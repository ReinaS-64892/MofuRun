using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using Unilacrum;
using N = System.Numerics;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<string,Texture2D> textures=new();
    readonly Dictionary<Texture,string> outputTextures=new();

    Texture2D TextureAsset(string id,byte[] decodedSource=null)
    {
        if (textures.TryGetValue(id,out var tex)) return tex;
        var input=Scene.Textures[id];
        tex=new Texture2D(input.Width,input.Height,TextureFormat.RGBA32,input.MipCount,input.Linear) {
            name=input.Name,Id=id,wrapModeU=(TextureWrapMode)input.WrapU,wrapModeV=(TextureWrapMode)input.WrapV,
            filterMode=(FilterMode)input.Filter, anisoLevel=input.Aniso, mipMapBias=input.MipBias
        };
        input.Rgba32.CopyTo(MemoryMarshal.AsBytes(tex.pixels.AsSpan()));
        if(Root.Node.Snapshots.TryGetValue("AvatarTexture."+id,out var settings) && settings.TypeName is "Texture2D" or "Cubemap")
        {
            if((settings.Fields.Find("rawTextureData")??settings.Fields.Find("rgbaHalf")) is {} raw)
            {
                var format=raw.Name=="rgbaHalf" ? TextureFormat.RGBAHalf : (TextureFormat)settings.Fields.IntOf("m_TextureFormat");
                // A fresh serialized import has already validated and decoded every level.
                if(decodedSource!=null)tex.AttachEncoding(format,decodedSource);
                else
                {
                    tex.AttachEncoding(format,null);
                    tex.LoadRawTextureData(raw.GetValue<ReadOnlyMemory<byte>>().Span);
                }
            }
            tex.importedNormalMap=settings.Fields.FlagOf("normalMap");
            if(!settings.Fields.FlagOf("m_IsReadable",true))tex.Apply(false,true);
            tex.streamingMipmaps=settings.Fields.FlagOf("m_StreamingMipmaps");
            tex.streamingMipmapsPriority=settings.Fields.IntOf("m_StreamingMipmapsPriority");
        }
        return textures[id]=tex;
    }

    Texture2D EmbeddedImage(ResourceReference reference)
    {
        var guid=reference.Guid;
        // A Texture2D view of the same source is not a cube. Project images
        // must pass the TextureImporter metadata check in ImportCubemap.
        if(reference.FileId==8900000)
        {
            if(resourceFiles.ContainsKey(guid))return null;
            string cubeId=guid+":8900000";
            return Scene.Textures.ContainsKey(cubeId) &&
                Root.Node.Snapshots.TryGetValue("AvatarTexture."+cubeId,out var data) && data.TypeName=="Cubemap"
                ? TextureAsset(cubeId) : null;
        }
        foreach(var id in new[]{guid+":"+reference.FileId,guid+"-"+reference.FileId,guid})
            if(Scene.Textures.ContainsKey(id))return TextureAsset(id);
        return null;
    }

    UnityEngine.Object ResolveRenderingAsset(Type type,ResourceReference reference)
    {
        if(reference.IsNull) return null;
        string guid=reference.Guid;
        if(type==typeof(Material))
        {
            if(externalMaterials.TryGetValue((guid,reference.FileId),out var id)) return Materials[id];
            foreach(var key in new[]{guid+":"+reference.FileId,guid+"-"+reference.FileId,guid})
                if(Materials.TryGetValue(key,out var material))return material;
        }
        if(type.IsAssignableFrom(typeof(Texture2D)))
        {
            if(EmbeddedImage(reference) is {} texture)return texture;
            if(resourceFiles.ContainsKey(guid))return LoadTexture(guid,reference.FileId);
        }
        if(type==typeof(Material) && HasMaterialFile(reference))return ReadMaterialAsset(reference);
        if(type==typeof(Material) && ModelMaterial(reference) is {} source)return BindModelMaterial(reference,source);
        throw new InvalidDataException($"Missing {type.Name} resource {guid}:{reference.FileId}");
    }

    static string TextureKey(string property) => property switch
    {
        "Diffuse" or "DiffuseColor" or "BaseColor" or "Albedo" or "MainTex" => "_MainTex",
        "NormalMap" or "Bump" => "_BumpMap",
        "Emission" or "EmissiveColor" => "_EmissionMap",
        _ => property
    };

    void BindMaterials()
    {
        foreach (var input in Scene.Materials.Values.ToArray())
        {
            if(input.External is {} external)
            {
                if(ModelMaterial(external) is {} model)
                {
                    BindModelMaterial(external,model,input.Id);
                    continue;
                }
                externalMaterials.TryAdd((external.Guid,external.FileId),input.Id);
                if(HasMaterialFile(external) && !Root.Node.Snapshots.ContainsKey("AvatarMaterial."+input.Id))
                {
                    ReadMaterialAsset(external,input.Id);
                    continue;
                }
            }
            BindMaterial(input);
        }
    }

    Material BindMaterial(SceneMaterial input)
    {
        string id=input.Id;
        var mat=Materials[id]=new Material { Id=id,name=id,Imported=true };
        bool captured=LoadCapturedMaterial(mat);
        if(input.External!=null && !captured)
        {
            mat.shader=Shader.Find("External");
            mat.Modified=false;
            return mat;
        }
        if(!captured)
        {
            mat.SetVector("_Color",new(input.BaseColor.X,input.BaseColor.Y,input.BaseColor.Z,input.Opacity));
            mat.SetFloat("_Glossiness",input.Smoothness??0.5f);
            mat.SetFloat("_BumpScale",input.NormalScale??1);
            if(input.EmissionColor is {} emission) mat.SetVector("_EmissionColor",emission);
            if(input.EmitsLight)mat.keywords.Add("_EMISSION");
            if(input.Textures.Any(t=>!Scene.Textures.ContainsKey(t.Id) || mat.shader.FindPropertyIndex(TextureKey(t.Property))<0))
                mat.shader=Shader.Find("External");
        }
        foreach(var binding in input.Textures)
        {
            if(!Scene.Textures.ContainsKey(binding.Id)) continue;
            var key=captured?binding.Property:TextureKey(binding.Property);
            mat.SetTexture(key,TextureAsset(binding.Id));
            if(key=="_BumpMap")mat.keywords.Add("_NORMALMAP");
            var uv=binding.MaterialUVTransform;
            mat.SetVector(key+"_ST",new(uv.M11,uv.M22,uv.M31,uv.M32));
        }
        mat.Modified=false;
        return mat;
    }

    // The scene's RGBA8 preview stays consumable by older readers. Keep
    // authoritative native levels alongside it, including block padding.
    static IEnumerable<SnapshotField> NativeTextureFields(TextureFormat format,byte[] data,bool hdr=false)
    {
        if(format==TextureFormat.RGBA32 || data==null)yield break;
        if(hdr && format is TextureFormat.RGBAHalf or TextureFormat.RGBAFloat)
        {
            yield return SnapshotField.Scalar("rgbaHalf","bytes",format==TextureFormat.RGBAHalf?data:HalfPreview(data));
            if(format==TextureFormat.RGBAHalf)yield break;
        }
        yield return SnapshotField.Scalar("rawTextureData","bytes",data);
    }

    internal void CommitTexturePixels()
    {
        foreach(var entry in Scene.Data.Textures)
        {
            if(!textures.TryGetValue(entry.Id,out var image) || !image)continue;
            var key="AvatarTexture."+entry.Id;
            Root.Node.Snapshots.TryGetValue(key,out var snapshot);
            var raw=snapshot?.Fields.Find("rawTextureData")??snapshot?.Fields.Find("rgbaHalf");
            var bytes=image.StoredBytes;
            if(raw!=null && bytes!=null && snapshot.Fields.IntOf("m_TextureFormat")==(int)image.format &&
                raw.GetValue<ReadOnlyMemory<byte>>().Span.SequenceEqual(bytes))continue;
            image.RefreshPreview();
            var rgba=MemoryMarshal.AsBytes(image.ReadPixelsSpan);
            bool changed=!rgba.SequenceEqual(entry.Rgba32.Span);
            if(changed)entry.Rgba32=Google.Protobuf.ByteString.CopyFrom(rgba);
            if(raw==null && bytes==null && !(changed && snapshot?.Fields.Any(f=>f.Name is "sourceFloat" or "sourceHalf")==true))continue;
            var fields=snapshot?.Fields.Where(f=>f.Name is not ("rawTextureData" or "rgbaHalf" or "sourceFloat" or "sourceHalf" or "m_TextureFormat"))??[];
            Store(new(key,snapshot?.TypeName??"Texture2D",[
                ..fields,I("m_TextureFormat",(int)image.format),
                ..NativeTextureFields(image.format,bytes,snapshot?.Fields.Find("rgbaHalf")!=null)]));
        }
    }

    string ExportTexture(Texture texture)
    {
        if(texture.Id!=null) return texture.Id;
        if(outputTextures.TryGetValue(texture,out var existing)) return existing;
        string id;
        int next=1;
        do id="texture-mofu-"+next++; while(Scene.Textures.ContainsKey(id));
        if(texture is Texture2D source)source.RefreshPreview();
        Scene.AddTexture(id,texture.name,texture.width,texture.height,MemoryMarshal.AsBytes(texture.ReadPixelsSpan),
            mipCount:(texture as Texture2D)?.mipmapCount ?? 1,linear:!texture.isDataSRGB,
            wrapU:(TextureWrap)texture.wrapModeU,wrapV:(TextureWrap)texture.wrapModeV,filter:(TextureFilter)texture.filterMode,
            aniso:texture.anisoLevel,mipBias:texture.mipMapBias);
        if(texture is Texture2D image && (image.streamingMipmaps || image.streamingMipmapsPriority!=0 ||
            image.format!=TextureFormat.RGBA32))
            Store(new("AvatarTexture."+id,"Texture2D",[
                I("m_TextureFormat",image.format==TextureFormat.RGBA32 ? -1 : (int)image.format),
                ..NativeTextureFields(image.format,image.StoredBytes),
                B("m_StreamingMipmaps",image.streamingMipmaps),
                I("m_StreamingMipmapsPriority",image.streamingMipmapsPriority)]));
        return outputTextures[texture]=id;
    }

    // Generated SDK materials have no source .mat. Give them the same snapshot
    // shape as imports, including nonstandard slots and shader identity.
    internal void BindMobileMaterial(Material material)
    {
        var shader = Unilacrum.AssetBundle.AndroidShader.ForName(material.shader.name);
        // VQT keeps the SDK Flat ramp in a static Lazy. Resolve it for this project's SDK.
        if (shader.Name=="VRChat/Mobile/Toon Standard" &&
            material.GetTexture("_Ramp")==KRT.VRCQuestTools.Models.Unity.ToonStandardMaterialWrapper.RampTexture.Flat)
            material.SetTexture("_Ramp",QuestFlatRamp());
        var schema = ShaderSchema(new ResourceReference(ComponentValue.Reference(4800000,shader.Guid,3)));
        if (schema==null || schema.Fields.TextOf("name")=="")
            schema=new("ShaderProperties."+shader.Guid,"Shader",[S("name",shader.Name),S("guid",shader.Guid)]);
        if (schema.Fields.TextOf("name")!=shader.Name)
            throw new InvalidDataException("Unexpected SDK shader for "+shader.Name);
        Store(schema);
        // This only attaches the schema to the same SDK shader.
        int queue=material.renderQueue;
        material.shader=CapturedShader(schema.Key);
        material.renderQueue=queue;
        material.Origin=GeneratedMaterial(material,schema);
    }

    static ObjectSnapshot GeneratedMaterial(Material material,ObjectSnapshot schema) =>
        new("AvatarMaterial.generated","Material",[
            Link("shader","Shader",schema.Key),I("m_LightmapFlags",4),B("m_EnableInstancingVariants",material.enableInstancing),
            B("m_DoubleSidedGI",material.doubleSidedGI)]);

    Texture2D QuestFlatRamp() =>
        resourceFiles.ContainsKey("8ed41581528c4fa4fa11970aca4edb8d") ? LoadTexture("8ed41581528c4fa4fa11970aca4edb8d") : Texture2D.whiteTexture;

    string ExportMaterial(Material material)
    {
        if(!material) throw new InvalidDataException("Missing renderer material");
        // A Standard material acquires a shader snapshot on its first switch
        // to another shader. Keep opaque external materials opaque.
        bool promoted=false;
        if(material.Origin==null && material.shader!=Shader.Find("Standard") && ShaderSnapshot(material.shader) is {} schema &&
            (material.Id??material.CopiedFromId) is {} sourceId && Scene.Materials[sourceId].External==null)
        {
            material.Origin=GeneratedMaterial(material,schema);
            promoted=true;
        }
        if(material.Id!=null)
        {
            if(material.Modified)
            {
                bool captured=material.Origin?.TypeName=="Material";
                if(captured)SaveCapturedMaterial(material);
                var source=Scene.Data.Materials.First(m=>m.Id==material.Id);
                for(int i=source.Textures.Count-1;i>=0;i--)
                {
                    var dest=source.Textures[i];
                    if(promoted)dest.Property=TextureKey(dest.Property);
                    var key=captured?dest.Property:TextureKey(dest.Property);
                    if(!Scene.Textures.ContainsKey(dest.Id)) continue;
                    var changed=material.GetTexture(key);
                    if(!changed) source.Textures.RemoveAt(i);
                    else
                    {
                        dest.Id=ExportTexture(changed);
                        dest.Embedded=true;
                    }
                }
                material.Modified=false;
            }
            return material.Id;
        }
        string id;
        int next=1;
        do id="material-mofu-"+next++; while(Scene.Materials.ContainsKey(id));
        var input = material.CopiedFromId is {} original ? Scene.Materials[original] : null;
        if (material.Origin!=null || input?.External!=null)
        {
            // Clones referenced only by animation clips still need the full
            // material schema, including shader-specific texture slots.
            if(material.Origin==null)
            {
                if(material.Modified)throw new InvalidDataException("Cannot serialize edits to an opaque external material.");
                return material.Id=material.CopiedFromId;
            }
            if(input?.External is {} link)Scene.AddExternalMaterial(id,link.Guid,link.FileId,link.Type??2);
            else
            {
                // Captured materials already embedded in a package use shader
                // property names directly, even for non-standard texture slots.
                var textures=material.textures.Where(p=>p.Value).Select(p=>
                {
                    var key=Shader.IDToProperty(p.Key);
                    var scale=material.GetTextureScale(key);
                    var offset=material.GetTextureOffset(key);
                    return new SceneTextureBinding(ExportTexture(p.Value),key,BindingName(p.Value.name),"",
                        new N.Matrix3x2(scale.x,0,0,scale.y,offset.x,offset.y),embedded:true);
                });
                var tint=material.HasColor("_Color")?material.GetColor("_Color"):input==null ? Color.white :
                    new Color(input.BaseColor.X,input.BaseColor.Y,input.BaseColor.Z,input.Opacity);
                Scene.AddHdrMaterial(id,new(tint.r,tint.g,tint.b),textures,Mathf.Clamp01(tint.a));
            }
            material.Id=id;
            inputMaterials.Add(id);
            SaveCapturedMaterial(material);
            material.Modified=false;
            return id;
        }
        var bindings=new List<SceneTextureBinding>();
        foreach(var key in new[]{"_MainTex","_BumpMap","_EmissionMap","_MetallicGlossMap","_OcclusionMap"})
        {
            if(material.GetTexture(key) is not {} texture) continue;
            var property=key switch {"_MainTex"=>"DiffuseColor","_BumpMap"=>"NormalMap","_EmissionMap"=>"EmissiveColor",_=>key};
            var st=material.HasVector(key+"_ST") ? material.GetVector(key+"_ST") : new Vector4(1,1);
            bindings.Add(new SceneTextureBinding(ExportTexture(texture),property,"","",new N.Matrix3x2(st.x,0,0,st.y,st.z,st.w),
                texture.wrapModeU==TextureWrapMode.Clamp,texture.wrapModeV==TextureWrapMode.Clamp,true));
        }
        var color=material.HasColor("_Color")?material.GetColor("_Color"):Color.white;
        Scene.AddStandardMaterial(id,new(color.r,color.g,color.b),material.GetFloat("_Glossiness"),false,
            bindings,color.a,material.HasColor("_EmissionColor")?(N.Vector4)material.GetVector("_EmissionColor"):null,
            normalScale:bindings.Any(t=>t.IsNormalMap) ? material.GetFloat("_BumpScale") : null);
        material.Modified=false;
        return material.Id=id;
    }
}
