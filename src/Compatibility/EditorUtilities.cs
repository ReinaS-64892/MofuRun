// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine.Pool
{
    // Build-scoped scratch collections. No static pool retains avatar references.
    public readonly struct CollectionLease<T>(ICollection<T> items) : IDisposable
    {
        public void Dispose()=>items.Clear();
    }
    public static class DictionaryPool<TKey,TValue>
    {
        public static CollectionLease<KeyValuePair<TKey,TValue>> Get(out Dictionary<TKey,TValue> items)=>new(items=new());
    }
    public static class HashSetPool<T>
    {
        public static CollectionLease<T> Get(out HashSet<T> items)=>new(items=new());
    }
    public static class ListPool<T>
    {
        public static CollectionLease<T> Get(out List<T> items)=>new(items=new());
        public static List<T> Get() => new();
        public static void Release(List<T> list) => list.Clear();
    }
}

namespace UnityEngine
{
    public sealed class ColorUsageAttribute : PropertyAttribute
    {
        public ColorUsageAttribute(bool showAlpha) { }
    }
    public sealed partial class ComputeShader : UnityEngine.Object
    {
        internal Action<ComputeShader,int,int> RunKernel;
        internal readonly Dictionary<string,object> Parameters = new();
        internal void Bind(string name, object value)
        {
            if (RunKernel == null) throw new NotSupportedException(name);
            Parameters[name] = value;
        }
        public void SetInt(string name, int value) => Bind(name, (float)value);
        public void SetInts(string name, params int[] values) => Bind(name, values);
        public void SetFloat(string name, float value) => Bind(name, value);
        public void SetVector(string name, Vector4 value) => Bind(name, value);
    }
}

namespace UnityEditor
{
    public static partial class EditorUtility
    {
        public static void DisplayProgressBar(string title, string info, float progress) { }
        public static void ClearProgressBar() { }
        public static void CompressTexture(Texture2D texture, TextureFormat format, int quality) =>
            CompressTexture(texture, format, TextureCompressionQuality.Normal);
    }
    public static partial class EditorGUILayout
    {
        public static void LabelField(string label) => throw new NotSupportedException("Inspector UI");
    }
    public enum TextureImporterType { Default, NormalMap }
    public enum TextureImporterAlphaSource { None, FromInput, FromGrayScale }
    public partial class TextureImporter
    {
        public TextureImporterType textureType;
        public TextureImporterAlphaSource alphaSource;
        internal bool SourceHasAlpha;
        public bool DoesSourceTextureHaveAlpha()=>SourceHasAlpha;
        public int compressionQuality = 50;
    }
}
