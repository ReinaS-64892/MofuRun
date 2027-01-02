using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using UnityEngine;
using UnityEngine.Serialization;
using Object = UnityEngine.Object;

namespace UnityEngine.Serialization
{
    // A record is identified independently of the current position in its
    // owner's list. Its copy on a variant or undo snapshot inherits that ID.
    public static class ManagedReferenceUtility
    {
        public const long RefIdUnknown = -1, RefIdNull = -2;
        static long sequence = 1L << 60;
        sealed record Identity(long Id);
        static readonly ConditionalWeakTable<object, Identity> identifiers = new();
        internal static long Id(object value) => value == null ? RefIdNull :
            identifiers.GetValue(value, _ => new(System.Threading.Interlocked.Increment(ref sequence))).Id;
        public static long GetManagedReferenceIdForObject(Object owner, object value) => Id(value);
        public static bool SetManagedReferenceIdForObject(Object owner, object value, long id)
        {
            if (value == null || id < 0) return false;
            return identifiers.GetValue(value, _ => new(id)).Id == id;
        }
        internal static void CopyIds(object original, Dictionary<object, object> copies)
        {
            if (original is IList entries)
            {
                foreach (var item in entries) CopyIds(item, copies);
            }
            else if (original != null && copies.TryGetValue(original, out var clone))
                SetManagedReferenceIdForObject(null, clone, Id(original));
        }
    }
}
namespace UnityEngine
{
    public static class JsonUtility
    {
        // Only the declared fields of the caller's concrete type are read.
        // No type names, managed object IDs or polymorphic converters in JSON.
        static readonly JsonSerializerOptions options = new() { TypeInfoResolver = CreateResolver() };
        static IJsonTypeInfoResolver CreateResolver()
        {
            var resolver = new DefaultJsonTypeInfoResolver();
            resolver.Modifiers.Add(info =>
            {
                if (info.Kind != JsonTypeInfoKind.Object) return;
                info.Properties.Clear();
                foreach (var field in UnityEditor.AssetGraph.Fields(info.Type))
                {
                    var property = info.CreateJsonPropertyInfo(field.FieldType, field.Name);
                    property.Get = field.GetValue;
                    if (!field.IsInitOnly) property.Set = field.SetValue;
                    info.Properties.Add(property);
                }
            });
            return resolver;
        }
        public static string ToJson(object data) => JsonSerializer.Serialize(data, options);
        static readonly JsonSerializerOptions indented=new(options){WriteIndented=true};
        public static string ToJson(object data,bool prettyPrint)=>JsonSerializer.Serialize(data,prettyPrint?indented:options);
        public static void FromJsonOverwrite(string text,object target)
        {
            using var document=JsonDocument.Parse(text);
            foreach(var field in UnityEditor.AssetGraph.Fields(target.GetType()))
                if(!field.IsInitOnly && document.RootElement.TryGetProperty(field.Name,out var value))
                    field.SetValue(target,value.Deserialize(field.FieldType,options));
        }
        public static T FromJson<T>(string text) => JsonSerializer.Deserialize<T>(text, options);
    }
}
namespace UnityEditor
{
    public partial class SerializedProperty : IDisposable
    {
        public void Dispose() => iterator?.Dispose();
        public bool editable => serializedObject.targetObject;
        public bool prefabOverride => PrefabUtility.HasOverride(serializedObject.targetObject, propertyPath);
        public long managedReferenceId => ManagedReferenceUtility.Id(managedReferenceValue);
        public object managedReferenceValue
        {
            get => propertyType == SerializedPropertyType.ManagedReference ? boxedValue : throw new InvalidOperationException("Not a managed reference");
            set
            {
                if (propertyType != SerializedPropertyType.ManagedReference) throw new InvalidOperationException("Not a managed reference");
                boxedValue = value;
            }
        }
        bool IsManagedList => this.field?.IsDefined(typeof(SerializeReference)) == true;
        public void InsertArrayElementAtIndex(int i)
        {
            if ((uint)i > arraySize) throw new ArgumentOutOfRangeException(nameof(i));
            var size = arraySize;
            arraySize = size + 1;
            var list = (IList)boxedValue;
            var initial = IsManagedList ? null : list[size];
            for (int j = size; j > i; j--) list[j] = list[j - 1];
            list[i] = initial;
            PrefabUtility.TrackInsert(serializedObject.targetObject, propertyPath, i);
        }
    }
}
