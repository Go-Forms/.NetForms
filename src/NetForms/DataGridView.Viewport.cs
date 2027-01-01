using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class DataGridView
{
    // One measurement per layout. Painting a later row should not walk all preceding rows.
    // Row coordinates belong to positions, not row objects. A large virtual
    // grid may have a single template for all of its offscreen positions.
    private readonly List<int> _visibleRows = new();
    private int[] _rowOffsets = Array.Empty<int>();
    private readonly List<DataGridViewColumn> _visibleColumns = new();
    private int _frozenWidth;
    private int _frozenHeight;
    private int _frozenRowCount;
    private int _frozenColumnCount;

    public override Size GetPreferredSize(Size proposedSize)
    {
        // Headers, the sizing margin and configured scroll bars always fit,
        // even when a caller proposes a smaller viewport. Use the same cached
        // band offsets as painting to avoid materializing shared rows.
        EnsureLayout();
        int edge = BorderStyle == BorderStyle.None ? 0 : 2;
        int width = edge + Padding.Horizontal + (RowHeadersVisible ? RowHeadersWidth : 0) +
            ((_scrollBars & ScrollBars.Vertical) != 0 ? SystemInformation.VerticalScrollBarWidth : 0);
        int height = edge + Padding.Vertical + (ColumnHeadersVisible ? ColumnHeadersHeight : 0) +
            ((_scrollBars & ScrollBars.Horizontal) != 0 ? SystemInformation.HorizontalScrollBarHeight : 0);
        return ConstrainPreferredSize(new Size(
            Dimension(width, _content.Width, proposedSize.Width, Padding.Horizontal),
            Dimension(height, _content.Height, proposedSize.Height, Padding.Vertical)));

        static int Dimension(int fixedSize, int content, int proposed, int padding)
        {
            int room = proposed <= 0 ? int.MaxValue : Math.Max(0, proposed - fixedSize - padding - 16);
            return (int)Math.Min(int.MaxValue, (long)fixedSize + 16 + padding + Math.Min(content, room));
        }
    }

    internal void FreezeBands(DataGridViewBand band, bool frozen)
    {
        if (band is DataGridViewColumn column)
        {
            for (int i = column.DisplayIndex; (uint)i < (uint)_columns.Count; i += frozen ? -1 : 1)
                _columns.DisplayOrder[i].SetFrozen(frozen);
        }
        else
        {
            for (int i = band.Index; (uint)i < (uint)_rows.Count; i += frozen ? -1 : 1)
                _rows[i].SetFrozen(frozen);
        }
        InvalidateGridLayout();
    }

    private void MeasureBands()
    {
        int width = 0, height = 0;
        _visibleColumns.Clear();
        _visibleRows.Clear();
        _frozenWidth = _frozenHeight = _frozenRowCount = _frozenColumnCount = 0;
        foreach (var column in _columns.DisplayOrder)
        {
            column.LayoutOffset = width;
            if (!column.Visible) continue;
            _visibleColumns.Add(column);
            width += column.Width;
            if (column.Frozen)
            {
                _frozenWidth = width;
                _frozenColumnCount++;
            }
        }
        int count = _rows.Count;
        if (_rowOffsets.Length <= count || count < _rowOffsets.Length / 4)
            _rowOffsets = new int[count + 1];
        _visibleRows.EnsureCapacity(count);
        for (int i = 0; i < count; i++)
        {
            _rowOffsets[i] = height;
            var row = _rows.SharedRow(i);
            if (!row.VisibleCore) continue;
            _visibleRows.Add(i);
            height += row.HeightAt(i);
            if (row.FrozenCore)
            {
                _frozenHeight = height;
                _frozenRowCount++;
            }
        }
        _rowOffsets[count] = height;
        _content = new Size(width, height);
    }

    // Upper bound gives the band containing a coordinate, including an exact left or top edge.
    private static int AtOffset<T>(List<T> bands, int position) where T : DataGridViewBand
    {
        int low = 0, high = bands.Count;
        while (low < high)
        {
            int mid = low + (high - low) / 2;
            if (bands[mid].LayoutOffset <= position) low = mid + 1;
            else high = mid;
        }
        return low - 1;
    }

    private int RowAtOffset(int position)
    {
        int low = 0, high = _visibleRows.Count;
        while (low < high)
        {
            int mid = low + (high - low) / 2;
            if (_rowOffsets[_visibleRows[mid]] <= position) low = mid + 1;
            else high = mid;
        }
        return low - 1;
    }

    private int AlignedRowOffset(int value)
    {
        if (value <= 0 || _visibleRows.Count <= _frozenRowCount) return 0;
        int maximum = Math.Max(0, _content.Height - CellsRectangle.Height);
        int target = Math.Min(value, maximum) + _frozenHeight;
        int index = Math.Min(_visibleRows.Count - 1, RowAtOffset(target - 1) + 1);
        return _rowOffsets[_visibleRows[index]] - _frozenHeight;
    }

    private int FirstColumnPosition => Math.Max(_frozenColumnCount, AtOffset(_visibleColumns, _scroll.X + _frozenWidth));
    private int FirstRowPosition => Math.Max(_frozenRowCount, RowAtOffset(_scroll.Y + _frozenHeight));

    private int? FirstScrollingRow()
    {
        int start = FirstRowPosition;
        return start < _visibleRows.Count && _frozenHeight < CellsRectangle.Height ? _visibleRows[start] : null;
    }

    private DataGridViewColumn? FirstScrollingColumn()
    {
        int start = FirstColumnPosition;
        return start < _visibleColumns.Count && _frozenWidth < CellsRectangle.Width ? _visibleColumns[start] : null;
    }

    private IEnumerable<DataGridViewColumn> DisplayedColumns()
    {
        int extent = CellsRectangle.Width;
        for (int i = 0; i < _frozenColumnCount && _visibleColumns[i].LayoutOffset < extent; i++)
            yield return _visibleColumns[i];
        if (_frozenWidth >= extent) yield break;
        for (int i = FirstColumnPosition; i < _visibleColumns.Count && _visibleColumns[i].LayoutOffset - _scroll.X < extent; i++)
            yield return _visibleColumns[i];
    }

    private IEnumerable<int> DisplayedRows()
    {
        int extent = CellsRectangle.Height;
        for (int i = 0; i < _frozenRowCount && _rowOffsets[_visibleRows[i]] < extent; i++)
            yield return _visibleRows[i];
        if (_frozenHeight >= extent) yield break;
        for (int i = FirstRowPosition; i < _visibleRows.Count && _rowOffsets[_visibleRows[i]] - _scroll.Y < extent; i++)
            yield return _visibleRows[i];
    }

    public int DisplayedColumnCount(bool includePartialColumns)
    {
        if (!Created) return 0;
        EnsureLayout();
        int count = 0;
        foreach (var column in DisplayedColumns())
            if (includePartialColumns || GetColumnDisplayRectangle(column.Index, true).Width == column.Width) count++;
        return count;
    }

    public int DisplayedRowCount(bool includePartialRow)
    {
        if (!Created) return 0;
        EnsureLayout();
        int count = 0;
        foreach (var row in DisplayedRows())
            if (includePartialRow || GetRowDisplayRectangle(row, true).Height == _rowOffsets[row + 1] - _rowOffsets[row]) count++;
        return count;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DataGridViewCell? FirstDisplayedCell
    {
        get
        {
            if (!Created) return null;
            EnsureLayout();
            var row = _frozenRowCount > 0 ? _visibleRows[0] : FirstScrollingRow();
            var column = _frozenColumnCount > 0 ? _visibleColumns[0] : FirstScrollingColumn();
            return row is int index && column != null ? _rows[index].Cells[column.Index] : null;
        }
        set
        {
            if (value == null) return;
            if (value.DataGridView != this || value.ColumnIndex < 0 || value.RowIndex < 0)
                throw new ArgumentException("The cell must be a data cell in this grid.", nameof(value));
            if (!value.Visible) throw new InvalidOperationException("The cell is not visible.");
            if (!value.OwningRow!.Frozen) FirstDisplayedScrollingRowIndex = value.RowIndex;
            if (!value.OwningColumn!.Frozen) FirstDisplayedScrollingColumnIndex = value.ColumnIndex;
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int FirstDisplayedScrollingRowIndex
    {
        get
        {
            if (!Created) return -1;
            EnsureLayout();
            return FirstScrollingRow() ?? -1;
        }
        set
        {
            if ((uint)value >= (uint)_rows.Count) throw new ArgumentOutOfRangeException(nameof(value));
            var row = _rows.SharedRow(value);
            if (!row.VisibleCore || row.FrozenCore) throw new InvalidOperationException("The row must be visible and scrollable.");
            if (!Created) CreateControl();
            EnsureLayout();
            ScrollTo(_scroll.X, _rowOffsets[value] - _frozenHeight);
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int FirstDisplayedScrollingColumnIndex
    {
        get
        {
            if (!Created) return -1;
            EnsureLayout();
            return FirstScrollingColumn()?.Index ?? -1;
        }
        set
        {
            if ((uint)value >= (uint)_columns.Count) throw new ArgumentOutOfRangeException(nameof(value));
            var column = _columns[value];
            if (!column.Visible || column.Frozen) throw new InvalidOperationException("The column must be visible and scrollable.");
            if (!Created) CreateControl();
            EnsureLayout();
            ScrollTo(column.LayoutOffset - _frozenWidth, _scroll.Y);
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int FirstDisplayedScrollingColumnHiddenWidth
    {
        get
        {
            EnsureLayout();
            return FirstScrollingColumn() is { } first ? _scroll.X + _frozenWidth - first.LayoutOffset : 0;
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int HorizontalScrollingOffset
    {
        get => _scroll.X;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ScrollTo(value, _scroll.Y);
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int VerticalScrollingOffset => _scroll.Y;

    [Category("Action")]
    [Description("Occurs when the grid scrolls.")]
    public event ScrollEventHandler? Scroll;
    protected virtual void OnScroll(ScrollEventArgs e) => Scroll?.Invoke(this, e);

    public Rectangle GetCellDisplayRectangle(int columnIndex, int rowIndex, bool cutOverflow)
    {
        if (columnIndex < -1 || columnIndex >= ColumnCount) throw new ArgumentOutOfRangeException(nameof(columnIndex));
        if (rowIndex < -1 || rowIndex >= RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        EnsureLayout();
        var viewport = ViewportRectangle;
        var column = columnIndex == -1
            ? new Rectangle(viewport.Left, viewport.Top, HeaderWidth, viewport.Height)
            : GetColumnDisplayRectangle(columnIndex, cutOverflow);
        var row = rowIndex == -1
            ? new Rectangle(viewport.Left, viewport.Top, viewport.Width, HeaderHeight)
            : GetRowDisplayRectangle(rowIndex, cutOverflow);
        if (column.Width <= 0 || row.Height <= 0) return Rectangle.Empty;
        return new Rectangle(column.Left, row.Top, column.Width, row.Height);
    }

    public Rectangle GetRowDisplayRectangle(int rowIndex, bool cutOverflow)
    {
        if ((uint)rowIndex >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        EnsureLayout();
        var row = _rows.SharedRow(rowIndex);
        if (!row.VisibleCore) return Rectangle.Empty;
        var viewport = ViewportRectangle;
        int start = CellsRectangle.Top + (row.FrozenCore ? 0 : _frozenHeight);
        int origin = CellsRectangle.Top - (row.FrozenCore ? 0 : _scroll.Y);
        int top = origin + _rowOffsets[rowIndex];
        int bottom = origin + _rowOffsets[rowIndex + 1];
        top = Math.Max(start, top);
        if (cutOverflow) bottom = Math.Min(bottom, viewport.Bottom);
        if (top >= viewport.Bottom || bottom <= top) return Rectangle.Empty;
        return Rectangle.FromLTRB(viewport.Left, top, viewport.Right, bottom);
    }

    public Rectangle GetColumnDisplayRectangle(int columnIndex, bool cutOverflow)
    {
        if ((uint)columnIndex >= (uint)ColumnCount) throw new ArgumentOutOfRangeException(nameof(columnIndex));
        EnsureLayout();
        var column = _columns[columnIndex];
        if (!column.Visible) return Rectangle.Empty;
        var viewport = ViewportRectangle;
        int start = CellsRectangle.Left + (column.Frozen ? 0 : _frozenWidth);
        int left = CellsRectangle.Left + column.LayoutOffset - (column.Frozen ? 0 : _scroll.X);
        int right = left + column.Width;
        left = Math.Max(start, left);
        if (cutOverflow) right = Math.Min(right, viewport.Right);
        if (left >= viewport.Right || right <= left) return Rectangle.Empty;
        return Rectangle.FromLTRB(left, viewport.Top, right, viewport.Bottom);
    }

    public sealed class HitTestInfo : DataGridViewHitTestInfo
    {
        public new static readonly HitTestInfo Nowhere = new(DataGridViewHitTestType.None);

        internal HitTestInfo(DataGridViewHitTestType type, int columnIndex = -1, int rowIndex = -1, int x = -1, int y = -1)
            : base(type, columnIndex, rowIndex) => (ColumnX, RowY) = (x, y);

        public new int ColumnIndex => base.ColumnIndex;
        public new int RowIndex => base.RowIndex;
        public new DataGridViewHitTestType Type => base.Type;
        public int ColumnX { get; }
        public int RowY { get; }

        public override bool Equals(object? value) => value is HitTestInfo other && other.Type == Type &&
            other.ColumnIndex == ColumnIndex && other.RowIndex == RowIndex;
        public override int GetHashCode() => HashCode.Combine(Type, ColumnIndex, RowIndex);
        public override string ToString() => $"{{ Type:{Type}, Column:{ColumnIndex}, Row:{RowIndex} }}";
    }

    public HitTestInfo HitTest(int x, int y)
    {
        EnsureLayout();
        var viewport = ViewportRectangle;
        if (_vVisible && _vscroll.Bounds.Contains(x, y)) return new HitTestInfo(DataGridViewHitTestType.VerticalScrollBar);
        if (_hVisible && _hscroll.Bounds.Contains(x, y)) return new HitTestInfo(DataGridViewHitTestType.HorizontalScrollBar);
        if (!viewport.Contains(x, y)) return HitTestInfo.Nowhere;
        var cells = CellsRectangle;
        bool headerRow = y < cells.Top;
        bool headerColumn = x < cells.Left;
        int column = -1, row = -1;
        if (!headerColumn)
        {
            int offset = x - cells.Left;
            if (offset >= _frozenWidth) offset += _scroll.X;
            if (offset >= _content.Width) return HitTestInfo.Nowhere;
            column = _visibleColumns[AtOffset(_visibleColumns, offset)].Index;
        }
        if (!headerRow)
        {
            int offset = y - cells.Top;
            if (offset >= _frozenHeight) offset += _scroll.Y;
            if (offset >= _content.Height) return HitTestInfo.Nowhere;
            row = _visibleRows[RowAtOffset(offset)];
        }
        var bounds = GetCellDisplayRectangle(column, row, true);
        var type = headerRow
            ? headerColumn ? DataGridViewHitTestType.TopLeftHeader : DataGridViewHitTestType.ColumnHeader
            : headerColumn ? DataGridViewHitTestType.RowHeader : DataGridViewHitTestType.Cell;
        return new HitTestInfo(type, column, row, bounds.Left, bounds.Top);
    }
}
