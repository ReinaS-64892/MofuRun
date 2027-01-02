using System;
using System.Collections.Generic;
using UnityEngine;
using Property=UnityEngine.Rendering.ShaderPropertyType;
namespace UnityEngine
{
    public enum TextureWrapMode {Repeat,Clamp,Mirror,MirrorOnce}
    public enum RenderTextureFormat { ARGB32,Default,ARGBFloat,ARGBHalf,ARGB4444,RGB565,R16,RG16,R8 }
    public partial class Texture : Object
    {
        public int width {get;protected set;}
        public int height {get;protected set;}
    }
    public partial class Texture2D
    {
        private bool discarded;
        public bool isReadable => PixelCount!=0 && !discarded;
        public void SetPixels32(Color32[] values,int level=0)
        {
            var target=Level(level);
            if(!isReadable || values.Length!=target.Length)throw new ArgumentException("Invalid texture data");
            if(DirectPixels)
            {
                int start=LevelRange(level).Start.Value;
                for(int i=0;i<values.Length;i++)WriteColor(start+i,values[i]);
                return;
            }
            values.AsSpan().CopyTo(target);
            InvalidateEncoding();
        }
        public Color32[] GetPixels32(int level=0) { RefreshPreview(); return ReadPixelsSpan[LevelRange(level)].ToArray(); }
    }
    public partial class Shader : Object
    {
        private static readonly Dictionary<string,int> ids=new();
        private static readonly List<string> names=new();
        // IDs are process-wide. Property *indices* belong to the declared
        // shader, independent of materials seen by this or previous builds.
        readonly List<(string Name,Property Type)> properties=new();
        readonly Dictionary<string,int> indices=new(StringComparer.Ordinal);
        internal readonly Dictionary<int,float> DefaultFloats=new();
        internal readonly Dictionary<int,Vector4> DefaultVectors=new();
        internal bool HasDeclarations=>properties.Count!=0;
        internal readonly Dictionary<string,Rendering.ShaderPropertyFlags> Flags=new(StringComparer.Ordinal);
        public Rendering.ShaderPropertyFlags GetPropertyFlags(int index)=>Flags.GetValueOrDefault(GetPropertyName(index));
        internal void Declare(string key,Property type)
        {
            if(indices.TryAdd(key,properties.Count)) properties.Add((key,type));
        }
        public int GetPropertyCount()=>properties.Count;
        public string GetPropertyName(int index)=>properties[index].Name;
        public int GetPropertyNameId(int index)=>PropertyToID(GetPropertyName(index));
        public Property GetPropertyType(int index)=>properties[index].Type;
        public int FindPropertyIndex(string name)
        {
            // An opaque shader cannot establish that an animated property is unused.
            if(!HasDeclarations)return PropertyToID(name)-1;
            return indices.GetValueOrDefault(name,-1);
        }
        public static string IDToProperty(int id)
        {
            lock(ids)return names[id-1];
        }
        public static int PropertyToID(string name)
        {
            lock(ids)
            {
                if(!ids.TryGetValue(name,out int value)) {ids[name]=value=ids.Count+1; names.Add(name);}
                return value;
            }
        }
    }
    public partial class Material
    {
        internal readonly Dictionary<int, float> scalars=new();
        internal readonly Dictionary<int, Vector4> vectors=new();
        // Only used by the optional NDMF real-time preview.
        public int ComputeCRC()=>throw new NotSupportedException("Material preview");
        public bool HasFloat(string key)=>scalars.ContainsKey(Shader.PropertyToID(key)) ||
            shader && shader.DefaultFloats.ContainsKey(Shader.PropertyToID(key));
        public bool HasInteger(string key)=>HasFloat(key);
        public bool HasInt(string key)=>HasFloat(key);
        public bool HasVector(string key)=>vectors.ContainsKey(Shader.PropertyToID(key)) ||
            shader && shader.DefaultVectors.ContainsKey(Shader.PropertyToID(key));
        public bool HasColor(string key)=>HasVector(key);
        public float GetFloat(string key)=>GetFloat(Shader.PropertyToID(key));
        public int GetInteger(string key)=>(int)GetFloat(key);
        public int GetInt(string key)=>GetInteger(key);
        public Vector4 GetVector(string key)=>GetVector(Shader.PropertyToID(key));
        public Color GetColor(string key)=>GetVector(key);
    }
}
namespace UnityEngine
{
    public partial class Shader
    {
        static readonly Dictionary<string,Shader> shaders=new();
        public string Guid {get;internal set;}="";
        internal bool SavedPropertiesOnly;
        public static Shader Find(string id)
        {
            if(MofuRun.EditorPackages.Current?.FindShader(id) is {} declared)return declared;
            if(shaders.TryGetValue(id,out var s))return s;
            s=new Shader{name=id};
            if(id is "Standard" or "VRChat/Mobile/Toon Lit" or "Mobile/VertexLit")
            {
                s.Declare("_MainTex",Property.Texture);
                s.Declare("_Color",Property.Color);
            }
            if(id=="Standard")
            {
                foreach(var prop in new[]{"_BumpMap","_EmissionMap","_MetallicGlossMap","_OcclusionMap","_ParallaxMap",
                    "_DetailMask","_DetailAlbedoMap","_DetailNormalMap"})s.Declare(prop,Property.Texture);
                foreach(var prop in new[]{"_Glossiness","_Metallic","_BumpScale","_Cutoff","_SmoothnessTextureChannel",
                    "_GlossMapScale","_SpecularHighlights","_GlossyReflections","_OcclusionStrength","_Parallax",
                    "_DetailNormalMapScale","_UVSec","_Mode","_SrcBlend","_DstBlend","_ZWrite"})s.Declare(prop,Property.Float);
                s.Declare("_EmissionColor",Property.Color);
            }
            return shaders[id]=s;
        }
        internal static Shader Builtin(long fileId) => fileId switch
        {
            46=>Find("Standard"),
            211=>Find("Particles/Standard Unlit"),
            10701=>Find("Mobile/VertexLit"),
            _=>null
        };

        internal static Shader FromGuid(string guid)
        {
            string name = guid switch
            {
                "affc81f3d164d734d8f13053effb1c5c" => "VRChat/Mobile/Toon Lit",
                "2d4f01f29e91494bb5eafd4c99153ab0" => "MergeTextureHelper",
                "43be1a4e52a840a2a309cc8b9715b4fe" => "MergeTextureHelperV2",
                _=>null
            };
            if(name==null) return null;
            var shader=Find(name);
            shader.Guid=guid;
            return shader;
        }
    }
    public partial class Material
    {
        internal readonly Dictionary<int,Texture> textures=new();
        // A missing asset reads as null. Explicitly clearing the slot, even
        // when its value was already null, discards the serialized pointer.
        internal readonly HashSet<int> unresolvedSlots=new();
        internal readonly Dictionary<int,Matrix4x4> matrices=new();
        internal readonly HashSet<string> keywords=new();
        internal readonly HashSet<string> disabledPasses=new();
        // Instantiate creates a distinct editable asset. Keep the source ID for
        // reconstructing its shader and captured properties when it is exported.
        internal string CopiedFromId;
        public Shader shader
        {
            get;
            set
            {
                if(field==value)return;
                field=value;
                renderQueue=-1;
                Modified=true;
            }
        }
        public Material() : this(Shader.Find("Standard")) {}
        public Material(Shader shader)
        {
            this.shader=shader;
            SetVector("_MainTex_ST",new Vector4(1,1,0,0));
        }
        public Material(Material source)
        {
            name=source.name;
            Origin=source.Origin;
            CopiedFromId=source.Id??source.CopiedFromId;
            shader=source.shader;
            scalars=new(source.scalars);
            vectors=new(source.vectors);
            textures=new(source.textures);
            unresolvedSlots=new(source.unresolvedSlots);
            matrices=new(source.matrices);
            keywords=new(source.keywords);
            disabledPasses=new(source.disabledPasses);
            tags=new(source.tags);
            renderQueue=source.renderQueue;
            Modified=source.Modified;
            overrides.UnionWith(source.overrides);
        }
        internal readonly Dictionary<string,string> tags=new();
        public string GetTag(string name,bool searchFallbacks,string defaultValue="")=>tags.GetValueOrDefault(name,defaultValue);
        public bool IsKeywordEnabled(string key)=>keywords.Contains(key);
        public string[] shaderKeywords
        {
            get=>System.Linq.Enumerable.ToArray(keywords);
            set {keywords.Clear();keywords.UnionWith(value??[]);Modified=true;}
        }
        public void EnableKeyword(string key)=>Modified|=keywords.Add(key);
        public void DisableKeyword(string key)=>Modified|=keywords.Remove(key);
        public void SetOverrideTag(string key,string value)
        {
            if(string.IsNullOrEmpty(value))tags.Remove(key);
            else tags[key]=value;
            Modified=true;
        }
        public void SetShaderPassEnabled(string key,bool enabled)=>
            Modified|=enabled?disabledPasses.Remove(key):disabledPasses.Add(key);
        public bool HasTexture(string key)=>textures.ContainsKey(Shader.PropertyToID(key));
        public Texture mainTexture {get=>GetTexture("_MainTex");set=>SetTexture("_MainTex",value);}
        public Texture GetTexture(string key)=>GetTexture(Shader.PropertyToID(key));
        public Texture GetTexture(int key)=>textures.GetValueOrDefault(key);
        public Vector4 GetVector(int key)=>vectors.TryGetValue(key,out var v)?v:shader?.DefaultVectors.GetValueOrDefault(key)??default;
        public float GetFloat(int key)=>scalars.TryGetValue(key,out var v)?v:shader?.DefaultFloats.GetValueOrDefault(key)??0;
        public string[] GetTexturePropertyNames()=>System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(textures.Keys,Shader.IDToProperty));
        internal bool Modified;
        public void SetInt(int key,int value)=>SetFloat(key,value);
        public void SetTexture(int key,Texture value)
        {
            if(unresolvedSlots.Remove(key) || GetTexture(key)!=value) Modified=true;
            textures[key]=value;
        }
        public void SetTexture(string key,Texture value)=>SetTexture(Shader.PropertyToID(key),value);
        public void SetVector(int key,Vector4 value)
        {
            if(!vectors.TryGetValue(key,out var previous) || previous!=value)Modified=true;
            vectors[key]=value;
        }
        public void SetVector(string key,Vector4 value)=>SetVector(Shader.PropertyToID(key),value);
        public void SetMatrix(int key,Matrix4x4 value)=>matrices[key]=value;
        public void SetFloat(string key,float value)=>SetFloat(Shader.PropertyToID(key),value);
    }
}
namespace UnityEditor
{
    public static class ShaderUtil
    {
        public enum ShaderPropertyType { Color, Vector, Float, Range, TexEnv, Int }
        public static int GetPropertyCount(Shader shader)=>shader.GetPropertyCount();
        public static string GetPropertyName(Shader shader,int index)=>shader.GetPropertyName(index);
        public static ShaderPropertyType GetPropertyType(Shader shader,int index)=>(ShaderPropertyType)shader.GetPropertyType(index);
    }

    public record struct GlobalObjectId(string id)
    {
        public static GlobalObjectId GetGlobalObjectIdSlow(UnityEngine.Object obj)=>throw new NotSupportedException("Editor asset creation");
        public string assetGUID=>id.Split('-')[2];
        public int identifierType=>int.Parse(id.Split('-')[1]);
        public ulong targetObjectId=>ulong.Parse(id.Split('-')[3]);
        public ulong targetPrefabId=>ulong.Parse(id.Split('-')[4]);
        public static bool TryParse(string text,out GlobalObjectId id)
        {
            id=default;
            if(text?.Split('-') is not ["GlobalObjectId_V1",var kind,var guid,var file,var prefab] ||
                !int.TryParse(kind,out _) || !System.Guid.TryParseExact(guid,"N",out _) ||
                !ulong.TryParse(file,out _) || !ulong.TryParse(prefab,out _))return false;
            id=new(text);
            return true;
        }
        public static UnityEngine.Object GlobalObjectIdentifierToObjectSlow(GlobalObjectId id)
        {
            if(id.id==null || id.targetPrefabId!=0)return null;
            string guid=id.assetGUID.ToLowerInvariant();
            // AAO's component information attributes store MonoScript file IDs
            // as unsigned 32-bit values, including negative DLL script IDs.
            if(id.identifierType==1 && id.targetObjectId<=uint.MaxValue &&
                MofuRun.BuiltinComponents.SdkScript(guid,unchecked((int)id.targetObjectId)) is {} type)
                return new MonoScript { Script=type,name=type.Name };
            if(id.identifierType!=4 || guid!="0000000000000000f000000000000000")return null;
            return Shader.Builtin((long)id.targetObjectId);
        }
    }
}
namespace UnityEngine.Rendering
{
    [Flags] public enum ShaderPropertyFlags { None=0, HDR=16, Gamma=32 }
}
namespace UnityEngine
{
    public enum ColorSpace { Gamma, Linear }
    public static partial class Mathf
    {
        public static float GammaToLinearSpace(float value)=>new Color(value,0,0).linear.r;
    }
}
namespace UnityEditor
{
    public static class PlayerSettings { public static ColorSpace colorSpace=>ColorSpace.Linear; }
}
namespace UnityEngine.Rendering { public enum ShaderPropertyType { Color,Vector,Float,Range,Texture,Int } }
namespace UnityEngine
{
    public partial class Renderer
    {
        public void GetSharedMaterials(List<Material> target) {target.Clear(); target.AddRange(sharedMaterials);}
    }
    public partial class Material
    {
        public Material parent;
        public void GetTexturePropertyNames(List<string> target) {target.Clear();target.AddRange(GetTexturePropertyNames());}
        public int[] GetTexturePropertyNameIDs()=>[..textures.Keys];
        public void GetTexturePropertyNameIDs(List<int> target) {target.Clear(); target.AddRange(textures.Keys);}
    }
}
