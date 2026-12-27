using System;
using System.Collections.Immutable;
using UnityEngine;
using System.Linq;
using UnityEngine.SceneManagement;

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
        public static ImmutableList<T> GetComponentsByType<T>(this ComputeContext ctx) where T:class=>
            Enumerable.Range(0,SceneManager.sceneCount)
                .SelectMany(i=>SceneManager.GetSceneAt(i).GetRootGameObjects())
                .Where(go=>go.hideFlags==0)
                .SelectMany(go=>ctx.GetComponentsInChildren<T>(go,true)).ToImmutableList();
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
