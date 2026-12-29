// Imported by the upstream VRChat tests, which use no APIs from this namespace.
namespace UnityEditor.Advertisements { }
namespace UnityEditor
{
    // Serialized settings with scene references represented by their local identity.
    using System;
    using System.Linq;
    using System.Text.Json;
    using System.Reflection;
    internal static class EditorJsonUtility
    {
        static FieldInfo[] Fields(object source)=>AssetGraph.Fields(source.GetType()).Where(f=>!f.IsInitOnly).ToArray();
        static object Value(object value)=>value switch
        {
            null=>null,
            UnityEngine.Object obj=>obj.GetInstanceID(),
            UnityEngine.Vector3 v=>new[]{v.x,v.y,v.z},
            UnityEngine.Bounds b=>new[]{Value(b.center),Value(b.size)},
            string or decimal=>value,
            System.Collections.IEnumerable list=>list.Cast<object>().Select(Value).ToArray(),
            _ when value.GetType().IsPrimitive || value.GetType().IsEnum=>value,
            _=>Settings(value)
        };
        static object Settings(object source)=>Fields(source).ToDictionary(f=>f.Name,f=>Value(f.GetValue(source)));
        public static string ToJson(object source)=>JsonSerializer.Serialize(Settings(source));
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
