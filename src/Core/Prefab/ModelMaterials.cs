using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using Unilacrum;
using Unilacrum.Prefabs;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    sealed class ModelResources
    {
        internal readonly Dictionary<long,SceneMaterial> Materials=new();
        internal readonly Dictionary<string,string> Images=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,byte[]> Embedded=new(StringComparer.Ordinal);
    }
    readonly Dictionary<string,ModelResources> modelResources=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> imageGuids=new(StringComparer.Ordinal);

    // UfbxBackend exports the material index as material-N. Resolve each
    // imported name independently of the order in the importer's ID table.
    SceneMaterial ModelMaterial(ResourceReference link)
    {
        if(link.Guid==null || !resourceFiles.TryGetValue(link.Guid,out var path) ||
            !IsModel(path))return null;
        return ResourcesForModel(link.Guid).Materials.GetValueOrDefault(link.FileId);
    }

    [DllImport("mofurun_ufbx",CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr mofu_texture_content(IntPtr scene,int index,out nuint length);

    static byte[] EmbeddedImage(IntPtr handle,int index)
    {
        try
        {
            var pointer=mofu_texture_content(handle,index,out var length);
            if(pointer==IntPtr.Zero || length is 0 or >268435456)
                throw new InvalidDataException($"Invalid embedded FBX texture {index}");
            var buffer=new byte[(int)length];
            Marshal.Copy(pointer,buffer,0,buffer.Length);
            return buffer;
        }
        catch(Exception e) when(e is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new NotSupportedException("Embedded FBX images require ./build-ufbx.sh and a rebuild of MofuRun.",e);
        }
    }

    ModelResources ResourcesForModel(string guid)
    {
        if(modelResources.TryGetValue(guid,out var ready))return ready;
        var path=resourceFiles[guid];
        var ids=ModelIdentities(path);
        bool declared=ids.HasMaterialIds;
        var materials=LoadModel(guid).Scene.Materials.Values;
        var resources=modelResources[guid]=new();
        if(!declared && materials.Count()==1)resources.Materials.Add(FbxObjectIds.SingleMaterialId,materials.Single());
        if(!declared && !materials.Any(m=>m.Textures.Count!=0))return resources;
        var bytes=File.ReadAllBytes(path);
        var error=new byte[1024];
        var handle=path.EndsWith(".obj",StringComparison.OrdinalIgnoreCase)
            ? UfbxNative.ul_load_obj(bytes,(nuint)bytes.Length,error,(nuint)error.Length)
            : UfbxNative.ul_load(bytes,(nuint)bytes.Length,error,(nuint)error.Length);
        if(handle==IntPtr.Zero)throw new InvalidDataException(Encoding.UTF8.GetString(error).TrimEnd('\0'));
        try
        {
            foreach(var source in materials)
            {
                if(!source.Id.StartsWith("material-",StringComparison.Ordinal) ||
                    !int.TryParse(source.Id.AsSpan(9),out int index) || index<0)continue;
                var name=Marshal.PtrToStringUTF8(UfbxNative.ul_material_name(handle,index));
                if(name!=null && ids.TryGetMaterial(name,out long id) && !resources.Materials.TryAdd(id,source))
                    throw new InvalidDataException($"Ambiguous FBX material {name} in {path}");
                int slots=UfbxNative.ul_texture_count(handle,index);
                for(int slot=0;slot<slots;slot++)
                {
                    int image=UfbxNative.ul_texture_transforms(handle,index,slot,out _,out var file,out _,out _,new float[10]);
                    string key="texture-"+image;
                    if(image<0 || source.Textures.FirstOrDefault(t=>t.Id==key) is not {} binding)continue;
                    if(binding.Embedded)
                    {
                        if(!resources.Embedded.ContainsKey(key))resources.Embedded[key]=EmbeddedImage(handle,image);
                        continue;
                    }
                    // Match the FBX connection exactly against the asset index.
                    // No filesystem access based on a path supplied by a model.
                    var relative=Marshal.PtrToStringUTF8(file)?.Replace('\\','/');
                    if(string.IsNullOrEmpty(relative) || Path.IsPathRooted(relative) || relative.Contains(':'))continue;
                    string candidate=Path.GetFullPath(relative,Path.GetDirectoryName(path));
                    if(imageGuids.TryGetValue(candidate,out var texture))resources.Images[key]=texture;
                }
            }
        }
        finally { UfbxNative.ul_free(handle); }
        return resources;
    }

    readonly HashSet<(string,long)> resolvingMaterials=new();
    Material BindModelMaterial(ResourceReference link,SceneMaterial model,string existing=null)
    {
        var key=(link.Guid,link.FileId);
        if(!resolvingMaterials.Add(key) || resolvingMaterials.Count>128)
            throw new InvalidDataException($"Circular or excessively deep FBX material remap {link.Guid}:{link.FileId}");
        try
        {
            Material result;
            if(model.External is {} remap)
                result=LinkedMaterial(V.Reference(remap.FileId,remap.Guid,remap.Type??2));
            else
            {
                var id=existing??link.Guid+"-"+model.Id;
                if(!Materials.TryGetValue(id,out result))
                {
                    if(existing!=null)Scene.DetachExternalMaterial(id);
                    result=BindMaterial(AddModelMaterial(link.Guid,model,id));
                }
            }
            externalMaterials[key]=result.Id;
            if(existing!=null)Materials[existing]=result;
            return result;
        }
        finally {resolvingMaterials.Remove(key);}
    }

    SceneMaterial AddModelMaterial(string guid,SceneMaterial source,string id)
    {
        inputMaterials.Add(id);
        if(Scene.Materials.TryGetValue(id,out var known))return known;
        var bindings=source.Textures.Select(t=>
        {
            var slot=t.ToWire();
            var resources=ResourcesForModel(guid);
            if(resources.Embedded.TryGetValue(slot.Id,out var bytes))
            {
                slot.Id=guid+"-"+slot.Id;
                if(!Scene.Textures.ContainsKey(slot.Id))
                {
                    using var stream=new MemoryStream(bytes,false);
                    DecodeTexture(slot.Id,t.FileName.Length>0?t.FileName:slot.Id,stream,new()
                    {
                        ["textureType"]=t.IsNormalMap?1:0,["wrapU"]=t.ClampU?1:0,["wrapV"]=t.ClampV?1:0
                    });
                }
            }
            else if(resources.Images.TryGetValue(slot.Id,out var image))
            {
                slot.Id=ReadTextureAsset(image);
                slot.Embedded=true;
            }
            else slot.Id=guid+"-"+slot.Id;
            return SceneTextureBinding.FromWire(slot);
        });
        if(source.Smoothness is {} smoothness)
            return Scene.AddStandardMaterial(id,source.BaseColor,smoothness,source.IsTransparent,bindings,source.Opacity,
                source.EmissionColor,source.EmissionColor==null?null:source.EmissionMode,source.NormalScale);
        return Scene.AddHdrMaterial(id,source.BaseColor,bindings,source.Opacity);
    }
}
