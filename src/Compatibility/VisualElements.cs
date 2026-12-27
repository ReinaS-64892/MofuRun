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
    public sealed class Style
    {
        public StyleEnum<DisplayStyle> display;
        public FlexDirection flexDirection;
        public Justify justifyContent;
        public Wrap flexWrap;
        public WhiteSpace whiteSpace;
        public float paddingLeft,paddingRight,paddingTop,paddingBottom,fontSize;
    }
    public sealed class StyleSheet : Object {}
    public class UxmlFactory<TElement,TTraits> {}
    public class VisualElement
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
        readonly Dictionary<Type,Delegate> callbacks=new();
        public void RegisterCallback<T>(Action<T> callback,TrickleDown phase=TrickleDown.NoTrickleDown)=>
            callbacks[typeof(T)]=Delegate.Combine(callbacks.GetValueOrDefault(typeof(T)),callback);
        public void SendEvent<T>(T evt)
        {
            if(callbacks.GetValueOrDefault(typeof(T)) is Action<T> callback)callback(evt);
        }
        public void Focus()=>throw new NotSupportedException("Editor UI");
        public void SendEvent(NavigationSubmitEvent evt)=>throw new NotSupportedException("Editor UI");
        public VisualElement this[int index]=>children[index];
        public int childCount=>children.Count;
        public void Clear()
        {
            foreach(var child in children)child.parent=null;
            children.Clear();
        }
        public void Add(VisualElement e)
        {
            for(var p=this;p!=null;p=p.parent)if(p==e)throw new ArgumentException("Cyclic element tree");
            e.parent?.children.Remove(e);
            children.Add(e);
            e.parent=this;
        }
    }
    public class NavigationSubmitEvent:IDisposable
    {
        public static NavigationSubmitEvent GetPooled()=>new();
        public void Dispose() {}
    }
    public class Label(string text=""):VisualElement {public string text {get;set;}=text;}
    public class Button:VisualElement
    {
        public class Selection {public bool isSelectable;}
        public readonly Selection selection=new();
        public string text {get;set;}
        public Button clickable=>this;
        public event Action clicked;
        public Button(Action action=null)=>clicked+=action;
        internal void Invoke(ClickEvent evt){if(enabledSelf)clicked?.Invoke();}
    }
    public record ChangeEvent<T>(T previousValue,T newValue);
    public abstract class BaseField<T>(string label):VisualElement
    {
        T current;
        event Action<ChangeEvent<T>> changed;
        public string label {get;set;}=label;
        public T value
        {
            get=>current;
            set
            {
                if(EqualityComparer<T>.Default.Equals(value,current))return;
                T before=current;
                current=value;
                changed?.Invoke(new(before,value));
            }
        }
        public void RegisterValueChangedCallback(Action<ChangeEvent<T>> callback)=>changed+=callback;
        public void SetValueWithoutNotify(T value)=>current=value;
    }
    public class ScrollView : VisualElement {}
    public enum CollectionVirtualizationMethod {FixedHeight,DynamicHeight}
    public enum SelectionType {None,Single,Multiple}
    public enum TrickleDown {NoTrickleDown,TrickleDown}
    public sealed class ClickEvent {public static ClickEvent GetPooled()=>new();}
    public sealed class KeyDownEvent
    {
        public KeyCode keyCode;
        public EventModifiers modifiers;
        public bool isPropagationStopped {get;private set;}
        public void StopPropagation()=>isPropagationStopped=true;
    }
    public class Image:VisualElement { public Texture image {get;set;} }
    public class ListView:VisualElement
    {
        public bool showBoundCollectionSize;
        public CollectionVirtualizationMethod virtualizationMethod;
        public SelectionType selectionType;
        public Func<VisualElement> makeItem;
        public Action<VisualElement,int> bindItem;
        public Action<IEnumerable<int>> itemsRemoved;
        public string bindingPath;
        public IList itemsSource;
        public IEnumerable<int> selectedIndices {get;private set;}=[];
        public int selectedIndex
        {
            get=>selectedIndices.FirstOrDefault(-1);
            set=>SetSelectionWithoutNotify(value<0 ? [] : [value]);
        }
        public void SetSelectionWithoutNotify(IEnumerable<int> indices)=>selectedIndices=indices.ToArray();
        public void RefreshItems()
        {
            Clear();
            if(itemsSource==null || bindItem==null)return;
            for(int i=0;i<itemsSource.Count;i++)
            {
                var row=makeItem?.Invoke()??new VisualElement();
                bindItem(row,i);
                Add(row);
            }
        }
    }
    public class Foldout : BaseField<bool>
    {
        public string text {get;set;}
        public Foldout():base(null)=>SetValueWithoutNotify(true);
    }
    public class FloatField(string label=null) : BaseField<float>(label) {}
    public class TextField(string label=null) : BaseField<string>(label)
    {
        public string text {get=>value;set=>this.value=value;}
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
            if(path.EndsWith(".uss",StringComparison.Ordinal))return new StyleSheet{name=path};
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
                "Label" or "HelpBox"=>new Label(text),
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
    }
    public class PropertyField:VisualElement
    {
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
        public static void TrackPropertyValue(this VisualElement element,SerializedProperty field,Action<SerializedProperty> callback)
        {
            var previous=(field.boxedValue,field.hasMultipleDifferentValues);
            callbacks.GetOrCreateValue(element).Add(()=>
            {
                if(!field.serializedObject.targetObject)return;
                var current=(field.boxedValue,field.hasMultipleDifferentValues);
                if(current.Equals(previous))return;
                previous=current;
                callback(field);
            });
        }
        internal static void Refresh()
        {
            foreach(var entry in callbacks)foreach(var cb in entry.Value.ToArray())cb();
        }
    }
}
namespace UnityEditor
{
    public interface IHasCustomMenu {void AddItemsToMenu(GenericMenu menu);}
}

namespace UnityEngine
{
    public enum KeyCode {None,Delete=127}
    [Flags] public enum EventModifiers {None=0,FunctionKey=64}
}
