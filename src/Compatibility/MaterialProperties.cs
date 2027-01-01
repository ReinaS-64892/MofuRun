using System.Collections.Generic;

namespace UnityEngine;

public partial record struct Color
{
    static float Linear(float v) => v <= .04045f ? v / 12.92f : System.MathF.Pow((v + .055f) / 1.055f, 2.4f);
    public Color linear => new(Linear(r), Linear(g), Linear(b), a);
    // The generated record formatter would recursively print linear.
    public override readonly string ToString() => $"RGBA({r}, {g}, {b}, {a})";
    public static Color black => new(0, 0, 0);
    public static Color gray => new(.5f, .5f, .5f);
}

public partial class Shader
{
    public Vector4 GetPropertyDefaultVectorValue(int index) => DefaultVectors.GetValueOrDefault(GetPropertyNameId(index));
    public float GetPropertyDefaultFloatValue(int index) => DefaultFloats.GetValueOrDefault(GetPropertyNameId(index));
    public int GetPropertyDefaultIntValue(int index) => (int)GetPropertyDefaultFloatValue(index);
}

public partial class Material
{
    internal readonly HashSet<string> overrides = new();
    int queue = -1;
    public int renderQueue
    {
        get => queue;
        set { Modified |= queue != value; queue = value; }
    }
    public bool isVariant=>overrides.Count!=0;
    public bool IsPropertyOverriden(int id)=>IsPropertyOverriden(Shader.IDToProperty(id));
    public bool IsPropertyOverriden(string name) => overrides.Contains(name);
    public bool HasProperty(int id)=>HasProperty(Shader.IDToProperty(id));
    public bool HasProperty(string name) => shader && shader.HasDeclarations && shader.FindPropertyIndex(name) >= 0;
    public int GetInt(int id) => (int)GetFloat(id);
    public Color GetColor(int id) => GetVector(id);
    public void SetInt(string name, int value) => SetInt(Shader.PropertyToID(name), value);
    public void SetColor(string name, Color value) => SetVector(name, value);
    public void SetColor(int id, Color value) => SetVector(id, value);
    public void SetFloat(int id, float value)
    {
        if (!scalars.TryGetValue(id, out float previous) || previous != value) Modified = true;
        scalars[id] = value;
    }

    Vector4 ScaleOffset(string name) => HasVector(name + "_ST") ? GetVector(name + "_ST") : new(1, 1, 0, 0);
    public Vector2 GetTextureScale(string name) => ScaleOffset(name);
    public Vector2 GetTextureOffset(string name)
    {
        var st = ScaleOffset(name);
        return new(st.z, st.w);
    }
    public void SetTextureScale(string name, Vector2 value) =>
        SetVector(name + "_ST", ScaleOffset(name) with { x = value.x, y = value.y });
    public void SetTextureOffset(string name, Vector2 value) =>
        SetVector(name + "_ST", ScaleOffset(name) with { z = value.x, w = value.y });
    public Vector2 GetTextureScale(int id) => GetTextureScale(Shader.IDToProperty(id));
    public Vector2 GetTextureOffset(int id) => GetTextureOffset(Shader.IDToProperty(id));
    public void SetTextureScale(int id, Vector2 value) => SetTextureScale(Shader.IDToProperty(id), value);
    public void SetTextureOffset(int id, Vector2 value) => SetTextureOffset(Shader.IDToProperty(id), value);
}
