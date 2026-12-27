using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using MofuRun;

namespace UnityEditor;

public static partial class AssetDatabase
{
    public static bool IsOpenForEdit(string path) => EditorContext.Current.MainAsset(path) is GameObject asset &&
        PrefabUtility.IsPartOfPrefabAsset(asset);
    public static void SaveAssetIfDirty(Object obj) => PrefabUtility.SaveChanges(obj);
}

public static partial class PrefabUtility
{
    public static event Action<GameObject> prefabInstanceUpdated;
    public static bool IsPartOfImmutablePrefab(Object obj) => Find(obj) == null && obj is { Imported: true };
    public static GameObject GetOutermostPrefabInstanceRoot(GameObject obj) =>
        IsPartOfPrefabInstance(obj) ? obj.transform.root.gameObject : null;
    public static Object GetPrefabInstanceHandle(GameObject obj) => GetOutermostPrefabInstanceRoot(obj);
    public static T GetCorrespondingObjectFromOriginalSource<T>(T obj) where T : Object
    {
        var source = GetCorrespondingObjectFromSource(obj);
        if (!source) return null;
        while (GetCorrespondingObjectFromSource(source) is { } next) source = next;
        return source;
    }
    public static T GetCorrespondingObjectFromSourceAtPath<T>(T obj, string path) where T : Object
    {
        for (var source = GetCorrespondingObjectFromSource(obj); source; source = GetCorrespondingObjectFromSource(source))
            if (AssetDatabase.GetAssetPath(source) == path) return source;
        return null;
    }
    internal static bool HasOverride(Object obj, string path) => obj is Component c &&
        Find(c) is { Editing: false } record && record.Overrides.Contains((Index(c), path));
    internal static void TrackInsert(Object obj, string path, int index)
    {
        if (!IsPartOfPrefabInstance(obj)) return;
        TrackOverride(obj, path + ".Array.size");
        TrackOverride(obj, $"{path}.Array.data[{index}]");
    }
    internal static void TrackDelete(Object obj, string path, int index, bool managed)
    {
        if (!managed) { TrackOverride(obj, path); return; }
        if (obj is not Component c || Find(c) is not { Asset: false, Editing: false } r) return;
        int owner = Index(c);
        string prefix = path + ".Array.data[";
        var retained = new HashSet<(int, string)>();
        foreach (var entry in r.Overrides)
        {
            var key = entry.Property;
            if (entry.Component == owner && key.StartsWith(prefix, StringComparison.Ordinal))
            {
                int end = key.IndexOf(']', prefix.Length);
                int at = int.Parse(key.AsSpan(prefix.Length, end - prefix.Length));
                if (at == index) continue;
                if (at > index) key = prefix + (at - 1) + key[end..];
            }
            retained.Add((entry.Component, key));
        }
        r.Overrides = retained;
        TrackOverride(obj, path + ".Array.size");
        int count = new SerializedObject(obj).FindProperty(path).arraySize;
        for (int i = index; i < count; i++) TrackOverride(obj, $"{path}.Array.data[{i}]");
    }

    // When reapplying an asset after a list edit, follow inherited records by
    // ID. The reference slot itself and ordinary inline arrays remain positional.
    static string Align(Component instance, Component source, string path)
    {
        const string marker = ".Array.data[";
        using var original = new SerializedObject(instance);
        using var updated = new SerializedObject(source);
        int offset = 0;
        string result = "";
        bool aligned = false;
        while (path.IndexOf(marker, offset, StringComparison.Ordinal) is var start && start >= 0)
        {
            int end = path.IndexOf(']', start);
            if (end < 0 || end == path.Length - 1) break;
            result += path[offset..start];
            var entry = original.FindProperty(path[..(end + 1)]);
            if (entry?.propertyType == SerializedPropertyType.ManagedReference && entry.managedReferenceId >= 0)
            {
                var list = updated.FindProperty(result);
                if (list == null) return null;
                long id = entry.managedReferenceId;
                int index = 0;
                while (index < list.arraySize && list.GetArrayElementAtIndex(index).managedReferenceId != id) index++;
                if (index == list.arraySize) return null;
                result += marker + index + "]";
                aligned = true;
            }
            else result += path[start..(end + 1)];
            offset = end + 1;
        }
        return aligned ? result + path[offset..] : null;
    }
    public static PropertyModification[] GetPropertyModifications(Object obj)
    {
        if (Find(obj) is not { Source: { } source } record) return [];
        int index = obj is Component c ? Index(c) : -1;
        var all = Components(source);
        var instance = Components(obj is GameObject go ? go.transform.root.gameObject : ((Component)obj).transform.root.gameObject);
        return record.Overrides.Where(p => index < 0 || p.Component == index).Select(p =>
        {
            // Managed-reference child modifications are stored against the
            // record ID. Only slot links themselves use the array path.
            string path = p.Property;
            int marker = path.IndexOf(".Array.data[", StringComparison.Ordinal);
            int end = marker < 0 ? -1 : path.IndexOf(']', marker);
            if (end >= 0 && end < path.Length - 1 && new SerializedObject(instance[p.Component]).FindProperty(path[..(end + 1)])
                is { propertyType: SerializedPropertyType.ManagedReference } slot)
                path = $"managedReferences[{slot.managedReferenceId}]" + path[(end + 1)..];
            return new PropertyModification { target = all[p.Component], propertyPath = path, InstancePath = p.Property };
        }).ToArray();
    }
    public static void SetPropertyModifications(Object root, PropertyModification[] modifications)
    {
        if (Find(root) is not { Source: { } source } record) throw new ArgumentException("Expected a prefab instance");
        var all = Components(source);
        record.Overrides = modifications.Select(item => (Array.IndexOf(all, item.target), item.InstancePath ?? item.propertyPath))
            .Where(p => p.Item1 >= 0).ToHashSet();
    }
    public static void RevertPropertyOverride(SerializedProperty property, InteractionMode mode)
    {
        if (property.serializedObject.targetObject is not Component c || Find(c) is not { } record) return;
        var source = GetCorrespondingObjectFromSource(c);
        if (!source) return;
        if (mode == InteractionMode.UserAction) Undo.RecordObject(c, "Revert property");
        var path = property.propertyPath;
        var sourcePath = Align(c, source, path) ?? path;
        // A list revert must not share mutable objects with the prefab.
        if (property.isArray)
        {
            var clone = (Component)Activator.CreateInstance(source.GetType(), true);
            clone.gameObject = c.gameObject;
            AssetGraph.Copy(source, clone);
            source = clone;
        }
        using var serialized = new SerializedObject(source);
        if (serialized.FindProperty(sourcePath) is { } original)
        {
            property.boxedValue = original.boxedValue;
            if (mode == InteractionMode.UserAction) property.serializedObject.ApplyModifiedProperties();
            else property.serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }
        int owner = Index(c);
        record.Overrides.RemoveWhere(o => o.Component == owner && (o.Property == path || o.Property.StartsWith(path + ".", StringComparison.Ordinal)));
        prefabInstanceUpdated?.Invoke(c.transform.root.gameObject);
    }
    public static void ApplyPropertyOverride(SerializedProperty property, string path, InteractionMode mode)
    {
        if (property.serializedObject.targetObject is not Component c || Find(c) is not { } record) return;
        var source = GetCorrespondingObjectFromSourceAtPath(c, path);
        if (!source) return;
        var key = property.propertyPath;
        using var serialized = new SerializedObject(source);
        var destination = serialized.FindProperty(Align(c, source, key) ?? key);
        if (destination == null) return;
        if (mode == InteractionMode.UserAction) Undo.RecordObject(c, "Apply property");
        destination.boxedValue = property.boxedValue;
        serialized.ApplyModifiedProperties();
        record.Overrides.Remove((Index(c), key));
        SaveChanges(source);
    }
    internal static void SaveChanges(Object obj)
    {
        if (Find(obj) is not { Asset: true } asset) return;
        var source = obj is Component c ? c.transform.root.gameObject : (GameObject)obj;
        foreach (var (instance, record) in EditorContext.Current.editedPrefabs.ToArray())
            if (instance && record.Source == source && !record.Editing) Apply(source, instance, asset);
        asset.Moves.Clear();
    }
}
