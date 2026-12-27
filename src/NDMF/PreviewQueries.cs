using System;
using VisibilitySet=System.Runtime.CompilerServices.ConditionalWeakTable<UnityEngine.GameObject,object>;
using UnityEngine;

namespace UnityEditor.Graphs { }

namespace nadena.dev.ndmf.preview
{
    internal delegate bool ExcludeRendererDelegate(Renderer renderer);

    public sealed class TogglablePreviewNode
    {
        public bool IsEnabled {get; private init;}
        public static TogglablePreviewNode Create(Func<string> displayName,string qualifiedName=null,bool initialState=true)=>
            new(){IsEnabled=initialState};
    }

    public static class PreviewQueries
    {
        public static bool Observe(this ComputeContext context,bool value)=>value;
    }
}

namespace UnityEditor
{
    public sealed class SceneVisibilityManager
    {
        public static SceneVisibilityManager instance {get;}=new();
        public static event Action visibilityChanged, pickingChanged;
        readonly VisibilitySet hidden=new();
        readonly VisibilitySet unpickable=new();
        public bool IsHidden(GameObject obj,bool includeDescendants=false)=>hidden.TryGetValue(obj,out _) &&
            (!includeDescendants || AllChildren(obj,hidden));
        public bool IsPickingDisabled(GameObject obj,bool includeDescendants=false)=>unpickable.TryGetValue(obj,out _) &&
            (!includeDescendants || AllChildren(obj,unpickable));

        static bool AllChildren(GameObject obj,VisibilitySet state)
        {
            foreach(Transform child in obj.transform)
                if(!state.TryGetValue(child.gameObject,out _)||!AllChildren(child.gameObject,state))return false;
            return true;
        }

        static bool Set(GameObject obj,bool includeDescendants,bool value,
            VisibilitySet state)
        {
            bool changed=value?state.TryAdd(obj,new object()):state.Remove(obj);
            if(includeDescendants)foreach(Transform child in obj.transform)
                changed|=Set(child.gameObject,true,value,state);
            return changed;
        }
        public void Hide(GameObject obj,bool includeDescendants){if(Set(obj,includeDescendants,true,hidden))visibilityChanged?.Invoke();}
        public void Show(GameObject obj,bool includeDescendants){if(Set(obj,includeDescendants,false,hidden))visibilityChanged?.Invoke();}
        public void DisablePicking(GameObject obj,bool includeDescendants){if(Set(obj,includeDescendants,true,unpickable))pickingChanged?.Invoke();}
        public void EnablePicking(GameObject obj,bool includeDescendants){if(Set(obj,includeDescendants,false,unpickable))pickingChanged?.Invoke();}
    }
}
