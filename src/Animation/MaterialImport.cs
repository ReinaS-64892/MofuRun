using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using Unilacrum.Yaml;
using N=System.Numerics;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<(string,long),string> externalMaterials=new();

    bool HasMaterialFile(ResourceReference link)=>link.Guid!=null && resourceFiles.TryGetValue(link.Guid,out var path)
        && path.EndsWith(".mat",StringComparison.OrdinalIgnoreCase);

    V MaterialFields(ResourceReference link)
    {
        var visited=new HashSet<(string,long)>();
        var layers=new Stack<V>();
        while(true)
        {
            if(!HasMaterialFile(link))return null;
            string path=resourceFiles[link.Guid];
            if(visited.Count>=128 || !visited.Add((path,link.FileId)))
                throw new InvalidDataException($"Circular or excessively deep material variant {path}:{link.FileId}");
            using var stream=File.OpenRead(path);
            var document=UnityYamlFile.Read(stream).Documents.SingleOrDefault(d=>d.FileId==link.FileId);
            if(document==null && layers.Count!=0)return null;
            if(document==null)throw new InvalidDataException($"No material {link.FileId} in {path}");
            var fields=V.FromDocument(YamlProtobuf.ToDocument(document))["Material"];
            layers.Push(fields);
            if(Field(fields,"m_Parent") is not {} pointer)break;
            var parent=new ResourceReference(pointer);
            if(parent.IsNull)break;
            // Non-shader overrides (render queue, instancing, GI, etc.) have
            // their own serialized mask. Leave these variants external.
            if(Number(fields,"m_ModifiedSerializedProperties")!=0)return null;
            link=parent.IsLocal?new ResourceReference(V.Reference(parent.FileId,link.Guid,2)):parent;
        }
        var basis=layers.Pop();
        if(layers.Count==0)return basis;
        if(Field(basis,"m_Shader")==null || Field(basis,"m_SavedProperties")==null)return null;
        // Overrides are per shader property. A texture environment includes
        // its scale and offset, and an explicit null texture is an override.
        var merged=basis.Entries.ToDictionary(e=>e.Key.Scalar,e=>e.Value);
        var values=new Dictionary<string,(string Group,V Value)>(StringComparer.Ordinal);
        string[] groups=["m_TexEnvs","m_Floats","m_Ints","m_Colors"];
        foreach(var layer in layers.Prepend(basis))
        {
            var saved=Field(layer,"m_SavedProperties");
            foreach(var group in groups)
                foreach(var item in Items(Field(saved,group)).SelectMany(v=>v.Entries))
                    values[item.Key.Scalar]=(group,item.Value);
            foreach(var key in new[]{"m_Name","m_ValidKeywords","disabledShaderPasses","stringTagMap"})
                if(Field(layer,key) is {} value)merged[key]=value;
        }
        merged["m_SavedProperties"]=V.Mapping(groups.Select(group=>(group,
            V.Sequence(values.Where(v=>v.Value.Group==group).Select(v=>V.Mapping((v.Key,v.Value.Value))).ToArray()))).ToArray());
        return V.Mapping(merged.Select(e=>(e.Key,e.Value)).ToArray());
    }

    // Import only the material model supported by SceneMaterial. Other shaders
    // stay as external links and must not be optimized as if they were Standard.
    Material ReadMaterialAsset(ResourceReference link,string existing=null)
    {
        string id=existing??link.Guid+"-"+link.FileId;
        if(existing==null)inputMaterials.Add(id);
        SceneMaterial External()=>existing==null ? Scene.AddExternalMaterial(id,link.Guid,link.FileId,link.Type??2) : Scene.Materials[id];
        var fields=MaterialFields(link);
        if(fields==null)return BindMaterial(External());
        var shader=new ResourceReference(fields["m_Shader"]);
        bool standard=shader is {Guid:"0000000000000000f000000000000000", FileId:46};
        var saved=Field(fields,"m_SavedProperties");
        IEnumerable<(string Name,V Value)> Entries(string group)=>Items(Field(saved,group))
            .SelectMany(e=>e.Entries).Select(e=>(e.Key.Scalar,e.Value));
        var textures=Entries("m_TexEnvs").Where(pair=>Field(pair.Value,"m_Texture") is {} pointer &&
            !new ResourceReference(pointer).IsNull).ToList();
        if(!standard || saved==null || textures.Any(tex=>tex.Name is not ("_MainTex" or "_BumpMap" or "_EmissionMap")))
        {
            var external=External();
            if(saved!=null)CaptureSourceMaterial(id,fields,saved,shader);
            return BindMaterial(external);
        }
        var colors=Entries("m_Colors").ToDictionary(e=>e.Name,e=>e.Value);
        var values=Entries("m_Floats").ToDictionary(e=>e.Name,e=>float.Parse(e.Value.Scalar,Invariant));
        static N.Vector4 ColorOf(V color)=>new(Number(color,"r",1),Number(color,"g",1),Number(color,"b",1),Number(color,"a",1));
        var color=ColorOf(colors.GetValueOrDefault("_Color"));
        var bindings=new List<SceneTextureBinding>();
        foreach(var (name,value) in textures)
        {
            var property=name switch { "_BumpMap"=>"NormalMap", "_EmissionMap"=>"EmissiveColor", _=>"DiffuseColor" };
            var image=(Texture2D)ResolveRenderingAsset(typeof(Texture2D),new ResourceReference(value["m_Texture"]));
            var scale=Field(value,"m_Scale");
            var offset=Field(value,"m_Offset");
            bindings.Add(new(image.Id,property,image.name,"",new N.Matrix3x2(Number(scale,"x",1),0,0,Number(scale,"y",1),
                Number(offset,"x"),Number(offset,"y")),image.wrapModeU==TextureWrapMode.Clamp,image.wrapModeV==TextureWrapMode.Clamp,true));
        }
        if(existing!=null)Scene.DetachExternalMaterial(id);
        var material=Scene.AddStandardMaterial(id,new(color.X,color.Y,color.Z),values.GetValueOrDefault("_Glossiness",.5f),
            values.GetValueOrDefault("_Mode")>=2,bindings,color.W,colors.TryGetValue("_EmissionColor",out var e)?ColorOf(e):null,
            normalScale:bindings.Any(b=>b.IsNormalMap)?values.GetValueOrDefault("_BumpScale",1):null);
        var result=BindMaterial(material);
        result.name=Field(fields,"m_Name")?.Scalar??id;
        return result;
    }
}
