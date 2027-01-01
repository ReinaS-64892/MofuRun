using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using Unilacrum.AssetBundle;
using N=System.Numerics;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<(string,long),string> externalMaterials=new();

    bool HasMaterialFile(ResourceReference link)=>link.Guid!=null && resourceFiles.TryGetValue(link.Guid,out var path)
        && Path.GetExtension(path).ToLowerInvariant() is ".mat" or ".asset";

    // Normalize local texture references before merging variant properties,
    // while the GUID of the file containing each layer is still known.
    V QualifyTextures(V fields,string guid,bool clearMissing)
    {
        if(Field(Field(fields,"m_SavedProperties"),"m_TexEnvs") is not {} slots)return fields;
        static V Map(V source,Func<string,V,V> convert)=>V.Mapping(source.Entries
            .Select(e=>(e.Key.Scalar,convert(e.Key.Scalar,e.Value))).ToArray());
        V Environment(string _,V value)=>Map(value,(key,item)=>
        {
            if(key!="m_Texture")return item;
            var link=new ResourceReference(item);
            if(clearMissing && tolerateMissing && !link.IsNull && !link.IsLocal && !resourceFiles.ContainsKey(link.Guid) && EmbeddedImage(link)==null &&
                MissingOptionalAsset(link,"material texture"))return V.Reference(0);
            return link.IsLocal ? V.Reference(link.FileId,guid,2):item;
        });
        var textures=V.Sequence(Items(slots).Select(entry=>Map(entry,Environment)).ToArray());
        return Map(fields,(key,value)=>key=="m_SavedProperties" ?
            Map(value,(name,data)=>name=="m_TexEnvs"?textures:data) : value);
    }

    static V MaterialDocument(string path,long id)
    {
        using var stream=File.OpenRead(path);
        Span<byte> header=stackalloc byte[12];
        if(stream.Read(header)==header.Length && System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[8..])==22)
            return SerializedAsset.Read(stream,id,21).Fields;
        stream.Position=0;
        var document=ImportCache.Yaml.ReadDocuments(stream).Documents.SingleOrDefault(d=>d.ClassId==21 && d.FileId==id);
        return document==null?null:V.FromDocument(document)["Material"];
    }

    static V ErrorMaterialFields(V fields)
    {
        var error=V.Mapping(("r",V.Text("1")),("g",V.Text("0")),("b",V.Text("1")),("a",V.Text("1")));
        return V.Mapping(("m_Name",Field(fields,"m_Name")??V.Text("Missing Shader")),
            ("m_SavedProperties",V.Mapping(("m_Colors",V.Sequence(V.Mapping(("_Color",error)))))));
    }

    // Bits observed by saving one override at a time in Unity 6000.0.67f1.
    // Unmodified fields are serialized too, often with default values.
    static readonly (long Bit,string Key)[] VariantSettings=[
        (2,"m_LightmapFlags"),(4,"m_EnableInstancingVariants"),(8,"m_DoubleSidedGI"),(16,"m_CustomRenderQueue")
    ];

    V MaterialFields(ResourceReference link,bool clearMissing=false,bool preview=false,Action<string> diagnostic=null)
    {
        var visited=new HashSet<(string,long)>();
        var layers=new Stack<V>();
        bool orphan=false;
        while(true)
        {
            if(!HasMaterialFile(link))
            {
                if(layers.Count!=0 && tolerateMissing && MissingProjectAsset(link.Guid))
                {
                    orphan=true;
                    break;
                }
                string reason=resourceFiles.TryGetValue(link.Guid,out var file)
                    ? "unsupported source "+Path.GetExtension(file) : "source outside the asset index";
                diagnostic?.Invoke($"{(layers.Count==0?"Material":"Parent material")} {link.Guid}:{link.FileId}, {reason}.");
                return null;
            }
            string path=resourceFiles[link.Guid];
            if(visited.Count>=128 || !visited.Add((path,link.FileId)))
                throw new InvalidDataException($"Circular or excessively deep material variant {path}:{link.FileId}");
            var fields=MaterialDocument(path,link.FileId);
            if(fields==null && layers.Count!=0)
            {
                if(!tolerateMissing)
                {
                    diagnostic?.Invoke($"Parent material {link.Guid}:{link.FileId} is absent from its source file.");
                    return null;
                }
                orphan=true;
                break;
            }
            if(fields==null)throw new InvalidDataException($"No material {link.FileId} in {path}");
            fields=QualifyTextures(fields,link.Guid,clearMissing);
            layers.Push(fields);
            if(Field(fields,"m_Parent") is not {} pointer)break;
            var parent=new ResourceReference(pointer);
            if(parent.IsNull)break;
            link=parent.IsLocal?new ResourceReference(V.Reference(parent.FileId,link.Guid,2)):parent;
        }
        var basis=layers.Pop();
        if(orphan)
        {
            // Unity 6000 reloads the closest surviving variant with its own
            // shader, saved overrides and shader defaults for inherited values.
            WarnMissing($"Missing parent material {link.Guid}:{link.FileId}. Using the surviving variant's shader and saved properties.");
            var shader=Field(basis,"m_Shader") is {} pointer ? new ResourceReference(pointer) : null;
            if(shader==null || shader.IsNull || MissingProjectAsset(shader.Guid))
            {
                if(!preview)
                {
                    diagnostic?.Invoke("Missing variant shader and parent material.");
                    return null;
                }
                diagnostic?.Invoke("Missing variant shader. Approximating Unity's InternalErrorShader with magenta.");
                return ErrorMaterialFields(basis);
            }
        }
        if(layers.Count==0)return basis;
        if(Field(basis,"m_Shader")==null || Field(basis,"m_SavedProperties")==null)
        {
            diagnostic?.Invoke($"Base material '{Field(basis,"m_Name")?.Scalar}' lacks a shader or saved properties.");
            return null;
        }
        var merged=basis.Entries.ToDictionary(e=>e.Key.Scalar,e=>e.Value);
        foreach(var layer in layers)
        {
            long mask=long.Parse(Field(layer,"m_ModifiedSerializedProperties")?.Scalar??"0",Invariant);
            long remaining=mask;
            foreach(var (bit,key) in VariantSettings)
            {
                if((mask&bit)==0 || Field(layer,key) is not {} value)continue;
                merged[key]=value;
                remaining&=~bit;
            }
            if(remaining==0)continue;
            string reason=$"Material variant '{Field(layer,"m_Name")?.Scalar}' has unsupported or incomplete serialized overrides "+
                $"(m_ModifiedSerializedProperties={mask}, unresolved bits 0x{remaining:X}).";
            diagnostic?.Invoke(preview?reason+" Inheriting parent render settings for those bits.":reason);
            if(!preview)return null;
        }
        // Overrides are per shader property. A texture environment includes
        // its scale and offset, and an explicit null texture is an override.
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
        ImportMaterialImages(textures.Select(pair=>new ResourceReference(pair.Value["m_Texture"])));
        var bindings=new List<SceneTextureBinding>();
        foreach(var (name,value) in textures)
        {
            var property=name switch { "_BumpMap"=>"NormalMap", "_EmissionMap"=>"EmissiveColor", _=>"DiffuseColor" };
            var pointer=new ResourceReference(value["m_Texture"]);
            if(tolerateMissing && !resourceFiles.ContainsKey(pointer.Guid) && EmbeddedImage(pointer)==null &&
                MissingOptionalAsset(pointer,"material texture"))continue;
            var image=(Texture2D)ResolveRenderingAsset(typeof(Texture2D),pointer);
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
