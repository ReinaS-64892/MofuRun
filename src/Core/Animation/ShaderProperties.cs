using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Unilacrum;
using UnityEngine;
using UnityEngine.Rendering;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Only use a complete ShaderLab Properties block as evidence that a
    // material value is obsolete. Skip variants, preprocessor directives,
    // and unfamiliar syntax. No shader program is compiled or executed.
    static readonly Regex shaderToken=new("""
        \G(?:(?:\s+|//[^\n]*|/\*.*?\*/)*)(?:"(?<str>(?:[^"\\]|\\.)*)"|(?<id>\w+)|(?<other>.))
        """,RegexOptions.Singleline|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1));

    static ObjectSnapshot ReadShaderProperties(string path,string guid,Shader metadata=null)
    {
        string text=File.ReadAllText(path);
        int offset=0;
        string token=null;
        string Advance()
        {
            var match=shaderToken.Match(text,offset);
            if(!match.Success)throw new InvalidDataException("Incomplete ShaderLab property block");
            offset+=match.Length;
            string previous=token;
            token=match.Groups["str"].Success?"\""+match.Groups["str"].Value:
                match.Groups["id"].Success?match.Groups["id"].Value:match.Groups["other"].Value;
            return previous;
        }
        void Expect(string expected)
        {
            if(token!=expected)throw new InvalidDataException("Unsupported ShaderLab property declaration");
            Advance();
        }
        string Skip(string start,string end)
        {
            Expect(start);
            string first=token;
            int depth=1;
            while(depth>0)
            {
                if(token==start)depth++;
                if(token==end)depth--;
                Advance();
            }
            return first;
        }
        Advance();
        Expect("Shader");
        if(!token.StartsWith('"'))return null;
        string name=Advance()[1..];
        Expect("{");
        Expect("Properties");
        Expect("{");
        float Numeric()
        {
            string literal="";
            while(token is "+" or "-" or "." || char.IsAsciiDigit(token[0]) || token=="e" || token=="E")
            {
                literal+=Advance();
                if(literal.Length>64)throw new InvalidDataException("Invalid shader property default");
            }
            if(!float.TryParse(literal,System.Globalization.NumberStyles.Float,Invariant,out float value) || !float.IsFinite(value))
                throw new InvalidDataException("Unsupported shader property default");
            return value;
        }
        var declarations=new Dictionary<string,F>(StringComparer.Ordinal);
        while(token!="}")
        {
            var flags=ShaderPropertyFlags.None;
            while(token=="[")
            {
                var attribute=Skip("[","]");
                if(attribute=="Gamma")flags|=ShaderPropertyFlags.Gamma;
                if(attribute=="HDR")flags|=ShaderPropertyFlags.HDR;
            }
            string key=Advance();
            if(!key.All(c=>c=='_' || char.IsAsciiLetterOrDigit(c)))return null;
            Expect("(");
            if(!token.StartsWith('"'))return null;
            Advance();
            Expect(",");
            var type=Advance().ToLowerInvariant() switch
            {
                "float" or "int"=>ShaderPropertyType.Float,
                "integer"=>ShaderPropertyType.Int,
                "color"=>ShaderPropertyType.Color,
                "vector"=>ShaderPropertyType.Vector,
                "range"=>ShaderPropertyType.Range,
                "2d" or "3d" or "cube" or "2darray" or "cubearray"=>ShaderPropertyType.Texture,
                _=>throw new InvalidDataException("Unsupported ShaderLab property type")
            };
            if(metadata!=null)
            {
                metadata.Declare(key,type);
                metadata.Flags[key]=flags;
            }
            if(type==ShaderPropertyType.Range)Skip("(",")");
            Expect(")");
            Expect("=");
            var fields=new List<F>{S("m_Name",key),I("m_Type",(int)type)};
            if(type is ShaderPropertyType.Vector or ShaderPropertyType.Color)
            {
                Expect("(");
                foreach(var axis in new[]{"x","y","z","w"})
                {
                    if(axis=="w" && token==")") { fields.Add(N(axis,1)); break; }
                    if(axis!="x")Expect(",");
                    fields.Add(N(axis,Numeric()));
                }
                Expect(")");
            }
            else if(type==ShaderPropertyType.Texture)
            {
                if(!token.StartsWith('"'))return null;
                fields.Add(S("defaultTexture",Advance()[1..]));
                if(token=="{")Skip("{","}");
            }
            else fields.Add(N("defaultValue",Numeric()));
            // Some shader inspectors reuse the same dummy declaration with
            // different display text. Conflicting defaults remain ambiguous.
            var declaration=Row("SerializedProperty",fields.ToArray());
            if(!declarations.TryAdd(key,declaration) && !declarations[key].Data.Equals(declaration.Data))return null;
        }
        if(declarations.Count==0)return null;
        return new("ShaderProperties."+guid,"Shader",[S("name",name),S("guid",guid),
            F.Group("m_PropInfo","SerializedProperties",[Vec("m_Props","SerializedProperty",declarations.Values)])]);
    }

    ObjectSnapshot ShaderSchema(ResourceReference shader)
    {
        // unity_builtin_extra shares a single GUID across all of its shaders.
        if(shader.Guid==BuiltinExtra)
        {
            if(Shader.Builtin(shader.FileId) is not {} builtin)return null;
            return new("ShaderProperties."+BuiltinExtra+"."+shader.FileId,"Shader",[
                S("name",builtin.name),S("guid",BuiltinExtra),I("fileID",(int)shader.FileId)]);
        }
        if(shader.Guid==null || shader.FileId!=4800000)return null;
        var root=Root.Node;
        if(!root.Snapshots.TryGetValue("ShaderProperties."+shader.Guid,out var schema))
        {
            if(resourceFiles.TryGetValue(shader.Guid,out string path))
            {
                if(!path.EndsWith(".shader",StringComparison.OrdinalIgnoreCase))return null;
                try { schema=ReadShaderProperties(path,shader.Guid); }
                catch(Exception e) when(e is InvalidDataException or RegexMatchTimeoutException) { return null; }
                if(schema==null)return null;
            }
            else
            {
                // AAO provides UV and texture usage for several SDK shaders by
                // GUID. Without declarations, retain every saved property name.
                var probe=new Shader{Guid=shader.Guid};
                if(Anatawa12.AvatarOptimizer.API.ShaderInformationRegistry.GetShaderInformation(probe)==null)return null;
                schema=new("ShaderProperties."+shader.Guid,"Shader",[
                    S("guid",shader.Guid),B("mofuRunSavedPropertiesOnly",true)]);
            }
        }
        return schema;
    }

    Shader SourceShader(ResourceReference link)
    {
        if(link.IsNull)return null;
        var schema=ShaderSchema(link)??throw new InvalidDataException("Missing or unsupported shader declaration.");
        if(!Root.Node.Snapshots.ContainsKey(schema.Key))Root.Node.AddSnapshot(schema);
        return CapturedShader(schema.Key);
    }

    // Keep the original external material link. Record the editable portion
    // separately, including resources referenced by the material. A shader
    // property table alone cannot be exported as a compiled shader.
    void CaptureSourceMaterial(string id,V fields,V saved,ResourceReference shader)
    {
        var schema=ShaderSchema(shader);
        if(schema==null)return;
        var root=Root.Node;
        IEnumerable<(string Name,V Value)> Entries(string group)=>Items(Field(saved,group))
            .SelectMany(e=>e.Entries).Select(e=>(e.Key.Scalar,e.Value));
        F Pair(string key,F value)=>Row("pair",S("first",key),value);
        F Vector(string name,V value,float fallback)=>F.Group(name,"Vector2",[
            N("x",Number(value,"x",fallback)),N("y",Number(value,"y",fallback))]);
        ImportMaterialImages(Entries("m_TexEnvs").Select(pair=>new ResourceReference(pair.Value["m_Texture"])));
        var slots=new List<F>();
        foreach(var (name,data) in Entries("m_TexEnvs"))
        {
            var link=new ResourceReference(data["m_Texture"]);
            string texture="";
            F missing=null;
            if(!link.IsNull)
            {
                if(link.Guid==null)return;
                if(EmbeddedImage(link) is {} embedded)texture=embedded.Id;
                else
                {
                    if(resourceFiles.TryGetValue(link.Guid,out var image) &&
                        (Path.GetExtension(image).ToLowerInvariant() is ".asset" or ".mat"||ImagePath(image)&&link.FileId==2800000))
                        texture=ReadTextureAsset(link.Guid,link.FileId);
                    else if(Guid.TryParseExact(link.Guid,"N",out _) &&
                        (link.FileId==2800000 && image==null ||
                         captureCubemapReferences && link.FileId==8900000 && image!=null && ImagePath(image)))
                        missing=F.Group("externalTexture","ResourceReference",[
                            S("guid",link.Guid),F.Scalar("fileID","SInt64",link.FileId),I("type",link.Type??3)]);
                    else return;
                }
            }
            slots.Add(TextureSlot(name,texture,Vector("m_Scale",Field(data,"m_Scale"),1),
                Vector("m_Offset",Field(data,"m_Offset"),0),missing));
        }
        var tags=Field(fields,"stringTagMap")?.Entries.Select(p=>Pair(p.Key.Scalar,S("second",p.Value.Scalar)))??[];
        IEnumerable<string> keywords=Field(fields,"m_ValidKeywords") is {} names
            ? Items(names).Select(p=>p.Scalar)
            : Field(fields,"m_ShaderKeywords")?.Scalar?.Split(' ',StringSplitOptions.RemoveEmptyEntries)??[];
        var captured=new ObjectSnapshot("AvatarMaterial."+id,"Material",[
            F.Reference("shader","Shader",schema.Key),S("name",Field(fields,"m_Name")?.Scalar??id),
            I("queue",(int)Number(fields,"m_CustomRenderQueue",-1)),I("m_LightmapFlags",(int)Number(fields,"m_LightmapFlags",4)),
            B("m_EnableInstancingVariants",Flag(fields,"m_EnableInstancingVariants")),B("m_DoubleSidedGI",Flag(fields,"m_DoubleSidedGI")),
            Vec("stringTagMap","pair",tags),Vec("textureSlots","TextureSlot",slots),
            Vec("disabledShaderPasses","string",Items(Field(fields,"disabledShaderPasses")).Select(p=>S("data",p.Scalar))),
            Vec("m_ValidKeywords","string",keywords.Select(k=>S("data",k))),
            Vec("m_Floats","pair",Entries("m_Floats").Select(e=>Pair(e.Name,N("second",float.Parse(e.Value.Scalar,Invariant))))),
            Vec("m_Ints","pair",Entries("m_Ints").Select(e=>Pair(e.Name,I("second",int.Parse(e.Value.Scalar,Invariant))))),
            Vec("m_Colors","pair",Entries("m_Colors").Select(e=>Pair(e.Name,F.Group("second","ColorRGBA",
                "rgba".Select(c=>N(c.ToString(),Number(e.Value,c.ToString())))))))]);
        if(!root.Snapshots.ContainsKey(schema.Key))root.AddSnapshot(schema);
        root.AddSnapshot(captured);
    }
}
