using System;
using System.Collections.Generic;
using UnityEngine;
using nadena.dev.ndmf.platform;

namespace JetBrains.Annotations
{
    public class PublicAPIAttribute : Attribute { }
    public class MeansImplicitUseAttribute:Attribute {}
    public class BaseTypeRequiredAttribute:Attribute {public BaseTypeRequiredAttribute(Type type){}}
    public class CanBeNullAttribute : Attribute { }
}
namespace UnityEditor
{
    internal static class SessionState
    {
        static readonly Dictionary<string, bool> Values = new();
        public static bool GetBool(string key, bool fallback) => Values.GetValueOrDefault(key, fallback);
        public static void SetBool(string key, bool value) => Values[key] = value;
    }
}
namespace UnityEngine
{

    public partial class Texture2D : Texture { }
    public class SerializeField : Attribute { }
    public class ExecuteInEditMode : Attribute { }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class RequireComponent(Type type,Type second=null,Type third=null) : Attribute
    {
        public readonly Type m_Type0=type, m_Type1=second, m_Type2=third;
    }
    public class DisallowMultipleComponent : Attribute { }
    public class AddComponentMenu : Attribute { public AddComponentMenu(string name) { } }
    public class HelpURL : Attribute { public HelpURL(string url) { } }
    public interface ISerializationCallbackReceiver
    {
        void OnBeforeSerialize();
        void OnAfterDeserialize();
    }
    namespace Animations { public class NotKeyableAttribute : Attribute { } }
    public static class Debug
    {
        public static void Log(object value, Object context = null) => Console.Error.WriteLine(value);
        public static void LogWarning(object value, Object context = null) => Log(value);
        public static void LogError(object value,Object context=null)=>Console.Error.WriteLine(value);
        public static void LogException(Exception e) => Log(e);
    }
}
namespace nadena.dev.ndmf.preview
{
    public interface IRenderFilter { }
    internal class SequencePoint { }
    internal class PreviewSession
    {
        internal void AddMutator(SequencePoint point, IRenderFilter filter) => throw new NotSupportedException();
    }
    namespace UI
    {
        internal class PreviewPrefs
        {
            internal static readonly PreviewPrefs instance = new();
            internal bool IsPreviewPluginEnabled(string id) => false;
        }
    }
}
namespace nadena.dev.ndmf.platform
{
    public interface INDMFPlatformProvider { string QualifiedName { get; } string DisplayName => QualifiedName; }
    internal record Platform(string QualifiedName) : INDMFPlatformProvider;
    internal static class AmbientPlatform
    {
        internal static readonly INDMFPlatformProvider CurrentPlatform = new Platform(WellKnownPlatforms.Generic);
    }
}
namespace nadena.dev.ndmf
{
    [RunsOnAllPlatforms]
    internal class InternalPasses : Plugin<InternalPasses>
    {
        protected override void Configure() => InPhase(BuildPhase.Resolving).Run(builtin.RemoveEditorOnlyPass.Instance);
    }
    public class BuildContext
    {
        internal MofuRun.SceneBinding Scene { get; init; }
        public Transform AvatarRootTransform => AvatarRootObject.transform;
        public bool IsTemporaryAsset(Mesh mesh) => mesh.Temporary;
        public bool IsTemporaryAsset(Material material)=>material.Id==null;
        public GameObject AvatarRootObject { get; init; }
        public INDMFPlatformProvider PlatformProvider { get; init; }
        public T[] GetComponents<T>() where T : Component => AvatarRootObject.GetComponentsInChildren<T>(true);
        private readonly Dictionary<Type, object> state = new();
        public T GetState<T>() where T : new()
        {
            if (!state.TryGetValue(typeof(T), out var obj)) state.Add(typeof(T), obj = new T());
            return (T)obj;
        }
        private readonly Dictionary<Type,IExtensionContext> extensions = new();
        internal void Activate(Type type)
        {
            var instance = (IExtensionContext)System.Activator.CreateInstance(type,true);
            extensions.Add(type,instance);
            instance.OnActivate(this);
        }
        internal void Deactivate(Type type)
        {
            if (extensions.Remove(type,out var instance)) instance.OnDeactivate(this);
        }
        public T Extension<T>() where T : IExtensionContext => (T)extensions[typeof(T)];
    }
    internal enum ErrorSeverity { Error }
    internal static class ErrorReport
    {
        public static void WithContextObject(Component component,Action action)=>action();
        public static IDisposable WithContextObject(UnityEngine.Object component) => null;
        public static void ReportException(Exception e)=>Debug.LogException(e);
        public static void ReportError(object localizer, ErrorSeverity severity, string message) =>
            throw new InvalidOperationException(message);
    }
}
namespace nadena.dev.modular_avatar.editor.ErrorReporting
{
    internal static class BuildReport
    {
        public static void ReportingObject(Component component, Action action) => action();
    }
}
namespace nadena.dev.modular_avatar.core
{
    internal static class Localization { public static object L => null; }
    internal static class RuntimeUtil
    {
        public static bool isPlaying => false;
        public static bool IsAvatarRoot(Transform t) => !t.parent;
        public static Transform FindAvatarTransformInParents(Transform t)
        {
            while (t.parent) t = t.parent;
            return t;
        }
        public static string AvatarRootPath(GameObject obj)
        {
            var path = new Stack<string>();
            for (var t = obj.transform; t.parent; t = t.parent) path.Push(t.name);
            return string.Join("/", path);
        }
    }
    public abstract class AvatarTagComponent : Component { public virtual void ResolveReferences() { } }
    public interface IHaveObjReferences { IEnumerable<AvatarObjectReference> GetObjectReferences(); }

}
namespace Anatawa12.AvatarOptimizer
{
    internal static class BuildLog
    {
        internal static void LogErrorWithAutoFix(string message,Action fix,params object[] args) => LogError(message,args);
        internal static void LogError(string message, params object[] args) =>
            throw new InvalidOperationException(message + " " + string.Join(", ",args));
        internal static void LogInfo(string message, params object[] args) => Debug.Log(message + " " + string.Join(", ",args));
        internal static void LogWarning(string message, params object[] args) => Debug.LogWarning(message + " " + string.Join(", ",args));
    }
}
