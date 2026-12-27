using System;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.UIElements;
using UnityEngine;
using Object=UnityEngine.Object;

namespace UnityEngine.UIElements
{
    // Only the tree, properties and events are modeled. No layout, drawing,
    // focus, or interactive editor is required when evaluating avatar data.
    public enum DisplayStyle { Flex, None }
    public enum FlexDirection { Column, Row }
    public enum Justify { SpaceBetween }
    public enum Wrap { Wrap }
    public enum WhiteSpace { Normal }
    public readonly record struct StyleEnum<T>(T value) where T:struct,Enum
    {
        public static implicit operator StyleEnum<T>(T value)=>new(value);
    }
    public sealed partial class Style
    {
        public StyleEnum<DisplayStyle> display;
        public FlexDirection flexDirection;
        public Justify justifyContent;
        public Wrap flexWrap;
        public WhiteSpace whiteSpace;
        public float paddingLeft,paddingRight,paddingTop,paddingBottom,fontSize;
    }
    public sealed partial class StyleSheet : Object { }
    public class UxmlFactory<TElement,TTraits> {}
    public partial class VisualElement
    {
        public class UxmlFactory {}
        public class UxmlTraits {}
        public readonly Style style=new();
        public readonly List<StyleSheet> styleSheets=new();
        public string name {get;set;}
        public string tooltip {get;set;}
        public bool enabledSelf {get;private set;}=true;
        public VisualElement parent {get;private set;}
        public void SetEnabled(bool enabled)=>enabledSelf=enabled;
        readonly List<VisualElement> children=new();
        readonly HashSet<string> classes=new();
        public IEnumerable<VisualElement> Children()=>children;
        public void AddToClassList(string cls)=>classes.Add(cls);
        public void RemoveFromClassList(string cls)=>classes.Remove(cls);
        public bool ClassListContains(string cls)=>classes.Contains(cls);
        public void EnableInClassList(string cls,bool enable)
        {
            if(enable)AddToClassList(cls);
            else RemoveFromClassList(cls);
        }
        IEnumerable<VisualElement> Contents()
        {
            yield return this;
            foreach(var child in children)foreach(var item in child.Contents())yield return item;
        }
        public IEnumerable<T> Query<T>(string name=null,string className=null,params string[] classes) where T:VisualElement=>
            Contents().OfType<T>().Where(e=>(name==null || name==e.name) &&
                (className==null || e.ClassListContains(className)) && classes.All(e.ClassListContains));
        public T Q<T>(string name=null,string className=null) where T:VisualElement=>Query<T>(name,className).FirstOrDefault();
        public VisualElement Q(string name=null,string className=null)=>Q<VisualElement>(name,className);
        public VisualElement this[int index]=>children[index];
        public int childCount=>children.Count;
        public void Clear()
        {
            foreach (var child in children.ToArray()) child.RemoveFromHierarchy();
        }
        public void Add(VisualElement e)
        {
            for(var p=this;p!=null;p=p.parent)if(p==e)throw new ArgumentException("Cyclic element tree");
            e.RemoveFromHierarchy();
            children.Add(e);
            e.parent=this;
            if (panel != null) e.Attach(panel);
        }
    }
    public class NavigationSubmitEvent : EventBase
    {
        public static NavigationSubmitEvent GetPooled()=>new();

    }
    public class Label(string text=""):VisualElement {public string text {get;set;}=text;}
    public class Button:VisualElement
    {
        public class Selection {public bool isSelectable;}
        public readonly Selection selection=new();
        public string text {get;set;}
        public Button clickable=>this;
        public event Action clicked;
        public event Action<EventBase> clickedWithEventInfo;
        public Button(Action action=null)=>clicked+=action;
        internal void Invoke(ClickEvent evt) => Activate(evt);
        internal void Activate(EventBase evt)
        {
            if (!enabledInHierarchy) return;
            clicked?.Invoke();
            clickedWithEventInfo?.Invoke(evt);
        }
    }
    public record ChangeEvent<T>(T previousValue,T newValue);
    public abstract class BaseField<T>(string label):VisualElement
    {
        T current;
        public string bindingPath;
        event Action<ChangeEvent<T>> changed;
        public string label {get;set;}=label;
        public T value
        {
            get=>current;
            set
            {
                if(EqualityComparer<T>.Default.Equals(value,current))return;
                T before=current;
                SetValueWithoutNotify(value);
                changed?.Invoke(new(before,value));
            }
        }
        public void RegisterValueChangedCallback(Action<ChangeEvent<T>> callback)=>changed+=callback;
        public virtual void SetValueWithoutNotify(T value) => current = value;
    }
    public class ScrollView : VisualElement
    {
        public ScrollerVisibility verticalScrollerVisibility;
        public float mouseWheelScrollSize;
        public enum NestedInteractionKind { Default, ForwardScrolling }
        public NestedInteractionKind nestedInteractionKind;
        public Vector2 scrollOffset;
        public readonly VisualElement contentViewport = new();
        public ScrollView() => Add(contentViewport);
    }
    public enum CollectionVirtualizationMethod {FixedHeight,DynamicHeight}
    public enum SelectionType {None,Single,Multiple}
    public enum TrickleDown {NoTrickleDown,TrickleDown}
    public sealed class ClickEvent : EventBase { public static ClickEvent GetPooled() => new(); }
    public class Image:VisualElement { public Texture image {get;set;} }
    public class Foldout : BaseField<bool>
    {
        public string text {get;set;}
        public Foldout():base(null)=>SetValueWithoutNotify(true);
    }
    public sealed class VisualTreeAsset : Object
    {
        readonly XElement template;
        VisualTreeAsset(XElement template)=>this.template=template;
        internal static Object Load(string path)
        {
            // Only explicitly embedded MA templates. Avatar-supplied documents
            // cannot select arbitrary classes via a UXML tag.
            if(!path.StartsWith("Packages/nadena.dev.modular-avatar/Editor/",StringComparison.Ordinal))return null;
            using var file=typeof(VisualTreeAsset).Assembly.GetManifestResourceStream(path);
            if(file==null)return null;
            if (path.EndsWith(".uss", StringComparison.Ordinal)) return StyleSheet.Read(path, file);
            return new VisualTreeAsset(XElement.Load(file)){name=path};
        }
        public VisualElement CloneTree()=>Clone(template);
        static VisualElement Clone(XElement node)
        {
            string label=(string)node.Attribute("label");
            string text=(string)node.Attribute("text");
            VisualElement element=node.Name.LocalName switch
            {
                "UXML" or "VisualElement" or "LogoImage" or "LanguageSwitcherElement"=>new VisualElement(),
                "Button"=>new Button{text=text},
                "Label" => new Label(text),
                "HelpBox" => new HelpBox(text, Enum.TryParse<HelpBoxMessageType>((string)node.Attribute("message-type"), out var type) ? type : default),
                "Toggle" => new Toggle(label) { text = text },
                "Slider" => new Slider(label),
                "ScrollView"=>new ScrollView(),
                "ListView"=>new ListView{bindingPath=(string)node.Attribute("binding-path")},
                "Foldout"=>new Foldout{text=text,value=(bool?)node.Attribute("value")??true},
                "FloatField"=>new FloatField(label),
                "TextField"=>new TextField(label){text=text},
                "ObjectField"=>new ObjectField(label),
                "PropertyField"=>new PropertyField{label=label,bindingPath=(string)node.Attribute("binding-path")},
                "StateOverrideController"=>new nadena.dev.modular_avatar.core.editor.StateOverrideController(),
                "ROSimulatorButton"=>new nadena.dev.modular_avatar.core.editor.ROSimulatorButton(),
                _=>throw new NotSupportedException("Unsupported UXML element "+node.Name)
            };
            element.name=(string)node.Attribute("name");
            foreach(var cls in ((string)node.Attribute("class")??"").Split(' ',StringSplitOptions.RemoveEmptyEntries))
                element.AddToClassList(cls);
            foreach(var child in node.Elements())element.Add(Clone(child));
            return element;
        }
    }
}
namespace UnityEditor.UIElements
{
    using UnityEngine.UIElements;

    public class ObjectField(string label=null) : BaseField<Object>(label)
    {
        public Type objectType;
        public bool allowSceneObjects=true;
        void OnObjectChanged(Object current) => value = current;
    }
    public class InspectorElement : VisualElement
    {
        public InspectorElement(Editor editor)
        {
            if (editor.CreateInspectorGUI() is { } root) Add(root);
        }
    }
    public class PropertyField:VisualElement
    {
        public PropertyField() { }
        public PropertyField(SerializedProperty property, string label) { this.label = label; BindProperty(property); }
        public void BindProperty(SerializedProperty field) { property = field; bindingPath = field.propertyPath; }
        public string label {get;set;}
        public string bindingPath {get;set;}
        public SerializedProperty property {get;internal set;}
    }
    public static class PropertyTracking
    {
        // Weak keys let the inspector and its callbacks disappear together.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<VisualElement,List<Action>> callbacks=new();
        public static void Bind(this VisualElement element,SerializedObject owner)
        {
            foreach(var field in element.Query<PropertyField>())
                field.property=owner.FindProperty(field.bindingPath);
            foreach(var list in element.Query<ListView>())
                if(!string.IsNullOrEmpty(list.bindingPath))list.itemsSource=owner.FindProperty(list.bindingPath)?.boxedValue as IList;
        }
        public static void Unbind(this VisualElement root)
        {
            foreach (var element in root.Query<VisualElement>()) callbacks.Remove(element);
        }
        public static void BindProperty<T>(this BaseField<T> element, SerializedProperty property)
        {
            element.bindingPath = property.propertyPath;
            element.SetValueWithoutNotify((T)property.boxedValue);
            element.TrackPropertyValue(property, current => element.SetValueWithoutNotify((T)current.boxedValue));
            element.RegisterValueChangedCallback(change =>
            {
                if (!property.serializedObject.targetObject || !callbacks.TryGetValue(element, out _)) return;
                Undo.IncrementCurrentGroup();
                property.boxedValue = change.newValue;
                property.serializedObject.ApplyModifiedProperties();
            });
        }
        public static void TrackSerializedObjectValue(this VisualElement element, SerializedObject obj, Action<SerializedObject> callback)
        {
            long before = obj.targetObject.EditVersion;
            callbacks.GetOrCreateValue(element).Add(() =>
            {
                if (!obj.targetObject || obj.targetObject.EditVersion == before) return;
                before = obj.targetObject.EditVersion;
                callback(obj);
            });
        }
        public static void TrackPropertyValue(this VisualElement element,SerializedProperty field,Action<SerializedProperty> callback)
        {
            object Snapshot(SerializedProperty property) => property.boxedValue is IList list ?
                string.Join(";", list.Cast<object>().Select(item => item == null ? "null" : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item).ToString())) : property.boxedValue;
            var previous = (Snapshot(field), field.hasMultipleDifferentValues);
            callbacks.GetOrCreateValue(element).Add(()=>
            {
                if(!field.serializedObject.targetObject)return;
                if (field.serializedObject.FindProperty(field.propertyPath) is not { } valid) return;
                var current = (Snapshot(valid), valid.hasMultipleDifferentValues);
                if(current.Equals(previous))return;
                previous=current;
                callback(valid);
            });
        }
        internal static void Refresh()
        {
            foreach (var entry in callbacks.ToArray())
                foreach (var cb in entry.Value.ToArray())
                    if (callbacks.TryGetValue(entry.Key, out var active) && active == entry.Value) cb();
        }
    }
}
namespace UnityEditor
{
    public interface IHasCustomMenu {void AddItemsToMenu(GenericMenu menu);}
}

namespace UnityEngine
{
    public enum KeyCode { None, Delete = 127, Return = 13, KeypadEnter = 271, UpArrow = 273, DownArrow = 274, Escape = 27 }
    [Flags] public enum EventModifiers {None=0,FunctionKey=64}
}
