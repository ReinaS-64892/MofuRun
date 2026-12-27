using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace MofuRun
{
    internal static class PrefabCollections
    {
        // AAO's set runtime looks up its editor counterpart by assembly
        // name. Both are compiled into this executable in the build profile.
        [ModuleInitializer]
        internal static void Register()
        {
            const string name="com.anatawa12.avatar-optimizer.internal.prefab-safe-set.editor";
            AppDomain.CurrentDomain.AssemblyResolve+=(_,args)=>
                new AssemblyName(args.Name).Name==name?typeof(PrefabCollections).Assembly:null;
        }
    }
}
namespace JetBrains.Annotations
{
    public sealed class UsedImplicitlyAttribute : Attribute { }
}
namespace UnityEditor
{
    public sealed class GenericMenu
    {
        public void AddDisabledItem(UnityEngine.GUIContent label)=>throw new NotSupportedException("Editor UI");
        public void AddItem(UnityEngine.GUIContent label,bool selected,Action callback)=>throw new NotSupportedException("Editor UI");
        public void AddItem(UnityEngine.GUIContent label,bool selected,Action<object> callback,object data)=>throw new NotSupportedException("Editor UI");
    }
    public static class L10n
    {
        public static string Tr(string text)=>text;
    }
}
namespace UnityEditor.SceneManagement
{
    public sealed class PrefabStage
    {
        public UnityEngine.SceneManagement.Scene scene {get;internal set;}
    }
    public static class PrefabStageUtility
    {
        public static PrefabStage GetCurrentPrefabStage()=>null;
    }
}
