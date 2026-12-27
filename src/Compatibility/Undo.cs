using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace UnityEditor;

public sealed class MenuCommand { public Object context; }

public static class Undo
{
    [ThreadStatic] static int group;
    [ThreadStatic] static string groupName;
    [ThreadStatic] static Dictionary<Object,Action> changes,redo;

    public static void ClearAll(){changes=redo=null;group=0;groupName=null;}
    public static int GetCurrentGroup()=>group;
    public static void SetCurrentGroupName(string name)=>groupName=name;
    public static string GetCurrentGroupName()=>groupName??"";
    public static void IncrementCurrentGroup()
    {
        group++;
        groupName=null;
        changes=new();
        redo=null;
    }
    public static void CollapseUndoOperations(int id)
    {
        if(id!=group)throw new NotSupportedException("Only a single undo group is supported");
    }
    public static void RegisterCreatedObjectUndo(Object obj,string name)=>
        changes?.TryAdd(obj,()=>Object.DestroyImmediate(obj));

    public static void RevertAllDownToGroup(int id)
    {
        if(id!=group)throw new NotSupportedException("Only a single undo group is supported");
        PerformUndo();
    }

    public static void PerformUndo()
    {
        if(changes==null)return;
        var pending=changes;
        changes=null;
        redo=Reverse(pending);
    }
    public static void PerformRedo()
    {
        if(redo==null)return;
        var pending=redo;
        redo=null;
        changes=Reverse(pending);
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
        var pending=changes;
        if(pending==null || pending.ContainsKey(obj))return null;
        var restore=Capture(obj);
        return restore==null ? null : ()=>pending.TryAdd(obj,restore);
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
