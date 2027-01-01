using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.Serialization;

namespace System.Windows.Forms;

public enum View
{
    LargeIcon = 0,
    Details = 1,
    SmallIcon = 2,
    List = 3,
    Tile = 4,
}

public enum ColumnHeaderStyle
{
    None = 0,
    Nonclickable = 1,
    Clickable = 2,
}

public enum SortOrder
{
    None = 0,
    Ascending = 1,
    Descending = 2,
}

public enum ListViewAlignment
{
    Default = 0,
    Left = 1,
    Top = 2,
    SnapToGrid = 5,
}

public enum ColumnHeaderAutoResizeStyle
{
    None = 0,
    HeaderSize = 1,
    ColumnContent = 2,
}

[Flags]
public enum ListViewHitTestLocations
{
    None = 1,
    Image = 2,
    Label = 4,
    StateImage = 0x200,
    AboveClientArea = 0x100,
    BelowClientArea = 0x10,
    LeftOfClientArea = 0x40,
    RightOfClientArea = 0x20,
}

/// <summary>One column of a Details-view <see cref="ListView"/>.</summary>
/// <remarks>A component, as in WinForms: the designer gives each column a field and a block of its own.</remarks>
[DefaultProperty(nameof(Text))]
[DesignTimeVisible(false)]
[ToolboxItem(false)]
[TypeConverter(typeof(ColumnHeaderConverter))]
public class ColumnHeader : Component, ICloneable
{
    private string _text = "ColumnHeader";
    private int _width = 60;
    private HorizontalAlignment _textAlign = HorizontalAlignment.Left;

    public ColumnHeader() { }

    public ColumnHeader(string? imageKey) => ImageKey = imageKey ?? string.Empty;

    private int _displayIndex = -1;
    internal int DisplayOffset { get; set; }
    internal void SetDisplayIndex(int value) => _displayIndex = value;

    [Browsable(false)]
    [Description("The list of images used for column headers.")]
    public ImageList? ImageList => ListView?.SmallImageList;

    private bool _textSet;

    public ColumnHeader(int imageIndex) => ImageIndex = imageIndex;

    [Description("The text displayed in the column header.")]
    [Localizable(true)]
    public string Text
    {
        get => _text;
        set
        {
            _text = value ?? string.Empty;
            _textSet = true;
            ListView?.Invalidate();
        }
    }

    // As in WinForms: a new column's text ("ColumnHeader"), its empty name and its own place are not written.
    internal bool ShouldSerializeText() => _textSet;
    internal bool ShouldSerializeName() => Name.Length != 0;
    internal bool ShouldSerializeDisplayIndex() => DisplayIndex != Index;

    private string _name = string.Empty;

    /// <summary>The name; unset, a designed column answers with its site's name (as WinForms), so the designer writes it.</summary>
    [Description("The name of the column header.")]
    [Browsable(false)]
    public string Name
    {
        get => _name.Length != 0 ? _name : Site?.Name ?? string.Empty;
        set => _name = value ?? string.Empty;
    }

    [Category("Data")]
    [Description("User-defined data associated with the object.")]
    [DefaultValue(null)]
    public object? Tag { get; set; }

    [DefaultValue(-1)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int ImageIndex { get; set; } = -1;

    [DefaultValue("")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string ImageKey { get; set; } = string.Empty;

    [Description("The visual width of the column in pixels.")]
    [DefaultValue(60)]
    [Localizable(true)]
    public int Width
    {
        get => _width;
        set
        {
            if (value is -1 or -2 && ListView != null)
                value = ListView.MeasureColumnWidth(this, value == -1 ? ColumnHeaderAutoResizeStyle.ColumnContent : ColumnHeaderAutoResizeStyle.HeaderSize);
            value = Math.Max(0, value);
            if (_width == value) return;
            _width = value;
            ListView?.ColumnResized(this);
        }
    }

    [Description("Indicates the horizontal alignment of the text displayed in the column header.")]
    [DefaultValue(HorizontalAlignment.Left)]
    [Localizable(true)]
    public HorizontalAlignment TextAlign
    {
        get => _textAlign;
        set
        {
            if (_textAlign == value) return;
            _textAlign = value;
            ListView?.Invalidate();
        }
    }

    [Description("Displays a collection of items in one of five different views.")]
    [Browsable(false)]
    public ListView? ListView { get; internal set; }

    [Browsable(false)]
    public int Index => ListView?.Columns.IndexOf(this) ?? -1;

    [Category("Behavior")]
    [Description("The display index of the column")]
    [Localizable(true)]
    public int DisplayIndex
    {
        get => _displayIndex;
        set
        {
            if (_displayIndex == value) return;
            if (ListView == null) _displayIndex = value;
            else ListView.Columns.MoveColumn(this, value);
        }
    }

    /// <summary>Widens the column to its header text, its content, or both (WinForms' -1/-2 widths).</summary>
    public void AutoResize(ColumnHeaderAutoResizeStyle headerAutoResize)
    {
        if (ListView == null) return;
        Width = ListView.MeasureColumnWidth(this, headerAutoResize);
    }

    public object Clone() => new ColumnHeader
    {
        _text = _text, _textSet = _textSet, _width = _width, _textAlign = _textAlign,
        Name = Name, Tag = Tag, ImageIndex = ImageIndex, ImageKey = ImageKey
    };

    public override string ToString() => "ColumnHeader: Text: " + _text;
}

/// <summary>A row of a <see cref="ListView"/>: a label, an image and any number of sub-items.</summary>
[DefaultProperty(nameof(Text))]
[Serializable]
[TypeConverter(typeof(ListViewItemConverter))]
public class ListViewItem : ICloneable, ISerializable
{
    private readonly ListViewSubItemCollection _subItems;
    private bool _checked;
    private Font? _font;
    private Color _foreColor = Color.Empty;
    private Color _backColor = Color.Empty;

    public ListViewItem() : this(string.Empty) { }

    public ListViewItem(string? text) : this(text, -1) { }

    public ListViewItem(string? text, int imageIndex)
    {
        _subItems = new ListViewSubItemCollection(this);
        _subItems.Add(new ListViewSubItem(this, text ?? string.Empty));
        ImageIndex = imageIndex;
    }

    public ListViewItem(string? text, string? imageKey) : this(text)
    {
        ImageKey = imageKey ?? string.Empty;
    }

    public ListViewItem(string[] items) : this(items, -1) { }

    public ListViewItem(string[] items, int imageIndex) : this(items is { Length: > 0 } ? items[0] : string.Empty, imageIndex)
    {
        if (items == null) return;
        for (int i = 1; i < items.Length; i++) _subItems.Add(new ListViewSubItem(this, items[i]));
    }

    public ListViewItem(string[] items, string? imageKey) : this(items, -1) => ImageKey = imageKey ?? string.Empty;

    public ListViewItem(string[] items, int imageIndex, Color foreColor, Color backColor, Font? font) : this(items, imageIndex)
    {
        _foreColor = foreColor;
        _backColor = backColor;
        _font = font;
    }

    public ListViewItem(string[] items, string? imageKey, Color foreColor, Color backColor, Font? font) : this(items, -1, foreColor, backColor, font)
        => ImageKey = imageKey ?? string.Empty;

    public ListViewItem(ListViewSubItem[] subItems, string? imageKey) : this(subItems, -1) => ImageKey = imageKey ?? string.Empty;

    public ListViewItem(ListViewSubItem[] subItems, int imageIndex) : this(string.Empty, imageIndex)
    {
        ArgumentNullException.ThrowIfNull(subItems);
        _subItems.Clear();
        foreach (var s in subItems)
        {
            s.Owner = this;
            _subItems.Add(s);
        }
        if (_subItems.Count == 0) _subItems.Add(new ListViewSubItem(this, string.Empty));
        // The first sub-item's style is the item's own, as in WinForms.
        var first = _subItems[0];
        if (first.HasCustomStyle) (_foreColor, _backColor, _font) = (first.RawForeColor, first.RawBackColor, first.RawFont);
    }

    /// <summary>Whether the item has a color or font of its own (WinForms: SubItems[0].CustomStyle).</summary>
    internal bool HasCustomStyle => _font != null || !_foreColor.IsEmpty || !_backColor.IsEmpty;
    internal Color RawForeColor => _foreColor;
    internal Color RawBackColor => _backColor;
    internal Font? RawFont => _font;

    public ListViewItem(ListViewGroup? group) : this() => Group = group;
    public ListViewItem(string? text, ListViewGroup? group) : this(text) => Group = group;
    public ListViewItem(string? text, int imageIndex, ListViewGroup? group) : this(text, imageIndex) => Group = group;
    public ListViewItem(string? text, string? imageKey, ListViewGroup? group) : this(text, imageKey) => Group = group;
    public ListViewItem(string[] items, ListViewGroup? group) : this(items) => Group = group;
    public ListViewItem(string[] items, int imageIndex, ListViewGroup? group) : this(items, imageIndex) => Group = group;
    public ListViewItem(string[] items, string? imageKey, ListViewGroup? group) : this(items, imageKey) => Group = group;
    public ListViewItem(string[] items, int imageIndex, Color foreColor, Color backColor, Font? font, ListViewGroup? group)
        : this(items, imageIndex, foreColor, backColor, font) => Group = group;
    public ListViewItem(string[] items, string? imageKey, Color foreColor, Color backColor, Font? font, ListViewGroup? group)
        : this(items, imageKey, foreColor, backColor, font) => Group = group;
    public ListViewItem(ListViewSubItem[] subItems, int imageIndex, ListViewGroup? group) : this(subItems, imageIndex) => Group = group;
    public ListViewItem(ListViewSubItem[] subItems, string? imageKey, ListViewGroup? group) : this(subItems, imageKey) => Group = group;

    [Category("Appearance")]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Text
    {
        get => _subItems.Count > 0 ? _subItems[0].Text : string.Empty;
        set
        {
            if (_subItems.Count == 0) _subItems.Add(new ListViewSubItem(this, value));
            else _subItems[0].Text = value ?? string.Empty;
            ListView?.ItemsChanged();
        }
    }

    [Localizable(true)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Name { get; set; } = string.Empty;

    [Category("Data")]
    [Description("User-defined data associated with the object.")]
    [DefaultValue(null)]
    public object? Tag { get; set; }

    [Category("Appearance")]
    [DefaultValue("")]
    public string ToolTipText { get; set; } = string.Empty;

    [Category("Data")]
    [Description("The SubItems for this ListViewItem.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ListViewSubItemCollection SubItems => _subItems;

    private int _imageIndex = -1;
    private ListViewGroup? _group;

    [Category("Behavior")]
    [Description("The ImageList index value of the image displayed when the list view item is in the unselected state.")]
    [DefaultValue(-1)]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int ImageIndex
    {
        get => _imageIndex;
        set
        {
            if (_imageIndex == value) return;
            _imageIndex = value;
            ListView?.Invalidate();
        }
    }

    [Category("Behavior")]
    [DefaultValue("")]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string ImageKey { get; set; } = string.Empty;

    [Category("Behavior")]
    [Description("The image-list index value of the state image displayed.")]
    [DefaultValue(-1)]
    [Localizable(true)]
    [TypeConverter(typeof(ListViewItemStateImageIndexConverter))]
    [RelatedImageList("ListView.StateImageList")]
    public int StateImageIndex { get; set; } = -1;

    [Category("Display")]
    [Description("Number of indents for a list ListViewItem")]
    [DefaultValue(0)]
    public int IndentCount { get; set; }

    /// <summary>Changing the group re-bands the list, so it has to go through the layout.</summary>
    [Category("Behavior")]
    [DefaultValue(null)]
    [Localizable(true)]
    public ListViewGroup? Group
    {
        get => _group;
        set
        {
            if (ReferenceEquals(_group, value)) return;
            if (ListView != null && value?.ListView != null && value.ListView != ListView)
                throw new ArgumentException("The group belongs to another ListView.", nameof(value));
            _group?.Items.Unlink(this);
            _group = value;
            _group?.Items.Link(this);
            ListView?.ItemsChanged();
        }
    }

    [Category("Appearance")]
    [DefaultValue(true)]
    public bool UseItemStyleForSubItems { get; set; } = true;

    [Description("Displays a collection of items in one of five different views.")]
    [Browsable(false)]
    public ListView? ListView { get; internal set; }

    [Browsable(false)]
    public int Index => ListView?.VirtualMode == true ? VirtualIndex : ListView?.Items.IndexOf(this) ?? -1;

    internal int VirtualIndex { get; set; } = -1;

    [Category("Appearance")]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Font Font
    {
        get => _font ?? ListView?.Font ?? Control.DefaultFont;
        set { _font = value; ListView?.ItemsChanged(); }
    }

    [Category("Appearance")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color ForeColor
    {
        get => !_foreColor.IsEmpty ? _foreColor : ListView?.ForeColor ?? Control.DefaultForeColor;
        set { _foreColor = value; ListView?.Invalidate(); }
    }

    [Category("Appearance")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BackColor
    {
        get => !_backColor.IsEmpty ? _backColor : ListView?.BackColor ?? Control.DefaultBackColor;
        set { _backColor = value; ListView?.Invalidate(); }
    }

    internal bool IsBackColorSet => !_backColor.IsEmpty;

    [Category("Appearance")]
    [DefaultValue(false)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            if (ListView != null) ListView.SetItemChecked(this, value);
            else _checked = value;
        }
    }

    internal void SetCheckedCore(bool value) => _checked = value;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => ListView != null && ListView.IsItemSelected(this);
        set => ListView?.SetItemSelected(this, value);
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Focused
    {
        get => ListView != null && ListView.FocusedItem?.Index == Index;
        set
        {
            if (value) ListView?.SetFocusedItem(this);
            else if (Focused) ListView?.SetFocusedItem(null);
        }
    }

    [Browsable(false)]
    public Rectangle Bounds => ListView?.GetItemRect(Index) ?? Rectangle.Empty;

    [Browsable(false)]
    [Description("The image list used to display the item.")]
    public ImageList? ImageList => ListView?.View is View.LargeIcon or View.Tile ? ListView.LargeImageList : ListView?.SmallImageList;

    public ListViewSubItem? GetSubItemAt(int x, int y)
    {
        if (ListView?.View != View.Details || !Bounds.Contains(x, y)) return null;
        for (int i = 0; i < _subItems.Count; i++)
            if (ListView.GetSubItemBounds(Index, i).Contains(x, y)) return _subItems[i];
        return null;
    }

    public Rectangle GetBounds(ItemBoundsPortion portion) => ListView?.GetItemRect(Index, portion) ?? Rectangle.Empty;

    internal Point? CustomPosition { get; set; }

    [Category("Display")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Point Position
    {
        get => ListView?.GetItemPosition(Index) ?? CustomPosition ?? new Point(-1, -1);
        set
        {
            if (ListView is { AutoArrange: true } or { VirtualMode: true }) return;
            CustomPosition = value;
            ListView?.ItemsChanged();
        }
    }

    public ListViewItem? FindNearestItem(SearchDirectionHint searchDirection)
    {
        if (ListView == null) return null;
        var bounds = Bounds;
        return ListView.FindNearestItem(searchDirection, bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
    }

    public virtual void EnsureVisible() => ListView?.EnsureVisible(Index);

    public virtual void Remove() => ListView?.Items.Remove(this);

    public void BeginEdit() => ListView?.BeginLabelEdit(this);

    public virtual object Clone()
    {
        var copy = new ListViewItem(Text, ImageIndex)
        {
            Name = Name, Tag = Tag, _font = _font, _foreColor = _foreColor, _backColor = _backColor,
            _checked = _checked, ImageKey = ImageKey, StateImageIndex = StateImageIndex, ToolTipText = ToolTipText,
            IndentCount = IndentCount, UseItemStyleForSubItems = UseItemStyleForSubItems, CustomPosition = CustomPosition
        };
        for (int i = 1; i < _subItems.Count; i++)
        {
            var item = _subItems[i];
            copy.SubItems.Add(new ListViewSubItem(copy, item.Text, item.RawForeColor, item.RawBackColor, item.RawFont)
            {
                Name = item.Name, Tag = item.Tag
            });
        }
        return copy;
    }

    public override string ToString() => "ListViewItem: {" + Text + "}";

    protected ListViewItem(SerializationInfo info, StreamingContext context) : this() => Deserialize(info, context);

    protected virtual void Serialize(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        info.AddValue("Text", Text);
        info.AddValue("ImageIndex", ImageIndex);
        if (!string.IsNullOrEmpty(ImageKey)) info.AddValue("ImageKey", ImageKey);
        if (_subItems.Count > 1)
        {
            info.AddValue("SubItemCount", _subItems.Count);
            for (int i = 1; i < _subItems.Count; i++)
                info.AddValue("SubItem" + i, _subItems[i], typeof(ListViewSubItem));
        }
        info.AddValue("BackColor", BackColor);
        info.AddValue("Checked", Checked);
        info.AddValue("Font", Font);
        info.AddValue("ForeColor", ForeColor);
        info.AddValue("UseItemStyleForSubItems", UseItemStyleForSubItems);
        if (Group != null) info.AddValue("Group", Group);
    }

    protected virtual void Deserialize(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        int count = 0;
        foreach (SerializationEntry entry in info)
        {
            switch (entry.Name)
            {
                case "Text": Text = info.GetString(entry.Name) ?? string.Empty; break;
                case "ImageIndex": ImageIndex = info.GetInt32(entry.Name); break;
                case "ImageKey": ImageKey = info.GetString(entry.Name) ?? string.Empty; break;
                case "SubItemCount": count = info.GetInt32(entry.Name); break;
                case "BackColor": BackColor = (Color)entry.Value!; break;
                case "Checked": Checked = info.GetBoolean(entry.Name); break;
                case "Font": _font = entry.Value as Font; break;
                case "ForeColor": ForeColor = (Color)entry.Value!; break;
                case "UseItemStyleForSubItems": UseItemStyleForSubItems = info.GetBoolean(entry.Name); break;
                case "Group": Group = entry.Value as ListViewGroup; break;
            }
        }
        for (int i = 1; i < count; i++)
        {
            if (info.GetValue("SubItem" + i, typeof(ListViewSubItem)) is not ListViewSubItem sub) continue;
            _subItems.Add(new ListViewSubItem(this, sub.Text, sub.RawForeColor, sub.RawBackColor, sub.RawFont)
                { Name = sub.Name, Tag = sub.Tag });
        }
    }

    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context) => Serialize(info, context);

    /// <summary>A cell of a Details-view row.</summary>
    [Serializable]
    public class ListViewSubItem
    {
        private string _text = string.Empty;
        private Font? _font;
        private Color _foreColor = Color.Empty;
        private Color _backColor = Color.Empty;

        public ListViewSubItem() { }

        public ListViewSubItem(ListViewItem? owner, string? text)
        {
            Owner = owner;
            _text = text ?? string.Empty;
        }

        public ListViewSubItem(ListViewItem? owner, string? text, Color foreColor, Color backColor, Font? font) : this(owner, text)
        {
            _foreColor = foreColor;
            _backColor = backColor;
            _font = font;
        }

        [field: NonSerialized]
        internal ListViewItem? Owner { get; set; }

        [Browsable(false)]
        public Rectangle Bounds => Owner?.ListView?.GetSubItemBounds(Owner.Index, Owner.SubItems.IndexOf(this)) ?? Rectangle.Empty;

        public string Text
        {
            get => _text;
            set
            {
                _text = value ?? string.Empty;
                Owner?.ListView?.ItemsChanged();
            }
        }

        public string Name { get; set; } = string.Empty;

        public object? Tag { get; set; }

        public Font Font
        {
            get => _font ?? Owner?.Font ?? Control.DefaultFont;
            set => _font = value;
        }

        public Color ForeColor
        {
            get => !_foreColor.IsEmpty ? _foreColor : Owner?.ForeColor ?? Control.DefaultForeColor;
            set => _foreColor = value;
        }

        public Color BackColor
        {
            get => !_backColor.IsEmpty ? _backColor : Owner?.BackColor ?? Control.DefaultBackColor;
            set => _backColor = value;
        }

        internal bool IsBackColorSet => !_backColor.IsEmpty;

        /// <summary>Whether this sub-item has a color or font of its own (WinForms: CustomStyle).</summary>
        internal bool HasCustomStyle => _font != null || !_foreColor.IsEmpty || !_backColor.IsEmpty;
        internal Color RawForeColor => _foreColor;
        internal Color RawBackColor => _backColor;
        internal Font? RawFont => _font;

        public void ResetStyle()
        {
            _font = null;
            _foreColor = Color.Empty;
            _backColor = Color.Empty;
        }

        public override string ToString() => "ListViewSubItem: {" + _text + "}";
    }

    public class ListViewSubItemCollection : IList, IList<ListViewSubItem>
    {
        private readonly ListViewItem _owner;
        private readonly List<ListViewSubItem> _items = new();

        public ListViewSubItemCollection(ListViewItem owner) => _owner = owner;

        public int Count => _items.Count;
        public bool IsReadOnly => false;

        public ListViewSubItem this[int index]
        {
            get => _items[index];
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                value.Owner = _owner;
                _items[index] = value;
            }
        }

        public virtual ListViewSubItem? this[string? key]
        {
            get
            {
                int i = IndexOfKey(key);
                return i >= 0 ? _items[i] : null;
            }
        }

        public ListViewSubItem Add(string? text)
        {
            var item = new ListViewSubItem(_owner, text);
            Add(item);
            return item;
        }

        public ListViewSubItem Add(string? text, Color foreColor, Color backColor, Font? font)
        {
            var item = new ListViewSubItem(_owner, text, foreColor, backColor, font);
            Add(item);
            return item;
        }

        public ListViewSubItem Add(ListViewSubItem item)
        {
            ArgumentNullException.ThrowIfNull(item);
            item.Owner = _owner;
            _items.Add(item);
            _owner.ListView?.ItemsChanged();
            return item;
        }

        void ICollection<ListViewSubItem>.Add(ListViewSubItem item) => Add(item);

        public void AddRange(params ListViewSubItem[] items)
        {
            ArgumentNullException.ThrowIfNull(items);
            foreach (var i in items) Add(i);
        }

        public void AddRange(params string[] items)
        {
            ArgumentNullException.ThrowIfNull(items);
            foreach (var i in items) Add(i);
        }

        public void AddRange(string[] items, Color foreColor, Color backColor, Font? font)
        {
            ArgumentNullException.ThrowIfNull(items);
            foreach (var text in items)
                if (text != null) Add(text, foreColor, backColor, font);
        }

        public void Clear()
        {
            foreach (var item in _items) item.Owner = null;
            _items.Clear();
            _owner.ListView?.ItemsChanged();
        }

        public bool Contains(ListViewSubItem subItem) => _items.Contains(subItem);
        public virtual bool ContainsKey(string? key) => IndexOfKey(key) >= 0;
        public int IndexOf(ListViewSubItem subItem) => _items.IndexOf(subItem);

        public virtual int IndexOfKey(string? key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Name, key, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        public void Insert(int index, ListViewSubItem item)
        {
            ArgumentNullException.ThrowIfNull(item);
            item.Owner = _owner;
            _items.Insert(index, item);
            _owner.ListView?.ItemsChanged();
        }

        public void Remove(ListViewSubItem item) => RemoveCore(item);
        bool ICollection<ListViewSubItem>.Remove(ListViewSubItem item) => RemoveCore(item);

        private bool RemoveCore(ListViewSubItem item)
        {
            int index = _items.IndexOf(item);
            if (index < 0) return false;
            RemoveAt(index);
            return true;
        }

        public void RemoveAt(int index)
        {
            _items[index].Owner = null;
            _items.RemoveAt(index);
            _owner.ListView?.ItemsChanged();
        }

        public virtual void RemoveByKey(string? key)
        {
            int i = IndexOfKey(key);
            if (i >= 0) RemoveAt(i);
        }

        public void CopyTo(ListViewSubItem[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);
        public IEnumerator GetEnumerator() => ((IEnumerable<ListViewSubItem>)this).GetEnumerator();
        IEnumerator<ListViewSubItem> IEnumerable<ListViewSubItem>.GetEnumerator() => _items.GetEnumerator();

        bool IList.IsFixedSize => false;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        object? IList.this[int index] { get => _items[index]; set => this[index] = (ListViewSubItem)value!; }
        int IList.Add(object? value) { Add((ListViewSubItem)value!); return _items.Count - 1; }
        bool IList.Contains(object? value) => value is ListViewSubItem s && Contains(s);
        int IList.IndexOf(object? value) => value is ListViewSubItem s ? IndexOf(s) : -1;
        void IList.Insert(int index, object? value) => Insert(index, (ListViewSubItem)value!);
        void IList.Remove(object? value) { if (value is ListViewSubItem s) Remove(s); }
        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
    }
}

public enum ItemBoundsPortion
{
    Entire = 0,
    Icon = 1,
    Label = 2,
    ItemOnly = 3,
}

/// <summary>A named band of items shown when <see cref="ListView.ShowGroups"/> is on.</summary>
[DefaultProperty(nameof(Header))]
[Serializable]
public sealed class ListViewGroup : ISerializable
{
    private ListViewGroup(SerializationInfo info, StreamingContext context)
    {
        int count = 0;
        foreach (SerializationEntry entry in info)
        {
            switch (entry.Name)
            {
                case "Header": Header = (string)entry.Value!; break;
                case "HeaderAlignment": HeaderAlignment = (HorizontalAlignment)entry.Value!; break;
                case "Footer": Footer = (string)entry.Value!; break;
                case "FooterAlignment": FooterAlignment = (HorizontalAlignment)entry.Value!; break;
                case "Tag": Tag = entry.Value; break;
                case "Name": Name = (string?)entry.Value; break;
                case "ItemsCount": count = (int)entry.Value!; break;
            }
        }
        for (int i = 0; i < count; i++)
            Items.Add((ListViewItem)info.GetValue("Item" + i, typeof(ListViewItem))!);
    }

    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        info.AddValue("Header", Header);
        info.AddValue("HeaderAlignment", HeaderAlignment);
        info.AddValue("Footer", Footer);
        info.AddValue("FooterAlignment", FooterAlignment);
        info.AddValue("Tag", Tag);
        if (!string.IsNullOrEmpty(Name)) info.AddValue("Name", Name);
        if (_items == null || _items.Count == 0) return;
        info.AddValue("ItemsCount", _items.Count);
        for (int i = 0; i < _items.Count; i++) info.AddValue("Item" + i, _items[i]);
    }

    private string _header = string.Empty;

    /// <summary>A group headed "ListViewGroup" and without a name, as in WinForms.</summary>
    public ListViewGroup() : this("ListViewGroup") { }

    public ListViewGroup(string? header) => _header = header ?? string.Empty;

    public ListViewGroup(string? key, string? headerText) : this(headerText) => Name = key;

    public ListViewGroup(string? header, HorizontalAlignment headerAlignment) : this(header) => HeaderAlignment = headerAlignment;

    [Category("Appearance")]
    [DefaultValue("")]
    public string Header
    {
        get => _header;
        set
        {
            _header = value ?? string.Empty;
            ListView?.Invalidate();
        }
    }

    [Category("Appearance")]
    [DefaultValue(HorizontalAlignment.Left)]
    public HorizontalAlignment HeaderAlignment { get; set; } = HorizontalAlignment.Left;

    private string _footer = string.Empty;
    private string _subtitle = string.Empty;
    private string _taskLink = string.Empty;
    private int _titleImageIndex = -1;
    private string _titleImageKey = string.Empty;
    private ListViewGroupCollapsedState _collapsedState;
    private HorizontalAlignment _footerAlignment;

    [Category("Appearance")]
    [DefaultValue(ListViewGroupCollapsedState.Default)]
    public ListViewGroupCollapsedState CollapsedState
    {
        get => _collapsedState;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ListViewGroupCollapsedState));
            if (value == _collapsedState) return;
            _collapsedState = value;
            ListView?.GroupCollapsed(this);
        }
    }

    [Category("Appearance")]
    [DefaultValue(HorizontalAlignment.Left)]
    public HorizontalAlignment FooterAlignment
    {
        get => _footerAlignment;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(HorizontalAlignment));
            _footerAlignment = value;
            ListView?.Invalidate();
        }
    }

    [Category("Appearance")]
    [DefaultValue("")]
    public string Footer
    {
        get => _footer;
        set { _footer = value ?? string.Empty; ListView?.ItemsChanged(); }
    }

    [Category("Appearance")]
    [DefaultValue("")]
    public string Subtitle
    {
        get => _subtitle;
        set { _subtitle = value ?? string.Empty; ListView?.ItemsChanged(); }
    }

    [Category("Appearance")]
    [DefaultValue("")]
    public string TaskLink
    {
        get => _taskLink;
        set { _taskLink = value ?? string.Empty; ListView?.ItemsChanged(); }
    }

    [Category("Behavior")]
    [DefaultValue(-1)]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [RelatedImageList("ListView.GroupImageList")]
    public int TitleImageIndex
    {
        get => _titleImageIndex;
        set
        {
            if (value < -1) throw new ArgumentOutOfRangeException(nameof(value));
            _titleImageIndex = value;
            _titleImageKey = string.Empty;
            ListView?.ItemsChanged();
        }
    }

    [Category("Behavior")]
    [DefaultValue("")]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [RelatedImageList("ListView.GroupImageList")]
    public string TitleImageKey
    {
        get => _titleImageKey;
        set
        {
            _titleImageKey = value ?? string.Empty;
            _titleImageIndex = -1;
            ListView?.ItemsChanged();
        }
    }

    [Category("Behavior")]
    [Description("The name of this group.")]
    [DefaultValue("")]
    public string? Name { get; set; }

    [Category("Data")]
    [Description("User-defined data associated with the object.")]
    [DefaultValue(null)]
    public object? Tag { get; set; }

    [Description("Displays a collection of items in one of five different views.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ListView? ListView { get; internal set; }

    private ListView.ListViewItemCollection? _items;

    [Browsable(false)]
    public ListView.ListViewItemCollection Items => _items ??= new ListView.ListViewItemCollection(this);

    public override string ToString() => _header;
}

public class ListViewHitTestInfo
{
    public ListViewHitTestInfo(ListViewItem? hitItem, ListViewItem.ListViewSubItem? hitSubItem, ListViewHitTestLocations hitLocation)
    {
        Item = hitItem;
        SubItem = hitSubItem;
        Location = hitLocation;
    }

    public ListViewItem? Item { get; }
    public ListViewItem.ListViewSubItem? SubItem { get; }
    public ListViewHitTestLocations Location { get; }
}

// --- event args -----------------------------------------------------------------------

public delegate void ColumnClickEventHandler(object? sender, ColumnClickEventArgs e);
public delegate void LabelEditEventHandler(object? sender, LabelEditEventArgs e);
public delegate void ItemCheckEventHandler(object? sender, ItemCheckEventArgs e);
public delegate void ItemCheckedEventHandler(object? sender, ItemCheckedEventArgs e);
public delegate void ListViewItemSelectionChangedEventHandler(object? sender, ListViewItemSelectionChangedEventArgs e);
public delegate void DrawListViewItemEventHandler(object? sender, DrawListViewItemEventArgs e);
public delegate void DrawListViewSubItemEventHandler(object? sender, DrawListViewSubItemEventArgs e);
public delegate void DrawListViewColumnHeaderEventHandler(object? sender, DrawListViewColumnHeaderEventArgs e);

public class ColumnClickEventArgs : EventArgs
{
    public ColumnClickEventArgs(int column) => Column = column;

    public int Column { get; }
}

public class LabelEditEventArgs : EventArgs
{
    public LabelEditEventArgs(int item) : this(item, null) { }

    public LabelEditEventArgs(int item, string? label)
    {
        Item = item;
        Label = label;
    }

    public int Item { get; }
    public string? Label { get; }
    public bool CancelEdit { get; set; }
}

public class ItemCheckEventArgs : EventArgs
{
    public ItemCheckEventArgs(int index, CheckState newCheckValue, CheckState currentValue)
    {
        Index = index;
        NewValue = newCheckValue;
        CurrentValue = currentValue;
    }

    public int Index { get; }
    public CheckState NewValue { get; set; }
    public CheckState CurrentValue { get; }
}

public class ItemCheckedEventArgs : EventArgs
{
    public ItemCheckedEventArgs(ListViewItem item) => Item = item;

    public ListViewItem Item { get; }
}

public class ListViewItemSelectionChangedEventArgs : EventArgs
{
    public ListViewItemSelectionChangedEventArgs(ListViewItem item, int itemIndex, bool isSelected)
    {
        Item = item;
        ItemIndex = itemIndex;
        IsSelected = isSelected;
    }

    public ListViewItem Item { get; }
    public int ItemIndex { get; }
    public bool IsSelected { get; }
}

[Flags]
public enum ListViewItemStates
{
    Checked = 8,
    Default = 32,
    Focused = 16,
    Grayed = 2,
    Hot = 64,
    Indeterminate = 256,
    Marked = 128,
    Selected = 1,
    ShowKeyboardCues = 512,
}

public class DrawListViewItemEventArgs : EventArgs
{
    public DrawListViewItemEventArgs(Graphics graphics, ListViewItem item, Rectangle bounds, int itemIndex, ListViewItemStates state)
    {
        Graphics = graphics;
        Item = item;
        Bounds = bounds;
        ItemIndex = itemIndex;
        State = state;
    }

    public Graphics Graphics { get; }
    public ListViewItem Item { get; }
    public Rectangle Bounds { get; }
    public int ItemIndex { get; }
    public ListViewItemStates State { get; }
    public bool DrawDefault { get; set; }

    public void DrawBackground()
    {
        using var brush = new SolidBrush(Item.BackColor);
        Graphics.FillRectangle(brush, Bounds);
    }

    private Rectangle TextBounds
    {
        get
        {
            if (Item.ListView?.View != View.Details || Item.ListView.FullRowSelect) return Bounds;
            var size = TextRenderer.MeasureText(Item.Text, Item.Font);
            return new Rectangle(Bounds.Left + 4, Bounds.Top, Math.Max(0, Math.Min(size.Width, Bounds.Width - 4)),
                Math.Min(size.Height, Bounds.Height));
        }
    }

    public void DrawFocusRectangle()
    {
        if ((State & ListViewItemStates.Focused) != 0)
            ControlPaint.DrawFocusRectangle(Graphics, TextBounds, Item.ForeColor, Item.BackColor);
    }

    public void DrawText() => DrawText(TextFormatFlags.EndEllipsis);

    public void DrawText(TextFormatFlags flags) =>
        TextRenderer.DrawText(Graphics, Item.Text, Item.Font, TextBounds, Item.ForeColor, flags);
}

public class DrawListViewSubItemEventArgs : EventArgs
{
    public DrawListViewSubItemEventArgs(Graphics graphics, Rectangle bounds, ListViewItem item, ListViewItem.ListViewSubItem subItem,
        int itemIndex, int columnIndex, ColumnHeader header, ListViewItemStates itemState)
    {
        Graphics = graphics;
        Bounds = bounds;
        Item = item;
        SubItem = subItem;
        ItemIndex = itemIndex;
        ColumnIndex = columnIndex;
        Header = header;
        ItemState = itemState;
    }

    public Graphics Graphics { get; }
    public Rectangle Bounds { get; }
    public ListViewItem Item { get; }
    public ListViewItem.ListViewSubItem SubItem { get; }
    public int ItemIndex { get; }
    public int ColumnIndex { get; }
    public ColumnHeader Header { get; }
    public ListViewItemStates ItemState { get; }
    public bool DrawDefault { get; set; }

    public void DrawBackground()
    {
        using var brush = new SolidBrush(SubItem.BackColor);
        Graphics.FillRectangle(brush, Bounds);
    }

    public void DrawFocusRectangle(Rectangle bounds)
    {
        if ((ItemState & ListViewItemStates.Focused) == 0) return;
        bounds.Inflate(-1, -1);
        ControlPaint.DrawFocusRectangle(Graphics, bounds, Item.ForeColor, Item.BackColor);
    }

    public void DrawText() => DrawText(DefaultFlags(Header));

    public void DrawText(TextFormatFlags flags) =>
        TextRenderer.DrawText(Graphics, SubItem.Text, SubItem.Font, Inset(Bounds, SubItem.Font), SubItem.ForeColor, flags);

    internal static TextFormatFlags DefaultFlags(ColumnHeader? header) =>
        TextFormatFlags.EndEllipsis | (header?.TextAlign switch
        {
            HorizontalAlignment.Right => TextFormatFlags.Right,
            HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
            _ => TextFormatFlags.Left
        });

    internal static Rectangle Inset(Rectangle bounds, Font? font)
    {
        int margin = Math.Min(Math.Max(0, bounds.Width / 2), TextRenderer.MeasureText(" ", font).Width);
        bounds.Inflate(-margin, 0);
        return bounds;
    }
}

public class DrawListViewColumnHeaderEventArgs : EventArgs
{
    public DrawListViewColumnHeaderEventArgs(Graphics graphics, Rectangle bounds, int columnIndex, ColumnHeader header,
        ListViewItemStates state, Color foreColor, Color backColor, Font? font)
    {
        Graphics = graphics;
        Bounds = bounds;
        ColumnIndex = columnIndex;
        Header = header;
        State = state;
        ForeColor = foreColor;
        BackColor = backColor;
        Font = font;
    }

    public Graphics Graphics { get; }
    public Rectangle Bounds { get; }
    public int ColumnIndex { get; }
    public ColumnHeader Header { get; }
    public ListViewItemStates State { get; }
    public Color ForeColor { get; }
    public Color BackColor { get; }
    public Font? Font { get; }
    public bool DrawDefault { get; set; }

    public void DrawBackground()
    {
        using var brush = new SolidBrush(BackColor);
        Graphics.FillRectangle(brush, Bounds);
        using var separator = new Pen(Theme.StripSeparator);
        Graphics.DrawLine(separator, Bounds.Right - 1, Bounds.Top, Bounds.Right - 1, Bounds.Bottom - 1);
    }

    public void DrawText() => DrawText(DrawListViewSubItemEventArgs.DefaultFlags(Header));

    public void DrawText(TextFormatFlags flags) =>
        TextRenderer.DrawText(Graphics, Header.Text, Font, DrawListViewSubItemEventArgs.Inset(Bounds, Font), ForeColor, flags);
}
