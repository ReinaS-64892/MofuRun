using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine.UIElements;

// Collection inspectors use the controller to commit structural changes on
// SerializedObject, independently of the display and its virtualized rows.
public enum ListViewReorderMode { Simple, Animated }
public class ListViewController
{
    internal BaseListView list;
    public event Action itemsSourceSizeChanged;
    public virtual void AddItems(int count) => throw new NotSupportedException();
    public void RemoveItem(int index) => RemoveItems([index]);
    public virtual void RemoveItems(List<int> indices) => throw new NotSupportedException();
    public virtual void Move(int index, int newIndex) => throw new NotSupportedException();
    protected void RaiseItemsAdded(IEnumerable<int> indices) => list.itemsAdded?.Invoke(indices);
    protected void RaiseItemsRemoved(IEnumerable<int> indices) => list.itemsRemoved?.Invoke(indices);
    protected void RaiseOnSizeChanged() => itemsSourceSizeChanged?.Invoke();
    protected void RaiseItemIndexChanged(int index, int newIndex) => list.itemIndexChanged?.Invoke(index, newIndex);
}

public class BaseListView : VisualElement
{
    public const string listViewWithFooterUssClassName = "unity-list-view--with-footer";
    public const string scrollViewWithFooterUssClassName = "unity-list-view__scroll-view--with-footer";
    public const string footerAddButtonName = "unity-list-view__add-button";
    public const string footerRemoveButtonName = "unity-list-view__remove-button";
    public bool showBoundCollectionSize, showBorder, reorderable;
    public ListViewReorderMode reorderMode;
    public float fixedItemHeight;
    public CollectionVirtualizationMethod virtualizationMethod;
    public SelectionType selectionType;
    public Func<VisualElement> makeItem;
    public Action<VisualElement, int> bindItem, unbindItem;
    public Action<IEnumerable<int>> itemsRemoved, itemsAdded;
    public Action<IEnumerable<object>> selectionChanged, itemsChosen;
    public Action<int, int> itemIndexChanged;
    public string bindingPath;
    public IList itemsSource;
    public IEnumerable<int> selectedIndices { get; private set; } = [];
    public ListViewController viewController { get; private set; }
    readonly ScrollView scroll = new();
    readonly VisualElement footer = new();
    public BaseListView()
    {
        Add(scroll);
        footer.Add(new Button(() => viewController.AddItems(1)) { name = footerAddButtonName });
        footer.Add(new Button(() => viewController.RemoveItems(selectedIndices.ToList())) { name = footerRemoveButtonName });
        SetViewController(new ListViewController());
    }
    public bool showAddRemoveFooter
    {
        get => footer.parent == this;
        set { if (value) Add(footer); else footer.RemoveFromHierarchy(); }
    }
    public void SetViewController(ListViewController controller)
    {
        viewController = controller;
        controller.list = this;
    }
    public int selectedIndex
    {
        get => selectedIndices.FirstOrDefault(-1);
        set => SetSelection(value);
    }
    public void ClearSelection() => SetSelection(-1);
    public void SetSelection(int index)
    {
        if (index == selectedIndex) return;
        SetSelectionWithoutNotify(index < 0 ? [] : [index]);
        selectionChanged?.Invoke(selectedIndices.Select(i => itemsSource[i]).ToArray());
    }
    public void SetSelectionWithoutNotify(IEnumerable<int> indices) => selectedIndices = indices.ToArray();
    public void ScrollToItem(int index) => scroll.scrollOffset = new(0, Math.Max(0, index) * fixedItemHeight);
    public VisualElement GetRootElementForIndex(int index)
    {
        var rows = scroll.contentViewport;
        return index < 0 || index >= rows.childCount ? null : rows[index];
    }
    public virtual void RefreshItems()
    {
        var rows = scroll.contentViewport;
        for (int i = 0; i < rows.childCount; i++) unbindItem?.Invoke(rows[i], i);
        int count = bindItem == null ? 0 : itemsSource?.Count ?? 0;
        // Keep the active row's focus while its data is rebound. A row's
        // own unbind callback cancels stale gestures and property observers.
        while (rows.childCount > count) rows[rows.childCount - 1].RemoveFromHierarchy();
        for (int i = 0; i < count; i++)
        {
            if (i >= rows.childCount) rows.Add(makeItem?.Invoke() ?? new VisualElement());
            bindItem(rows[i], i);
        }
    }
}
public class ListView : BaseListView { }
public readonly struct TreeViewItemData<T>(int id, T data, IList<TreeViewItemData<T>> children = null)
{
    public int id { get; } = id;
    public T data { get; } = data;
    public IEnumerable<TreeViewItemData<T>> children { get; } = children ?? [];
    public bool hasChildren => children.Any();
}
public class TreeView : BaseListView
{
    readonly HashSet<int> expanded = new();
    readonly List<(int Id, object Data, int[] Parents)> nodes = new();
    public TreeView() => itemsSource = new List<object>();
    public T GetItemDataForIndex<T>(int index) => (T)itemsSource[index];
    public IEnumerable<int> GetRootIds() => nodes.Where(n => n.Parents.Length == 0).Select(n => n.Id);
    public int GetTreeCount() => nodes.Count;
    public bool IsExpanded(int id) => expanded.Contains(id);
    public void ExpandRootItems() { expanded.UnionWith(GetRootIds()); UpdateRows(); }
    public void ExpandItem(int id) { expanded.Add(id); UpdateRows(); }
    public void CollapseItem(int id) { expanded.Remove(id); UpdateRows(); }
    public void SetRootItems<T>(IList<TreeViewItemData<T>> roots)
    {
        nodes.Clear();
        Append(roots, []);
        UpdateRows();
        void Append(IEnumerable<TreeViewItemData<T>> children, int[] parents)
        {
            foreach (var node in children)
            {
                nodes.Add((node.id, node.data, parents));
                if (node.hasChildren) Append(node.children, [.. parents, node.id]);
            }
        }
    }
    void UpdateRows() => itemsSource = nodes.Where(node => node.Parents.All(expanded.Contains)).Select(node => node.Data).ToList();
}
