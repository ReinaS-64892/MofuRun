using System;
using System.Collections.Immutable;
using UnityEngine;
using nadena.dev.ndmf.preview;

// Observations live until an explicit importer, serialization or hierarchy
// change. NDMF handles dependency propagation and batched invalidation.
namespace nadena.dev.ndmf.preview
{
    public static class ComputeContextQueries
    {
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnityEngine.Object,
            cs.ListenerSet<object>> observers=new();
        static bool Watches(ComputeContext ctx)=>ctx!=ComputeContext.NullContext && !ctx.IsInvalidated;
        static cs.ListenerSet<object> Listeners(UnityEngine.Object obj)=>observers.GetValue(obj,_=>new());

        internal static void NotifyChanged(UnityEngine.Object obj)
        {
            if(obj is not null && observers.TryGetValue(obj,out var listeners))listeners.Fire(obj);
        }
        public static TResult Observe<T,TResult>(this ComputeContext ctx,T value,Func<T,TResult> read,Func<TResult,TResult,bool> compare=null)
            where T:UnityEngine.Object
        {
            var result=read(value);
            if(value && Watches(ctx))
            {
                if(compare==null)Listeners(value).Register(ctx);
                else Listeners(value).Register(_=>!value || !compare(result,read(value)),ctx);
            }
            return result;
        }
        public static void Observe(this ComputeContext ctx,UnityEngine.Object obj)
        {
            if(obj && Watches(ctx))Listeners(obj).Register(ctx);
        }
        public static T Observe<T>(this ComputeContext ctx,PublishedValue<T> value)=>ctx.Observe(value,t=>t);
        public static TResult Observe<T,TResult>(this ComputeContext ctx,PublishedValue<T> value,Func<T,TResult> read,
            Func<TResult,TResult,bool> compare=null)=>Watches(ctx)?
            value.Observe(ctx,read,compare??System.Collections.Generic.EqualityComparer<TResult>.Default.Equals):read(value.Value);
        public static T[] GetComponentsInChildren<T>(this ComputeContext ctx,GameObject obj,bool includeInactive=false)
        {
            if(Watches(ctx))
                foreach(var t in obj.GetComponentsInChildren<Transform>(true))ctx.Observe(t.gameObject);
            return obj.GetComponentsInChildren<T>(includeInactive);
        }
        public static Component[] GetComponents(this ComputeContext ctx,GameObject obj,Type type)
        {
            ctx.Observe(obj);
            return obj.GetComponents(type);
        }
        public static void ObservePath(this ComputeContext ctx,Transform obj)
        {
            for(var t=obj;t;t=t.parent)ctx.Observe(t);
        }
        public static T[] GetComponents<T>(this ComputeContext ctx,GameObject obj)
        {
            ctx.Observe(obj);
            return obj.GetComponents<T>();
        }
        public static T GetComponent<T>(this ComputeContext ctx,GameObject obj)
        {
            ctx.Observe(obj);
            return obj ? obj.GetComponent<T>() : default;
        }
    }

    // A build runs synchronously on its calling thread. Work that the
    // editor would defer is dispatched by the headless update loop.
    public static class NDMFSyncContext
    {
        sealed class QueueContext:System.Threading.SynchronizationContext
        {
            public override void Post(System.Threading.SendOrPostCallback callback,object state)=>
                UnityEditor.EditorApplication.delayCall+=()=>callback(state);
        }
        public static readonly System.Threading.SynchronizationContext Context=new QueueContext();
        public static void RunOnMainThread(System.Threading.SendOrPostCallback callback,object state)=>callback(state);
    }
}

namespace UnityEditor
{
    public static class SceneView
    {
        public static void RepaintAll() {}
    }
}

namespace Unity.Profiling
{
    public readonly struct ProfilerMarker(string name)
    {
        public nadena.dev.ndmf.ProfilerScope Auto()=>new(name);
    }
}
namespace nadena.dev.modular_avatar.core.editor
{
    namespace Simulator
    {
        internal class ROSimulator:UnityEditor.EditorWindow
        {
            public static void OpenDebugger(GameObject obj)=>throw new NotSupportedException("Editor UI");
            internal static readonly PublishedValue<ImmutableDictionary<string,float>> PropertyOverrides=new(null,"ROSimulator.PropertyOverrides");
            internal static readonly PublishedValue<ImmutableDictionary<string,ModularAvatarMenuItem>> MenuItemOverrides=new(null,"ROSimulator.MenuItemOverrides");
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
    internal sealed class ScaleAdjusterPreview : DisabledRenderFilter {}
    internal sealed class MeshDeleterPreview : DisabledRenderFilter {}
    internal sealed class ShapeChangerPreview : DisabledRenderFilter {}
    internal sealed class ObjectSwitcherPreview : DisabledRenderFilter {}
    internal sealed class MaterialSetterPreview : DisabledRenderFilter {}
    internal sealed class ReactiveMovePreview : DisabledRenderFilter {}
    internal sealed class RemoveVertexColorPreview : DisabledRenderFilter {}
    internal static class LogoDisplay {public static Texture2D LOGO_ASSET=>null;}
}
namespace nadena.dev.ndmf.preview
{
    public static class NDMFPreview {public static GameObject GetOriginalObjectForProxy(GameObject obj)=>obj;}
}
