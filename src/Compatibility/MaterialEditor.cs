// SPDX-License-Identifier: AGPL-3.0-or-later
using UnityEngine;

namespace UnityEngine.Rendering
{
    public enum CullMode { Off, Front, Back }
}

namespace UnityEditor
{
    public static class MaterialEditor
    {
        public static MaterialProperty GetMaterialProperty(Object[] targets,string name) => new((Material)targets[0],name);
    }

    public sealed class MaterialProperty(Material material,string key)
    {
        public enum PropType { Color, Vector, Float, Range, Texture, Int }
        public string name => key;
        public PropType type
        {
            get
            {
                int index = material.shader.FindPropertyIndex(key);
                if (index>=0 && index<material.shader.GetPropertyCount()) return (PropType)material.shader.GetPropertyType(index);
                if (material.GetTexture(key)) return PropType.Texture;
                if (material.HasVector(key)) return key.StartsWith("_Color") ? PropType.Color : PropType.Vector;
                return PropType.Float;
            }
        }
        public Color colorValue => material.GetColor(key);
        public Vector4 vectorValue => material.GetVector(key);
        public Texture textureValue => material.GetTexture(key);
        public float floatValue => material.GetFloat(key);
        public int intValue => material.GetInt(key);
    }
}

namespace UnityEngine
{
    public class Cubemap : Texture { }
    public partial class Texture2D
    {
        public static Texture2D whiteTexture { get; } = Solid(Color.white);
        public static Texture2D blackTexture { get; } = Solid(Color.black);
        static Texture2D Solid(Color color)
        {
            var t = new Texture2D(2,2,TextureFormat.RGBA32,false);
            System.Array.Fill(t.pixels,(Color32)color);
            return t;
        }
    }
    public partial class Material
    {
        public bool doubleSidedGI,enableInstancing;
        public int globalIlluminationFlags;
        public Color color { get => HasColor("_Color") ? GetColor("_Color") : Color.white; set => SetColor("_Color",value); }
        public Vector2 mainTextureOffset { get => GetTextureOffset("_MainTex"); set => SetTextureOffset("_MainTex",value); }
        public Vector2 mainTextureScale { get => GetTextureScale("_MainTex"); set => SetTextureScale("_MainTex",value); }
    }
    public partial record struct Color
    {
        public float maxColorComponent => System.Math.Max(r,System.Math.Max(g,b));
        public Color linear => Graphics.LinearTint(this);
        // The generated record formatter would recursively print linear.linear...
        public override string ToString() => $"RGBA({r:F3}, {g:F3}, {b:F3}, {a:F3})";
        public static Color operator *(Color a,Color b) => new(a.r*b.r,a.g*b.g,a.b*b.b,a.a*b.a);
        public static Color operator /(Color c,float x) => new(c.r/x,c.g/x,c.b/x,c.a/x);
        public static Color Lerp(Color x,Color y,float t) => new(Mathf.Lerp(x.r,y.r,t),Mathf.Lerp(x.g,y.g,t),
            Mathf.Lerp(x.b,y.b,t),Mathf.Lerp(x.a,y.a,t));
    }
}
