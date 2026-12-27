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
    readonly Dictionary<string,Dictionary<long,SceneMaterial>> modelMaterials=new(StringComparer.OrdinalIgnoreCase);

    // UfbxBackend exports the material index as material-N. Resolve names only
    // when a fileID actually addresses an FBX material. Never infer the index
    // from the order of the importer's ID table.
    SceneMaterial ModelMaterial(ResourceReference link)
    {
        if(link.Guid==null || !resourceFiles.TryGetValue(link.Guid,out var path) ||
            !path.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase))return null;
        if(modelMaterials.TryGetValue(link.Guid,out var ready))return ready.GetValueOrDefault(link.FileId);
        var names=NamedIds(path);
        bool declared=names.Keys.Any(k=>k.Item1==21);
        if(!declared && link.FileId!=2100000)return null;
        var materials=LoadModel(link.Guid).Scene.Materials.Values;
        var ids=modelMaterials[link.Guid]=new();
        if(!declared)
        {
            if(materials.Count()==1)ids.Add(2100000,materials.Single());
            return ids.GetValueOrDefault(link.FileId);
        }
        var bytes=File.ReadAllBytes(path);
        var error=new byte[1024];
        var handle=UfbxNative.ul_load(bytes,(nuint)bytes.Length,error,(nuint)error.Length);
        if(handle==IntPtr.Zero)throw new InvalidDataException(Encoding.UTF8.GetString(error).TrimEnd('\0'));
        try
        {
            foreach(var source in materials)
            {
                if(!source.Id.StartsWith("material-",StringComparison.Ordinal) ||
                    !int.TryParse(source.Id.AsSpan(9),out int index) || index<0)continue;
                var name=Marshal.PtrToStringUTF8(UfbxNative.ul_material_name(handle,index));
                if(name!=null && names.TryGetValue((21,name),out long id) && !ids.TryAdd(id,source))
                    throw new InvalidDataException($"Ambiguous FBX material {name} in {path}");
            }
        }
        finally { UfbxNative.ul_free(handle); }
        return ids.GetValueOrDefault(link.FileId);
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
            slot.Id=guid+"-"+slot.Id;
            return SceneTextureBinding.FromWire(slot);
        });
        if(source.Smoothness is {} smoothness)
            return Scene.AddStandardMaterial(id,source.BaseColor,smoothness,source.IsTransparent,bindings,source.Opacity,
                source.EmissionColor,source.EmissionColor==null?null:source.EmissionMode,source.NormalScale);
        return Scene.AddHdrMaterial(id,source.BaseColor,bindings,source.Opacity);
    }
}
