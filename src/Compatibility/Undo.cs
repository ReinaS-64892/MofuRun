using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace UnityEditor;

public sealed class MenuCommand { public Object context; }

public static class Undo
{
    [ThreadStatic] static int group;
    [ThreadStatic] static Dictionary<Object,Action> changes;

    public static void ClearAll(){changes=null;group=0;}
    public static int GetCurrentGroup()=>group;
    public static void SetCurrentGroupName(string name){}
    public static void IncrementCurrentGroup()
    {
        group++;
        changes=new();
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
        foreach(var restore in changes.Values)restore();
        changes=null;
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
        Action restore;
        if(obj is Transform t)
        {
            var parent=t.parent;
            var position=t.localPosition;
            var rotation=t.localRotation;
            var scale=t.localScale;
            restore=()=>{t.SetParent(parent,false);t.localPosition=position;t.localRotation=rotation;t.localScale=scale;};
        }
        else if(obj is Component component)
        {
            var copy=(Component)Activator.CreateInstance(component.GetType(),true);
            copy.gameObject=component.gameObject;
            AssetGraph.Copy(component,copy);
            restore=()=>AssetGraph.Copy(copy,component);
        }
        else if(obj is GameObject go)
        {
            var original=go.name;
            restore=()=>go.name=original;
        }
        else return null;
        return ()=>pending.TryAdd(obj,restore);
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
