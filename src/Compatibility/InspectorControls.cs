using System;
using System.Collections.Generic;
using UnityEngine;

// Some MA commands such as propagating menu item settings are implemented
// on inspector classes. Expose their widget signatures for compilation only.
namespace UnityEditor
{
    public class MaterialProperty { public string name; }
    public static class MaterialEditor
    {
        public static MaterialProperty[] GetMaterialProperties(UnityEngine.Object[] targets)=>throw new NotSupportedException("Material inspector");
    }
    public class ShaderImporter : AssetImporter
    {
        public Texture GetDefaultTexture(string name)=>throw new NotSupportedException("Shader importer defaults");
    }
    public static partial class PrefabUtility
    {
        public static string GetPrefabAssetPathOfNearestInstanceRoot(UnityEngine.Object obj)=>throw new NotSupportedException("Prefab editing");
        public static void RevertPrefabInstance(GameObject obj,InteractionMode mode)=>throw new NotSupportedException("Prefab editing");
    }
    public static class GizmoUtility { public static void SetIconEnabled(Type type,bool enabled)=>throw new NotSupportedException("Editor UI"); }
    public abstract class PopupWindowContent
    {
        public EditorWindow editorWindow=>throw new NotSupportedException("Editor UI");
        public virtual void OnOpen() { }
        public abstract void OnGUI(Rect rect);
        public virtual Vector2 GetWindowSize()=>throw new NotSupportedException("Editor UI");
    }
    public static class PopupWindow
    {
        public static void Show(Rect rect,PopupWindowContent content)=>throw new NotSupportedException("Editor UI");
    }
}

namespace UnityEditor.IMGUI.Controls
{
    public class SearchField
    {
        public string OnGUI(Rect rect,string text)=>throw new NotSupportedException("Editor UI");
    }
    public class TreeViewState {}
    public class TreeViewItem {public int id,depth; public string displayName;}
    public abstract class TreeView
    {
        protected TreeView(TreeViewState state){}
        public string searchString;
        protected float extraSpaceBeforeIconAndLabel;
        protected float GetContentIndent(TreeViewItem item)=>throw new NotSupportedException("Editor UI");
        public void Reload()=>throw new NotSupportedException("Editor UI");
        public void OnGUI(Rect rect)=>throw new NotSupportedException("Editor UI");
        protected struct RowGUIArgs {public TreeViewItem item; public Rect rowRect;}
        protected virtual void SelectionChanged(IList<int> ids)=>throw new NotSupportedException("Editor UI");
        protected virtual void DoubleClickedItem(int id)=>throw new NotSupportedException("Editor UI");
        protected virtual void RowGUI(RowGUIArgs args)=>throw new NotSupportedException("Editor UI");
        protected abstract TreeViewItem BuildRoot();
        protected static void SetupParentsAndChildrenFromDepths(TreeViewItem root,IList<TreeViewItem> items)=>throw new NotSupportedException("Editor UI");
    }
}

namespace UnityEngine
{
    public enum FocusType { Passive,Keyboard }
    public enum EventType { Repaint, MouseDown, MouseUp }
    public enum TextAnchor { UpperLeft,MiddleLeft,MiddleCenter }
    public enum ImagePosition { ImageOnly }
    public class Event
    {
        public static Event current=>throw new NotSupportedException("Editor UI");
        public EventType type;
        public Vector2 mousePosition;
        public int button, clickCount;
        public string commandName;
    }
    public class GUISkin {public GUIStyle horizontalSlider,box;}
    public class GUIStyleState {public Color textColor;}
    public class RectOffset {public int top,bottom,left,right;}
    public partial class GUIStyle
    {
        public int fontSize;
        public FontStyle fontStyle;
        public RectOffset padding;
        public GUIStyleState normal=new(),focused=new(),active=new(),hover=new(),onNormal=new(),onFocused=new(),onActive=new();
        public bool richText,stretchHeight,stretchWidth;
        public TextAnchor alignment;
        public ImagePosition imagePosition;
        public RectOffset margin=new();
        public Vector2 CalcSize(GUIContent content)=>throw new NotSupportedException("Editor UI");
        public static implicit operator GUIStyle(string name)=>throw new NotSupportedException("Editor UI");
    }
    public static partial class GUIUtility
    {
        public static void ExitGUI()=>throw new NotSupportedException("Editor UI");
        public static int GetControlID(int hint,FocusType type,Rect rect)=>throw new NotSupportedException("Editor UI");
    }
    public static partial class GUI
    {
        public static bool Toggle(Rect rect,bool value,GUIContent content,GUIStyle style)=>throw new NotSupportedException("Editor UI");
        public static GUISkin skin=>throw new NotSupportedException("Editor UI");
        public static void Box(Rect rect,GUIContent content,GUIStyle style)=>throw new NotSupportedException("Editor UI");
        public static void DrawTexture(Rect rect,Texture texture)=>throw new NotSupportedException("Editor UI");
        public static void Label(Rect rect,GUIContent content,GUIStyle style)=>throw new NotSupportedException("Editor UI");
        public static bool Button(Rect rect,GUIContent content,GUIStyle style=null)=>throw new NotSupportedException("Editor UI");
    }
    public static partial class GUILayout
    {
        public static Vector2 BeginScrollView(Vector2 position,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static void EndScrollView()=>throw new NotSupportedException("Editor UI");
        public static GUILayoutOption Width(float value)=>throw new NotSupportedException("Editor UI");
        public static GUILayoutOption Height(float value)=>throw new NotSupportedException("Editor UI");
        public static GUILayoutOption ExpandHeight(bool value)=>throw new NotSupportedException("Editor UI");
        public static GUILayoutOption MaxWidth(float value)=>throw new NotSupportedException("Editor UI");
        public static bool Button(string text,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static bool Button(GUIContent content,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static void Label(string text,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static void Space(float value)=>throw new NotSupportedException("Editor UI");
        public static void BeginHorizontal()=>throw new NotSupportedException("Editor UI");
        public static void EndHorizontal()=>throw new NotSupportedException("Editor UI");
        public static void EndVertical()=>throw new NotSupportedException("Editor UI");
    }
    public static partial class GUILayoutUtility
    {
        public static Rect GetAspectRect(float aspect,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static Rect GetRect(GUIContent content,GUIStyle style,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static Rect GetRect(float minW,float maxW,float minH,float maxH,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
    }
}
namespace UnityEditor
{
    public static partial class EditorStyles
    {
        public static GUIStyle foldout=>GUIStyle.none;
        public static GUIStyle linkLabel=>GUIStyle.none;
        public static GUIStyle toggle=>GUIStyle.none;
        public static GUIStyle textField=>GUIStyle.none;
        public static GUIStyle numberField=>GUIStyle.none;
        public static GUIStyle boldLabel=>GUIStyle.none;
        public static GUIStyle miniButton=>GUIStyle.none;
    }
    public static partial class EditorGUIUtility
    {
        public static GUIContent TrTempContent(string text)=>new(text);
        public static GUIContent IconContent(string name)=>throw new NotSupportedException("Editor UI");
        public static Texture2D FindTexture(string name)=>null;
        public static void PingObject(UnityEngine.Object obj)=>throw new NotSupportedException("Editor UI");
        public static void ShowObjectPicker<T>(UnityEngine.Object obj,bool allowSceneObjects,string filter,int id)=>throw new NotSupportedException("Editor UI");
        public static int GetObjectPickerControlID()=>throw new NotSupportedException("Editor UI");
        public static UnityEngine.Object GetObjectPickerObject()=>throw new NotSupportedException("Editor UI");
    }
    public static partial class EditorGUI
    {
        public static Rect IndentedRect(Rect rect)=>throw new NotSupportedException("Editor UI");
        public sealed class DisabledScope:IDisposable
        {
            public DisabledScope(bool disabled)=>throw new NotSupportedException("Editor UI");
            public void Dispose(){}
        }
        public static bool ToggleLeft(Rect rect,GUIContent label,bool value)=>throw new NotSupportedException("Editor UI");
        public static string TextField(Rect rect,GUIContent label,string text,GUIStyle style=null)=>throw new NotSupportedException("Editor UI");
        public static void LabelField(Rect rect,string text)=>throw new NotSupportedException("Editor UI");
        public static void LabelField(Rect rect,GUIContent content)=>throw new NotSupportedException("Editor UI");
        public static int Popup(Rect rect,GUIContent label,int selected,GUIContent[] options)=>throw new NotSupportedException("Editor UI");
        public static bool DropdownButton(Rect rect,GUIContent content,FocusType focus,GUIStyle style)=>throw new NotSupportedException("Editor UI");
    }
    public static partial class EditorGUILayout
    {
        public static Enum EnumPopup(Enum value)=>throw new NotSupportedException("Editor UI");
        public static UnityEngine.Object ObjectField(UnityEngine.Object obj,Type type,bool allowSceneObjects,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static void BeginVertical(GUIStyle style=null)=>throw new NotSupportedException("Editor UI");
        public static void EndVertical()=>throw new NotSupportedException("Editor UI");
        public static bool Foldout(bool value,GUIContent label)=>throw new NotSupportedException("Editor UI");
        public static void LabelField(string text,GUIStyle style,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static UnityEngine.Object ObjectField(UnityEngine.Object obj,Type type)=>throw new NotSupportedException("Editor UI");
        public sealed class VerticalScope : IDisposable
        {
            public VerticalScope(GUIStyle style)=>throw new NotSupportedException("Editor UI");
            public void Dispose() {}
        }
        public static bool BeginFoldoutHeaderGroup(bool open,GUIContent label,GUIStyle style)=>throw new NotSupportedException("Editor UI");
        public static void EndFoldoutHeaderGroup()=>throw new NotSupportedException("Editor UI");
        public static int Popup(int value,string[] options,params GUILayoutOption[] layout)=>throw new NotSupportedException("Editor UI");
        public static int Popup(GUIContent label,int value,string[] options)=>throw new NotSupportedException("Editor UI");
        public static int Popup(GUIContent label,int value,GUIContent[] options)=>throw new NotSupportedException("Editor UI");
        public static bool Toggle(GUIContent label,bool value)=>throw new NotSupportedException("Editor UI");
        public static string TextField(string text,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static string TextField(string text,GUIStyle style)=>throw new NotSupportedException("Editor UI");
        public static void LabelField(string label,string text,GUIStyle style,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static void LabelField(GUIContent label,GUIStyle style)=>throw new NotSupportedException("Editor UI");
        public static Rect GetControlRect(params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static Rect GetControlRect(bool hasLabel,float height,GUIStyle style)=>throw new NotSupportedException("Editor UI");
        public static void PropertyField(SerializedProperty prop,GUIContent label,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
        public static UnityEngine.Object ObjectField(GUIContent label,UnityEngine.Object obj,Type type,bool allowSceneObjects,params GUILayoutOption[] options)=>throw new NotSupportedException("Editor UI");
    }
}
