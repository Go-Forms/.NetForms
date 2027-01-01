using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public enum ItemActivation
{
    Standard = 0,
    OneClick = 1,
    TwoClick = 2
}

public sealed class ListViewInsertionMark
{
    private readonly ListView _owner;
    private Color _color = Color.Black;
    private int _index;
    private bool _after;
    private bool _active;

    internal ListViewInsertionMark(ListView owner) => _owner = owner;

    public bool AppearsAfterItem
    {
        get => _after;
        set { _after = value; _owner.Invalidate(); }
    }

    public Color Color
    {
        get => _color;
        set { _color = value; _owner.Invalidate(); }
    }

    public int Index
    {
        get => _index;
        set { _index = value; _active = value >= 0; _owner.Invalidate(); }
    }

    public Rectangle Bounds
    {
        get
        {
            if (!_active || (uint)_index >= (uint)_owner.Items.Count || _owner.View is View.Details or View.List)
                return Rectangle.Empty;
            var bounds = _owner.GetItemRect(_index);
            return new Rectangle((_after ? bounds.Right : bounds.Left) - 3, bounds.Top, 7, bounds.Height);
        }
    }

    public int NearestIndex(Point pt) => _owner.NearestIndex(pt);

    internal void Paint(Graphics graphics)
    {
        var bounds = Bounds;
        if (bounds.IsEmpty) return;
        using var brush = new SolidBrush(_color);
        graphics.FillRectangle(brush, bounds.Left + 2, bounds.Top, 3, bounds.Height);
        graphics.FillRectangle(brush, bounds.Left, bounds.Top, bounds.Width, 2);
        graphics.FillRectangle(brush, bounds.Left, bounds.Bottom - 2, bounds.Width, 2);
    }
}

public partial class ListView
{
    private ListViewInsertionMark? _insertionMark;
    private ItemActivation _activation;
    private bool _hotTracking;
    private bool _hoverSelection;
    private bool _autoArrange = true;
    private bool _backgroundImageTiled;
    private ListViewAlignment? _arrangeAlignment;

    [Category("Behavior")]
    [Description("Determines how an item is activated with the mouse.")]
    [DefaultValue(ItemActivation.Standard)]
    public ItemActivation Activation
    {
        get => _activation;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ItemActivation));
            if (HotTracking && value != ItemActivation.OneClick)
                throw new ArgumentException("Hot tracking requires one-click activation.", nameof(value));
            _activation = value;
        }
    }

    [Category("Behavior")]
    [Description("Highlights the item under the pointer and activates it with one click.")]
    [DefaultValue(false)]
    public bool HotTracking
    {
        get => _hotTracking;
        set
        {
            if (_hotTracking == value) return;
            _hotTracking = value;
            if (value)
            {
                HoverSelection = true;
                Activation = ItemActivation.OneClick;
            }
            UpdateExtendedStyles();
        }
    }

    [Category("Behavior")]
    [Description("Arranges icons automatically when the view changes.")]
    [DefaultValue(true)]
    public bool AutoArrange
    {
        get => _autoArrange;
        set
        {
            if (_autoArrange == value) return;
            _autoArrange = value;
            InvalidateLayout();
        }
    }

    [Category("Appearance")]
    [Description("Repeats the background image across the list.")]
    [DefaultValue(false)]
    public bool BackgroundImageTiled
    {
        get => _backgroundImageTiled;
        set
        {
            if (value == _backgroundImageTiled) return;
            _backgroundImageTiled = value;
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Description("The insertion indicator used for drag-and-drop operations.")]
    public ListViewInsertionMark InsertionMark => _insertionMark ??= new ListViewInsertionMark(this);

    protected void RealizeProperties()
    {
        ColumnsChanged();
        Invalidate();
    }

    protected void UpdateExtendedStyles() => InvalidateLayout();

    public void ArrangeIcons() => ArrangeIcons(Alignment);

    public void ArrangeIcons(ListViewAlignment value)
    {
        if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ListViewAlignment));
        if (_view is not (View.LargeIcon or View.SmallIcon)) return;
        _arrangeAlignment = value;
        if (!VirtualMode)
        {
            var cell = _view == View.LargeIcon ? LargeCellSize() : SmallCellSize();
            foreach (ListViewItem item in _items)
            {
                if (value == ListViewAlignment.SnapToGrid && item.CustomPosition is { } p)
                    item.CustomPosition = new Point((int)Math.Round((double)p.X / cell.Width) * cell.Width,
                        (int)Math.Round((double)p.Y / cell.Height) * cell.Height);
                else item.CustomPosition = null;
            }
        }
        InvalidateLayout();
    }

    public void RedrawItems(int startIndex, int endIndex, bool invalidateOnly)
    {
        if ((uint)startIndex >= (uint)_items.Count) throw new ArgumentOutOfRangeException(nameof(startIndex));
        if ((uint)endIndex >= (uint)_items.Count) throw new ArgumentOutOfRangeException(nameof(endIndex));
        if (startIndex > endIndex) throw new ArgumentException("The end index cannot precede the start index.");
        EnsureLayout();
        var area = ItemsRectangle;
        if (startIndex == endIndex) area.Intersect(GetItemRect(startIndex));
        else if (_view == View.Details)
        {
            var first = GetItemRect(startIndex);
            var last = GetItemRect(endIndex);
            area.Intersect(Rectangle.Union(first, last));
        }
        if (area.Width > 0 && area.Height > 0) Invalidate(area);
        if (!invalidateOnly) Update();
    }

    public ListViewItem? FindNearestItem(SearchDirectionHint dir, Point point) =>
        FindNearestItem(dir, point.X, point.Y);

    public ListViewItem? FindNearestItem(SearchDirectionHint searchDirection, int x, int y)
    {
        if (_view is not (View.LargeIcon or View.SmallIcon)) throw new InvalidOperationException("Directional searches require an icon view.");
        if (!Enum.IsDefined(searchDirection)) throw new InvalidEnumArgumentException(nameof(searchDirection), (int)searchDirection, typeof(SearchDirectionHint));
        var point = new Point(x, y);
        if (VirtualMode) return SearchVirtual(new SearchForVirtualItemEventArgs(false, false, false, string.Empty, point, searchDirection, 0));
        int index = NearestIndex(point, searchDirection);
        return index < 0 ? null : _items[index];
    }

    internal int NearestIndex(Point point, SearchDirectionHint? direction = null)
    {
        EnsureLayout();
        int best = -1;
        double distance = double.MaxValue;
        void Consider(int index)
        {
            var rect = ContentToClient(ItemLayout(index));
            if (rect.IsEmpty) return;
            double dx = rect.X + rect.Width / 2 - point.X, dy = rect.Y + rect.Height / 2 - point.Y;
            if (direction != null && rect.Contains(point)) return;
            if (direction switch
            {
                SearchDirectionHint.Left => dx >= 0,
                SearchDirectionHint.Right => dx <= 0,
                SearchDirectionHint.Up => dy >= 0,
                SearchDirectionHint.Down => dy <= 0,
                _ => false
            }) return;
            double metric = dx * dx + dy * dy;
            if (metric >= distance) return;
            distance = metric;
            best = index;
        }

        if (VirtualMode)
        {
            var (first, last) = VirtualViewport();
            for (int i = first; i <= last; i++) Consider(i);
        }
        else foreach (int i in _order) Consider(i);
        return best;
    }
}
