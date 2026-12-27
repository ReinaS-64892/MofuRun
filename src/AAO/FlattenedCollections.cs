using System;
using System.Collections.Generic;
using UnityEngine;
using MofuRun;
using Unilacrum;

// Prefab layers are resolved once at import. The headless scene is always flattened.
namespace Anatawa12.AvatarOptimizer.PrefabSafeSet
{
    public class PrefabSafeSet<T> : IFlatCollection
    {
        void IFlatCollection.Apply(ComponentValue entry,bool remove,Func<Type,ComponentValue,object> read)
        {
            if (read(typeof(T),entry) is not T item) return;
            if (remove) Values.Remove(item); else Values.Add(item);
        }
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
        public void SetValueNonPrefab(IEnumerable<T> items) { Values.Clear(); Values.UnionWith(items); }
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
    public class PrefabSafeMap<TKey, TValue> : IFlatCollection
    {
        void IFlatCollection.Apply(ComponentValue entry,bool remove,Func<Type,ComponentValue,object> read)
        {
            if (remove) Values.Remove((TKey)read(typeof(TKey),entry));
            else Values[(TKey)read(typeof(TKey),entry["key"])] = (TValue)read(typeof(TValue),entry["value"]);
        }
        public PrefabSafeMap(Component owner) { }
        internal readonly Dictionary<TKey, TValue> Values = new();
        public Dictionary<TKey,TValue> GetAsMap() => new(Values);
    }
    internal static class PrefabSafeMap
    {
        internal static void OnValidate<T, V>(T owner, Func<T, V> selector) { }
    }
}
