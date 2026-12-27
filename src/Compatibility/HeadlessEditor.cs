using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEditor
{
    public class EditorWindow:ScriptableObject
    {
        public static T GetWindow<T>(string title=null) where T:EditorWindow
        {
            var window=CreateInstance<T>();
            if(title!=null)window.titleContent=new GUIContent(title);
            return window;
        }
        public Rect position;
        public Vector2 minSize,maxSize;
        public GUIContent titleContent;
        public VisualElement rootVisualElement {get;}=new();
        public void ShowModal()=>throw new NotSupportedException("Editor UI");
        public void Close()=>DestroyImmediate(this);
    }
    public static partial class EditorGUIUtility {public static Rect GetMainWindowPosition()=>default;}
    public static class TypeCache
    {
        public static IEnumerable<Type> GetTypesWithAttribute<T>() where T:Attribute=>
            typeof(TypeCache).Assembly.GetTypes().Where(t=>t.IsDefined(typeof(T),false));
    }
    public class MonoScript:ScriptableObject
    {
        internal Type Script;
        public static MonoScript FromMonoBehaviour(MonoBehaviour component)=>component ? new(){Script=component.GetType()} : null;
        public Type GetClass()=>Script;
    }
}
namespace Anatawa12.AvatarOptimizer
{
    internal class AvatarOptimizerSettings:ScriptableObject
    {
        public static readonly AvatarOptimizerSettings instance=new();
        public bool IsIgnored(Type type)=>false;
        public void AddIgnoredComponent(UnityEditor.MonoScript script)=>throw new NotSupportedException("Editor settings");
    }
}

namespace UnityEditor
{
    public static class Menu
    {
        public static void SetChecked(string path,bool value) {}
    }
    public static partial class EditorUtility
    {
        public static string OpenFilePanel(string title,string directory,string extension)=>throw new NotSupportedException("Editor UI");
        public static string SaveFilePanelInProject(string title,string name,string extension,string message)=>throw new NotSupportedException("Editor UI");
    }
}
