using System;
using UnityEngine;
using Object=UnityEngine.Object;

// Build sources include a few inspector-only declarations. There is no editor UI.
namespace NUnit.Framework {}
namespace UnityEditor
{
    public class CustomEditor:Attribute { public CustomEditor(Type target,bool children=false){} }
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
        public static string SaveFilePanel(string title,string dir,string name,string extension)=>throw new NotSupportedException("Inspector UI");
    }
    public static class EditorMaterialUtility { internal static bool disableApplyMaterialPropertyDrawers {get;set;} }
}
namespace UnityEngine
{
    public class GUIContent {public GUIContent(string text=""){} public static GUIContent none=new();}
    public static class GUILayout { public static bool Button(string label)=>throw new NotSupportedException("Inspector UI");}
    public static class GUIUtility { public static string systemCopyBuffer; }
    public static class GUI { public static Color color; public static void Label(Rect bounds,string label)=>throw new NotSupportedException("Inspector UI");}
}
namespace UnityEngine {public class TextAreaAttribute:Attribute {}}
namespace nadena.dev.ndmf.localization
{
    public static class LanguagePrefs { public static string Language=>System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName; }
}
namespace UnityEngine
{
    public static class Application
    {
        public static void OpenURL(string url)=>throw new NotSupportedException("Inspector UI");
    }
}
namespace UnityEditor
{
    public partial class Editor
    {
        public SerializedObject serializedObject=>new(target);
    }
    public static partial class EditorStyles
    {
        public static object wordWrappedLabel=>null;
    }
    public static partial class EditorGUILayout
    {
        public static void LabelField(string text,object style)=>throw new NotSupportedException("Inspector UI");
        public static void Space(float size)=>throw new NotSupportedException("Inspector UI");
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
