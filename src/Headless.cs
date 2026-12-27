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
        public static void Assert(bool condition)
        {
            if(!condition)throw new InvalidOperationException("Assertion failed");
        }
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
    public sealed partial class BuildContext
    {
        public T[] GetComponents<T>() => AvatarRootObject.GetComponentsInChildren<T>(true);
    }
}
namespace nadena.dev.modular_avatar.editor.ErrorReporting
{
    using nadena.dev.ndmf;
    internal static class BuildReport
    {
        public static void LogFatal(string message, params object[] args)=>Log(ErrorSeverity.Error,message,args);
        public static void Log(ErrorSeverity severity,string message,params object[] args)=>ErrorReport.ReportError(nadena.dev.ndmf.localization.NDMFLocales.L,severity,message,args);
        public static void LogException(Exception e)=>System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
        public static void ReportingObject(UnityEngine.Object component, Action action) => action();
        public static T ReportingObject<T>(UnityEngine.Object component, Func<T> action) => action();
    }
}
namespace nadena.dev.modular_avatar.core.editor
{
    internal static class Localization
    {
        public static nadena.dev.ndmf.localization.Localizer L => nadena.dev.ndmf.localization.NDMFLocales.L;
        public static GUIContent G(string key)=>new(key);
        public static void ShowLanguageUI()=>throw new NotSupportedException("Inspector UI");
        public static string S(string key)=>key;
        public static string S_f(string key,params object[] args)=>key+" "+string.Join(", ",args);
    }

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
            ErrorReport.ReportError(nadena.dev.ndmf.localization.NDMFLocales.L,ErrorSeverity.Error,message,args);
        internal static void LogInfo(string message, params object[] args) => ErrorReport.ReportError(nadena.dev.ndmf.localization.NDMFLocales.L,ErrorSeverity.Information,message,args);
        internal static void LogWarning(string message, params object[] args) => ErrorReport.ReportError(nadena.dev.ndmf.localization.NDMFLocales.L,ErrorSeverity.NonFatal,message,args);
    }
}

namespace UnityEditor
{
    public static class GameObjectUtility
    {
        public static int GetMonoBehavioursWithMissingScriptCount(GameObject go)=>
            go.GetComponents<MofuRun.StoredComponent>().Count(c=>c.MissingScript);
        public static int RemoveMonoBehavioursWithMissingScript(GameObject go)
        {
            int count=0;
            foreach(var placeholder in go.GetComponents<MofuRun.StoredComponent>())
                if(placeholder.MissingScript)
                {
                    UnityEngine.Object.DestroyImmediate(placeholder);
                    count++;
                }
            return count;
        }
    }
}
