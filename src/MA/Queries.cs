using System;
using System.Collections.Immutable;
using UnityEngine;
using nadena.dev.ndmf.preview;

// In a single, synchronous build all inspected properties are read directly.
// No invalidation tracking, preview caching, debug recording or UI overrides.
namespace nadena.dev.ndmf.preview
{
    public sealed class ComputeContext
    {
        public static readonly ComputeContext NullContext=new();
        public TResult Observe<T,TResult>(T value,Func<T,TResult> read,Func<TResult,TResult,bool> compare=null)=>read(value);
        public void Observe(UnityEngine.Object obj){}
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
namespace nadena.dev.ndmf.vrchat
{
    public static class VRChatContextExtensions
    {
        public static VRC.SDK3.Avatars.Components.VRCAvatarDescriptor VRChatAvatarDescriptor(this BuildContext context)
            => context.AvatarRootObject.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
    }
}
namespace nadena.dev.ndmf.preview
{
    public static class NDMFPreview {public static GameObject GetOriginalObjectForProxy(GameObject obj)=>obj;}
}
namespace nadena.dev.ndmf
{
    public static partial class ObjectRegistry
    {
        public class Registry
        {
            public ObjectReference GetReference(UnityEngine.Object obj,bool create)=>ObjectRegistry.GetReference(obj);
        }
        public static Registry ActiveRegistry {get;}=new();
    }
    public partial class BuildContext
    {
        public T GetState<T>(Func<BuildContext,T> create)
        {
            if(!state.TryGetValue(typeof(T),out var obj)) state.Add(typeof(T),obj=create(this));
            return (T)obj;
        }
    }
}
