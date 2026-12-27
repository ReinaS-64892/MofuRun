// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine.Pool
{
    public static class ListPool<T>
    {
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
    public sealed class ComputeShader : UnityEngine.Object
    {
        public void SetTexture(int kernel, string name, Texture texture) => throw new NotSupportedException();
        public void Dispatch(int kernel, int x, int y, int z) => throw new NotSupportedException();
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
    public partial class TextureImporter
    {
        public TextureImporterType textureType;
        public int compressionQuality = 50;
    }
}
