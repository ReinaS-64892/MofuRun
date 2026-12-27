using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Unilacrum;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // A property table can identify obsolete material properties. A shader
    // with a known GUID also enables upstream AAO texture and UV analysis.
    readonly Dictionary<string,Shader> capturedShaders=new(StringComparer.Ordinal);
    Shader CapturedShader(string key)
    {
        if(capturedShaders.TryGetValue(key,out var shader))return shader;
        shader=capturedShaders[key]=new Shader{name=key,Imported=true};
        if(!Root.Node.Snapshots.TryGetValue(key,out var data) || data.TypeName!="Shader")return shader;
        shader.name=data.Fields.TextOf("name",key);
        foreach(var prop in data.Fields.Rows("m_PropInfo").Rows("m_Props"))
        {
            string name=prop.Children.TextOf("m_Name");
            int type=prop.Children.IntOf("m_Type",-1);
            if(name.Length==0 || type is <0 or >5)
                return capturedShaders[key]=new Shader{name=shader.name,Imported=true};
            shader.Declare(name,(ShaderPropertyType)type);
            int id=Shader.PropertyToID(name);
            var f=prop.Children;
            // AvatarShader snapshots carry the four serialized defaults.
            // Range properties store their minimum and maximum after slot 0.
            if(f.Find("m_DefValue[0]")!=null)
            {
                float Value(int i)=>f.FloatOf($"m_DefValue[{i}]");
                switch((ShaderPropertyType)type)
                {
                    case ShaderPropertyType.Color or ShaderPropertyType.Vector:
                        shader.DefaultVectors[id]=new(Value(0),Value(1),Value(2),Value(3));
                        break;
                    case ShaderPropertyType.Float or ShaderPropertyType.Int or ShaderPropertyType.Range:
                        shader.DefaultFloats[id]=Value(0);
                        break;
                }
            }
            if(f.Find("defaultValue")!=null)shader.DefaultFloats[id]=f.FloatOf("defaultValue");
            if(f.Find("x")!=null)shader.DefaultVectors[id]=new(f.FloatOf("x"),f.FloatOf("y"),f.FloatOf("z"),f.FloatOf("w"));
            if(type==(int)ShaderPropertyType.Texture)shader.DefaultVectors[Shader.PropertyToID(name+"_ST")]=new(1,1,0,0);
        }
        shader.SavedPropertiesOnly=data.Fields.FlagOf("mofuRunSavedPropertiesOnly");
        string guid=data.Fields.TextOf("guid");
        if(Guid.TryParseExact(guid,"N",out _))
        {
            shader.Guid=guid;
            RegisterAssetPath(guid,AssetPath(guid)??guid,shader);
        }
        return shader;
    }

    bool LoadCapturedMaterial(Material mat)
    {
        if(!Root.Node.Snapshots.TryGetValue("AvatarMaterial."+mat.Id,out var data) || data.TypeName!="Material")
            return false;
        var fields=data.Fields;
        mat.Origin=data;
        mat.name=fields.TextOf("name",mat.Id);
        mat.shader=CapturedShader(fields.TextOf("shader"));
        if(mat.shader.SavedPropertiesOnly)
        {
            foreach(var slot in fields.Rows("textureSlots"))mat.shader.Declare(slot.Children.TextOf("property"),ShaderPropertyType.Texture);
            foreach(var entry in fields.Rows("m_Floats"))mat.shader.Declare(entry.Children.TextOf("first"),ShaderPropertyType.Float);
            foreach(var entry in fields.Rows("m_Ints"))mat.shader.Declare(entry.Children.TextOf("first"),ShaderPropertyType.Int);
            foreach(var entry in fields.Rows("m_Colors"))mat.shader.Declare(entry.Children.TextOf("first"),ShaderPropertyType.Color);
        }
        foreach(var keyword in fields.Rows("m_ValidKeywords"))mat.keywords.Add(keyword.GetValue<string>());
        foreach(var tag in fields.Rows("stringTagMap"))
            mat.tags[tag.Children.TextOf("first")]=tag.Children.TextOf("second");
        foreach(var value in fields.Rows("m_Floats"))
            mat.SetFloat(value.Children.TextOf("first"),value.Children.FloatOf("second"));
        foreach(var value in fields.Rows("m_Ints"))
            mat.SetInt(Shader.PropertyToID(value.Children.TextOf("first")),value.Children.IntOf("second"));
        foreach(var value in fields.Rows("m_Colors"))
        {
            var rgba=value.Children.Rows("second");
            mat.SetVector(value.Children.TextOf("first"),
                new(rgba.FloatOf("r"),rgba.FloatOf("g"),rgba.FloatOf("b"),rgba.FloatOf("a")));
        }
        foreach(var slot in fields.Rows("textureSlots"))
        {
            string name=slot.Children.TextOf("property");
            var scale=slot.Children.Rows("m_Scale");
            var offset=slot.Children.Rows("m_Offset");
            string id=slot.Children.TextOf("texture");
            if(id.Length!=0 && inputMaterials.Contains(mat.Id))inputTextures.Add(id);
            mat.SetTexture(name,id.Length==0?null:TextureAsset(id));
            mat.SetVector(name+"_ST",new(scale.FloatOf("x",1),scale.FloatOf("y",1),offset.FloatOf("x"),offset.FloatOf("y")));
        }
        return true;
    }

    void SaveCapturedMaterial(Material material)
    {
        var data=material.Origin.Data.Clone();
        foreach(var field in data.Fields)
        {
            var key=field.Name switch
            {
                "textureSlots"=>"property",
                "m_Floats" or "m_Colors"=>"first",
                _=>null
            };
            if(key==null)continue;
            Retain(field.Children,row=>
            {
                string name=row.Children.Single(f=>f.Name==key).Text;
                if(field.Name=="textureSlots" && row.Children.FirstOrDefault(f=>f.Name=="texture") is {} link)
                {
                    var texture=material.GetTexture(name);
                    link.Reference=texture?ExportTexture(texture):"";
                }
                return field.Name switch
                {
                    "textureSlots"=>material.HasTexture(name),
                    "m_Floats"=>material.HasFloat(name),
                    _=>material.HasVector(name)
                };
            });
        }
        Store(new(data));
    }
}
