using System;
using System.Collections.Generic;
using UnityEngine;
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
        public bool isReadable => pixels != null;
        public Color32[] GetPixels32() => pixels.AsSpan(0,width*height).ToArray();
    }
    public partial class Shader : Object
    {
        private static readonly Dictionary<string,int> ids=new();
        private static readonly List<string> names=new();
        public static string IDToProperty(int id)=>names[id-1];
        public int GetPropertyCount()=>names.Count;
        public string GetPropertyName(int index)=>names[index];
        public int FindPropertyIndex(string name) => ids.TryGetValue(name,out var id) ? id : -1;
        public static int PropertyToID(string name)
        {
            if(!ids.TryGetValue(name,out int value)) {ids[name]=value=ids.Count+1; names.Add(name);}
            return value;
        }
    }
    public partial class Material
    {
        internal readonly Dictionary<int, float> scalars=new();
        internal readonly Dictionary<int, Vector4> vectors=new();
        public bool HasFloat(string key)=>scalars.ContainsKey(Shader.PropertyToID(key));
        public bool HasInteger(string key)=>HasFloat(key);
        public bool HasInt(string key)=>HasFloat(key);
        public bool HasVector(string key)=>vectors.ContainsKey(Shader.PropertyToID(key));
        public bool HasColor(string key)=>HasVector(key);
        public float GetFloat(string key)=>scalars.GetValueOrDefault(Shader.PropertyToID(key));
        public int GetInteger(string key)=>(int)GetFloat(key);
        public int GetInt(string key)=>GetInteger(key);
        public Vector4 GetVector(string key)=>vectors.GetValueOrDefault(Shader.PropertyToID(key));
        public Color GetColor(string key)=>GetVector(key);
    }
}
namespace UnityEngine
{
    public partial class Shader
    {
        static readonly Dictionary<string,Shader> shaders=new();
        public string Guid {get;private set;}="";
        public static Shader Find(string id)
        {
            if (!shaders.TryGetValue(id,out var s)) shaders[id]=s=new Shader{name=id};
            return s;
        }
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
        internal readonly Dictionary<int,Matrix4x4> matrices=new();
        internal readonly HashSet<string> keywords=new();
        public Shader shader;
        public Material() : this(Shader.Find("Standard")) {}
        public Material(Shader shader)
        {
            this.shader=shader;
            SetVector("_MainTex_ST",new Vector4(1,1,0,0));
        }
        public Material(Material source)
        {
            name=source.name;
            shader=source.shader;
            scalars=new(source.scalars);
            vectors=new(source.vectors);
            textures=new(source.textures);
            matrices=new(source.matrices);
            keywords=new(source.keywords);
        }
        public string GetTag(string name,bool searchFallbacks,string defaultValue="")=>defaultValue;
        public bool IsKeywordEnabled(string key)=>keywords.Contains(key);
        public bool HasTexture(string key)=>textures.ContainsKey(Shader.PropertyToID(key));
        public Texture GetTexture(string key)=>GetTexture(Shader.PropertyToID(key));
        public Texture GetTexture(int key)=>textures.GetValueOrDefault(key);
        public Vector4 GetVector(int key)=>vectors.GetValueOrDefault(key);
        public float GetFloat(int key)=>scalars.GetValueOrDefault(key);
        public string[] GetTexturePropertyNames()=>System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(textures.Keys,Shader.IDToProperty));
        internal bool Modified;
        public void SetInt(int key,int value)=>scalars[key]=value;
        public void SetTexture(int key,Texture value)
        {
            if(GetTexture(key)!=value) Modified=true;
            textures[key]=value;
        }
        public void SetTexture(string key,Texture value)=>SetTexture(Shader.PropertyToID(key),value);
        public void SetVector(int key,Vector4 value)=>vectors[key]=value;
        public void SetVector(string key,Vector4 value)=>SetVector(Shader.PropertyToID(key),value);
        public void SetMatrix(int key,Matrix4x4 value)=>matrices[key]=value;
        public void SetFloat(string key,float value)=>scalars[Shader.PropertyToID(key)]=value;
    }
}
namespace UnityEditor
{
    public record struct GlobalObjectId(string id)
    {
        public static GlobalObjectId GetGlobalObjectIdSlow(UnityEngine.Object obj)=>throw new NotSupportedException("Editor asset creation");
        public string assetGUID=>id.Split('-')[2];
        public int identifierType=>int.Parse(id.Split('-')[1]);
        public ulong targetObjectId=>ulong.Parse(id.Split('-')[3]);
        public ulong targetPrefabId=>ulong.Parse(id.Split('-')[4]);
        public static bool TryParse(string text,out GlobalObjectId id)
        {
            id=new(text);
            return text.StartsWith("GlobalObjectId_V1-");
        }
        public static UnityEngine.Object GlobalObjectIdentifierToObjectSlow(GlobalObjectId id) =>
            id.id.EndsWith("-46-0") ? Shader.Find("Standard") :
            id.id.EndsWith("-10701-0") ? Shader.Find("Mobile/VertexLit") : null;
    }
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
    }
    public partial class Shader
    {
        public int GetPropertyNameId(int index)=>PropertyToID(GetPropertyName(index));
        public Rendering.ShaderPropertyType GetPropertyType(int index) => GetPropertyName(index) switch
        {
            "_Color" or "_EmissionColor"=>Rendering.ShaderPropertyType.Color,
            "_Glossiness" or "_BumpScale"=>Rendering.ShaderPropertyType.Float,
            var p when p.EndsWith("_ST")=>Rendering.ShaderPropertyType.Vector,
            _=>Rendering.ShaderPropertyType.Texture
        };
    }
}
