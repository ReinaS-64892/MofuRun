using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

// AAO's optional unknown-component auto-fix dialog is compiled with its
// dependency collector. No inspector or interactive auto-fix is run.
namespace UnityEngine.UIElements
{
    public enum DisplayStyle { Flex }
    public enum FlexDirection { Column, Row }
    public enum Justify { SpaceBetween }
    public enum Wrap { Wrap }
    public enum WhiteSpace { Normal }
    public sealed class Style
    {
        public DisplayStyle display;
        public FlexDirection flexDirection;
        public Justify justifyContent;
        public Wrap flexWrap;
        public WhiteSpace whiteSpace;
        public float paddingLeft,paddingRight,paddingTop,paddingBottom,fontSize;
    }
    public class VisualElement
    {
        public readonly Style style=new();
        public T Q<T>(string name=null,string className=null) where T:VisualElement=>throw new NotSupportedException("Editor UI");
        public void Focus()=>throw new NotSupportedException("Editor UI");
        public void SendEvent(NavigationSubmitEvent evt)=>throw new NotSupportedException("Editor UI");
        public VisualElement this[int index]=>throw new NotSupportedException("Editor UI");
        public void Add(VisualElement e)=>throw new NotSupportedException("Editor UI");
    }
    public class NavigationSubmitEvent:IDisposable
    {
        public static NavigationSubmitEvent GetPooled()=>new();
        public void Dispose() {}
    }
    public class Label:VisualElement {public Label(string text) {}}
    public class Button:VisualElement
    {
        public class Selection {public bool isSelectable;}
        public readonly Selection selection=new();
        public string text;
        public Button(Action action) {}
    }
}
namespace UnityEditor
{
    public class EditorWindow:ScriptableObject
    {
        public static T GetWindow<T>(string title=null) where T:EditorWindow=>throw new NotSupportedException("Editor UI");
        public Rect position;
        public Vector2 minSize,maxSize;
        public GUIContent titleContent;
        public VisualElement rootVisualElement=>throw new NotSupportedException("Editor UI");
        public void ShowModal()=>throw new NotSupportedException("Editor UI");
        public void Close() {}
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
