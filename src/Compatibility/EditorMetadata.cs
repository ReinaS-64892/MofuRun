// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Text.Json;

namespace UnityEditor
{
    public static partial class EditorGUIUtility
    {
        public static bool isProSkin => false;
    }

    public static class EditorJsonUtility
    {
        // Package version metadata. Leave fields absent from the manifest unchanged.
        public static void FromJsonOverwrite(string json, object target)
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var field in AssetGraph.Fields(target.GetType()))
            {
                if (!doc.RootElement.TryGetProperty(field.Name, out var component)) continue;
                if (field.FieldType != typeof(string)) throw new NotSupportedException(field.Name);
                field.SetValue(target, component.GetString());
            }
        }
    }
}

namespace UnityEngine.Rendering
{
    public enum BlendMode { Zero, One, DstColor=2, SrcColor=3, SrcAlpha=5, OneMinusSrcColor=6, OneMinusSrcAlpha=10 }
    public enum BlendOp { Add, ReverseSubtract=2, Max=4 }
    public static class GraphicsSettings
    {
        public static Object currentRenderPipeline => null;
    }
}
