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

    public static int GetCurrentGroup()=>group;
    public static void SetCurrentGroupName(string name){}
    public static void IncrementCurrentGroup()
    {
        group++;
        changes=new();
    }
    public static void CollapseUndoOperations(int id)
    {
        if(id!=group)throw new NotSupportedException("Only a single transform undo group is supported");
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
    public static void RegisterCompleteObjectUndo(Object obj,string name)=>RecordObject(obj,name);
    public static void RecordObject(Object obj,string name)
    {
        if(changes==null || changes.ContainsKey(obj))return;
        if(obj is Transform t)
        {
            var position=t.localPosition;
            var rotation=t.localRotation;
            var scale=t.localScale;
            changes[obj]=()=>{t.localPosition=position;t.localRotation=rotation;t.localScale=scale;};
        }
        if(obj is GameObject go)
        {
            var original=go.name;
            changes[obj]=()=>go.name=original;
        }
    }
    public static void DestroyObjectImmediate(Object obj)=>Object.DestroyImmediate(obj);
}
