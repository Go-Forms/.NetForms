using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public delegate void ColumnReorderedEventHandler(object? sender, ColumnReorderedEventArgs e);
public delegate void ColumnWidthChangedEventHandler(object? sender, ColumnWidthChangedEventArgs e);
public delegate void ColumnWidthChangingEventHandler(object? sender, ColumnWidthChangingEventArgs e);

public class ColumnReorderedEventArgs : CancelEventArgs
{
    public ColumnReorderedEventArgs(int oldDisplayIndex, int newDisplayIndex, ColumnHeader? header)
    {
        OldDisplayIndex = oldDisplayIndex;
        NewDisplayIndex = newDisplayIndex;
        Header = header;
    }

    public int OldDisplayIndex { get; }
    public int NewDisplayIndex { get; }
    public ColumnHeader? Header { get; }
}

public class ColumnWidthChangedEventArgs : EventArgs
{
    public ColumnWidthChangedEventArgs(int columnIndex) => ColumnIndex = columnIndex;
    public int ColumnIndex { get; }
}

public class ColumnWidthChangingEventArgs : CancelEventArgs
{
    public ColumnWidthChangingEventArgs(int columnIndex, int newWidth) : this(columnIndex, newWidth, false) { }
    public ColumnWidthChangingEventArgs(int columnIndex, int newWidth, bool cancel) : base(cancel)
    {
        ColumnIndex = columnIndex;
        NewWidth = newWidth;
    }

    public int ColumnIndex { get; }
    public int NewWidth { get; set; }
}

public partial class ListView
{
    private bool _rightToLeftLayout;
    private bool MirroredColumns => _rightToLeftLayout && RightToLeft == RightToLeft.Yes;

    [Category("Behavior")]
    [Description("Allows the user to drag column headers into a different order.")]
    [DefaultValue(false)]
    public bool AllowColumnReorder { get; set; }

    [Category("Appearance")]
    [Description("Mirrors the layout when the reading direction is right to left.")]
    [Localizable(true)]
    [DefaultValue(false)]
    public virtual bool RightToLeftLayout
    {
        get => _rightToLeftLayout;
        set
        {
            if (_rightToLeftLayout == value) return;
            _rightToLeftLayout = value;
            InvalidateLayout();
            OnRightToLeftLayoutChanged(EventArgs.Empty);
        }
    }

    [Category("Property Changed")]
    [Description("Occurs when the layout mirroring setting changes.")]
    public event EventHandler? RightToLeftLayoutChanged;
    protected virtual void OnRightToLeftLayoutChanged(EventArgs e) => RightToLeftLayoutChanged?.Invoke(this, e);

    [Category("Property Changed")]
    [Description("Occurs before a user reorders a column.")]
    public event ColumnReorderedEventHandler? ColumnReordered;
    protected virtual void OnColumnReordered(ColumnReorderedEventArgs e) => ColumnReordered?.Invoke(this, e);

    [Category("Property Changed")]
    [Description("Occurs after a column changes width.")]
    public event ColumnWidthChangedEventHandler? ColumnWidthChanged;
    protected virtual void OnColumnWidthChanged(ColumnWidthChangedEventArgs e) => ColumnWidthChanged?.Invoke(this, e);

    [Category("Property Changed")]
    [Description("Occurs while the user is changing the width of a column.")]
    public event ColumnWidthChangingEventHandler? ColumnWidthChanging;
    protected virtual void OnColumnWidthChanging(ColumnWidthChangingEventArgs e) => ColumnWidthChanging?.Invoke(this, e);

    internal void ColumnResized(ColumnHeader column)
    {
        ColumnsChanged();
        if (Created) OnColumnWidthChanged(new ColumnWidthChangedEventArgs(column.Index));
    }

    // Display and collection indices are independent. The first collection column always
    // contains the icon, checkbox and item label, even after it has moved horizontally.
    private Rectangle ColumnBounds(ColumnHeader column, Rectangle row)
    {
        int x = MirroredColumns ? ItemsRectangle.Right + _scroll.X - column.DisplayOffset - column.Width
            : ItemsRectangle.Left - _scroll.X + column.DisplayOffset;
        return new Rectangle(x, row.Top, column.Width, row.Height);
    }

    private Rectangle PrimaryBounds(Rectangle row) =>
        _view == View.Details && _columns.Count > 0 ? ColumnBounds(_columns[0], row) : row;

    internal Rectangle GetSubItemBounds(int rowIndex, int columnIndex)
    {
        if ((uint)rowIndex >= (uint)_items.Count || (uint)columnIndex >= (uint)_columns.Count || _view != View.Details)
            return Rectangle.Empty;
        return ColumnBounds(_columns[columnIndex], GetItemRect(rowIndex));
    }

    private int ColumnAtX(int x)
    {
        foreach (var column in _columns.DisplayOrder)
        {
            var bounds = ColumnBounds(column, HeaderRectangle);
            if (x >= bounds.Left && x < bounds.Right) return column.Index;
        }
        return -1;
    }

    private ColumnHeader? _resizingColumn;
    private int _resizeOrigin;
    private int _resizeWidth;

    private bool BeginColumnResize(Point location)
    {
        if (HeaderHeight == 0 || !HeaderRectangle.Contains(location)) return false;
        foreach (var column in _columns.DisplayOrder)
        {
            var bounds = ColumnBounds(column, HeaderRectangle);
            int edge = MirroredColumns ? bounds.Left : bounds.Right;
            if (Math.Abs(location.X - edge) > 3) continue;
            _resizingColumn = column;
            _resizeOrigin = location.X;
            _resizeWidth = column.Width;
            Capture = true;
            return true;
        }
        return false;
    }

    private void ResizeColumnAt(int x)
    {
        if (_resizingColumn is not { } column || column.ListView != this) return;
        int width = Math.Max(0, _resizeWidth + (x - _resizeOrigin) * (MirroredColumns ? -1 : 1));
        if (width == column.Width) return;
        var args = new ColumnWidthChangingEventArgs(column.Index, width);
        OnColumnWidthChanging(args);
        if (!args.Cancel && column.ListView == this) column.Width = Math.Max(0, args.NewWidth);
    }

    private void ReorderColumn(int from, int to)
    {
        if (!AllowColumnReorder || (uint)from >= (uint)_columns.Count || (uint)to >= (uint)_columns.Count) return;
        var source = _columns[from];
        var target = _columns[to];
        var args = new ColumnReorderedEventArgs(source.DisplayIndex, target.DisplayIndex, source);
        OnColumnReordered(args);
        if (!args.Cancel && source.ListView == this && target.ListView == this)
            source.DisplayIndex = target.DisplayIndex;
    }
}
