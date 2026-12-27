// Imported by the upstream VRChat tests, which use no APIs from this namespace.
namespace UnityEditor.Advertisements { }
namespace UnityEditor
{
    // Scalar bookmark fields only. No editor project or asset file is written.
    using System;
    using System.Linq;
    using System.Text.Json;
    using System.Reflection;
    internal static class EditorJsonUtility
    {
        static FieldInfo[] Fields(object source)=>AssetGraph.Fields(source.GetType()).Where(f=>!f.IsInitOnly).ToArray();
        public static string ToJson(object source)=>JsonSerializer.Serialize(Fields(source)
            .ToDictionary(f=>f.Name,f=>f.GetValue(source)));
        public static void FromJsonOverwrite(string json,object target)
        {
            using var data=JsonDocument.Parse(json);
            foreach(var field in Fields(target))
                if(data.RootElement.TryGetProperty(field.Name,out var item))
                    field.SetValue(target,item.Deserialize(field.FieldType));
        }
    }
}

namespace UnityEngine.Assertions.Must { }
