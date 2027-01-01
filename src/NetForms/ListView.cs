using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// The list control with four (five, counting Tile) faces. Items live in a single collection and
/// are placed by <see cref="PerformItemLayout"/> into content coordinates; the viewport scrolls
/// over that content, so every view shares the same hit-test, selection and keyboard code.
/// </summary>
[DefaultProperty(nameof(Items))]
[DefaultEvent(nameof(SelectedIndexChanged))]
[Docking(DockingBehavior.Ask)]
public partial class ListView : Control
{
    // Members WinForms hides from the designer on this control (Browsable(false)); checked against the real
    // WinForms by AttributeDiffTests.

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override ImageLayout BackgroundImageLayout
    {
        get => base.BackgroundImageLayout;
        set => base.BackgroundImageLayout = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageLayoutChanged
    {
        add => base.BackgroundImageLayoutChanged += value;
        remove => base.BackgroundImageLayoutChanged -= value;
    }

    private readonly ListViewItemCollection _items;
    private readonly ColumnHeaderCollection _columns;
    private readonly ListViewGroupCollection _groups;
    private readonly List<ListViewItem> _selection = new();

    // Layout, in content coordinates; index-parallel with _items.
    private readonly List<Rectangle> _layout = new();
    private readonly List<(ListViewGroup Group, Rectangle Bounds)> _groupBands = new();
    private readonly List<int> _order = new();
    private Size _content;
    private bool _layoutDirty = true;

    private ListViewItem? _focused;
    private ListViewItem? _anchor;
    private Point _scroll;
    private readonly ScrollBarCore _vscroll;
    private readonly ScrollBarCore _hscroll;
    private bool _vVisible;
    private bool _hVisible;
    private int _updateCount;

    private View _view = View.LargeIcon;
    private BorderStyle _borderStyle = BorderStyle.Fixed3D;
    private ColumnHeaderStyle _headerStyle = ColumnHeaderStyle.Clickable;
    private SortOrder _sorting = SortOrder.None;
    private bool _checkBoxes;
    private bool _gridLines;
    private bool _fullRowSelect;
    private bool _multiSelect = true;
    private bool _showGroups = true;
    private Size _tileSize = new Size(158, 40);
    private ImageList? _largeImages;
    private ImageList? _smallImages;
    private ImageList? _stateImages;
    private int _pressedColumn = -1;
    private int _hotColumn = -1;
    private TextBox? _editor;
    private ListViewItem? _editing;

    public ListView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.StandardClick | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        _items = new ListViewItemCollection(this);
        _columns = new ColumnHeaderCollection(this);
        _groups = new ListViewGroupCollection(this);
        _vscroll = new ScrollBarCore(this, vertical: true, (v, _) => ScrollTo(_scroll.X, v));
        _hscroll = new ScrollBarCore(this, vertical: false, (v, _) => ScrollTo(v, _scroll.Y));
    }

    public override Color BackColor
    {
        get => IsBackColorSet ? base.BackColor : SystemColors.Window;
        set => base.BackColor = value;
    }

    protected override Size DefaultSize => new Size(121, 97);

    // --- appearance ---------------------------------------------------------------------

    [Category("Appearance")]
    [Description("Selects one of five different views that items can be shown in.")]
    [DefaultValue(View.LargeIcon)]
    public View View
    {
        get => _view;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(View));
            if (_view == value) return;
            if (value == View.Tile && VirtualMode) throw new NotSupportedException("Tile view does not support virtual mode.");
            _view = value;
            _scroll = Point.Empty;
            InvalidateLayout();
        }
    }

    [Category("Appearance")]
    [Description("The border style of the control.")]
    [DefaultValue(BorderStyle.Fixed3D)]
    public BorderStyle BorderStyle
    {
        get => _borderStyle;
        set
        {
            if (_borderStyle == value) return;
            _borderStyle = value;
            InvalidateLayout();
        }
    }

    [Category("Behavior")]
    [Description("The style of the column headers in Details view.")]
    [DefaultValue(ColumnHeaderStyle.Clickable)]
    public ColumnHeaderStyle HeaderStyle
    {
        get => _headerStyle;
        set
        {
            if (_headerStyle == value) return;
            _headerStyle = value;
            InvalidateLayout();
        }
    }

    [Category("Appearance")]
    [Description("Indicates whether check boxes are displayed beside items.")]
    [DefaultValue(false)]
    public bool CheckBoxes
    {
        get => _checkBoxes;
        set
        {
            if (_checkBoxes == value) return;
            _checkBoxes = value;
            InvalidateLayout();
        }
    }

    [Category("Appearance")]
    [Description("Displays grid lines around items and SubItems. Only shown when in Details view.")]
    [DefaultValue(false)]
    public bool GridLines
    {
        get => _gridLines;
        set { _gridLines = value; Invalidate(); }
    }

    [Category("Appearance")]
    [Description("Indicates whether all SubItems are highlighted along with the item when selected.")]
    [DefaultValue(false)]
    public bool FullRowSelect
    {
        get => _fullRowSelect;
        set { _fullRowSelect = value; Invalidate(); }
    }

    [Category("Behavior")]
    [Description("Allows multiple items to be selected.")]
    [DefaultValue(true)]
    public bool MultiSelect
    {
        get => _multiSelect;
        set
        {
            _multiSelect = value;
            if (!value && SelectionCount > 1) SelectOnly(VirtualMode ? RetrieveItem(_virtualSelection.At(0)) : _selection[0]);
        }
    }

    /// <summary>False since .NET 5 (WinForms on .NET Framework defaulted to true); verified by the compat diff.</summary>
    [Category("Behavior")]
    [Description("Removes highlighting from the selected item when the control does not have focus.")]
    [DefaultValue(false)]
    public bool HideSelection { get; set; }

    [Category("Behavior")]
    [Description("Allows item labels to be edited in place by the user.")]
    [DefaultValue(false)]
    public bool LabelEdit { get; set; }

    [Category("Behavior")]
    [Description("Determines whether label text can wrap to a new line.")]
    [DefaultValue(true)]
    [Localizable(true)]
    public bool LabelWrap { get; set; } = true;

    [Category("Behavior")]
    [Description("Indicates whether the control will display scroll bars if it contains more items than can fit in the client area.")]
    [DefaultValue(true)]
    public bool Scrollable { get; set; } = true;

    [Category("Behavior")]
    [Description("Allows items to be selected by hovering over them with the mouse.")]
    [DefaultValue(false)]
    public bool HoverSelection
    {
        get => _hoverSelection;
        set
        {
            if (!value && HotTracking) throw new ArgumentException("Hot tracking requires hover selection.", nameof(value));
            _hoverSelection = value;
        }
    }

    [Category("Behavior")]
    [Description("Allows ListViewItems to display ToolTips.")]
    [DefaultValue(false)]
    public bool ShowItemToolTips { get; set; }

    [DefaultValue(true)]
    [Browsable(false)]
    public bool UseCompatibleStateImageBehavior { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether the system or the user paints items/SubItems.")]
    [DefaultValue(false)]
    public bool OwnerDraw { get; set; }

    [Category("Behavior")]
    [Description("Indicates how items are aligned within the ListView.")]
    [DefaultValue(ListViewAlignment.Top)]
    [Localizable(true)]
    public ListViewAlignment Alignment
    {
        get => _alignment;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ListViewAlignment));
            _alignment = value;
            _arrangeAlignment = null;
            InvalidateLayout();
        }
    }

    private ListViewAlignment _alignment = ListViewAlignment.Top;

    [Category("Behavior")]
    [Description("Indicates whether the control will display the items in group form.")]
    [DefaultValue(true)]
    public bool ShowGroups
    {
        get => _showGroups;
        set
        {
            if (_showGroups == value) return;
            _showGroups = value;
            InvalidateLayout();
        }
    }

    [Category("Appearance")]
    [Description("The size of the tile in Tile view.")]
    public Size TileSize
    {
        get => _tileSize;
        set
        {
            if (_tileSize == value) return;
            _tileSize = value;
            InvalidateLayout();
        }
    }

    internal bool ShouldSerializeTileSize() => _tileSize != new Size(158, 40);

    [Category("Behavior")]
    [Description("The ImageList control used by the ListView for images in Large Icon View.")]
    [DefaultValue(null)]
    public ImageList? LargeImageList
    {
        get => _largeImages;
        set { _largeImages = value; InvalidateLayout(); }
    }

    [Category("Behavior")]
    [Description("The ImageList control used by the ListView for images in all views except for the large icon view.")]
    [DefaultValue(null)]
    public ImageList? SmallImageList
    {
        get => _smallImages;
        set { _smallImages = value; InvalidateLayout(); }
    }

    [Category("Behavior")]
    [Description("The ImageList control used by the ListView for custom states.")]
    [DefaultValue(null)]
    public ImageList? StateImageList
    {
        get => _stateImages;
        set { _stateImages = value; InvalidateLayout(); }
    }

    [Category("Behavior")]
    [Description("Indicates the manner in which items are to be sorted.")]
    [DefaultValue(SortOrder.None)]
    public SortOrder Sorting
    {
        get => _sorting;
        set
        {
            if (_sorting == value) return;
            _sorting = value;
            if (!VirtualMode) Sort();
        }
    }

    [Category("Behavior")]
    [Description("The sorting comparer for this view.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IComparer? ListViewItemSorter { get; set; }

    // --- collections ----------------------------------------------------------------------

    [Category("Behavior")]
    [Description("The items in the ListView.")]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public ListViewItemCollection Items => _items;

    [Category("Behavior")]
    [Description("The columns shown in Details view.")]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public ColumnHeaderCollection Columns => _columns;

    [Category("Behavior")]
    [Description("The groups in the ListView.")]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public ListViewGroupCollection Groups => _groups;

    [Category("Appearance")]
    [Description("A collection of items that are currently selected in the ListView.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SelectedListViewItemCollection SelectedItems => field ??= new SelectedListViewItemCollection(this);

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SelectedIndexCollection SelectedIndices => field ??= new SelectedIndexCollection(this);

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CheckedListViewItemCollection CheckedItems => field ??= new CheckedListViewItemCollection(this);

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CheckedIndexCollection CheckedIndices => field ??= new CheckedIndexCollection(this);

    internal IReadOnlyList<ListViewItem> SelectionCore => _selection;

    [Category("Appearance")]
    [Description("The ListView item that currently has the user focus.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ListViewItem? FocusedItem
    {
        get => _focused;
        set => SetFocusedItem(value);
    }

    [Category("Appearance")]
    [Description("The first item that is visible to the user.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ListViewItem? TopItem
    {
        get
        {
            if (_view is not (View.Details or View.List)) throw new InvalidOperationException("TopItem requires Details or List view.");
            EnsureLayout();
            if (VirtualMode)
            {
                var (first, last) = VirtualViewport();
                return first <= last ? RetrieveItem(first) : null;
            }
            var area = ItemsRectangle;
            foreach (int index in _order)
            {
                if (ContentToClient(_layout[index]).Bottom > area.Top) return _items[index];
            }
            return _items.Count > 0 ? _items[0] : null;
        }
        set
        {
            if (_view is not (View.Details or View.List)) throw new InvalidOperationException("TopItem requires Details or List view.");
            if (value?.ListView != this || (uint)value.Index >= (uint)_items.Count) return;
            EnsureLayout();
            var target = ItemLayout(value.Index);
            if (_view == View.Details) ScrollTo(_scroll.X, target.Top);
            else ScrollTo(target.Left, _scroll.Y);
        }
    }

    // --- events ------------------------------------------------------------------------------

    [Category("Behavior")]
    [Description("Occurs whenever the 'SelectedIndex' property for this ListView changes.")]
    public event EventHandler? SelectedIndexChanged;

    [Category("Behavior")]
    [Description("Event raised when the selection state of an item has changed.")]
    public event ListViewItemSelectionChangedEventHandler? ItemSelectionChanged;

    [Category("Action")]
    [Description("Occurs when a column header is clicked.")]
    public event ColumnClickEventHandler? ColumnClick;

    [Category("Behavior")]
    [Description("Indicates that an item is about to have its checked state changed. The value is not updated until after the event occurs.")]
    public event ItemCheckEventHandler? ItemCheck;

    [Category("Behavior")]
    [Description("Event raised when the checked property of a ListView item changes.")]
    public event ItemCheckedEventHandler? ItemChecked;

    [Category("Action")]
    [Description("Occurs when an item is activated.")]
    public event EventHandler? ItemActivate;

    [Category("Behavior")]
    [Description("Occurs when the text of an item is about to be edited by the user.")]
    public event LabelEditEventHandler? BeforeLabelEdit;

    [Category("Behavior")]
    [Description("Occurs when the text of an item has been edited by the user.")]
    public event LabelEditEventHandler? AfterLabelEdit;

    [Category("Behavior")]
    [Description("Occurs in owner-draw mode, when an item needs to be drawn.")]
    public event DrawListViewItemEventHandler? DrawItem;

    [Category("Behavior")]
    [Description("Occurs in owner-draw mode, when a SubItem (Details view only) needs to be drawn.")]
    public event DrawListViewSubItemEventHandler? DrawSubItem;

    [Category("Behavior")]
    [Description("Occurs in owner draw mode, when a column header needs to be drawn.")]
    public event DrawListViewColumnHeaderEventHandler? DrawColumnHeader;

    protected virtual void OnSelectedIndexChanged(EventArgs e) => SelectedIndexChanged?.Invoke(this, e);
    protected virtual void OnItemSelectionChanged(ListViewItemSelectionChangedEventArgs e) => ItemSelectionChanged?.Invoke(this, e);
    protected virtual void OnColumnClick(ColumnClickEventArgs e) => ColumnClick?.Invoke(this, e);
    protected virtual void OnItemCheck(ItemCheckEventArgs ice) => ItemCheck?.Invoke(this, ice);
    protected virtual void OnItemChecked(ItemCheckedEventArgs e) => ItemChecked?.Invoke(this, e);
    protected virtual void OnItemActivate(EventArgs e) => ItemActivate?.Invoke(this, e);

    [Category("Action")]
    [Description("Occurs when the user begins dragging an item.")]
    public event ItemDragEventHandler? ItemDrag;

    [Category("Action")]
    [Description("Occurs when the mouse hovers over an item.")]
    public event ListViewItemMouseHoverEventHandler? ItemMouseHover;

    protected virtual void OnItemDrag(ItemDragEventArgs e) => ItemDrag?.Invoke(this, e);

    protected virtual void OnItemMouseHover(ListViewItemMouseHoverEventArgs e) => ItemMouseHover?.Invoke(this, e);

    /// <summary>A button pressed on an item, until released or turned into a drag.</summary>
    private sealed class DragPress(ListViewItem item, MouseButtons button, Point at)
    {
        public ListViewItem Item { get; } = item;
        public MouseButtons Button { get; } = button;
        public Point At { get; } = at;
        public bool SelectOnRelease { get; set; }
        public bool WasSelected { get; } = item.Selected;
    }

    private DragPress? _dragPress;
    private ListViewItem? _hoverCandidate;
    private ListViewItem? _lastHoverItem;
    private Timer? _hoverTimer;

    private Timer CreateHoverTimer()
    {
        var timer = new Timer { Interval = SystemInformation.MouseHoverTime };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            OnHoverElapsed();
        };
        return timer;
    }

    /// <summary>The pointer rested: ItemMouseHover for a new item, MouseHover over empty space (WM_MOUSEHOVER).</summary>
    internal void OnHoverElapsed()
    {
        var item = _hoverCandidate;
        if (item != null)
        {
            if (item == _lastHoverItem) return;
            _lastHoverItem = item;
            OnItemMouseHover(new ListViewItemMouseHoverEventArgs(item));
        }
        else
        {
            _lastHoverItem = null;
            OnMouseHover(EventArgs.Empty);
        }
    }
    protected virtual void OnBeforeLabelEdit(LabelEditEventArgs e) => BeforeLabelEdit?.Invoke(this, e);
    protected virtual void OnAfterLabelEdit(LabelEditEventArgs e) => AfterLabelEdit?.Invoke(this, e);
    protected virtual void OnDrawItem(DrawListViewItemEventArgs e) => DrawItem?.Invoke(this, e);
    protected virtual void OnDrawSubItem(DrawListViewSubItemEventArgs e) => DrawSubItem?.Invoke(this, e);
    protected virtual void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e) => DrawColumnHeader?.Invoke(this, e);

    // --- bulk updates --------------------------------------------------------------------------

    public void BeginUpdate() => _updateCount++;

    public void EndUpdate()
    {
        if (_updateCount > 0) _updateCount--;
        if (_updateCount == 0) InvalidateLayout();
    }

    internal void ItemsChanged()
    {
        _selection.RemoveAll(i => i.ListView != this);
        if (_focused != null && _focused.ListView != this) _focused = null;
        InvalidateLayout();
    }

    internal void ColumnsChanged()
    {
        int x = 0;
        foreach (var column in _columns.DisplayOrder)
        {
            column.DisplayOffset = x;
            x += column.Width;
        }
        InvalidateLayout();
    }

    private void InvalidateLayout()
    {
        _layoutDirty = true;
        if (_updateCount == 0)
        {
            PerformItemLayout();
            Invalidate();
        }
    }

    // --- geometry -------------------------------------------------------------------------------

    private int BorderSize => _borderStyle switch { BorderStyle.None => 0, BorderStyle.FixedSingle => 1, _ => 2 };

    private Rectangle InnerRectangle
    {
        get
        {
            int b = BorderSize;
            return new Rectangle(b, b, Math.Max(0, Width - 2 * b), Math.Max(0, Height - 2 * b));
        }
    }

    /// <summary>The inner rectangle minus whichever scroll bars are showing.</summary>
    private Rectangle ViewportRectangle
    {
        get
        {
            var r = InnerRectangle;
            if (_vVisible) r.Width = Math.Max(0, r.Width - ScrollBarCore.Thickness);
            if (_hVisible) r.Height = Math.Max(0, r.Height - ScrollBarCore.Thickness);
            return r;
        }
    }

    internal int HeaderHeight => _view == View.Details && _headerStyle != ColumnHeaderStyle.None ? Font.Height + 6 : 0;

    private Rectangle HeaderRectangle
    {
        get
        {
            var v = ViewportRectangle;
            return new Rectangle(v.X, v.Y, v.Width, HeaderHeight);
        }
    }

    /// <summary>Where items are drawn: the viewport below the column header.</summary>
    private Rectangle ItemsRectangle
    {
        get
        {
            var v = ViewportRectangle;
            int h = HeaderHeight;
            return new Rectangle(v.X, v.Y + h, v.Width, Math.Max(0, v.Height - h));
        }
    }

    internal int RowHeight
    {
        get
        {
            int image = _view == View.Details || _view == View.SmallIcon || _view == View.List ? _smallImages?.ImageSize.Height ?? 0 : 0;
            int state = _checkBoxes ? 16 : 0;
            return Math.Max(Font.Height + 2, Math.Max(image, state) + 2);
        }
    }

    private Size LargeIconSize => _largeImages?.ImageSize ?? new Size(32, 32);

    private Size SmallIconSize => _smallImages?.ImageSize ?? Size.Empty;

    private int CheckWidth => _checkBoxes ? 16 + 2 : 0;

    private Rectangle ContentToClient(Rectangle r)
    {
        var area = ItemsRectangle;
        int x = _view == View.Details && MirroredColumns ? area.Right - r.Right + _scroll.X : r.X + area.X - _scroll.X;
        return new Rectangle(x, r.Y + area.Y - _scroll.Y, r.Width, r.Height);
    }

    private Point ClientToContent(Point p)
    {
        var area = ItemsRectangle;
        return new Point(p.X - area.X + _scroll.X, p.Y - area.Y + _scroll.Y);
    }

    // --- layout ------------------------------------------------------------------------------------

    internal void EnsureLayout()
    {
        if (_layoutDirty) PerformItemLayout();
    }

    /// <summary>Places every item in content coordinates for the current <see cref="View"/>.</summary>
    private void PerformItemLayout()
    {
        _layoutDirty = false;
        _layout.Clear();
        _groupBands.Clear();
        _groupFooters.Clear();
        _sections.Clear();
        _order.Clear();
        if (VirtualMode)
        {
            LayoutVirtualItems();
            bool v = _vVisible, h = _hVisible;
            UpdateScrollBars();
            if (v != _vVisible || h != _hVisible)
            {
                LayoutVirtualItems();
                UpdateScrollBars();
            }
            return;
        }
        for (int i = 0; i < _items.Count; i++) _layout.Add(Rectangle.Empty);

        BuildDisplayOrder();

        var viewport = ViewportRectangle;
        int usableWidth = Math.Max(1, viewport.Width);
        int usableHeight = Math.Max(1, viewport.Height - HeaderHeight);

        _content = _view switch
        {
            View.Details => LayoutDetails(),
            View.List => LayoutList(usableHeight),
            View.SmallIcon => LayoutGrid(SmallCellSize(), usableWidth),
            View.Tile => LayoutGrid(_tileSize, usableWidth),
            _ => LayoutGrid(LargeCellSize(), usableWidth),
        };

        UpdateScrollBars();
    }

    private Size LargeCellSize()
    {
        var icon = LargeIconSize;
        int width = Math.Max(icon.Width + 16, 76);
        int height = icon.Height + Font.Height * (LabelWrap ? 2 : 1) + 8;
        return new Size(width, height);
    }

    private Size SmallCellSize()
    {
        if (VirtualMode) return new Size(Math.Max(100, CheckWidth + SmallIconSize.Width + Font.Height * 8), RowHeight);
        int textWidth = 0;
        foreach (ListViewItem item in _items)
        {
            textWidth = Math.Max(textWidth, TextRenderer.MeasureText(item.Text, item.Font).Width);
        }
        int width = CheckWidth + SmallIconSize.Width + textWidth + 8;
        return new Size(Math.Max(width, 40), RowHeight);
    }

    private Size LayoutDetails()
    {
        int totalWidth = 0;
        foreach (ColumnHeader column in _columns) totalWidth += column.Width;

        int rowHeight = RowHeight;
        int y = 0;
        foreach (var (group, start, count) in _sections)
        {
            int width = Math.Max(totalWidth, ItemsRectangle.Width);
            y = AddGroupHeader(group, width, y);
            for (int i = start; i < start + count; i++)
            {
                _layout[_order[i]] = new Rectangle(0, y, Math.Max(totalWidth, 1), rowHeight);
                y += rowHeight;
            }
            y = AddGroupFooter(group, width, y);
        }
        return new Size(totalWidth, y);
    }

    private Size LayoutList(int usableHeight)
    {
        var cell = SmallCellSize();
        int rows = Math.Max(1, usableHeight / Math.Max(1, cell.Height));
        int columns = 0;
        for (int n = 0; n < _order.Count; n++)
        {
            int column = n / rows;
            int row = n % rows;
            _layout[_order[n]] = new Rectangle(column * cell.Width, row * cell.Height, cell.Width, cell.Height);
            columns = Math.Max(columns, column + 1);
        }
        return new Size(columns * cell.Width, Math.Min(_order.Count, rows) * cell.Height);
    }

    private Size LayoutGrid(Size cell, int usableWidth)
    {
        bool vertical = (_arrangeAlignment ?? Alignment) == ListViewAlignment.Left && _view != View.Tile;
        int stride = vertical ? Math.Max(1, ItemsRectangle.Height / cell.Height) : Math.Max(1, usableWidth / cell.Width);
        int y = 0, right = 0, bottom = 0;
        foreach (var (group, start, count) in _sections)
        {
            int width = Math.Max(usableWidth, cell.Width);
            y = AddGroupHeader(group, width, y);
            for (int n = 0; n < count; n++)
            {
                int index = _order[start + n];
                int column = vertical ? n / stride : n % stride;
                int row = vertical ? n % stride : n / stride;
                var position = new Point(column * cell.Width, y + row * cell.Height);
                if (!AutoArrange && _view != View.Tile && _items[index].CustomPosition is { } custom) position = custom;
                var bounds = new Rectangle(position, cell);
                _layout[index] = bounds;
                right = Math.Max(right, bounds.Right);
                bottom = Math.Max(bottom, bounds.Bottom);
            }
            y = AddGroupFooter(group, width, Math.Max(y, bottom));
        }
        return new Size(right, y);
    }

    private void UpdateScrollBars()
    {
        if (!Scrollable)
        {
            _vVisible = _hVisible = false;
            return;
        }

        var inner = InnerRectangle;
        int header = HeaderHeight;
        bool v = _content.Height > inner.Height - header;
        bool h = _content.Width > inner.Width - (v ? ScrollBarCore.Thickness : 0);
        if (h && !v) v = _content.Height > inner.Height - header - ScrollBarCore.Thickness;
        _vVisible = v;
        _hVisible = h;

        var viewport = ViewportRectangle;
        int pageHeight = Math.Max(1, viewport.Height - header);
        _vscroll.Minimum = 0;
        _vscroll.Maximum = Math.Max(0, _content.Height - 1);
        _vscroll.LargeChange = pageHeight;
        _vscroll.SmallChange = Math.Max(1, RowHeight);
        _vscroll.Bounds = new Rectangle(inner.Right - ScrollBarCore.Thickness, inner.Y, ScrollBarCore.Thickness, Math.Max(0, viewport.Height));
        _vscroll.Enabled = Enabled;

        _hscroll.Minimum = 0;
        _hscroll.Maximum = Math.Max(0, _content.Width - 1);
        _hscroll.LargeChange = Math.Max(1, viewport.Width);
        _hscroll.SmallChange = Math.Max(1, RowHeight);
        _hscroll.Bounds = new Rectangle(inner.X, inner.Bottom - ScrollBarCore.Thickness, Math.Max(0, viewport.Width), ScrollBarCore.Thickness);
        _hscroll.Enabled = Enabled;

        int maxX = Math.Max(0, _content.Width - viewport.Width);
        int maxY = Math.Max(0, _content.Height - pageHeight);
        _scroll = new Point(Math.Clamp(_scroll.X, 0, maxX), Math.Clamp(_scroll.Y, 0, maxY));
        _vscroll.Value = _scroll.Y;
        _hscroll.Value = _scroll.X;
    }

    private void ScrollTo(int x, int y)
    {
        var viewport = ViewportRectangle;
        int maxX = Math.Max(0, _content.Width - viewport.Width);
        int maxY = Math.Max(0, _content.Height - Math.Max(1, viewport.Height - HeaderHeight));
        var next = new Point(Math.Clamp(x, 0, maxX), Math.Clamp(y, 0, maxY));
        if (next == _scroll) return;
        _scroll = next;
        _vscroll.Value = next.Y;
        _hscroll.Value = next.X;
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        InvalidateLayout();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        InvalidateLayout();
    }

    // --- item geometry and hit-testing ------------------------------------------------------------

    internal Point GetItemPosition(int index)
    {
        EnsureLayout();
        return (uint)index < (uint)_items.Count ? ItemLayout(index).Location : new Point(-1, -1);
    }

    public Rectangle GetItemRect(int index) => GetItemRect(index, ItemBoundsPortion.Entire);

    public Rectangle GetItemRect(int index, ItemBoundsPortion portion)
    {
        if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        EnsureLayout();
        var layout = ItemLayout(index);
        if (layout.IsEmpty) return Rectangle.Empty;
        var bounds = ContentToClient(layout);
        return portion switch
        {
            ItemBoundsPortion.Icon => IconRect(bounds),
            ItemBoundsPortion.Label => LabelRect(index, bounds),
            _ => bounds,
        };
    }

    private Rectangle IconRect(Rectangle bounds)
    {
        if (_view is View.LargeIcon or View.Tile)
        {
            var icon = LargeIconSize;
            return _view == View.Tile
                ? new Rectangle(bounds.X + 2, bounds.Y + (bounds.Height - icon.Height) / 2, icon.Width, icon.Height)
                : new Rectangle(bounds.X + (bounds.Width - icon.Width) / 2, bounds.Y + 4, icon.Width, icon.Height);
        }
        var small = SmallIconSize;
        bounds = PrimaryBounds(bounds);
        int x = MirroredColumns ? bounds.Right - CheckWidth - small.Width : bounds.X + CheckWidth;
        return new Rectangle(x, bounds.Y + (bounds.Height - small.Height) / 2, small.Width, small.Height);
    }

    private Rectangle LabelRect(int index, Rectangle bounds)
    {
        if (_view is View.LargeIcon)
        {
            int top = bounds.Y + 4 + LargeIconSize.Height + 2;
            return new Rectangle(bounds.X + 1, top, bounds.Width - 2, Math.Max(0, bounds.Bottom - top));
        }
        if (_view == View.Tile) return TileText(index, bounds).Block;
        bounds = PrimaryBounds(bounds);
        int offset = CheckWidth + SmallIconSize.Width + (SmallIconSize.Width > 0 ? 2 : 0);
        int x = MirroredColumns ? bounds.X : bounds.X + offset;
        return new Rectangle(x, bounds.Y, Math.Max(0, bounds.Width - offset), bounds.Height);
    }

    /// <summary>
    /// The text block of a Tile item: the label on the first line and one line per sub-item after
    /// it (at most one per column), centred beside the icon - the way WinForms stacks tile text.
    /// </summary>
    private (Rectangle Block, int LineHeight, int Lines) TileText(int index, Rectangle bounds)
    {
        var item = _items[index];
        int lineHeight = Math.Max(1, item.Font.Height);
        int wanted = Math.Max(1, Math.Min(item.SubItems.Count, Math.Max(1, _columns.Count)));
        int lines = Math.Max(1, Math.Min(wanted, bounds.Height / lineHeight));
        int left = bounds.X + 2 + LargeIconSize.Width + 4;
        int top = bounds.Y + Math.Max(0, (bounds.Height - lines * lineHeight) / 2);
        return (new Rectangle(left, top, Math.Max(0, bounds.Right - left - 2), lines * lineHeight), lineHeight, lines);
    }

    private Rectangle CheckRect(Rectangle bounds)
    {
        bounds = PrimaryBounds(bounds);
        return new Rectangle(MirroredColumns ? bounds.Right - 15 : bounds.X + 2, bounds.Y + (bounds.Height - 13) / 2, 13, 13);
    }

    public ListViewItem? GetItemAt(int x, int y)
    {
        EnsureLayout();
        if (!ItemsRectangle.Contains(x, y)) return null;
        var point = new Point(x, y);
        if (VirtualMode)
        {
            int index = VirtualIndexAt(point);
            return index < 0 ? null : RetrieveItem(index);
        }
        foreach (int index in _order)
        {
            if (ContentToClient(_layout[index]).Contains(point)) return _items[index];
        }
        return null;
    }

    public new ListViewHitTestInfo HitTest(Point point) => HitTest(point.X, point.Y);

    public ListViewHitTestInfo HitTest(int x, int y)
    {
        var item = GetItemAt(x, y);
        if (item == null) return new ListViewHitTestInfo(null, null, ListViewHitTestLocations.None);

        var bounds = GetItemRect(item.Index);
        var location = ListViewHitTestLocations.None;
        if (_checkBoxes && CheckRect(bounds).Contains(x, y)) location = ListViewHitTestLocations.StateImage;
        else if (IconRect(bounds).Contains(x, y) && IconRect(bounds).Width > 0) location = ListViewHitTestLocations.Image;
        else location = ListViewHitTestLocations.Label;

        int column = _view == View.Details ? ColumnAtX(x) : 0;
        var subItem = (uint)column < (uint)item.SubItems.Count ? item.SubItems[column] : null;

        return new ListViewHitTestInfo(item, subItem, location);
    }

    public ListViewItem? FindItemWithText(string text) => _items.Count == 0 ? null : FindItemWithText(text, true, 0, true);

    public ListViewItem? FindItemWithText(string text, bool includeSubItemsInSearch, int startIndex) =>
        FindItemWithText(text, includeSubItemsInSearch, startIndex, true);

    public ListViewItem? FindItemWithText(string text, bool includeSubItemsInSearch, int startIndex, bool isPrefixSearch)
    {
        if ((uint)startIndex >= (uint)_items.Count) throw new ArgumentOutOfRangeException(nameof(startIndex));
        if (VirtualMode) return SearchVirtual(new SearchForVirtualItemEventArgs(true, isPrefixSearch, includeSubItemsInSearch,
            text, Point.Empty, SearchDirectionHint.Down, startIndex));
        if (string.IsNullOrEmpty(text)) return null;
        for (int i = startIndex; i < _items.Count; i++)
        {
            var item = _items[i];
            if (Matches(item.Text)) return item;
            if (!includeSubItemsInSearch) continue;
            for (int s = 1; s < item.SubItems.Count; s++)
            {
                if (Matches(item.SubItems[s].Text)) return item;
            }
        }
        return null;

        bool Matches(string candidate) => isPrefixSearch
            ? candidate.StartsWith(text, StringComparison.CurrentCultureIgnoreCase)
            : string.Equals(candidate, text, StringComparison.CurrentCultureIgnoreCase);
    }

    public void EnsureVisible(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        EnsureLayout();
        var target = ItemLayout(index);
        var area = ItemsRectangle;
        int x = _scroll.X, y = _scroll.Y;
        if (target.Bottom > y + area.Height) y = target.Bottom - area.Height;
        if (target.Top < y) y = target.Top;
        if (target.Right > x + area.Width) x = target.Right - area.Width;
        if (target.Left < x) x = target.Left;
        ScrollTo(x, y);
    }

    public void Clear()
    {
        _items.Clear();
        _columns.Clear();
    }

    /// <summary>The width a column needs for its header text, its content, or the wider of the two.</summary>
    internal int MeasureColumnWidth(ColumnHeader column, ColumnHeaderAutoResizeStyle style)
    {
        int index = _columns.IndexOf(column);
        if (index < 0) return column.Width;
        int width = 0;
        if (style != ColumnHeaderAutoResizeStyle.ColumnContent)
        {
            width = TextRenderer.MeasureText(column.Text, Font).Width + 12;
        }
        if (style != ColumnHeaderAutoResizeStyle.HeaderSize)
        {
            int start = 0, end = _items.Count - 1;
            if (VirtualMode)
            {
                EnsureLayout();
                (start, end) = VirtualViewport();
            }
            for (int i = start; i <= end; i++)
            {
                var item = _items[i];
                if (index >= item.SubItems.Count) continue;
                int cell = TextRenderer.MeasureText(item.SubItems[index].Text, item.SubItems[index].Font).Width + 8;
                if (index == 0) cell += CheckWidth + SmallIconSize.Width;
                width = Math.Max(width, cell);
            }
        }
        return Math.Max(width, 12);
    }

    public void AutoResizeColumn(int columnIndex, ColumnHeaderAutoResizeStyle headerAutoResize) =>
        _columns[columnIndex].AutoResize(headerAutoResize);

    public void AutoResizeColumns(ColumnHeaderAutoResizeStyle headerAutoResize)
    {
        BeginUpdate();
        foreach (ColumnHeader column in _columns) column.AutoResize(headerAutoResize);
        EndUpdate();
    }

    // --- selection and checking ----------------------------------------------------------------

    internal bool IsItemSelected(ListViewItem item) =>
        VirtualMode ? _virtualSelection.Contains(item.Index) : _selection.Contains(item);

    internal void SetItemSelected(ListViewItem item, bool selected)
    {
        if (VirtualMode)
        {
            SelectVirtualItem(item, selected, selected && !_multiSelect);
            return;
        }
        if (selected == _selection.Contains(item)) return;
        if (selected)
        {
            if (!_multiSelect) _selection.Clear();
            _selection.Add(item);
        }
        else
        {
            _selection.Remove(item);
        }
        OnItemSelectionChanged(new ListViewItemSelectionChangedEventArgs(item, item.Index, selected));
        OnSelectedIndexChanged(EventArgs.Empty);
        Invalidate();
    }

    private void SelectOnly(ListViewItem item)
    {
        if (VirtualMode)
        {
            SelectVirtualItem(item, true, true);
            return;
        }
        bool changed = _selection.Count != 1 || _selection[0] != item;
        var previous = _selection.ToArray();
        _selection.Clear();
        _selection.Add(item);
        if (changed)
        {
            foreach (var old in previous)
            {
                if (old != item) OnItemSelectionChanged(new ListViewItemSelectionChangedEventArgs(old, old.Index, false));
            }
            OnItemSelectionChanged(new ListViewItemSelectionChangedEventArgs(item, item.Index, true));
            OnSelectedIndexChanged(EventArgs.Empty);
        }
        Invalidate();
    }

    private void SelectRange(ListViewItem from, ListViewItem to)
    {
        EnsureLayout();
        if (VirtualMode)
        {
            SelectVirtualRange(from.Index, to.Index);
            return;
        }
        int a = _order.IndexOf(from.Index);
        int b = _order.IndexOf(to.Index);
        if (a < 0 || b < 0) return;
        if (a > b) (a, b) = (b, a);
        _selection.Clear();
        for (int n = a; n <= b; n++) _selection.Add(_items[_order[n]]);
        OnSelectedIndexChanged(EventArgs.Empty);
        Invalidate();
    }

    internal void SetFocusedItem(ListViewItem? item)
    {
        if (_focused == item) return;
        _focused = item;
        Invalidate();
    }

    internal void SetItemChecked(ListViewItem item, bool value)
    {
        var e = new ItemCheckEventArgs(item.Index, value ? CheckState.Checked : CheckState.Unchecked,
            item.Checked ? CheckState.Checked : CheckState.Unchecked);
        OnItemCheck(e);
        bool result = e.NewValue != CheckState.Unchecked;
        if (result == item.Checked) return;
        item.SetCheckedCore(result);
        OnItemChecked(new ItemCheckedEventArgs(item));
        Invalidate();
    }

    public void Sort()
    {
        if (VirtualMode) throw new InvalidOperationException("In virtual mode the data source determines item order.");
        if (_items.Count == 0) return;
        var comparer = ListViewItemSorter;
        if (comparer == null)
        {
            if (_sorting == SortOrder.None) return;
            comparer = new TextComparer(_sorting);
        }
        _items.SortCore(comparer);
        InvalidateLayout();
    }

    private sealed class TextComparer : IComparer
    {
        private readonly SortOrder _order;

        public TextComparer(SortOrder order) => _order = order;

        public int Compare(object? x, object? y)
        {
            int result = string.Compare(((ListViewItem)x!).Text, ((ListViewItem)y!).Text, StringComparison.CurrentCulture);
            return _order == SortOrder.Descending ? -result : result;
        }
    }

    // --- label editing ------------------------------------------------------------------------

    internal void BeginLabelEdit(ListViewItem item)
    {
        if (!LabelEdit || item.ListView != this) return;
        var e = new LabelEditEventArgs(item.Index);
        OnBeforeLabelEdit(e);
        if (e.CancelEdit) return;

        EnsureVisible(item.Index);
        var bounds = GetItemRect(item.Index, ItemBoundsPortion.Label);
        _editing = item;
        _editor ??= CreateEditor();
        _editor.Bounds = new Rectangle(bounds.X, bounds.Y, Math.Max(40, bounds.Width), Math.Max(_editor.PreferredHeight, bounds.Height));
        _editor.Text = item.Text;
        _editor.Visible = true;
        _editor.Focus();
        _editor.SelectAll();
    }

    private TextBox CreateEditor()
    {
        var editor = new TextBox { BorderStyle = BorderStyle.FixedSingle, Visible = false };
        editor.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Return) { EndLabelEdit(commit: true); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape) { EndLabelEdit(commit: false); e.Handled = true; }
        };
        editor.LostFocus += (_, _) => EndLabelEdit(commit: true);
        Controls.Add(editor);
        return editor;
    }

    private void EndLabelEdit(bool commit)
    {
        if (_editing == null || _editor == null) return;
        var item = _editing;
        _editing = null;
        string text = _editor.Text;
        _editor.Visible = false;

        var e = new LabelEditEventArgs(item.Index, commit ? text : null);
        OnAfterLabelEdit(e);
        if (commit && !e.CancelEdit) item.Text = text;
        if (CanFocus) Focus();
    }

    // --- input ------------------------------------------------------------------------------------

    internal override bool IsOverlayPoint(Point p) =>
        (_vVisible && _vscroll.Bounds.Contains(p)) || (_hVisible && _hscroll.Bounds.Contains(p));

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) switch
    {
        Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown => true,
        _ => base.IsInputKey(keyData),
    };

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (CanFocus) Focus();

        if (e.Button == MouseButtons.Left)
        {
            if (_vVisible && _vscroll.Bounds.Contains(e.Location)) { _vscroll.MouseDown(e.Location); base.OnMouseDown(e); return; }
            if (_hVisible && _hscroll.Bounds.Contains(e.Location)) { _hscroll.MouseDown(e.Location); base.OnMouseDown(e); return; }

            if (HandleGroupClick(e.Location)) { base.OnMouseDown(e); return; }
            if (BeginColumnResize(e.Location)) { base.OnMouseDown(e); return; }
            int column = ColumnFromPoint(e.Location);
            if (column >= 0)
            {
                _pressedColumn = column;
                Invalidate(HeaderRectangle);
                base.OnMouseDown(e);
                return;
            }
        }

        var item = GetItemAt(e.X, e.Y);
        if (item != null && e.Button == MouseButtons.Left)
        {
            if (_checkBoxes && CheckRect(GetItemRect(item.Index)).Contains(e.Location))
            {
                SetItemChecked(item, !item.Checked);
                base.OnMouseDown(e);
                return;
            }

            bool control = (ModifierKeys & Keys.Control) != 0;
            bool shift = (ModifierKeys & Keys.Shift) != 0;
            _dragPress = new DragPress(item, e.Button, e.Location);
            if (_multiSelect && shift && _anchor != null) SelectRange(_anchor, item);
            else if (_multiSelect && control) { SetItemSelected(item, !item.Selected); _anchor = item; }
            // A press on one of several selected items keeps them all, so they can be dragged together; the
            // release without a drag then selects just this one (the native list view does the same).
            else if (item.Selected && SelectionCount > 1) { _dragPress.SelectOnRelease = true; _anchor = item; }
            else { SelectOnly(item); _anchor = item; }
            SetFocusedItem(item);
        }
        else if (item != null && e.Button == MouseButtons.Right)
        {
            if (!item.Selected) SelectOnly(item);
            SetFocusedItem(item);
            _dragPress = new DragPress(item, e.Button, e.Location);
        }
        else if (item == null && e.Button == MouseButtons.Left) ClearItemSelection();
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool left = (e.Button & MouseButtons.Left) != 0;
        if (left && _resizingColumn != null)
        {
            ResizeColumnAt(e.X);
            base.OnMouseMove(e);
            return;
        }
        if (_vVisible) _vscroll.MouseMove(e.Location, left);
        if (_hVisible) _hscroll.MouseMove(e.Location, left);

        int column = ColumnFromPoint(e.Location);
        if (column != _hotColumn)
        {
            _hotColumn = column;
            if (HeaderHeight > 0) Invalidate(HeaderRectangle);
        }
        if (HoverSelection)
        {
            var item = GetItemAt(e.X, e.Y);
            if (item != null && !item.Selected) SelectOnly(item);
        }

        if (_dragPress is { } press && (e.Button & press.Button) != 0)
        {
            var drag = SystemInformation.DragSize;
            if (Math.Abs(e.X - press.At.X) > drag.Width / 2 || Math.Abs(e.Y - press.At.Y) > drag.Height / 2)
            {
                _dragPress = null;
                // LVN_BEGINDRAG / LVN_BEGINRDRAG: the item under the press; the handler usually drags SelectedItems.
                OnItemDrag(new ItemDragEventArgs(press.Button, press.Item));
            }
        }

        var hovered = GetItemAt(e.X, e.Y);
        if (hovered != _hoverCandidate)
        {
            _hoverCandidate = hovered;
            _hoverTimer ??= CreateHoverTimer();
            _hoverTimer.Stop();
            _hoverTimer.Start();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_dragPress is { } press && press.Button == e.Button)
        {
            _dragPress = null;
            if (press.SelectOnRelease && press.Item.ListView == this) SelectOnly(press.Item);
            if (e.Button == MouseButtons.Left && (Activation == ItemActivation.OneClick ||
                Activation == ItemActivation.TwoClick && press.WasSelected) && GetItemAt(e.X, e.Y)?.Index == press.Item.Index)
                OnItemActivate(EventArgs.Empty);
        }
        if (e.Button == MouseButtons.Left)
        {
            if (_resizingColumn != null)
            {
                _resizingColumn = null;
                Capture = false;
            }
            if (_vVisible) _vscroll.MouseUp(e.Location);
            if (_hVisible) _hscroll.MouseUp(e.Location);

            if (_pressedColumn >= 0)
            {
                int column = ColumnFromPoint(e.Location);
                int pressed = _pressedColumn;
                _pressedColumn = -1;
                Invalidate(HeaderRectangle);
                if (column != pressed) ReorderColumn(pressed, column);
                else if (_headerStyle == ColumnHeaderStyle.Clickable)
                {
                    OnColumnClick(new ColumnClickEventArgs(pressed));
                }
            }
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _vscroll.MouseLeave();
        _hscroll.MouseLeave();
        _hoverTimer?.Stop();
        _hoverCandidate = null;
        _lastHoverItem = null;
        if (_hotColumn != -1)
        {
            _hotColumn = -1;
            if (HeaderHeight > 0) Invalidate(HeaderRectangle);
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int notches = e.Delta / 120;
        if (notches == 0) notches = Math.Sign(e.Delta);
        if (_vVisible) ScrollTo(_scroll.X, _scroll.Y - notches * RowHeight * 3);
        else if (_hVisible) ScrollTo(_scroll.X - notches * RowHeight * 3, _scroll.Y);
        base.OnMouseWheel(e);
    }

    protected override void OnDoubleClick(EventArgs e)
    {
        if (_focused != null && Activation == ItemActivation.Standard) OnItemActivate(EventArgs.Empty);
        base.OnDoubleClick(e);
    }

    /// <summary>Where a column's header is, in client coordinates (cut to the header); empty without a header. The designer selects a column by it.</summary>
    internal Rectangle GetColumnHeaderBounds(int index)
    {
        if (HeaderHeight == 0 || index < 0 || index >= _columns.Count) return Rectangle.Empty;
        var header = HeaderRectangle;
        return Rectangle.Intersect(ColumnBounds(_columns[index], header), header);
    }

    private int ColumnFromPoint(Point p) => HeaderHeight > 0 && HeaderRectangle.Contains(p) ? ColumnAtX(p.X) : -1;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        EnsureLayout();
        int count = VirtualMode ? _virtualListSize : _order.Count;
        if (count > 0)
        {
            int current = _focused == null ? -1 : VirtualMode ? _focused.Index : _order.IndexOf(_focused.Index);
            int next = current;
            int perRow = ItemsPerRow();

            switch (e.KeyCode)
            {
                case Keys.Up: next = _view is View.Details or View.SmallIcon or View.LargeIcon or View.Tile ? current - perRow : current - 1; break;
                case Keys.Down: next = _view is View.Details or View.SmallIcon or View.LargeIcon or View.Tile ? current + perRow : current + 1; break;
                case Keys.Left: next = _view == View.Details ? current : current - 1; break;
                case Keys.Right: next = _view == View.Details ? current : current + 1; break;
                case Keys.Home: next = 0; break;
                case Keys.End: next = count - 1; break;
                case Keys.PageUp: next = current - Math.Max(1, ItemsRectangle.Height / Math.Max(1, RowHeight)); break;
                case Keys.PageDown: next = current + Math.Max(1, ItemsRectangle.Height / Math.Max(1, RowHeight)); break;
                case Keys.Space:
                    if (_checkBoxes && _focused != null)
                    {
                        SetItemChecked(_focused, !_focused.Checked);
                        e.Handled = true;
                    }
                    break;
                case Keys.Return:
                    if (_focused != null)
                    {
                        OnItemActivate(EventArgs.Empty);
                        e.Handled = true;
                    }
                    break;
                case Keys.F2:
                    if (LabelEdit && _focused != null)
                    {
                        BeginLabelEdit(_focused);
                        e.Handled = true;
                    }
                    break;
                case Keys.A when (e.Modifiers & Keys.Control) != 0 && _multiSelect:
                    if (VirtualMode)
                    {
                        SelectVirtualRange(0, _virtualListSize - 1);
                        e.Handled = true;
                        break;
                    }
                    _selection.Clear();
                    foreach (int index in _order) _selection.Add(_items[index]);
                    OnSelectedIndexChanged(EventArgs.Empty);
                    Invalidate();
                    e.Handled = true;
                    break;
            }

            if (next != current && !e.Handled)
            {
                next = Math.Clamp(next, 0, count - 1);
                var item = _items[VirtualMode ? next : _order[next]];
                SetFocusedItem(item);
                if (e.Shift && _multiSelect && _anchor != null) SelectRange(_anchor, item);
                else { SelectOnly(item); _anchor = item; }
                EnsureVisible(item.Index);
                e.Handled = true;
            }
        }
        base.OnKeyDown(e);
    }

    private int ItemsPerRow()
    {
        if (_view == View.Details) return 1;
        var cell = _view switch
        {
            View.Tile => _tileSize,
            View.SmallIcon or View.List => SmallCellSize(),
            _ => LargeCellSize(),
        };
        return Math.Max(1, ViewportRectangle.Width / Math.Max(1, cell.Width));
    }

    // --- painting -----------------------------------------------------------------------------------

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        using var brush = new SolidBrush(BackColor);
        pevent.Graphics.FillRectangle(brush, ClientRectangle);
        if (BackgroundImage is { Width: > 0, Height: > 0 } image)
        {
            if (!BackgroundImageTiled) pevent.Graphics.DrawImage(image, 0, 0, image.Width, image.Height);
            else
            {
                for (int y = 0; y < ClientSize.Height; y += image.Height)
                    for (int x = 0; x < ClientSize.Width; x += image.Width)
                        pevent.Graphics.DrawImage(image, x, y, image.Width, image.Height);
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        EnsureLayout();
        var g = e.Graphics;

        var items = ItemsRectangle;
        var state = g.Save();
        g.IntersectClip(items);
        foreach (var (group, bounds) in _groupBands) PaintGroupBand(g, group, ContentToClient(bounds));
        foreach (var (group, bounds) in _groupFooters)
            TextRenderer.DrawText(g, group.Footer, Font, ContentToClient(bounds), ForeColor, GroupFlags(group.FooterAlignment));
        if (VirtualMode) PaintVirtualItems(g, items);
        else
        {
            foreach (int index in _order)
            {
                var bounds = ContentToClient(ItemLayout(index));
                if (!bounds.IntersectsWith(items)) continue;
                PaintItem(g, _items[index], index, bounds);
            }
        }
        if (_gridLines && _view == View.Details) PaintGridLines(g, items);
        _insertionMark?.Paint(g);
        g.Restore(state);

        if (HeaderHeight > 0) PaintHeader(g);
        PaintBorder(g);
        base.OnPaint(e);
    }

    internal override void OnPaintOverlay(Graphics g)
    {
        if (_vVisible) _vscroll.Paint(g);
        if (_hVisible) _hscroll.Paint(g);
        if (_vVisible && _hVisible)
        {
            var inner = InnerRectangle;
            using var corner = new SolidBrush(SystemColors.Control);
            g.FillRectangle(corner, new Rectangle(inner.Right - ScrollBarCore.Thickness, inner.Bottom - ScrollBarCore.Thickness, ScrollBarCore.Thickness, ScrollBarCore.Thickness));
        }
        base.OnPaintOverlay(g);
    }

    private void PaintBorder(Graphics g)
    {
        if (_borderStyle == BorderStyle.None) return;
        using var pen = new Pen(_borderStyle == BorderStyle.Fixed3D ? Theme.WindowBorder : Theme.ButtonBorder);
        g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    private void PaintItem(Graphics g, ListViewItem item, int index, Rectangle bounds)
    {
        bool selected = IsItemSelected(item);
        bool showSelection = selected && (!HideSelection || Focused || ContainsFocus);

        if (OwnerDraw)
        {
            var state = (selected ? ListViewItemStates.Selected : 0) | (IsItemFocused(item) ? ListViewItemStates.Focused : 0)
                | (item.Checked ? ListViewItemStates.Checked : 0);
            var args = new DrawListViewItemEventArgs(g, item, bounds, index, state);
            OnDrawItem(args);
            if (!args.DrawDefault)
            {
                if (_view == View.Details) PaintOwnerDrawSubItems(g, item, index, bounds, state, showSelection);
                return;
            }
        }

        PaintDefaultItem(g, item, index, bounds, showSelection);
    }

    private void PaintDefaultItem(Graphics g, ListViewItem item, int index, Rectangle bounds, bool showSelection, int columnIndex = -1)
    {
        if (columnIndex > 0)
        {
            if (showSelection && _fullRowSelect)
            {
                using var selection = new SolidBrush(Focused || ContainsFocus ? Theme.Highlight : Theme.HighlightInactive);
                g.FillRectangle(selection, bounds);
            }
            PaintSubItem(g, item, _columns[columnIndex], bounds, showSelection);
            return;
        }
        var label = LabelRect(index, bounds);
        var highlight = _fullRowSelect && _view == View.Details ? bounds : label;

        if (item.IsBackColorSet && !showSelection)
        {
            using var back = new SolidBrush(item.BackColor);
            g.FillRectangle(back, _view == View.Details ? bounds : highlight);
        }
        if (showSelection)
        {
            using var brush = new SolidBrush(Focused || ContainsFocus ? Theme.Highlight : Theme.HighlightInactive);
            g.FillRectangle(brush, highlight);
        }

        if (_checkBoxes)
        {
            CheckBox.PaintBox(g, CheckRect(bounds), item.Checked ? CheckState.Checked : CheckState.Unchecked,
                Enabled, hot: false, pressed: false, flat: false, ForeColor);
        }

        var imageList = _view is View.LargeIcon or View.Tile ? _largeImages : _smallImages;
        if (imageList != null)
        {
            int imageIndex = item.ImageKey.Length != 0 ? imageList.Images.IndexOfKey(item.ImageKey) : item.ImageIndex;
            var iconRect = IconRect(bounds);
            if ((uint)imageIndex < (uint)imageList.Images.Count)
                imageList.Draw(g, iconRect.X, iconRect.Y, iconRect.Width, iconRect.Height, imageIndex);
        }

        var foreColor = showSelection ? Theme.HighlightText :
            HotTracking && _hoverCandidate?.Index == index ? Theme.Accent : item.ForeColor;
        var textFlags = _view == View.LargeIcon
            ? TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | (LabelWrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine) | TextFormatFlags.EndEllipsis
            : TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

        // A tile puts its label on the first line of the block and the sub-items under it.
        var textRect = label;
        if (_view == View.Tile)
        {
            var (block, lineHeight, _) = TileText(index, bounds);
            textRect = new Rectangle(block.X, block.Y, block.Width, lineHeight);
        }
        TextRenderer.DrawText(g, item.Text, item.Font, textRect, foreColor, textFlags);

        if (_view == View.Details && columnIndex == -1)
        {
            foreach (var column in _columns.DisplayOrder)
                if (column.Index != 0) PaintSubItem(g, item, column, bounds, showSelection);
        }
        else if (_view == View.Tile) PaintTileLines(g, item, index, bounds, showSelection);

        if (IsItemFocused(item) && Focused && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(g, _fullRowSelect && _view == View.Details ? bounds : label);
        }
    }

    private void PaintSubItem(Graphics g, ListViewItem item, ColumnHeader column, Rectangle bounds, bool selected)
    {
        int c = column.Index;
        if (c >= item.SubItems.Count) return;
        int x = ColumnBounds(column, bounds).Left;
        var cell = new Rectangle(x + 4, bounds.Y, Math.Max(0, column.Width - 8), bounds.Height);
        var sub = item.SubItems[c];
        var color = selected && _fullRowSelect ? Theme.HighlightText : item.UseItemStyleForSubItems ? item.ForeColor : sub.ForeColor;
        if (!(selected && _fullRowSelect) && !item.UseItemStyleForSubItems && sub.IsBackColorSet)
        {
            using var back = new SolidBrush(sub.BackColor);
            g.FillRectangle(back, new Rectangle(x, bounds.Y, column.Width, bounds.Height));
        }
        var flags = DrawListViewSubItemEventArgs.DefaultFlags(column) | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, sub.Text, item.UseItemStyleForSubItems ? item.Font : sub.Font, cell, color, flags);
    }

    private void PaintOwnerDrawSubItems(Graphics g, ListViewItem item, int index, Rectangle bounds, ListViewItemStates state, bool showSelection)
    {
        foreach (var column in _columns.DisplayOrder)
        {
            int c = column.Index;
            if (c >= item.SubItems.Count) continue;
            var cell = ColumnBounds(column, bounds);
            var args = new DrawListViewSubItemEventArgs(g, cell, item, item.SubItems[c], index, c, column, state);
            OnDrawSubItem(args);
            if (!args.DrawDefault) continue;
            var saved = g.Save();
            g.IntersectClip(cell);
            PaintDefaultItem(g, item, index, bounds, showSelection, c);
            g.Restore(saved);
        }
    }

    private void PaintTileLines(Graphics g, ListViewItem item, int index, Rectangle bounds, bool selected)
    {
        var (block, lineHeight, lines) = TileText(index, bounds);
        var color = selected ? Theme.HighlightText : Theme.DisabledText;
        for (int s = 1; s < lines && s < item.SubItems.Count; s++)
        {
            var line = new Rectangle(block.X, block.Y + s * lineHeight, block.Width, lineHeight);
            TextRenderer.DrawText(g, item.SubItems[s].Text, item.Font, line, color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    private void PaintGridLines(Graphics g, Rectangle area)
    {
        using var pen = new Pen(Theme.StripSeparator);
        int rowHeight = RowHeight;
        for (int y = area.Y - _scroll.Y % rowHeight; y < area.Bottom; y += rowHeight)
        {
            g.DrawLine(pen, area.Left, y, area.Right, y);
        }
        foreach (var column in _columns.DisplayOrder)
        {
            var bounds = ColumnBounds(column, area);
            int x = MirroredColumns ? bounds.Left : bounds.Right;
            if (x > area.Left && x < area.Right) g.DrawLine(pen, x, area.Top, x, area.Bottom);
        }
    }

    private void PaintHeader(Graphics g)
    {
        var header = HeaderRectangle;
        using (var back = new SolidBrush(Theme.StripBackground))
        {
            g.FillRectangle(back, header);
        }
        using var pen = new Pen(Theme.StripBorder);
        g.DrawLine(pen, header.Left, header.Bottom - 1, header.Right, header.Bottom - 1);

        var state = g.Save();
        g.IntersectClip(header);
        foreach (var column in _columns.DisplayOrder)
        {
            int i = column.Index;
            var bounds = ColumnBounds(column, header);
            if (bounds.Right < header.Left || bounds.Left > header.Right) continue;

            if (OwnerDraw)
            {
                var args = new DrawListViewColumnHeaderEventArgs(g, bounds, i, column, ListViewItemStates.ShowKeyboardCues, ForeColor, Theme.StripBackground, Font);
                OnDrawColumnHeader(args);
                if (!args.DrawDefault) continue;
            }

            if (i == _pressedColumn || i == _hotColumn)
            {
                using var hot = new SolidBrush(i == _pressedColumn ? Theme.StripItemPressed : Theme.StripItemHot);
                g.FillRectangle(hot, new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1));
            }
            g.DrawLine(pen, bounds.Right - 1, bounds.Y + 3, bounds.Right - 1, bounds.Bottom - 4);

            var flags = column.TextAlign switch
            {
                HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
                HorizontalAlignment.Right => TextFormatFlags.Right,
                _ => TextFormatFlags.Left,
            } | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            int offset = 4;
            if (column.ImageList is { } images)
            {
                int image = column.ImageKey.Length > 0 ? images.Images.IndexOfKey(column.ImageKey) : column.ImageIndex;
                if ((uint)image < (uint)images.Images.Count)
                {
                    images.Draw(g, bounds.X + offset, bounds.Y + (bounds.Height - images.ImageSize.Height) / 2, image);
                    offset += images.ImageSize.Width + 3;
                }
            }
            TextRenderer.DrawText(g, column.Text, Font, new Rectangle(bounds.X + offset, bounds.Y, Math.Max(0, bounds.Width - offset - 4), bounds.Height), ForeColor, flags);
        }
        g.Restore(state);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _vscroll.Dispose();
            _hscroll.Dispose();
            _hoverTimer?.Dispose();
            if (_groupImages != null) _groupImages.Disposed -= GroupImagesDisposed;
        }
        base.Dispose(disposing);
    }

    public override string ToString() => base.ToString() + ", Items.Count: " + _items.Count;

    // --- collections ------------------------------------------------------------------------------

    public class ListViewItemCollection : IList, IList<ListViewItem>
    {
        private readonly ListView? _owner;
        private readonly ListViewGroup? _group;
        private readonly List<ListViewItem> _list = new();

        public ListViewItemCollection(ListView owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        internal ListViewItemCollection(ListViewGroup group) => _group = group;

        internal void Link(ListViewItem item) => _list.Add(item);
        internal void Unlink(ListViewItem item) => _list.Remove(item);

        private void RequireStoredItems()
        {
            if (_owner?.VirtualMode == true) throw new InvalidOperationException("The Items collection is supplied by RetrieveVirtualItem in virtual mode.");
        }

        public int Count => _owner?.VirtualMode == true ? _owner.VirtualListSize : _list.Count;
        public bool IsReadOnly => false;

        public virtual ListViewItem this[int index]
        {
            get => _owner?.VirtualMode == true ? _owner.RetrieveItem(index) : _list[index];
            set
            {
                RequireStoredItems();
                ArgumentNullException.ThrowIfNull(value);
                if (ReferenceEquals(_list[index], value)) return;
                ValidateItem(value);
                RemoveAt(index);
                Insert(index, value);
            }
        }

        public virtual ListViewItem? this[string? key]
        {
            get
            {
                int i = IndexOfKey(key);
                return i >= 0 ? this[i] : null;
            }
        }

        private void ValidateItem(ListViewItem item)
        {
            if (item.ListView != null && (_group == null || _group.ListView != null && item.ListView != _group.ListView))
                throw new ArgumentException("The item already belongs to a ListView.", nameof(item));
            if (_owner != null && item.Group?.ListView != null && item.Group.ListView != _owner)
                throw new ArgumentException("The item's group belongs to another ListView.", nameof(item));
        }

        public virtual ListViewItem Add(string? text) => Add(new ListViewItem(text));
        public virtual ListViewItem Add(string? text, int imageIndex) => Add(new ListViewItem(text, imageIndex));
        public virtual ListViewItem Add(string? text, string? imageKey) => Add(new ListViewItem(text, imageKey));
        public virtual ListViewItem Add(string? key, string? text, int imageIndex) =>
            Add(new ListViewItem(text, imageIndex) { Name = key ?? string.Empty });
        public virtual ListViewItem Add(string? key, string? text, string? imageKey) =>
            Add(new ListViewItem(text, imageKey) { Name = key ?? string.Empty });
        public virtual ListViewItem Add(ListViewItem value) => Insert(Count, value);
        void ICollection<ListViewItem>.Add(ListViewItem item) => Add(item);

        public void AddRange(params ListViewItem[] items)
        {
            ArgumentNullException.ThrowIfNull(items);
            RequireStoredItems();
            _owner?.BeginUpdate();
            try
            {
                foreach (var item in items) Add(item);
            }
            finally { _owner?.EndUpdate(); }
        }

        public void AddRange(ListViewItemCollection items)
        {
            ArgumentNullException.ThrowIfNull(items);
            AddRange(items.ToArray());
        }

        public virtual void Clear()
        {
            if (_group != null)
            {
                foreach (var item in _list.ToArray()) item.Group = null;
                return;
            }
            foreach (var item in _list) item.ListView = null;
            _list.Clear();
            _owner!.ItemsChanged();
        }

        public bool Contains(ListViewItem item) => _list.Contains(item);
        public virtual bool ContainsKey(string? key) => IndexOfKey(key) >= 0;
        public int IndexOf(ListViewItem item) => _list.IndexOf(item);

        public virtual int IndexOfKey(string? key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            for (int i = 0; i < Count; i++)
                if (string.Equals(this[i].Name, key, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        public virtual ListViewItem Insert(int index, ListViewItem item)
        {
            RequireStoredItems();
            ArgumentNullException.ThrowIfNull(item);
            if ((uint)index > (uint)_list.Count) throw new ArgumentOutOfRangeException(nameof(index));
            ValidateItem(item);
            if (_group != null)
            {
                item.Group = _group;
                int current = _list.IndexOf(item);
                if (current != index && index < _list.Count)
                {
                    _list.RemoveAt(current);
                    _list.Insert(index, item);
                }
            }
            else
            {
                item.ListView = _owner;
                _list.Insert(index, item);
                _owner!.ItemsChanged();
            }
            return item;
        }

        public virtual ListViewItem Insert(int index, string? text) => Insert(index, new ListViewItem(text));
        public virtual ListViewItem Insert(int index, string? text, int imageIndex) => Insert(index, new ListViewItem(text, imageIndex));
        public virtual ListViewItem Insert(int index, string? text, string? imageKey) => Insert(index, new ListViewItem(text, imageKey));
        public virtual ListViewItem Insert(int index, string? key, string? text, int imageIndex) =>
            Insert(index, new ListViewItem(text, imageIndex) { Name = key ?? string.Empty });
        public virtual ListViewItem Insert(int index, string? key, string? text, string? imageKey) =>
            Insert(index, new ListViewItem(text, imageKey) { Name = key ?? string.Empty });

        void IList<ListViewItem>.Insert(int index, ListViewItem item) => Insert(index, item);

        public virtual void Remove(ListViewItem item)
        {
            RequireStoredItems();
            int index = _list.IndexOf(item);
            if (index >= 0) RemoveAt(index);
        }

        bool ICollection<ListViewItem>.Remove(ListViewItem item)
        {
            if (!Contains(item)) return false;
            Remove(item);
            return true;
        }

        public virtual void RemoveAt(int index)
        {
            RequireStoredItems();
            var item = _list[index];
            if (_group != null) item.Group = null;
            else
            {
                item.ListView = null;
                _list.RemoveAt(index);
                _owner!.ItemsChanged();
            }
        }

        public virtual void RemoveByKey(string? key)
        {
            int i = IndexOfKey(key);
            if (i >= 0) RemoveAt(i);
        }

        public ListViewItem[] Find(string key, bool searchAllSubItems)
        {
            var result = new List<ListViewItem>();
            foreach (ListViewItem item in this)
            {
                if (string.Equals(item.Name, key, StringComparison.OrdinalIgnoreCase)) result.Add(item);
                else if (searchAllSubItems && item.SubItems.ContainsKey(key)) result.Add(item);
            }
            return result.ToArray();
        }

        internal void SortCore(IComparer comparer) => _list.Sort((a, b) => comparer.Compare(a, b));

        public ListViewItem[] ToArray() { RequireStoredItems(); return _list.ToArray(); }
        public void CopyTo(ListViewItem[] array, int arrayIndex) => CopyTo((Array)array, arrayIndex);
        public void CopyTo(Array dest, int index) { RequireStoredItems(); ((ICollection)_list).CopyTo(dest, index); }
        public IEnumerator GetEnumerator() => ((IEnumerable<ListViewItem>)this).GetEnumerator();
        IEnumerator<ListViewItem> IEnumerable<ListViewItem>.GetEnumerator() { RequireStoredItems(); return _list.GetEnumerator(); }

        bool IList.IsFixedSize => false;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        object? IList.this[int index] { get => this[index]; set => this[index] = (ListViewItem)value!; }
        int IList.Add(object? value) { Add((ListViewItem)value!); return Count - 1; }
        bool IList.Contains(object? value) => value is ListViewItem i && Contains(i);
        int IList.IndexOf(object? value) => value is ListViewItem i ? IndexOf(i) : -1;
        void IList.Insert(int index, object? value) => Insert(index, (ListViewItem)value!);
        void IList.Remove(object? value) { if (value is ListViewItem i) Remove(i); }
    }

    public class ColumnHeaderCollection : IList, IList<ColumnHeader>
    {
        private readonly ListView _owner;
        private readonly List<ColumnHeader> _list = new();
        private readonly List<ColumnHeader> _displayOrder = new();
        internal IReadOnlyList<ColumnHeader> DisplayOrder => _displayOrder;

        internal void MoveColumn(ColumnHeader column, int value)
        {
            if ((uint)value >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(ColumnHeader.DisplayIndex));
            _displayOrder.RemoveAt(column.DisplayIndex);
            _displayOrder.Insert(value, column);
            UpdatePositions();
        }

        private void UpdatePositions()
        {
            for (int i = 0; i < _displayOrder.Count; i++) _displayOrder[i].SetDisplayIndex(i);
            _owner.ColumnsChanged();
        }

        public ColumnHeaderCollection(ListView owner) => _owner = owner;

        public int Count => _list.Count;
        public bool IsReadOnly => false;

        public virtual ColumnHeader this[int index] => _list[index];

        ColumnHeader IList<ColumnHeader>.this[int index]
        {
            get => _list[index];
            set => throw new NotSupportedException();
        }

        public virtual ColumnHeader? this[string? key]
        {
            get
            {
                int i = IndexOfKey(key);
                return i >= 0 ? _list[i] : null;
            }
        }

        public virtual int Add(ColumnHeader value)
        {
            int index = Count;
            Insert(index, value);
            return index;
        }

        public virtual ColumnHeader Add(string? text) => Add(text, 60, HorizontalAlignment.Left);

        public virtual ColumnHeader Add(string? text, int width) => Add(text, width, HorizontalAlignment.Left);

        public virtual ColumnHeader Add(string? text, int width, HorizontalAlignment textAlign)
        {
            var column = new ColumnHeader { Text = text ?? string.Empty, Width = width, TextAlign = textAlign };
            Add(column);
            return column;
        }

        public virtual ColumnHeader Add(string? key, string? text, int width)
        {
            var column = Add(text, width);
            column.Name = key ?? string.Empty;
            return column;
        }

        public virtual ColumnHeader Add(string? key, string? text) => Add(key, text, 60);

        public virtual ColumnHeader Add(string? key, string? text, int width, HorizontalAlignment textAlign, string? imageKey)
        {
            var column = new ColumnHeader(imageKey) { Name = key ?? string.Empty, Text = text ?? string.Empty, Width = width, TextAlign = textAlign };
            Add(column);
            return column;
        }

        public virtual ColumnHeader Add(string? key, string? text, int width, HorizontalAlignment textAlign, int imageIndex)
        {
            var column = new ColumnHeader(imageIndex) { Name = key ?? string.Empty, Text = text ?? string.Empty, Width = width, TextAlign = textAlign };
            Add(column);
            return column;
        }

        void ICollection<ColumnHeader>.Add(ColumnHeader item) => Add(item);

        public virtual void AddRange(params ColumnHeader[] values)
        {
            ArgumentNullException.ThrowIfNull(values);
            _owner.BeginUpdate();
            try
            {
                var positions = new int[values.Length];
                bool permutation = Count == 0;
                var seen = new HashSet<int>();
                for (int i = 0; i < values.Length; i++)
                {
                    positions[i] = values[i].DisplayIndex < 0 ? i : values[i].DisplayIndex;
                    permutation &= positions[i] < values.Length && seen.Add(positions[i]);
                    Add(values[i]);
                }
                if (permutation)
                {
                    for (int i = 0; i < values.Length; i++) _displayOrder[positions[i]] = values[i];
                    UpdatePositions();
                }
            }
            finally { _owner.EndUpdate(); }
        }

        public virtual void Clear()
        {
            foreach (var column in _list)
            {
                column.ListView = null;
                column.SetDisplayIndex(-1);
            }
            _list.Clear();
            _displayOrder.Clear();
            _owner.ColumnsChanged();
        }

        public bool Contains(ColumnHeader value) => _list.Contains(value);
        public virtual bool ContainsKey(string? key) => IndexOfKey(key) >= 0;
        public int IndexOf(ColumnHeader value) => _list.IndexOf(value);

        public virtual int IndexOfKey(string? key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            for (int i = 0; i < _list.Count; i++)
            {
                if (string.Equals(_list[i].Name, key, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        public void Insert(int index, ColumnHeader value)
        {
            ArgumentNullException.ThrowIfNull(value);
            if ((uint)index > (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (value.ListView != null) throw new ArgumentException("The column already belongs to a ListView.", nameof(value));
            int display = (uint)value.DisplayIndex <= (uint)Count ? value.DisplayIndex : index;
            value.ListView = _owner;
            _list.Insert(index, value);
            _displayOrder.Insert(display, value);
            UpdatePositions();
        }

        public void Insert(int index, string? text) => Insert(index, text, 60);
        public void Insert(int index, string? text, int width) => Insert(index, text, width, HorizontalAlignment.Left);
        public void Insert(int index, string? text, int width, HorizontalAlignment textAlign) =>
            Insert(index, new ColumnHeader { Text = text ?? string.Empty, Width = width, TextAlign = textAlign });
        public void Insert(int index, string? key, string? text) => Insert(index, key, text, 60);
        public void Insert(int index, string? key, string? text, int width) =>
            Insert(index, key, text, width, HorizontalAlignment.Left, -1);
        public void Insert(int index, string? key, string? text, int width, HorizontalAlignment textAlign, string? imageKey) =>
            Insert(index, new ColumnHeader(imageKey) { Name = key ?? string.Empty, Text = text ?? string.Empty, Width = width, TextAlign = textAlign });
        public void Insert(int index, string? key, string? text, int width, HorizontalAlignment textAlign, int imageIndex) =>
            Insert(index, new ColumnHeader(imageIndex) { Name = key ?? string.Empty, Text = text ?? string.Empty, Width = width, TextAlign = textAlign });

        public virtual void Remove(ColumnHeader column)
        {
            int index = IndexOf(column);
            if (index >= 0) RemoveAt(index);
        }

        bool ICollection<ColumnHeader>.Remove(ColumnHeader column)
        {
            if (!Contains(column)) return false;
            Remove(column);
            return true;
        }

        public virtual void RemoveAt(int index)
        {
            var column = _list[index];
            _list.RemoveAt(index);
            _displayOrder.RemoveAt(column.DisplayIndex);
            column.ListView = null;
            column.SetDisplayIndex(-1);
            UpdatePositions();
        }

        public virtual void RemoveByKey(string? key)
        {
            int i = IndexOfKey(key);
            if (i >= 0) RemoveAt(i);
        }

        public void CopyTo(ColumnHeader[] array, int arrayIndex) => _list.CopyTo(array, arrayIndex);
        public IEnumerator GetEnumerator() => ((IEnumerable<ColumnHeader>)this).GetEnumerator();
        IEnumerator<ColumnHeader> IEnumerable<ColumnHeader>.GetEnumerator() => _list.GetEnumerator();

        bool IList.IsFixedSize => false;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        object? IList.this[int index] { get => _list[index]; set => throw new NotSupportedException(); }
        int IList.Add(object? value) => Add((ColumnHeader)value!);
        bool IList.Contains(object? value) => value is ColumnHeader c && Contains(c);
        int IList.IndexOf(object? value) => value is ColumnHeader c ? IndexOf(c) : -1;
        void IList.Insert(int index, object? value) => Insert(index, (ColumnHeader)value!);
        void IList.Remove(object? value) { if (value is ColumnHeader c) Remove(c); }
        void ICollection.CopyTo(Array array, int index) => ((ICollection)_list).CopyTo(array, index);
    }

    /// <summary>Selected items in display order. A retained collection follows selection changes.</summary>
    public class SelectedListViewItemCollection : IList, IReadOnlyList<ListViewItem>
    {
        private readonly ListView _owner;

        public SelectedListViewItemCollection(ListView owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

        private void RequireStoredItems()
        {
            if (_owner.VirtualMode) throw new InvalidOperationException("Use SelectedIndices to access the selection in virtual mode.");
        }

        public int Count { get { RequireStoredItems(); return _owner._selection.Count; } }

        public ListViewItem this[int index]
        {
            get
            {
                RequireStoredItems();
                return _owner.Items[_owner.SelectedIndices[index]];
            }
        }

        public virtual ListViewItem? this[string? key]
        {
            get
            {
                int index = IndexOfKey(key);
                return index < 0 ? null : this[index];
            }
        }

        public void Clear() => _owner.ClearItemSelection();

        public bool Contains(ListViewItem item) { RequireStoredItems(); return _owner._selection.Contains(item); }
        public virtual bool ContainsKey(string? key) => IndexOfKey(key) >= 0;
        public int IndexOf(ListViewItem item) => item?.ListView == _owner ? _owner.SelectedIndices.IndexOf(item.Index) : -1;
        public virtual int IndexOfKey(string? key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            int index = 0;
            foreach (ListViewItem item in this)
            {
                if (string.Equals(item.Name, key, StringComparison.OrdinalIgnoreCase)) return index;
                index++;
            }
            return -1;
        }

        public void CopyTo(Array dest, int index) { foreach (ListViewItem item in this) dest.SetValue(item, index++); }
        public IEnumerator GetEnumerator() => ((IEnumerable<ListViewItem>)this).GetEnumerator();
        IEnumerator<ListViewItem> IEnumerable<ListViewItem>.GetEnumerator()
        {
            RequireStoredItems();
            foreach (int index in _owner.SelectedIndices) yield return _owner._items[index];
        }

        bool IList.IsFixedSize => true;
        public bool IsReadOnly => true;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        object? IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
        int IList.Add(object? value) => throw new NotSupportedException();
        bool IList.Contains(object? value) => value is ListViewItem i && Contains(i);
        int IList.IndexOf(object? value) => value is ListViewItem i ? IndexOf(i) : -1;
        void IList.Insert(int index, object? value) => throw new NotSupportedException();
        void IList.Remove(object? value) => throw new NotSupportedException();
        void IList.RemoveAt(int index) => throw new NotSupportedException();
    }

    public class SelectedIndexCollection : IList, IReadOnlyList<int>
    {
        private readonly ListView _owner;

        public SelectedIndexCollection(ListView owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

        public int Count => _owner.SelectionCount;
        public int this[int index]
        {
            get
            {
                if (_owner.VirtualMode) return _owner._virtualSelection.At(index);
                if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                foreach (int item in this) if (index-- == 0) return item;
                throw new ArgumentOutOfRangeException(nameof(index));
            }
        }

        public int Add(int itemIndex)
        {
            if ((uint)itemIndex >= (uint)_owner.Items.Count) throw new ArgumentOutOfRangeException(nameof(itemIndex));
            if (_owner.VirtualMode && !_owner.Created) return -1;
            _owner.Items[itemIndex].Selected = true;
            return Count;
        }

        public void Remove(int itemIndex)
        {
            if ((uint)itemIndex >= (uint)_owner.Items.Count) throw new ArgumentOutOfRangeException(nameof(itemIndex));
            if (Contains(itemIndex)) _owner.Items[itemIndex].Selected = false;
        }

        public void Clear() => _owner.ClearItemSelection();
        public bool Contains(int selectedIndex) => IndexOf(selectedIndex) >= 0;
        public int IndexOf(int selectedIndex)
        {
            if (_owner.VirtualMode) return _owner._virtualSelection.IndexOf(selectedIndex);
            int i = 0;
            foreach (int index in this)
            {
                if (index == selectedIndex) return i;
                i++;
            }
            return -1;
        }

        public void CopyTo(Array dest, int index) { foreach (int value in this) dest.SetValue(value, index++); }
        public IEnumerator GetEnumerator() => ((IEnumerable<int>)this).GetEnumerator();
        IEnumerator<int> IEnumerable<int>.GetEnumerator()
        {
            if (_owner.VirtualMode)
            {
                for (int i = 0; i < Count; i++) yield return _owner._virtualSelection.At(i);
            }
            else
            {
                _owner.EnsureLayout();
                foreach (int index in _owner._order)
                    if (_owner._selection.Contains(_owner._items[index])) yield return index;
            }
        }

        bool IList.IsFixedSize => false;
        public bool IsReadOnly => false;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        object? IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
        int IList.Add(object? value) => Add((int)value!);
        bool IList.Contains(object? value) => value is int i && Contains(i);
        int IList.IndexOf(object? value) => value is int i ? IndexOf(i) : -1;
        void IList.Insert(int index, object? value) => throw new NotSupportedException();
        void IList.Remove(object? value) { if (value is int i) Remove(i); }
        void IList.RemoveAt(int index) => Remove(this[index]);
    }

    public class CheckedListViewItemCollection : IList, IReadOnlyList<ListViewItem>
    {
        private readonly ListView _owner;

        public CheckedListViewItemCollection(ListView owner) => _owner = owner;

        public int Count => _owner.CheckedIndices.Count;
        public ListViewItem this[int index] => _owner.Items[_owner.CheckedIndices[index]];
        public virtual ListViewItem? this[string? key] => FindByKey(key, out _);
        public bool Contains(ListViewItem item) => item?.ListView == _owner && item.Checked;
        public virtual bool ContainsKey(string? key) => IndexOfKey(key) >= 0;
        public int IndexOf(ListViewItem item) => Contains(item) ? _owner.CheckedIndices.IndexOf(item.Index) : -1;
        public virtual int IndexOfKey(string? key)
        {
            FindByKey(key, out int index);
            return index;
        }

        private ListViewItem? FindByKey(string? key, out int index)
        {
            if (!string.IsNullOrEmpty(key))
            {
                index = 0;
                foreach (ListViewItem item in this)
                {
                    if (string.Equals(item.Name, key, StringComparison.OrdinalIgnoreCase)) return item;
                    index++;
                }
            }
            index = -1;
            return null;
        }

        public void CopyTo(Array dest, int index) => ((ICollection)new List<ListViewItem>(this)).CopyTo(dest, index);
        public IEnumerator GetEnumerator() => ((IEnumerable<ListViewItem>)this).GetEnumerator();

        IEnumerator<ListViewItem> IEnumerable<ListViewItem>.GetEnumerator()
        {
            foreach (int i in _owner.CheckedIndices) yield return _owner.Items[i];
        }

        bool IList.IsFixedSize => true;
        public bool IsReadOnly => true;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        object? IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
        int IList.Add(object? value) => throw new NotSupportedException();
        void IList.Clear() => throw new NotSupportedException();
        bool IList.Contains(object? value) => value is ListViewItem i && Contains(i);
        int IList.IndexOf(object? value) => value is ListViewItem i ? IndexOf(i) : -1;
        void IList.Insert(int index, object? value) => throw new NotSupportedException();
        void IList.Remove(object? value) => throw new NotSupportedException();
        void IList.RemoveAt(int index) => throw new NotSupportedException();
    }

    public class CheckedIndexCollection : IList, IReadOnlyList<int>
    {
        private readonly ListView _owner;

        public CheckedIndexCollection(ListView owner) => _owner = owner;

        private IEnumerable<int> Indices()
        {
            if (!_owner.CheckBoxes) yield break;
            if (_owner.VirtualMode && _owner.VirtualListSize != 0)
                throw new InvalidOperationException("Checked items cannot be enumerated in virtual mode.");
            for (int i = 0; i < _owner.Items.Count; i++)
                if (_owner.Items[i].Checked) yield return i;
        }

        public int Count
        {
            get
            {
                int count = 0;
                foreach (int _ in Indices()) count++;
                return count;
            }
        }

        public int this[int index]
        {
            get
            {
                int next = 0;
                foreach (int i in Indices())
                    if (next++ == index) return i;
                throw new ArgumentOutOfRangeException(nameof(index));
            }
        }

        public bool Contains(int checkedIndex) => (uint)checkedIndex < (uint)_owner.Items.Count && _owner.Items[checkedIndex].Checked;
        public int IndexOf(int checkedIndex)
        {
            int index = 0;
            foreach (int i in Indices())
            {
                if (i == checkedIndex) return index;
                index++;
            }
            return -1;
        }

        public void CopyTo(Array dest, int index) => ((ICollection)new List<int>(Indices())).CopyTo(dest, index);
        public IEnumerator GetEnumerator() => Indices().GetEnumerator();
        IEnumerator<int> IEnumerable<int>.GetEnumerator() => Indices().GetEnumerator();

        bool IList.IsFixedSize => true;
        public bool IsReadOnly => true;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        object? IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
        int IList.Add(object? value) => throw new NotSupportedException();
        void IList.Clear() => throw new NotSupportedException();
        bool IList.Contains(object? value) => value is int i && Contains(i);
        int IList.IndexOf(object? value) => value is int i ? IndexOf(i) : -1;
        void IList.Insert(int index, object? value) => throw new NotSupportedException();
        void IList.Remove(object? value) => throw new NotSupportedException();
        void IList.RemoveAt(int index) => throw new NotSupportedException();
    }

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Layout")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Padding Padding { get => base.Padding; set => base.Padding = value; }

    [Category("Appearance")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override string Text { get => base.Text; set => base.Text = value; }

    [Category("Layout")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? PaddingChanged
    {
        add => base.PaddingChanged += value;
        remove => base.PaddingChanged -= value;
    }

    [Category("Appearance")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event PaintEventHandler? Paint
    {
        add => base.Paint += value;
        remove => base.Paint -= value;
    }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? TextChanged
    {
        add => base.TextChanged += value;
        remove => base.TextChanged -= value;
    }
}

public class ListViewGroupCollection : IList, IList<ListViewGroup>
{
    private readonly ListView _owner;
    private readonly List<ListViewGroup> _list = new();

    internal ListViewGroupCollection(ListView owner) => _owner = owner;

    public int Count => _list.Count;
    public bool IsReadOnly => false;

    public ListViewGroup this[int index]
    {
        get => _list[index];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (_list.Contains(value)) return;
            _list[index].ListView = null;
            value.ListView = _owner;
            _list[index] = value;
            _owner.ColumnsChanged();
        }
    }

    public ListViewGroup? this[string? key]
    {
        get
        {
            foreach (var group in _list)
            {
                if (group.Name == key) return group;
            }
            return null;
        }
        set
        {
            int index = _list.FindIndex(group => group.Name == key);
            if (index >= 0 && value != null) this[index] = value;
        }
    }

    public int Add(ListViewGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (_list.Contains(group)) return -1;
        group.ListView = _owner;
        _list.Add(group);
        _owner.ColumnsChanged();
        return _list.Count - 1;
    }

    public ListViewGroup Add(string? key, string? headerText)
    {
        var group = new ListViewGroup(key, headerText);
        Add(group);
        return group;
    }

    void ICollection<ListViewGroup>.Add(ListViewGroup item) => Add(item);

    public void AddRange(params ListViewGroup[] groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        foreach (var g in groups) Add(g);
    }

    public void AddRange(ListViewGroupCollection groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        foreach (ListViewGroup g in groups) Add(g);
    }

    public void Clear()
    {
        foreach (var group in _list) group.ListView = null;
        _list.Clear();
        _owner.ColumnsChanged();
    }

    public bool Contains(ListViewGroup value) => _list.Contains(value);
    public int IndexOf(ListViewGroup value) => _list.IndexOf(value);

    public void Insert(int index, ListViewGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (_list.Contains(group)) return;
        group.ListView = _owner;
        _list.Insert(index, group);
        _owner.ColumnsChanged();
    }

    public void Remove(ListViewGroup group) => RemoveCore(group);
    bool ICollection<ListViewGroup>.Remove(ListViewGroup group) => RemoveCore(group);

    private bool RemoveCore(ListViewGroup group)
    {
        if (group == null || !_list.Remove(group)) return false;
        group.ListView = null;
        _owner.ColumnsChanged();
        return true;
    }

    public void RemoveAt(int index)
    {
        _list[index].ListView = null;
        _list.RemoveAt(index);
        _owner.ColumnsChanged();
    }

    public void CopyTo(Array array, int index) => ((ICollection)_list).CopyTo(array, index);
    void ICollection<ListViewGroup>.CopyTo(ListViewGroup[] array, int arrayIndex) => _list.CopyTo(array, arrayIndex);
    public IEnumerator GetEnumerator() => ((IEnumerable<ListViewGroup>)this).GetEnumerator();
    IEnumerator<ListViewGroup> IEnumerable<ListViewGroup>.GetEnumerator() => _list.GetEnumerator();

    bool IList.IsFixedSize => false;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    object? IList.this[int index] { get => _list[index]; set => this[index] = (ListViewGroup)value!; }
    int IList.Add(object? value) => Add((ListViewGroup)value!);
    bool IList.Contains(object? value) => value is ListViewGroup g && Contains(g);
    int IList.IndexOf(object? value) => value is ListViewGroup g ? IndexOf(g) : -1;
    void IList.Insert(int index, object? value) => Insert(index, (ListViewGroup)value!);
    void IList.Remove(object? value) { if (value is ListViewGroup g) Remove(g); }
    void ICollection.CopyTo(Array array, int index) => ((ICollection)_list).CopyTo(array, index);
}
