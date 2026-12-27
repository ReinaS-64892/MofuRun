using System;
using System.Collections.Generic;
using UnityEngine;

// Prefab layers are resolved once at import. The headless scene is always flattened.
namespace Anatawa12.AvatarOptimizer.PrefabSafeSet
{
    public class PrefabSafeSet<T>
    {
        public PrefabSafeSet(Component owner) { }
        public HashSet<T> GetAsSet() => new(Values);
        public List<T> GetAsList() => new(Values);
        public bool AddRange(IEnumerable<T> values)
        {
            var count = Values.Count;
            Values.UnionWith(values);
            return Values.Count != count;
        }
        public bool RemoveRange(IEnumerable<T> values)
        {
            var count = Values.Count;
            Values.ExceptWith(values);
            return Values.Count != count;
        }
        public void Clear() => Values.Clear();
        public void RemoveIf(Func<T, bool> predicate) => Values.RemoveWhere(predicate.Invoke);
        internal readonly HashSet<T> Values = new();
    }
    internal static class PrefabSafeSet
    {
        internal static void OnValidate<T, V>(T owner, Func<T, V> selector) { }
    }
}
namespace Anatawa12.AvatarOptimizer.PrefabSafeMap
{
    public class PrefabSafeMap<TKey, TValue>
    {
        public PrefabSafeMap(Component owner) { }
        internal readonly Dictionary<TKey, TValue> Values = new();
        public Dictionary<TKey,TValue> GetAsMap() => new(Values);
    }
    internal static class PrefabSafeMap
    {
        internal static void OnValidate<T, V>(T owner, Func<T, V> selector) { }
    }
}
