using System;
using UnityEngine;
using Object=UnityEngine.Object;

// Build sources include a few inspector-only declarations. There is no editor UI.
namespace NUnit.Framework {}
namespace UnityEditor
{
    public class CustomEditor : Attribute { public CustomEditor(Type target, bool children = false) { Target = target; } internal Type Target; }
    public class CustomPropertyDrawer:Attribute {public CustomPropertyDrawer(Type type,bool children=false){} }
    public partial class Editor : ScriptableObject
    {
        public Object target;
        public virtual void OnInspectorGUI()=>throw new NotSupportedException("Inspector UI");
    }
    public class PropertyDrawer
    {
        public virtual float GetPropertyHeight(SerializedProperty property, GUIContent label)=>throw new NotSupportedException("Inspector UI");
        public virtual void OnGUI(Rect position,SerializedProperty property,GUIContent label)=>throw new NotSupportedException("Inspector UI");
    }
    public static partial class EditorGUI
    {
        public static int indentLevel;
        public static void ObjectField(Rect bounds,SerializedProperty property,GUIContent label)=>throw new NotSupportedException("Inspector UI");
    }
    public static partial class EditorGUIUtility { public static float labelWidth; }
    public static partial class EditorUtility
    {
        public static bool DisplayDialog(string title, string message, string ok, string cancel) => false;
        public static string SaveFilePanel(string title,string dir,string name,string extension)=>throw new NotSupportedException("Inspector UI");
    }
    public static class EditorMaterialUtility { internal static bool disableApplyMaterialPropertyDrawers {get;set;} }
}
namespace UnityEngine
{
    public class GUIContent
    {
        public string text,tooltip;
        public Texture image;
        public GUIContent(string text="",string tooltip=null)=>(this.text,this.tooltip)=(text,tooltip);
        public GUIContent(Texture image,string tooltip=null)=>(this.image,this.tooltip)=(image,tooltip);
        public static GUIContent none=new();
    }
    public static partial class GUILayout
    {
        public static bool Button(string label,GUIStyle style=null)=>throw new NotSupportedException("Inspector UI");
        public static void FlexibleSpace()=>throw new NotSupportedException("Inspector UI");
        public static GUILayoutOption ExpandWidth(bool expand)=>throw new NotSupportedException("Inspector UI");
    }
    public static partial class GUIUtility { public static string systemCopyBuffer; }
    public static partial class GUI { public static bool Button(Rect bounds,string text)=>throw new NotSupportedException("Inspector UI"); public static Color color; public static void Label(Rect bounds,string label)=>throw new NotSupportedException("Inspector UI");}
}
namespace UnityEngine {public class TextAreaAttribute:Attribute {}}
namespace UnityEngine
{
    public static class Application
    {
        [ThreadStatic] internal static string ProjectDirectory;
        public static string dataPath=>System.IO.Path.GetFullPath("Assets",ProjectDirectory??Environment.CurrentDirectory);
        public static bool isBatchMode=>true;
        public static void OpenURL(string url)=>throw new NotSupportedException("Inspector UI");
    }
}
namespace UnityEditor
{
    public partial class Editor
    {
        Object[] selected;
        public Object[] targets=>selected??[target];
        SerializedObject serialized;
        public SerializedObject serializedObject => serialized ??= new(targets);
        internal void Release()
        {
            InvokeLifecycle("OnDisable");
            InvokeLifecycle("OnDestroy");
            serialized?.Dispose();
        }
        void InvokeLifecycle(string name)
        {
            if (GetType() == typeof(Editor)) return;
            var method = GetType().GetMethod(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            method?.Invoke(this, null);
        }
        public virtual UnityEngine.UIElements.VisualElement CreateInspectorGUI()=>null;
        public static Editor CreateEditor(Object obj,Type type)=>CreateEditor([obj],type);
        public static Editor CreateEditor(Object[] objects,Type type)
        {
            var editor=(Editor)Activator.CreateInstance(type,true);
            editor.selected=(Object[])objects.Clone();
            editor.target=objects[0];
            // The defaults in AvatarParametersEditor.cs.meta point to these
            // two package assets. Never resolve references from caller code.
            if(editor is nadena.dev.modular_avatar.core.editor.AvatarParametersEditor)
            {
                const string root="Packages/nadena.dev.modular-avatar/Editor/Inspector/Parameters/";
                const System.Reflection.BindingFlags privateField=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                type.GetField("uxml",privateField).SetValue(editor,AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>(root+"ParametersMainUI.uxml"));
                type.GetField("uss",privateField).SetValue(editor,AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.StyleSheet>(root+"Parameters.uss"));
            }
            editor.InvokeLifecycle("OnEnable");
            return editor;
        }
    }
    public static partial class EditorStyles
    {
        public static object wordWrappedLabel=>null;
    }
    public static partial class EditorGUILayout
    {
        public static void LabelField(string text,object style)=>throw new NotSupportedException("Inspector UI");
        public static void Space(float size=0)=>throw new NotSupportedException("Inspector UI");
        public static void PropertyField(SerializedProperty value,bool children=false)=>throw new NotSupportedException("Inspector UI");
    }
    public static partial class EditorGUIUtility
    {
        public static float singleLineHeight=>18;
        public static GUIContent TrTextContent(string label,string tooltip)=>new(label);
    }
    public static partial class EditorGUI
    {
        public static bool showMixedValue;
        public static Object ObjectField(Rect rect,GUIContent label,Object obj,Type type,bool scene)=>throw new NotSupportedException("Inspector UI");
        public static void LabelField(Rect rect,GUIContent label,GUIContent text)=>throw new NotSupportedException("Inspector UI");
        public static Rect PrefixLabel(Rect rect,GUIContent label)=>throw new NotSupportedException("Inspector UI");
        public static void BeginChangeCheck()=>throw new NotSupportedException("Inspector UI");
        public static bool EndChangeCheck()=>throw new NotSupportedException("Inspector UI");
        public static string TextField(Rect rect,string text)=>throw new NotSupportedException("Inspector UI");
        public static Enum EnumPopup(Rect rect,Enum value)=>throw new NotSupportedException("Inspector UI");
    }
}
namespace UnityEditor
{
    public enum MessageType {None,Info,Warning,Error}
    public static partial class EditorGUIUtility
    {
        public static float standardVerticalSpacing=>2;
    }
    public static partial class EditorStyles
    {
        public static GUIStyle foldoutHeader=>null;
    }
    public static partial class EditorUtility
    {
        public static int DisplayDialogComplex(string title,string message,string ok,string cancel,string alt)=>throw new NotSupportedException("Inspector UI");
    }
    public static partial class EditorGUILayout
    {
        public static void HelpBox(string text,MessageType type)=>throw new NotSupportedException("Inspector UI");
        public static int IntField(string label,int value)=>throw new NotSupportedException("Inspector UI");
        public static Object ObjectField(string label,Object obj,Type type,bool scene)=>throw new NotSupportedException("Inspector UI");
        public static void PropertyField(SerializedProperty property,GUIContent label)=>throw new NotSupportedException("Inspector UI");
        public static Rect GetControlRect(bool label=true,float height=18)=>throw new NotSupportedException("Inspector UI");
    }
    public static partial class EditorGUI
    {
        public static bool Foldout(Rect rect,bool value,GUIContent label)=>throw new NotSupportedException("Inspector UI");
        public static bool Foldout(Rect rect,bool value,string label,GUIStyle style)=>throw new NotSupportedException("Inspector UI");
        public static void BeginDisabledGroup(bool disabled)=>throw new NotSupportedException("Inspector UI");
        public static void EndDisabledGroup()=>throw new NotSupportedException("Inspector UI");
        public static void BeginProperty(Rect rect,GUIContent label,SerializedProperty property)=>throw new NotSupportedException("Inspector UI");
        public static void EndProperty()=>throw new NotSupportedException("Inspector UI");
        public static float GetPropertyHeight(SerializedProperty property,GUIContent label,bool children)=>throw new NotSupportedException("Inspector UI");
        public static bool PropertyField(Rect rect,SerializedProperty property,GUIContent label,bool children=false)=>throw new NotSupportedException("Inspector UI");
        public static void LabelField(Rect rect,string label,string text)=>throw new NotSupportedException("Inspector UI");
        public static int Popup(Rect rect,int index,string[] options)=>throw new NotSupportedException("Inspector UI");
        public static AnimationCurve CurveField(Rect rect,string label,AnimationCurve curve,Color color,Rect range)=>throw new NotSupportedException("Inspector UI");
    }
}

namespace UnityEditor
{
    public static partial class EditorStyles
    {
        public static GUIStyle label=>GUIStyle.none;
        public static GUIStyle miniButtonRight=>GUIStyle.none;
        public static GUIStyle helpBox=>GUIStyle.none;
    }
    public static partial class EditorGUILayout
    {
        public static bool ToggleLeft(string label,bool value)=>throw new NotSupportedException("Inspector UI");
        public static void BeginHorizontal()=>throw new NotSupportedException("Inspector UI");
        public static void EndHorizontal()=>throw new NotSupportedException("Inspector UI");
    }
}
namespace UnityEditor
{
    public class CanEditMultipleObjects:Attribute {}
    public static partial class EditorGUILayout
    {
        public static void ObjectField(SerializedProperty obj,Type type,GUIContent label)=>throw new NotSupportedException("Inspector UI");
    }
}
