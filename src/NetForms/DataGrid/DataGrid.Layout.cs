using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class DataGrid
{
    [Flags]
    public enum HitTestType
    {
        None = 0, Cell = 1, ColumnHeader = 2, RowHeader = 4, ColumnResize = 8, RowResize = 16,
        Caption = 32, ParentRows = 64
    }

    public sealed class HitTestInfo
    {
        public static readonly HitTestInfo Nowhere = new(HitTestType.None);
        internal HitTestInfo(HitTestType type, int row = -1, int col = -1) => (Type, Row, Column) = (type, row, col);
        public int Column { get; }
        public int Row { get; }
        public HitTestType Type { get; }
        public override bool Equals(object? value) =>
            value is HitTestInfo info && info.Row == Row && info.Column == Column && info.Type == Type;
        public override int GetHashCode() => HashCode.Combine(Type, Row, Column);
        public override string ToString() => $"{{ {Type},{Row},{Column} }}";
    }

    private readonly Dictionary<int, int> _rowHeights = new();
    private readonly List<int> _specialRows = new();
    private readonly List<int> _extraHeight = new();
    private int[] _edges = [0];
    private bool _layingOut;
    private Point _offset;
    private Rectangle _caption, _parentArea, _headers, _cells;
    private int _baseHeight, _minimumHeight, _rowHeaderWidth;
    private int _firstRow, _lastRow, _firstColumn, _lastColumn;
    private bool Mirrored => RightToLeft == RightToLeft.Yes;
    private int LinkHeight => Font.Height + 4;
    private int LineWidth => (_style?.GridLineStyle ?? GridLineStyle) == DataGridLineStyle.None ? 0 : 1;
    private int TotalHeight => RowTop(RowCount);
    private int TotalWidth => _edges[^1];

    [Browsable(false)] public int FirstVisibleColumn => _firstColumn;
    [Browsable(false)] public int VisibleColumnCount => Math.Max(0, _lastColumn - _firstColumn + 1);
    [Browsable(false)] public int VisibleRowCount => Math.Max(0, _lastRow - _firstRow + 1);

    protected override void OnResize(EventArgs e) { base.OnResize(e); RefreshGridStyle(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); RefreshGridStyle(); }
    protected override void OnRightToLeftChanged(EventArgs e) { base.OnRightToLeftChanged(e); RefreshGridStyle(); }

    // Only resized or expanded rows need a stored height. Both hit testing and scrolling
    // jump to the first visible row without walking all the rows before it.
    private int RowTop(int row)
    {
        int position = _specialRows.BinarySearch(row);
        if (position < 0) position = ~position;
        return (int)Math.Min(int.MaxValue, (long)_baseHeight * row + (position == 0 ? 0 : _extraHeight[position - 1]));
    }

    private int RowAt(int logicalY)
    {
        if (logicalY < 0 || logicalY >= TotalHeight) return -1;
        if (_specialRows.Count == 0) return logicalY / _baseHeight;
        int lo = 0, hi = RowCount;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (RowTop(mid + 1) <= logicalY) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private int ColumnAt(int logicalX)
    {
        if (logicalX < 0 || logicalX >= TotalWidth) return -1;
        int index = Array.BinarySearch(_edges, logicalX);
        if (index < 0) return ~index - 1;
        while (index < ColumnCount && _edges[index + 1] == logicalX) index++;
        return index == ColumnCount ? -1 : index;
    }

    private int RowHeight(int row) => Math.Max(_minimumHeight, _rowHeights.GetValueOrDefault(row, _baseHeight));
    private int CellWidth(int col) => _edges[col + 1] - _edges[col];

    private int MeasureColumn(int index)
    {
        var column = _columns[index];
        int size = TextRenderer.MeasureText(column.HeaderText, _style?.HeaderFont ?? HeaderFont).Width + 18;
        if (_manager == null || RowCount == 0) return size;
        using var bitmap = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(bitmap);
        for (int row = 0; row < RowCount; row++)
        {
            var value = column.GetColumnValueAtRow(_manager, row);
            size = Math.Max(size, column.GetPreferredSize(graphics, value).Width);
        }
        return size;
    }

    private void LayoutGrid()
    {
        if (!_initialized || _layingOut || _disposing) return;
        _layingOut = true;
        try
        {
            _minimumHeight = 3;
            int width = _style?.PreferredColumnWidth ?? PreferredColumnWidth;
            if (_edges.Length != ColumnCount + 1) _edges = new int[ColumnCount + 1];
            for (int i = 0; i < ColumnCount; i++)
            {
                _minimumHeight = Math.Max(_minimumHeight, _columns[i].GetMinimumHeight());
                int w = _columns[i].WidthOrDefault(width);
                if (w == -1) w = MeasureColumn(i);
                _edges[i + 1] = (int)Math.Min(int.MaxValue, (long)_edges[i] + w);
            }
            _baseHeight = Math.Max(_minimumHeight, _style?.PreferredRowHeight ?? PreferredRowHeight);
            _specialRows.Clear();
            _extraHeight.Clear();
            _specialRows.AddRange(_rowHeights.Keys);
            if (AllowNavigation)
                foreach (int row in _expanded) if (!_rowHeights.ContainsKey(row)) _specialRows.Add(row);
            _specialRows.Sort();
            int extra = 0;
            foreach (int row in _specialRows)
            {
                extra += RowHeight(row) - _baseHeight;
                if (AllowNavigation && _expanded.Contains(row)) extra += _relations.Count * LinkHeight;
                _extraHeight.Add(extra);
            }

            int border = BorderStyle == BorderStyle.None ? 0 : BorderStyle == BorderStyle.FixedSingle ? 1 : 2;
            var inner = new Rectangle(border, border, Math.Max(0, Width - 2 * border), Math.Max(0, Height - 2 * border));
            _caption = TakeTop(ref inner, CaptionVisible ? CaptionFont.Height + 7 : 0);
            _parentArea = TakeTop(ref inner, ParentRowsVisible ? _parents.Count * LinkHeight : 0);
            var view = inner;
            var headerFont = _style?.HeaderFont ?? HeaderFont;
            _headers = TakeTop(ref inner, (_style?.ColumnHeadersVisible ?? ColumnHeadersVisible) ? headerFont.Height + 6 : 0);
            _rowHeaderWidth = (_style?.RowHeadersVisible ?? RowHeadersVisible)
                ? Math.Min(inner.Width, _style?.RowHeaderWidth ?? RowHeaderWidth) : 0;
            const int bar = ScrollBarCore.Thickness;
            bool vertical = TotalHeight > inner.Height;
            bool horizontal = TotalWidth > inner.Width - _rowHeaderWidth - (vertical ? bar : 0);
            vertical |= TotalHeight > inner.Height - (horizontal ? bar : 0);
            horizontal |= TotalWidth > inner.Width - _rowHeaderWidth - (vertical ? bar : 0);
            int v = vertical ? Math.Min(bar, inner.Width) : 0;
            int h = horizontal ? Math.Min(bar, inner.Height) : 0;
            _headers.Width = Math.Max(0, inner.Width - v);
            if (Mirrored) _headers.X += v;
            _cells = new Rectangle(inner.X + (Mirrored ? v : _rowHeaderWidth), inner.Y,
                Math.Max(0, inner.Width - _rowHeaderWidth - v), inner.Height - h);
            _vertical.Bounds = new Rectangle(Mirrored ? view.X : view.Right - v, view.Y, v, view.Height - h);
            _horizontal.Bounds = new Rectangle(_headers.Left, view.Bottom - h, _headers.Width, h);
            _horizontal.RightToLeft = RightToLeft;
            _vertical.Visible = vertical;
            _horizontal.Visible = horizontal;
            _horizontal.Maximum = Math.Max(0, TotalWidth - 1);
            _horizontal.LargeChange = Math.Max(1, _cells.Width);
            _horizontal.SmallChange = Math.Max(1, Font.Height);
            _vertical.Maximum = Math.Max(0, TotalHeight - 1);
            _vertical.LargeChange = Math.Max(1, _cells.Height);
            _vertical.SmallChange = _baseHeight;
            ScrollTo(_offset.X, _offset.Y, false);
        }
        finally { _layingOut = false; }

        static Rectangle TakeTop(ref Rectangle rect, int height)
        {
            int used = Math.Min(rect.Height, height);
            var result = new Rectangle(rect.X, rect.Y, rect.Width, used);
            rect.Y += used;
            rect.Height -= used;
            return result;
        }
    }

    private void ScrollTo(int x, int y, bool raise = true)
    {
        var old = _offset;
        _offset = new Point(Math.Clamp(x, 0, Math.Max(0, TotalWidth - Math.Max(1, _cells.Width))),
            Math.Clamp(y, 0, Math.Max(0, TotalHeight - Math.Max(1, _cells.Height))));
        _horizontal.Value = _offset.X;
        _vertical.Value = _offset.Y;
        _firstColumn = Math.Max(0, ColumnAt(_offset.X));
        _lastColumn = _cells.Width == 0 ? -1 : ColumnAt(Math.Min(TotalWidth, _offset.X + _cells.Width) - 1);
        _firstRow = Math.Max(0, RowAt(_offset.Y));
        _lastRow = _cells.Height == 0 ? -1 : RowAt(Math.Min(TotalHeight, _offset.Y + _cells.Height) - 1);
        int c = _editing == null ? -1 : _columns.IndexOf(_editing);
        if (_editing is DataGridTextBoxColumn text && (uint)_editRow < (uint)RowCount && c >= 0)
        {
            var visible = Rectangle.Intersect(_cells, CellRect(_editRow, c));
            text.PositionEditor(visible, visible.Width > 3 && visible.Height > 3);
        }
        if (old == _offset || !raise) return;
        OnScroll(EventArgs.Empty);
        Invalidate();
    }

    protected virtual void GridHScrolled(object sender, ScrollEventArgs se) => ScrollTo(se.NewValue, _offset.Y);
    protected virtual void GridVScrolled(object sender, ScrollEventArgs se) => ScrollTo(_offset.X, se.NewValue);
    private void EnsureVisible()
    {
        int c = _current.ColumnNumber, r = _current.RowNumber;
        if (c < 0 || c >= _edges.Length - 1 || r < 0 || r >= RowCount || _layingOut) return;
        static int Fit(int old, int start, int end, int length) =>
            start < old || end - start >= length ? start : Math.Max(old, end - length);
        ScrollTo(Fit(_offset.X, _edges[c], _edges[c + 1], _cells.Width),
            Fit(_offset.Y, RowTop(r), RowTop(r) + RowHeight(r), _cells.Height));
    }

    public Rectangle GetCurrentCellBounds() => _current.RowNumber < 0 ? Rectangle.Empty : GetCellBounds(_current);
    public Rectangle GetCellBounds(int row, int col) { CheckCell(row, col); return CellRect(row, col); }
    public Rectangle GetCellBounds(DataGridCell dgc) => GetCellBounds(dgc.RowNumber, dgc.ColumnNumber);

    private int ColumnX(int col) => Mirrored
        ? _cells.Right - (_edges[col + 1] - _offset.X) : _cells.Left + (_edges[col] - _offset.X);
    private int RowY(int row) => _cells.Top + RowTop(row) - _offset.Y;
    private Rectangle CellRect(int row, int col) => new(ColumnX(col), RowY(row), CellWidth(col), RowHeight(row));
    private Rectangle HeaderRect(int col) => new(ColumnX(col), _headers.Y, CellWidth(col), _headers.Height);
    private Rectangle RowHeader(int row) => new(Mirrored ? _cells.Right : _headers.Left, RowY(row), _rowHeaderWidth, RowHeight(row));

    internal Rectangle HeaderScreenBounds(DataGridColumnStyle column)
    {
        int index = _columns.IndexOf(column);
        return index < 0 ? Rectangle.Empty : RectangleToScreen(Rectangle.Intersect(HeaderRect(index), _headers));
    }

    public HitTestInfo HitTest(int x, int y) => HitTest(new Point(x, y));
    public new HitTestInfo HitTest(Point position)
    {
        if (_caption.Contains(position)) return new(HitTestType.Caption);
        if (_parentArea.Contains(position)) return new(HitTestType.ParentRows);
        if (position.X < _headers.Left || position.X >= _headers.Right) return HitTestInfo.Nowhere;
        int x = (Mirrored ? _cells.Right - 1 - position.X : position.X - _cells.Left);
        int c = x < 0 ? -1 : ColumnAt(x + _offset.X);
        if (_headers.Contains(position))
        {
            if (c < 0) return HitTestInfo.Nowhere;
            bool resize = Math.Abs(x + _offset.X - _edges[c + 1]) <= 3;
            return new(resize ? HitTestType.ColumnResize : HitTestType.ColumnHeader, -1, c);
        }
        if (position.Y < _cells.Top || position.Y >= _cells.Bottom) return HitTestInfo.Nowhere;
        int r = RowAt(position.Y - _cells.Top + _offset.Y);
        if (r < 0) return HitTestInfo.Nowhere;
        if (x < 0)
            return new(Math.Abs(position.Y - RowY(r) - RowHeight(r)) <= 3 ? HitTestType.RowResize : HitTestType.RowHeader, r);
        return c < 0 ? HitTestInfo.Nowhere : new(HitTestType.Cell, r, c);
    }
}
