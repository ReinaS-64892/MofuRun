using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using nadena.dev.ndmf.platform;

namespace JetBrains.Annotations
{
    public class PublicAPIAttribute : Attribute { }
    public enum ImplicitUseKindFlags { InstantiatedWithFixedConstructorSignature }
    public enum ImplicitUseTargetFlags { Itself }
    public class MeansImplicitUseAttribute:Attribute {public MeansImplicitUseAttribute(){} public MeansImplicitUseAttribute(ImplicitUseKindFlags kind,ImplicitUseTargetFlags target=ImplicitUseTargetFlags.Itself){} }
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
    public class AddComponentMenu : Attribute { public string componentMenu {get;} public AddComponentMenu(string name) { componentMenu=name; } }
    public class HelpURL : Attribute { public HelpURL(string url) { } }
    public interface ISerializationCallbackReceiver
    {
        void OnBeforeSerialize();
        void OnAfterDeserialize();
    }
    namespace Animations { public class NotKeyableAttribute : Attribute { } }
    public enum LogType {Error,Assert,Warning,Log,Exception}
    public static class Debug
    {
        [ThreadStatic] internal static Action<LogType,string> Listener;
        internal static bool Verbose=>Environment.GetEnvironmentVariable("MOFURUN_DEBUG")=="1";
        static void Write(LogType type,object value)
        {
            if(type==LogType.Log && !Verbose && Listener==null)return;
            var message=value?.ToString()??"null";
            Listener?.Invoke(type,message);
            if(type!=LogType.Log || Verbose)Console.Error.WriteLine(message);
        }
        public static void Log(object value,Object context=null)=>Write(LogType.Log,value);
        public static void LogWarning(object value,Object context=null)=>Write(LogType.Warning,value);
        public static void LogError(object value,Object context=null)=>Write(LogType.Error,value);
        public static void LogException(Exception e,Object context=null)=>Write(LogType.Exception,e);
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
    internal record Platform(string QualifiedName) : INDMFPlatformProvider
    {
        public string DisplayName => QualifiedName;
    }
}
namespace nadena.dev.ndmf
{
    public partial class BuildContext
    {
        internal MofuRun.SceneBinding Scene { get; init; }
        public Transform AvatarRootTransform => AvatarRootObject.transform;
        public bool IsTemporaryAsset(Mesh mesh) => mesh.Temporary;
        public bool IsTemporaryAsset(Material material)=>!material.Imported && material.shader && material.shader.HasDeclarations;
        public GameObject AvatarRootObject { get; init; }
        public INDMFPlatformProvider PlatformProvider { get; init; }
        public T[] GetComponents<T>() => AvatarRootObject.GetComponentsInChildren<T>(true);
        private readonly Dictionary<Type, object> state = new();
        public T GetState<T>() where T : new()
        {
            if (!state.TryGetValue(typeof(T), out var obj)) state.Add(typeof(T), obj = new T());
            return (T)obj;
        }
        readonly Dictionary<Type,IExtensionContext> extensions = new();
        readonly Dictionary<Type,IExtensionContext> active = new();
        internal IExtensionContext Activate(Type type)
        {
            if(active.TryGetValue(type,out var instance)) return instance;
            if(!extensions.TryGetValue(type,out instance))
                extensions.Add(type,instance=(IExtensionContext)System.Activator.CreateInstance(type,true));
            if(instance is animator.VirtualControllerContext)Scene?.CheckControllers();
            instance.OnActivate(this);
            active.Add(type,instance);
            if(instance is animator.AnimatorServicesContext asc) Scene?.BeginObjectRemapping(asc.ObjectPathRemapper);
            return instance;
        }
        public T ActivateExtensionContext<T>() where T:IExtensionContext => (T)Activate(typeof(T));
        public void DeactivateExtensionContext<T>() where T:IExtensionContext=>Deactivate(typeof(T));
        public void DeactivateAllExtensionContexts()
        {
            foreach(var type in active.Keys.Reverse().ToArray())Deactivate(type);
        }
        public T ActivateExtensionContextRecursive<T>() where T : IExtensionContext => (T)ActivateRecursive(typeof(T));
        IExtensionContext ActivateRecursive(Type type)
        {
            foreach(var dependency in type.RequiredContexts()) ActivateRecursive(dependency);
            return Activate(type);
        }
        internal void Deactivate(Type type)
        {
            if(!active.Remove(type,out var instance)) return;
            if(instance is animator.AnimatorServicesContext asc) Scene?.EndObjectRemapping(asc.ObjectPathRemapper);
            if(instance is Anatawa12.AvatarOptimizer.ObjectMappingContext {MappingBuilder: {} builder})
                Scene.Mapping=builder.BuildObjectMapping();
            instance.OnDeactivate(this);
            if(instance is animator.VirtualControllerContext)Scene?.RememberControllers();
        }
        public T Extension<T>() where T : IExtensionContext => (T)active[typeof(T)];
    }
    public enum ErrorSeverity { Information, NonFatal, Error }
    public record SimpleError(ErrorSeverity Severity,string TitleKey,string Message)
    {
        public string ToMessage()=>Message;
    }
    public record ErrorContext(SimpleError TheError, PluginBase Plugin=null);
    public sealed class ErrorReport
    {
        public bool TryResolveAvatar(out GameObject avatar)
        {
            avatar=MofuRun.SceneBinding.Active?.Root;
            return avatar;
        }
        [ThreadStatic] static List<ErrorContext> captured;
        [ThreadStatic] internal static PluginBase ActivePlugin;
        internal static List<ErrorContext> CaptureErrors(Action action)
        {
            var previous=captured;
            captured=new();
            try { action(); return captured; }
            finally { captured=previous; }
        }
        public static void WithContextObject(Component component,Action action)=>action();
        public static IDisposable WithContextObject(UnityEngine.Object component) => null;
        public static void ReportException(Exception e)=>Debug.LogException(e);
        public static void ReportError(object localizer, ErrorSeverity severity, string message,params object[] args)
        {
            string detail=message+" "+string.Join(", ",args);
            if(captured!=null){ captured.Add(new(new(severity,message,detail),ActivePlugin)); return; }
            if(severity==ErrorSeverity.Error) throw new InvalidOperationException(detail);
            if(severity==ErrorSeverity.NonFatal) Debug.LogWarning(detail);
        }
    }
}
namespace nadena.dev.modular_avatar.editor.ErrorReporting
{
    using nadena.dev.ndmf;
    internal static class BuildReport
    {
        public static void LogFatal(string message, params object[] args)=>Log(ErrorSeverity.Error,message,args);
        public static void Log(ErrorSeverity severity,string message,params object[] args)=>ErrorReport.ReportError(null,severity,message,args);
        public static void LogException(Exception e)=>System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
        public static void ReportingObject(UnityEngine.Object component, Action action) => action();
        public static T ReportingObject<T>(UnityEngine.Object component, Func<T> action) => action();
    }
}
namespace nadena.dev.modular_avatar.core
{
    internal static class Localization { public static object L => null; }

}
namespace Anatawa12.AvatarOptimizer
{
    using nadena.dev.ndmf;
    internal static class BuildLog
    {
        internal sealed class Warning { public string AutoFixKey {get;set;} }
        internal static Warning LogWarningWithAutoFix(string message,Action fix,params object[] args) {LogWarning(message,args);return new();}
        internal static void LogErrorWithAutoFix(string message,Action fix,params object[] args) => LogError(message,args);
        internal static void LogError(string message, params object[] args) =>
            ErrorReport.ReportError(null,ErrorSeverity.Error,message,args);
        internal static void LogInfo(string message, params object[] args) => ErrorReport.ReportError(null,ErrorSeverity.Information,message,args);
        internal static void LogWarning(string message, params object[] args) => ErrorReport.ReportError(null,ErrorSeverity.NonFatal,message,args);
    }
}

namespace UnityEditor
{
    public static class GameObjectUtility
    {
        public static int RemoveMonoBehavioursWithMissingScript(GameObject go)
        {
            int count=0;
            foreach(var placeholder in go.GetComponents<MofuRun.StoredComponent>())
                if(placeholder.Source is {ClassId:114} source &&
                    MofuRun.SceneBinding.Field(source.ScriptReference,"fileID")?.Scalar is null or "0")
                {
                    UnityEngine.Object.DestroyImmediate(placeholder);
                    count++;
                }
            return count;
        }
    }
}
