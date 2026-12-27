using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace UnityEditor;

public sealed class MenuCommand { public Object context; }

public readonly record struct UndoRedoInfo(int undoGroup, string undoName, bool isRedo);
public static class Undo
{
    public delegate void UndoRedoCallback(in UndoRedoInfo info);
    public static event UndoRedoCallback undoRedoEvent;
    [ThreadStatic] static int group;
    [ThreadStatic] static string groupName;
    [ThreadStatic] static Dictionary<Object, Action> changes;
    [ThreadStatic] static Stack<Group> history, future;
    sealed record Group(int Id, string Name, Dictionary<Object, Action> Changes)
    {
        public readonly Dictionary<Object,HashSet<string>> Excluded=new();
    }
    internal static bool HasHistory=>history is {Count:>0}||future is {Count:>0};

    // An unrecorded field edit must survive restoration of an older, whole
    // component snapshot. Other fields on the same component stay undoable.
    internal static void PreserveUnrecorded(Object obj,HashSet<string> paths)
    {
        Add(history);
        Add(future);
        void Add(Stack<Group> stack)
        {
            if(stack==null)return;
            foreach(var group in stack)
            {
                if(!group.Changes.ContainsKey(obj))continue;
                if(!group.Excluded.TryGetValue(obj,out var fields))group.Excluded.Add(obj,fields=new());
                fields.UnionWith(paths);
            }
        }
    }

    public static void ClearAll() { changes = null; history = future = null; group = 0; groupName = null; }
    public static void FlushUndoRecordObjects() { } // RecordObject captures the snapshot immediately.
    public static void ClearUndo(Object obj)
    {
        changes?.Remove(obj);
        if (history != null) foreach (var entry in history) entry.Changes.Remove(obj);
        if (future != null) foreach (var entry in future) entry.Changes.Remove(obj);
    }
    public static int GetCurrentGroup()=>group;
    public static void SetCurrentGroupName(string name)=>groupName=name;
    public static string GetCurrentGroupName()=>groupName??"";
    static void Finish()
    {
        if (changes is { Count: > 0 })
        {
            (history ??= new()).Push(new(group, GetCurrentGroupName(), changes));
            future?.Clear();
        }
        changes = new();
    }
    public static void IncrementCurrentGroup()
    {
        Finish();
        group++;
        groupName=null;
    }
    public static void CollapseUndoOperations(int id)
    {
        if (id > group) throw new ArgumentOutOfRangeException(nameof(id));
        // A single snapshot per object, from its first change in the range.
        while (history != null && history.TryPeek(out var entry) && entry.Id >= id)
        {
            history.Pop();
            foreach (var pair in entry.Changes) changes[pair.Key] = pair.Value;
        }
    }
    public static void RegisterCreatedObjectUndo(Object obj,string name)=>
        changes?.TryAdd(obj,()=>Object.DestroyImmediate(obj));

    public static void RevertAllDownToGroup(int id)
    {
        CollapseUndoOperations(id);
        if (changes is not { Count: > 0 }) return;
        PerformUndo();
        future?.Clear();
    }

    public static void PerformUndo()
    {
        Finish();
        if (history != null) Restore(history, future ??= new(), false);
    }
    public static void PerformRedo()
    {
        Finish();
        if (future != null) Restore(future, history ??= new(), true);
    }
    static void Restore(Stack<Group> from, Stack<Group> to, bool isRedo)
    {
        while (from.TryPop(out var entry))
        {
            if (entry.Changes.Count == 0) continue;
            var keep=new List<(Object Target,string Path,object Value)>();
            foreach(var (obj,paths) in entry.Excluded)
                if(obj&&entry.Changes.ContainsKey(obj))
                {
                    using var data=new SerializedObject(obj);
                    foreach(string path in paths)
                        if(data.FindProperty(path) is {} field)keep.Add((obj,path,field.boxedValue));
                }
            to.Push(entry with { Changes = Reverse(entry.Changes) });
            foreach(var (obj,path,value) in keep)
                if(obj)new SerializedObject(obj).FindProperty(path)?.Set(obj,value);
            undoRedoEvent?.Invoke(new(entry.Id, entry.Name, isRedo));
            return;
        }
    }
    static Dictionary<Object,Action> Reverse(Dictionary<Object,Action> pending)
    {
        var inverse=new Dictionary<Object,Action>();
        foreach(var obj in pending.Keys)
            if(Capture(obj) is {} action)inverse.Add(obj,action);
        foreach(var restore in pending.Values)restore();
        return inverse;
    }

    public static T AddComponent<T>(GameObject go) where T:Component
    {
        var component=go.AddComponent<T>();
        changes?.Add(component,()=>Object.DestroyImmediate(component));
        return component;
    }
    public static void SetTransformParent(Transform child,Transform parent,string name)
    {
        RecordObject(child,name);
        child.SetParent(parent);
    }
    public static void RegisterCompleteObjectUndo(Object obj,string name)=>RecordObject(obj,name);
    public static void RecordObject(Object obj,string name)=>PrepareRecord(obj)?.Invoke();

    internal static Action PrepareRecord(Object obj)
    {
        // Some inspectors start a group between editing a SerializedProperty
        // and applying its value. Capture now, choose the group on commit.
        if (changes == null && undoRedoEvent == null) return null;
        var restore=Capture(obj);
        return restore == null ? null : () => (changes ??= new()).TryAdd(obj, restore);
    }

    static Action Capture(Object obj)
    {
        if(!obj)return ()=>Object.DestroyImmediate(obj);
        if(obj is Transform t)
        {
            var parent=t.parent;
            var position=t.localPosition;
            var rotation=t.localRotation;
            var scale=t.localScale;
            return ()=>{t.SetParent(parent,false);t.localPosition=position;t.localRotation=rotation;t.localScale=scale;};
        }
        else if(obj is Component component)
        {
            var copy=(Component)Activator.CreateInstance(component.GetType(),true);
            copy.gameObject=component.gameObject;
            AssetGraph.Copy(component,copy);
            var overrides=PrefabUtility.CaptureOverrides(component);
            int index=component.gameObject.Components.IndexOf(component);
            return ()=>
            {
                if(!component && component.gameObject && component.Source==null && index>=0)
                {
                    component.destroyed=false;
                    var targets=component.gameObject.Components;
                    targets.Insert(Math.Min(index,targets.Count),component);
                }
                AssetGraph.Copy(copy,component);
                overrides?.Invoke();
                EditorUtility.SetDirty(component);
            };
        }
        else if(obj is GameObject go)
        {
            var original=go.name;
            return ()=>go.name=original;
        }
        return null;
    }
    public static void DestroyObjectImmediate(Object obj)
    {
        if(changes!=null && obj is Component {Source:null} component && component)
        {
            var list=component.gameObject.Components;
            int index=list.IndexOf(component);
            changes.TryGetValue(obj,out var restore);
            changes[obj]=()=>
            {
                component.destroyed=false;
                list.Insert(Math.Min(index,list.Count),component);
                restore?.Invoke();
            };
        }
        Object.DestroyImmediate(obj);
    }
}
