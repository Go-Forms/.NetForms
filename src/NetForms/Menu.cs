using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;

namespace System.Windows.Forms;

public enum MenuMerge
{
    Add,
    Replace,
    MergeItems,
    Remove
}

/// <summary>Classic WinForms menu model. Its visible items are hosted by a MenuStrip or ContextMenuStrip.</summary>
public abstract class Menu : Component
{
    public const int FindHandle = 0;
    public const int FindShortcut = 1;

    private IntPtr _handle;
    private bool _disposing;
    internal event EventHandler? Changed;

    protected Menu(MenuItem[]? items)
    {
        MenuItems = new MenuItemCollection(this);
        if (items != null) MenuItems.AddRange(items);
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IntPtr Handle => _handle == IntPtr.Zero ? _handle = CreateMenuHandle() : _handle;

    // Managed drop-downs have no native HMENU.
    protected virtual IntPtr CreateMenuHandle() => IntPtr.Zero;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual bool IsParent => MenuItems.Count != 0;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MenuItem? MdiListItem
    {
        get
        {
            foreach (MenuItem item in MenuItems)
            {
                if (item.MdiList) return item;
                if (item.MdiListItem is { } nested) return nested;
            }
            return null;
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Name
    {
        get => Site?.Name ?? field;
        set
        {
            if (Site != null) Site.Name = value;
            field = value ?? string.Empty;
            ItemsChanged();
        }
    } = string.Empty;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public MenuItemCollection MenuItems { get; }

    [DefaultValue(null)]
    [TypeConverter(typeof(StringConverter))]
    public object? Tag { get; set; }

    internal void ItemsChanged()
    {
        if (_disposing) return;
        Changed?.Invoke(this, EventArgs.Empty);
        if (this is MenuItem item) item.Parent?.ItemsChanged();
    }

    private Menu Root
    {
        get
        {
            Menu root = this;
            while (root is MenuItem { Parent: { } parent }) root = parent;
            return root;
        }
    }

    public ContextMenu? GetContextMenu() => Root as ContextMenu;
    public MainMenu? GetMainMenu() => Root as MainMenu;

    public MenuItem? FindMenuItem(int type, IntPtr value)
    {
        if (value == IntPtr.Zero) return null;
        foreach (MenuItem item in MenuItems)
        {
            if (type == FindShortcut && (int)item.Shortcut == value.ToInt64()) return item;
            if (type == FindHandle && item.Handle == value) return item;
            if (item.FindMenuItem(type, value) is { } nested) return nested;
        }
        return null;
    }

    protected internal virtual bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (FindMenuItem(FindShortcut, (IntPtr)(int)keyData) is not { } item) return false;
        for (MenuItem? parent = item; parent != null; parent = parent.Parent as MenuItem)
            if (!parent.Enabled || !parent.Visible) return false;
        item.PerformClick();
        return true;
    }

    protected internal void CloneMenu(Menu menuSrc)
    {
        ArgumentNullException.ThrowIfNull(menuSrc);
        if (ReferenceEquals(menuSrc, this)) return;
        MenuItems.Clear();
        foreach (MenuItem item in menuSrc.MenuItems) MenuItems.Add(item.CloneMenu());
    }

    protected int FindMergePosition(int mergeOrder)
    {
        int position = 0;
        while (position < MenuItems.Count && MenuItems[position].MergeOrder <= mergeOrder) position++;
        return position;
    }

    public virtual void MergeMenu(Menu menuSrc)
    {
        ArgumentNullException.ThrowIfNull(menuSrc);
        if (menuSrc == this) throw new ArgumentException("A menu cannot be merged with itself.", nameof(menuSrc));
        foreach (MenuItem item in menuSrc.MenuItems)
        {
            int position = FindMergePosition(item.MergeOrder);
            if (item.MergeType != MenuMerge.Add)
            {
                int match = 0;
                while (match < position &&
                    (MenuItems[match].MergeOrder != item.MergeOrder || MenuItems[match].MergeType == MenuMerge.Add)) match++;
                if (match < position)
                {
                    if (item.MergeType == MenuMerge.MergeItems && MenuItems[match].MergeType == MenuMerge.MergeItems)
                    {
                        MenuItems[match].MergeMenu((Menu)item);
                        continue;
                    }
                    MenuItems.RemoveAt(match);
                    position = match;
                }
                if (item.MergeType == MenuMerge.Remove) continue;
            }
            MenuItems.Add(position, item.MergeMenu());
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposing)
        {
            _disposing = true;
            if (this is MenuItem item) item.Parent?.MenuItems.Remove(item);
            while (MenuItems.Count != 0) MenuItems[MenuItems.Count - 1].Dispose();
            Changed = null;
        }
        base.Dispose(disposing);
    }

    public class MenuItemCollection : IList
    {
        private readonly Menu _owner;
        private readonly List<MenuItem> _items = new();

        public MenuItemCollection(Menu owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        public int Count => _items.Count;
        public bool IsReadOnly => false;
        public virtual MenuItem this[int index] => _items[index];
        public virtual MenuItem? this[string? key]
        {
            get
            {
                int index = IndexOfKey(key);
                return index >= 0 ? this[index] : null;
            }
        }
        public virtual MenuItem Add(string? caption) => AddNew(new MenuItem(caption));
        public virtual MenuItem Add(string? caption, EventHandler? onClick) => AddNew(new MenuItem(caption, onClick));
        public virtual MenuItem Add(string? caption, MenuItem[]? items) => AddNew(new MenuItem(caption, items));

        private MenuItem AddNew(MenuItem item)
        {
            Add(item);
            return item;
        }

        public virtual int Add(MenuItem item) => Add(Count, item);
        public virtual int Add(int index, MenuItem item)
        {
            ArgumentNullException.ThrowIfNull(item);
            if ((uint)index > (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            for (Menu? ancestor = _owner; ancestor != null; ancestor = (ancestor as MenuItem)?.Parent)
                if (ancestor == item) throw new ArgumentException("A menu item cannot contain itself.", nameof(item));
            if (item.Parent == _owner)
            {
                _items.Remove(item);
                index = Math.Min(index, _items.Count);
            }
            else item.Parent?.MenuItems.Remove(item);
            _items.Insert(index, item);
            item.Parent = _owner;
            _owner.ItemsChanged();
            return index;
        }

        public virtual void AddRange(MenuItem[] items)
        {
            ArgumentNullException.ThrowIfNull(items);
            foreach (var item in items) Add(item);
        }

        public virtual void Clear()
        {
            if (Count == 0) return;
            foreach (var item in _items) item.Parent = null;
            _items.Clear();
            _owner.ItemsChanged();
        }

        public bool Contains(MenuItem value) => _items.Contains(value);
        public virtual bool ContainsKey(string? key) => IndexOfKey(key) >= 0;
        public int IndexOf(MenuItem value) => _items.IndexOf(value);
        public virtual int IndexOfKey(string? key) => string.IsNullOrEmpty(key)
            ? -1 : _items.FindIndex(item => string.Equals(item.Name, key, StringComparison.OrdinalIgnoreCase));

        public MenuItem[] Find(string key, bool searchAllChildren)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentNullException(nameof(key));
            var matches = new List<MenuItem>();
            foreach (var item in _items)
                if (string.Equals(item.Name, key, StringComparison.OrdinalIgnoreCase)) matches.Add(item);
            if (searchAllChildren)
                foreach (var item in _items)
                    if (item.MenuItems.Count != 0) matches.AddRange(item.MenuItems.Find(key, true));
            return matches.ToArray();
        }

        public virtual void RemoveAt(int index)
        {
            var item = _items[index];
            _items.RemoveAt(index);
            item.Parent = null;
            _owner.ItemsChanged();
        }

        public virtual void RemoveByKey(string? key)
        {
            int index = IndexOfKey(key);
            if (index >= 0) RemoveAt(index);
        }

        public virtual void Remove(MenuItem item)
        {
            int index = _items.IndexOf(item);
            if (index >= 0) RemoveAt(index);
        }

        public void CopyTo(Array dest, int index) => ((ICollection)_items).CopyTo(dest, index);
        public IEnumerator GetEnumerator() => _items.GetEnumerator();
        object? IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
        bool IList.IsFixedSize => false;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        int IList.Add(object? value) => Add(AsItem(value));
        bool IList.Contains(object? value) => value is MenuItem item && Contains(item);
        int IList.IndexOf(object? value) => value is MenuItem item ? IndexOf(item) : -1;
        void IList.Insert(int index, object? value) => Add(index, AsItem(value));
        void IList.Remove(object? value) { if (value is MenuItem item) Remove(item); }
        private static MenuItem AsItem(object? value) => value as MenuItem ?? throw new ArgumentException("Expected a menu item.", nameof(value));
    }
}
