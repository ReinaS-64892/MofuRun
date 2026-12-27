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

    // Import only the material model supported by SceneMaterial. Other shaders
    // stay as external links and must not be optimized as if they were Standard.
    Material ReadMaterialAsset(ResourceReference link,string existing=null)
    {
        string path=resourceFiles[link.Guid];
        using var stream=File.OpenRead(path);
        var document=UnityYamlFile.Read(stream).Documents.SingleOrDefault(d=>d.FileId==link.FileId)
            ?? throw new InvalidDataException($"No material {link.FileId} in {path}");
        V fields=V.FromDocument(YamlProtobuf.ToDocument(document))["Material"];
        string id=existing??link.Guid+"-"+link.FileId;
        if(existing==null)inputMaterials.Add(id);
        var shader=new ResourceReference(fields["m_Shader"]);
        bool standard=shader is {Guid:"0000000000000000f000000000000000", FileId:46};
        var saved=Field(fields,"m_SavedProperties");
        IEnumerable<(string Name,V Value)> Entries(string group)=>Items(Field(saved,group))
            .SelectMany(e=>e.Entries).Select(e=>(e.Key.Scalar,e.Value));
        var textures=Entries("m_TexEnvs").Where(pair=>Field(pair.Value,"m_Texture") is {} pointer &&
            !new ResourceReference(pointer).IsNull).ToList();
        bool inherited=Field(fields,"m_Parent") is {} parent && !new ResourceReference(parent).IsNull;
        if(!standard || saved==null || textures.Any(tex=>tex.Name is not ("_MainTex" or "_BumpMap" or "_EmissionMap"))
            || inherited)
        {
            var external=existing==null ? Scene.AddExternalMaterial(id,link.Guid,link.FileId,link.Type??2) : Scene.Materials[id];
            if(saved!=null && !inherited)CaptureSourceMaterial(id,fields,saved,shader);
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
