using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Unilacrum;
using static MofuRun.PlaybackFields;
using F=Unilacrum.SnapshotField;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // A property table can identify obsolete material properties. A shader
    // with a known GUID also enables upstream AAO texture and UV analysis.
    readonly Dictionary<string,Shader> capturedShaders=new(StringComparer.Ordinal);
    // AAO registers built-ins by object identity. Keep the process-wide
    // Shader.Find instances free of document-specific snapshot references.
    readonly Dictionary<Shader,ObjectSnapshot> builtinShaders=new();
    ObjectSnapshot ShaderSnapshot(Shader shader)=>shader ? shader.Origin??builtinShaders.GetValueOrDefault(shader) : null;

    Shader CapturedShader(string key)
    {
        if(capturedShaders.TryGetValue(key,out var shader))return shader;
        shader=capturedShaders[key]=new Shader{name=key,Imported=true};
        if(!Root.Node.Snapshots.TryGetValue(key,out var data) || data.TypeName!="Shader")return shader;
        if(data.Fields.TextOf("guid")==BuiltinExtra && Shader.Builtin(data.Fields.IntOf("fileID")) is {} builtin)
        {
            builtinShaders[builtin]=data;
            return capturedShaders[key]=builtin;
        }
        shader.Origin=data;
        shader.name=data.Fields.TextOf("name",key);
        foreach(var prop in data.Fields.Rows("m_PropInfo").Rows("m_Props"))
        {
            string name=prop.Children.TextOf("m_Name");
            int type=prop.Children.IntOf("m_Type",-1);
            if(name.Length==0 || type is <0 or >5)
                return capturedShaders[key]=new Shader{name=shader.name,Imported=true,Origin=data};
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

    static F TextureSlot(string name,string id,F scale,F offset,F external)
    {
        var property=S("property",name);
        var link=Link("texture","Texture2D",id);
        return external==null?Row("TextureSlot",property,link,scale,offset):
            Row("TextureSlot",property,link,scale,offset,external);
    }

    bool LoadCapturedMaterial(Material mat)
    {
        if(!Root.Node.Snapshots.TryGetValue("AvatarMaterial."+mat.Id,out var data) || data.TypeName!="Material")
            return false;
        var fields=data.Fields;
        mat.Origin=data;
        mat.name=fields.TextOf("name",mat.Id);
        mat.shader=CapturedShader(fields.TextOf("shader"));
        mat.renderQueue=fields.IntOf("queue",-1);
        if(mat.shader.SavedPropertiesOnly)
        {
            foreach(var slot in fields.Rows("textureSlots"))mat.shader.Declare(slot.Children.TextOf("property"),ShaderPropertyType.Texture);
            foreach(var entry in fields.Rows("m_Floats"))mat.shader.Declare(entry.Children.TextOf("first"),ShaderPropertyType.Float);
            foreach(var entry in fields.Rows("m_Ints"))mat.shader.Declare(entry.Children.TextOf("first"),ShaderPropertyType.Int);
            foreach(var entry in fields.Rows("m_Colors"))mat.shader.Declare(entry.Children.TextOf("first"),ShaderPropertyType.Color);
        }
        foreach(var keyword in fields.Rows("m_ValidKeywords"))mat.keywords.Add(keyword.GetValue<string>());
        foreach(var pass in fields.Rows("disabledShaderPasses"))mat.disabledPasses.Add(pass.GetValue<string>());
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
        bool resolved=false;
        foreach(var slot in fields.Rows("textureSlots"))
        {
            string name=slot.Children.TextOf("property");
            var scale=slot.Children.Rows("m_Scale");
            var offset=slot.Children.Rows("m_Offset");
            string id=slot.Children.TextOf("texture");
            // One unavailable image must not hide every other property from
            // NDMF. Keep its identity, and retry when a later build supplies it.
            var external=slot.Children.Find("externalTexture");
            if(id.Length==0 && external!=null && external.Children.IntOf("fileID")==2800000)
            {
                string guid=external.Children.TextOf("guid");
                if(Scene.Textures.ContainsKey(guid) || (resourceFiles.TryGetValue(guid,out var path) && ImagePath(path)))
                {
                    id=ReadTextureAsset(guid);
                    resolved=true;
                }
            }
            if(id.Length!=0 && inputMaterials.Contains(mat.Id))inputTextures.Add(id);
            mat.SetTexture(name,id.Length==0?null:TextureAsset(id));
            if(id.Length==0 && external!=null)mat.unresolvedSlots.Add(Shader.PropertyToID(name));
            mat.SetVector(name+"_ST",new(scale.FloatOf("x",1),scale.FloatOf("y",1),offset.FloatOf("x"),offset.FloatOf("y")));
        }
        if(resolved)SaveCapturedMaterial(mat);
        return true;
    }

    void SaveCapturedMaterial(Material material)
    {
        var source=material.Origin;
        var fields=source.Fields.ToDictionary(f=>f.Name);
        // Keep the captured render settings and any fields unknown to
        // the editor. Rebuild the editable tables from the live material so
        // new properties, replacements and removals all survive a round trip.
        if(ShaderSnapshot(material.shader) is {} shader)
            fields["shader"]=Link("shader","Shader",shader.Key);
        else if(material.shader!=capturedShaders.GetValueOrDefault(source.Fields.TextOf("shader")))
            throw new System.IO.InvalidDataException($"Cannot save replacement shader '{material.shader?.name}' on material '{material.name}' without a shader snapshot.");
        fields["name"]=S("name",material.name);
        fields["queue"]=I("queue",material.renderQueue);
        fields["m_ValidKeywords"]=Vec("m_ValidKeywords","string",material.keywords.Select(k=>S("data",k)));
        fields["disabledShaderPasses"]=Vec("disabledShaderPasses","string",material.disabledPasses.Select(k=>S("data",k)));
        fields["stringTagMap"]=Vec("stringTagMap","pair",material.tags.Select(p=>Pair(p.Key,S("second",p.Value))));
        static F Pair(string key,F value)=>Row("pair",S("first",key),value);
        static F Vector(string key,Vector2 v)=>F.Group(key,"Vector2",[N("x",v.x),N("y",v.y)]);
        static F Color(Vector4 v)=>F.Group("second","ColorRGBA",[N("r",v.x),N("g",v.y),N("b",v.z),N("a",v.w)]);

        var integers=source.Fields.Rows("m_Ints").Select(p=>p.Children.TextOf("first")).ToHashSet();
        var colors=source.Fields.Rows("m_Colors").Select(p=>p.Children.TextOf("first")).ToHashSet();
        var floats=new List<F>();
        var ints=new List<F>();
        foreach(var (id,value) in material.scalars)
        {
            var key=Shader.IDToProperty(id);
            if(integers.Contains(key))ints.Add(Pair(key,I("second",(int)value)));
            else floats.Add(Pair(key,N("second",value)));
        }
        fields["m_Floats"]=Vec("m_Floats","pair",floats);
        fields["m_Ints"]=Vec("m_Ints","pair",ints);
        fields["m_Colors"]=Vec("m_Colors","pair",material.vectors
            .Select(p=>(Name:Shader.IDToProperty(p.Key),p.Value))
            .Where(p=>colors.Contains(p.Name) || !p.Name.EndsWith("_ST",StringComparison.Ordinal))
            .Select(p=>Pair(p.Name,Color(p.Value))));
        var slots=source.Fields.Rows("textureSlots").DistinctBy(p=>p.Children.TextOf("property"))
            .ToDictionary(p=>p.Children.TextOf("property"),p=>p.Children.Find("externalTexture"));
        fields["textureSlots"]=Vec("textureSlots","TextureSlot",material.textures
            .Where(p=>p.Value || slots.ContainsKey(Shader.IDToProperty(p.Key))).Select(p=>
        {
            string name=Shader.IDToProperty(p.Key);
            return TextureSlot(name,p.Value?ExportTexture(p.Value):"",
                Vector("m_Scale",material.GetTextureScale(name)),Vector("m_Offset",material.GetTextureOffset(name)),
                material.unresolvedSlots.Contains(p.Key)?slots.GetValueOrDefault(name):null);
        }));
        material.Origin=new("AvatarMaterial."+material.Id,source.TypeName,fields.Values,source.TypeNamespace,
            source.AssemblyName,source.MonoScriptAssemblyName);
        Store(material.Origin);
    }
}
