using System;
using System.Collections.Generic;

namespace UnityEngine.UIElements;

public partial class VisualElement
{
    public void RemoveFromHierarchy()
    {
        if (panel != null) Detach();
        parent?.children.Remove(this);
        parent = null;
    }
    public int IndexOf(VisualElement child) => children.IndexOf(child);
    public void Insert(int index, VisualElement child)
    {
        Add(child);
        children.RemoveAt(children.Count - 1);
        children.Insert(index, child);
    }
    public bool Contains(VisualElement element)
    {
        for (var node = element; node != null; node = node.parent) if (node == this) return true;
        return false;
    }
    public VisualElement hierarchy => this;
}
public enum StyleKeyword { Auto, None }
public sealed partial class Style
{
    public float height, width, minHeight, maxHeight, flexGrow, flexShrink;
    public StyleKeyword flexBasis;
}
public enum HelpBoxMessageType { None, Info, Warning, Error }
public class HelpBox(string text, HelpBoxMessageType messageType) : VisualElement
{
    public string text { get; set; } = text;
    public HelpBoxMessageType messageType { get; set; } = messageType;
}
public class Toggle(string label = null) : BaseField<bool>(label) { public string text; }
public class Slider(string label = null, float lowValue = 0, float highValue = 1) : BaseField<float>(label) { public bool showInputField; public float lowValue = lowValue, highValue = highValue; }
public class DropdownMenuAction(string name, Action<DropdownMenuAction> action, Func<DropdownMenuAction, DropdownMenuAction.Status> state)
{
    public enum Status { None, Normal, Disabled, Checked, Hidden }
    public string name { get; } = name;
    public Status status => state?.Invoke(this) ?? Status.Normal;
    public void Execute() => action(this);
}
public class DropdownMenu
{
    readonly List<DropdownMenuAction> items = new();
    public List<DropdownMenuAction> MenuItems() => items;
    public void PrepareForDisplay(EventBase evt) { } // Status callbacks are evaluated on demand.
    public void AppendAction(string name, Action<DropdownMenuAction> action, Func<DropdownMenuAction, DropdownMenuAction.Status> state = null) => items.Add(new(name, action, state));
}

public enum MouseButton { LeftMouse, RightMouse, MiddleMouse }
public enum PickingMode { Position, Ignore }
public enum ScrollerVisibility { Auto, AlwaysVisible, Hidden }
public abstract class EventBase : IDisposable
{
    public VisualElement target;
    public bool isPropagationStopped { get; private set; }
    public void StopPropagation() => isPropagationStopped = true;
    public void Dispose() { }
}
public sealed class AttachToPanelEvent : EventBase { }
public sealed class DetachFromPanelEvent : EventBase { }
public sealed class GeometryChangedEvent : EventBase { }
public sealed class NavigationCancelEvent : EventBase { }
public sealed class InputEvent : EventBase { }
public sealed class BlurEvent : EventBase { }
public sealed class FocusInEvent : EventBase { }
public sealed class FocusOutEvent : EventBase { }
public sealed class KeyDownEvent : EventBase
{
    public KeyCode keyCode;
    public EventModifiers modifiers;
    public char character;
    public static KeyDownEvent GetPooled(char c, KeyCode key, EventModifiers modifiers) =>
        new() { keyCode = key, modifiers = modifiers, character = c };
}
public sealed class ExecuteCommandEvent : EventBase
{
    public string commandName;
    public static ExecuteCommandEvent GetPooled(string command) => new() { commandName = command };
}
public abstract class PointerEvent(Event evt) : EventBase
{
    public int button { get; } = evt.button;
    public Vector2 position { get; } = evt.mousePosition;
}
public sealed class PointerDownEvent(Event evt) : PointerEvent(evt) { public static PointerDownEvent GetPooled(Event evt) => new(evt); }
public sealed class PointerUpEvent(Event evt) : PointerEvent(evt) { public static PointerUpEvent GetPooled(Event evt) => new(evt); }
public sealed class MouseDownEvent(Event evt) : PointerEvent(evt) { public static MouseDownEvent GetPooled(Event evt) => new(evt); }
public sealed class MouseUpEvent(Event evt) : PointerEvent(evt) { public static MouseUpEvent GetPooled(Event evt) => new(evt); }
public sealed class ContextualMenuPopulateEvent : EventBase
{
    public DropdownMenu menu;
    public static ContextualMenuPopulateEvent GetPooled(EventBase trigger, DropdownMenu menu, VisualElement target, object manager) =>
        new() { target = target, menu = menu };
}
public sealed class ContextualMenuManipulator(Action<ContextualMenuPopulateEvent> populate)
{
    internal void Bind(VisualElement target) => target.RegisterCallback(populate);
}
public sealed class ScheduledAction(Action callback)
{
    int generation;
    public void Pause() => generation++;
    public void ExecuteLater(long delay)
    {
        if (delay != 0) throw new NotSupportedException("Timed editor callbacks");
        var token = ++generation;
        UnityEditor.EditorApplication.delayCall += () => { if (token == generation) callback(); };
    }
}
public sealed class Scheduler
{
    public ScheduledAction Execute(Action action)
    {
        var task = new ScheduledAction(action);
        task.ExecuteLater(0);
        return task;
    }
}

// Panels model event ordering, focus and hit targets. In the absence of
// graphical layout, each element occupies one row in tree traversal order.
public sealed class Panel(VisualElement root)
{
    public VisualElement visualTree => root;
    internal VisualElement focused, pressed;
    public VisualElement Pick(Vector2 point)
    {
        int index = (int)Math.Floor(point.y / 18);
        foreach (var element in root.Query<VisualElement>())
            if (index-- == 0) return element.pickingMode == PickingMode.Ignore ? element.parent : element;
        return null;
    }
    internal void Focus(VisualElement element)
    {
        if (element == focused) return;
        var before = focused;
        focused = element;
        if (before != null)
        {
            before.SendEvent(new FocusOutEvent());
            before.SendEvent(new BlurEvent());
        }
        element?.SendEvent(new FocusInEvent());
    }
}
public partial class VisualElement
{
    public PickingMode pickingMode;
    public object userData;
    public Panel panel { get; private set; }
    public bool enabledInHierarchy => enabledSelf && (parent?.enabledInHierarchy ?? true);
    public Scheduler schedule { get; } = new();
    public Rect worldBound
    {
        get
        {
            int row = 0;
            if (panel != null) foreach (var e in panel.visualTree.Contents()) { if (e == this) break; row++; }
            return new(0, 18 * row, style.width > 0 ? style.width : 120, 18);
        }
    }
    public Rect layout => worldBound;
    public Rect contentRect => new(0, 0, worldBound.width, worldBound.height);
    public Vector2 ChangeCoordinatesTo(VisualElement other, Vector2 point) => point + worldBound.position - other.worldBound.position;
    public void Focus() => panel?.Focus(this);
    internal void Attach(Panel target)
    {
        if (panel == target) return;
        panel = target;
        SendEvent(new AttachToPanelEvent());
        foreach (var e in children.ToArray()) e.Attach(target);
    }
    internal void Detach()
    {
        if (panel == null) return;
        if (Contains(panel.focused)) panel.Focus(null);
        SendEvent(new DetachFromPanelEvent());
        foreach (var e in children.ToArray()) e.Detach();
        panel = null;
    }
    bool hasContextualMenu;
    public void AddManipulator(ContextualMenuManipulator manipulator) { hasContextualMenu = true; manipulator.Bind(this); }
    readonly Dictionary<(Type, TrickleDown), List<(Delegate Original, Action<object> Handler)>> callbacks = new();
    public void RegisterCallback<T>(Action<T> callback, TrickleDown phase = TrickleDown.NoTrickleDown)
    {
        var key = (typeof(T), phase);
        if (!callbacks.TryGetValue(key, out var entries)) callbacks.Add(key, entries = new());
        entries.Add((callback, o => callback((T)o)));
    }
    public void UnregisterCallback<T>(Action<T> callback, TrickleDown phase = TrickleDown.NoTrickleDown)
    {
        if (callbacks.TryGetValue((typeof(T), phase), out var entries)) entries.RemoveAll(entry => entry.Original.Equals(callback));
    }
    void Dispatch(object evt, TrickleDown phase)
    {
        if (callbacks.TryGetValue((evt.GetType(), phase), out var entries))
            foreach (var entry in entries.ToArray()) entry.Handler(evt);
    }
    public void SendEvent<T>(T value)
    {
        if (value is not EventBase evt) { Dispatch(value, TrickleDown.NoTrickleDown); return; }
        if (evt is PointerEvent p && evt.target == null) evt.target = panel?.Pick(p.position);
        evt.target ??= this;
        var path = new List<VisualElement> { evt.target };
        if (evt is not (AttachToPanelEvent or DetachFromPanelEvent or GeometryChangedEvent))
            while (path[^1].parent is { } ancestor) path.Add(ancestor);
        for (int i = path.Count - 1; i >= 0 && !evt.isPropagationStopped; i--) path[i].Dispatch(evt, TrickleDown.TrickleDown);
        foreach (var node in path)
        {
            if (evt.isPropagationStopped) return;
            node.Dispatch(evt, TrickleDown.NoTrickleDown);
        }
        if (evt.isPropagationStopped) return;
        var target = evt.target;
        if (evt is PointerDownEvent or MouseDownEvent)
        {
            if (panel != null) { panel.pressed = target; panel.Focus(target); }
        }
        if (evt is PointerUpEvent or MouseUpEvent)
        {
            var pressed = panel?.pressed;
            if (panel != null) panel.pressed = null;
            if (((PointerEvent)evt).button == (int)MouseButton.RightMouse)
            {
                foreach (var element in path)
                    if (element.hasContextualMenu)
                    {
                        element.SendEvent(ContextualMenuPopulateEvent.GetPooled(evt, new(), element, null));
                        break;
                    }
            }
            else if (pressed == target && target is Button button) button.Activate(evt);
        }
        if (evt is NavigationSubmitEvent or ClickEvent && target is Button submitted) submitted.Activate(evt);
        if (target is TextElement input) input.Edit(evt);
    }
}
public class PanelSettings : ScriptableObject { }
public class UIDocument : MonoBehaviour
{
    public VisualElement rootVisualElement { get; } = new();
    public PanelSettings panelSettings
    {
        get;
        set
        {
            field = value;
            if (value) rootVisualElement.Attach(new Panel(rootVisualElement));
            else rootVisualElement.Detach();
        }
    }
}
