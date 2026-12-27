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
    public static class GUI { public static void Label(Rect bounds,string label)=>throw new NotSupportedException("Inspector UI");}
}
