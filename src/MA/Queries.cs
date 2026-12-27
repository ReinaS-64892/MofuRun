using System;
using System.Collections.Immutable;
using UnityEngine;
using nadena.dev.ndmf.preview;

// In a single, synchronous build all inspected properties are read directly.
// Record observed assets to invalidate queries on an explicit reimport.
namespace nadena.dev.ndmf.preview
{
    public sealed class ComputeContext
    {
        public ComputeContext(string name=null) {}
        public static readonly ComputeContext NullContext=new();
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnityEngine.Object,
            System.Collections.Generic.HashSet<ComputeContext>> observers=new();
        public bool IsInvalidated {get;private set;}
        public void Invalidate()=>IsInvalidated=true;
        public static void FlushInvalidates(){} // Notifications are synchronous.
        internal static void NotifyChanged(UnityEngine.Object obj)
        {
            if(!obj || !observers.TryGetValue(obj,out var seen))return;
            foreach(var context in seen)context.Invalidate();
            observers.Remove(obj);
        }
        public TResult Observe<T,TResult>(T value,Func<T,TResult> read,Func<TResult,TResult,bool> compare=null)
        {
            if(value is UnityEngine.Object obj)Observe(obj);
            return read(value);
        }
        public void Observe(UnityEngine.Object obj)
        {
            if(obj && this!=NullContext && !IsInvalidated)observers.GetOrCreateValue(obj).Add(this);
        }
        public T[] GetComponentsInChildren<T>(GameObject obj,bool includeInactive=false)=>obj.GetComponentsInChildren<T>(includeInactive);
        public Component[] GetComponents(GameObject obj,Type type)=>obj.GetComponents(type);
        public void ObservePath(Transform obj){}
        public T[] GetComponents<T>(GameObject obj)=>obj.GetComponents<T>();
        public T GetComponent<T>(GameObject obj)=>obj ? obj.GetComponent<T>() : default;
    }
    public sealed class PropCache<TKey,TValue>(string name, Func<ComputeContext,TKey,TValue> compute)
    {
        // Parameter introspection also observes dependencies while computing the
        // parameter table itself. That nested observation needs no second read.
        readonly System.Collections.Generic.HashSet<TKey> evaluating=new();
        public TValue Get(ComputeContext context,TKey key)
        {
            if(!evaluating.Add(key))return default;
            try{return compute(context,key);}
            finally{evaluating.Remove(key);}
        }
        public override string ToString()=>name;
    }
}
namespace nadena.dev.modular_avatar.core.editor
{
    namespace Simulator
    {
        internal static class ROSimulator
        {
            internal static ImmutableDictionary<string,float> PropertyOverrides=>null;
            internal static ImmutableDictionary<string,ModularAvatarMenuItem> MenuItemOverrides=>null;
        }
    }
    namespace rc
    {
        internal sealed class ReactiveDebugProbe:IDisposable
        {
            public static readonly ReactiveDebugProbe None=new();
            public static ReactiveDebugProbe Create()=>None;
            public void ConfigurePlatform(string platform){}
            public void Offer(string stage,params object[] data){}
            public void Dispose(){}
        }
    }
    internal sealed class ScaleAdjusterPreview : IRenderFilter {}
    internal sealed class MeshDeleterPreview : IRenderFilter {}
    internal sealed class ShapeChangerPreview : IRenderFilter {}
    internal sealed class ObjectSwitcherPreview : IRenderFilter {}
    internal sealed class MaterialSetterPreview : IRenderFilter {}
    internal sealed class ReactiveMovePreview : IRenderFilter {}
    internal sealed class BlendshapeSyncPreview : IRenderFilter {}
    internal sealed class RemoveVertexColorPreview : IRenderFilter {}
    internal static class LogoDisplay {public static Texture2D LOGO_ASSET=>null;}
}
namespace nadena.dev.ndmf.preview
{
    public static class NDMFPreview {public static GameObject GetOriginalObjectForProxy(GameObject obj)=>obj;}
}
