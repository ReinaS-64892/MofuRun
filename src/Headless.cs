using System;
using System.Collections.Generic;
using UnityEngine;
using nadena.dev.ndmf.platform;

namespace JetBrains.Annotations
{
    public class PublicAPIAttribute : Attribute { }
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
    public struct Color { }
    public class Texture2D { }
    public class SerializeField : Attribute { }
    public class ExecuteInEditMode : Attribute { }
    public class RequireComponent : Attribute { public RequireComponent(Type type) { } }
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
        public static void Log(object value) => Console.Error.WriteLine(value);
        public static void LogWarning(object value) => Log(value);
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
    public interface INDMFPlatformProvider { string QualifiedName { get; } }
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
        protected override void Configure() => InPhase(BuildPhase.Resolving).Run("Strip EditorOnly", ctx =>
        {
            foreach (var obj in ctx.AvatarRootObject.GetComponentsInChildren<Transform>(true))
                if (obj.gameObject.Node.Tag == "EditorOnly") UnityEngine.Object.DestroyImmediate(obj.gameObject);
        });
    }
    public class BuildContext
    {
        public Transform AvatarRootTransform => AvatarRootObject.transform;
        public bool IsTemporaryAsset(Mesh mesh) => mesh.Temporary;
        public GameObject AvatarRootObject { get; init; }
        public INDMFPlatformProvider PlatformProvider { get; init; }
        public T[] GetComponents<T>() where T : Component => AvatarRootObject.GetComponentsInChildren<T>(true);
        public T Extension<T>() where T : new() => new T();
    }
    internal enum ErrorSeverity { Error }
    internal static class ErrorReport
    {
        public static IDisposable WithContextObject(Component component) => null;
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
    internal class AvatarTagComponent : Component { }
    internal class AAOLocalizedAttribute : Attribute { public AAOLocalizedAttribute(params string[] keys) { } }
    internal class GCComponentInfoContext
    {
        public void SetParent(Transform child, Transform parent) => child.parent = parent;
    }
    internal static class DestroyTracker
    {
        internal static void DestroyImmediate(Component component) => UnityEngine.Object.DestroyImmediate(component);
    }
    namespace PrefabSafeSet
    {
        internal class PrefabSafeSet<T>
        {
            public PrefabSafeSet(Component owner) { }
            public HashSet<T> GetAsSet() => new(Values);
            internal readonly HashSet<T> Values = new();
        }
        internal static class PrefabSafeSet
        {
            internal static void OnValidate<T, V>(T owner, Func<T, V> selector) { }
        }
    }
}
