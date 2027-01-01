using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace JetBrains.Annotations
{
    public class PublicAPIAttribute : Attribute { }
    public enum ImplicitUseKindFlags { InstantiatedWithFixedConstructorSignature }
    public enum ImplicitUseTargetFlags { Itself }
    public class MeansImplicitUseAttribute:Attribute {public MeansImplicitUseAttribute(){} public MeansImplicitUseAttribute(ImplicitUseKindFlags kind,ImplicitUseTargetFlags target=ImplicitUseTargetFlags.Itself){} }
    public class BaseTypeRequiredAttribute:Attribute {public BaseTypeRequiredAttribute(Type type){}}
    public class CanBeNullAttribute : Attribute { }
    public class NotNullAttribute : Attribute { }
}

namespace UnityEditor
{
    public static class SessionState
    {
        static readonly Dictionary<string, int> Integers = new();
        public static int GetInt(string key,int fallback)=>Integers.GetValueOrDefault(key,fallback);
        public static void SetInt(string key,int value)=>Integers[key]=value;
        static readonly Dictionary<string, bool> Values = new();
        public static bool GetBool(string key, bool fallback) => Values.GetValueOrDefault(key, fallback);
        public static void SetBool(string key, bool value) => Values[key] = value;
    }
}

namespace UnityEngine
{

    public partial class Texture2D : Texture { }
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class IconAttribute : Attribute { public IconAttribute(string path) {} }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HideInCallstackAttribute : Attribute { }
    public sealed class NonReorderableAttribute : PropertyAttribute { }
    public class SerializeField : Attribute { }
    public class ExecuteInEditMode : Attribute { }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class RequireComponent(Type type,Type second=null,Type third=null) : Attribute
    {
        public readonly Type m_Type0=type, m_Type1=second, m_Type2=third;
    }
    public class DisallowMultipleComponent : Attribute { }
    public class AddComponentMenu : Attribute { public string componentMenu {get;} public AddComponentMenu(string name) { componentMenu=name; } }
    [AttributeUsage(AttributeTargets.Method, AllowMultiple=true)]
    public sealed class ContextMenu(string name) : Attribute { public string menuItem { get; } = name; }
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
            bool tracing=value is string text && text.StartsWith("[AAO TRACING:",StringComparison.Ordinal);
            if(type==LogType.Log && !Verbose && Listener==null && !tracing)return;
            var message=value?.ToString()??"null";
            // Log assertions see the originating exception. Keep the full
            // wrapper and stack on stderr for command-line diagnostics.
            if(value is Exception ex)
            {
                var cause=ex.GetBaseException();
                Listener?.Invoke(type,$"{cause.GetType().Name}: {cause.Message}");
            }
            else Listener?.Invoke(type,message);
            if((type!=LogType.Log || Verbose || tracing) && MofuRun.EditorPackages.Current?.DeferLog(type,message)!=true)
                Console.Error.WriteLine(message);
        }
        public static void LogFormat(string format,params object[] args)=>Log(string.Format(format,args));
        public static void LogErrorFormat(string format,params object[] args)=>LogError(string.Format(format,args));
        public static void AssertFormat(bool condition,string format,params object[] args)
        {
            if(!condition)Assert(false,string.Format(format,args));
        }
        public static void Log(object value,Object context=null)=>Write(LogType.Log,value);
        public static void LogWarning(object value,Object context=null)=>Write(LogType.Warning,value);
        public static void Assert(bool condition, string message="Assertion failed")
        {
            if(!condition)throw new InvalidOperationException(message);
        }
        public static void LogError(object value,Object context=null)=>Write(LogType.Error,value);
        public static void LogException(Exception e,Object context=null)=>Write(LogType.Exception,e);
    }
}

namespace UnityEditor
{
    public static class GameObjectUtility
    {
        public static string GetUniqueNameForSibling(Transform parent,string name)
        {
            if(!parent)return name;
            var names=parent.gameObject.Children.Select(child=>child.name).ToHashSet(StringComparer.Ordinal);
            if(!names.Contains(name))return name;
            int i=1;
            while(names.Contains($"{name} ({i})"))i++;
            return $"{name} ({i})";
        }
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
