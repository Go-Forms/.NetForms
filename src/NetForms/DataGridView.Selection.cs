using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace System.Windows.Forms;

public partial class DataGridView
{
    // A selected band and a set of individually selected cells have different states and events.
    // Keep bands compact even when a column spans thousands of virtual rows.
    private readonly SelectionRanges _selectedCells = new();
    private readonly SelectionRanges _selectedRows = new();
    private readonly SelectionRanges _selectedColumns = new();
    private int _selectionDepth;
    private bool _selectionChanged;

    private long SelectedCellCount => _selectedCells.Count + _selectedRows.Count * ColumnCount + _selectedColumns.Count * RowCount;
    private long CellIndex(int column, int row) => column < 0 || row < 0 ? -1 : (long)row * ColumnCount + column;
    private bool CanBatchSelection => GetType() == typeof(DataGridView)
        && RowStateChanged == null && ColumnStateChanged == null && CellStateChanged == null;

    private readonly struct SelectionUpdate : IDisposable
    {
        private readonly DataGridView _owner;

        internal SelectionUpdate(DataGridView owner)
        {
            _owner = owner;
            owner._selectionDepth++;
        }

        public void Dispose()
        {
            if (--_owner._selectionDepth != 0 || !_owner._selectionChanged) return;
            _owner._selectionChanged = false;
            _owner.OnSelectionChanged(EventArgs.Empty);
            _owner.Invalidate();
        }
    }

    private void SelectionStateChanged(DataGridViewElement element)
    {
        _selectionChanged = true;
        NotifyStateChanged(element, DataGridViewElementStates.Selected);
    }

    internal bool IsExplicitlySelected(int columnIndex, int rowIndex) => _selectedCells.Contains(CellIndex(columnIndex, rowIndex));
    internal bool IsRowSelected(int rowIndex) => _selectedRows.Contains(rowIndex);
    internal bool IsColumnSelected(int columnIndex) => _selectedColumns.Contains(columnIndex);
    internal bool IsCellSelected(int columnIndex, int rowIndex) =>
        IsExplicitlySelected(columnIndex, rowIndex) || IsRowSelected(rowIndex) || IsColumnSelected(columnIndex);

    internal void SetCellSelected(int columnIndex, int rowIndex, bool selected)
    {
        using var update = new SelectionUpdate(this);
        if (selected && !MultiSelect) ClearSelectionExcept(columnIndex, rowIndex);
        if (SelectionMode == DataGridViewSelectionMode.FullRowSelect) SetSelectedRowCore(rowIndex, selected);
        else if (SelectionMode == DataGridViewSelectionMode.FullColumnSelect) SetSelectedColumnCore(columnIndex, selected);
        else SetSelectedCellCore(columnIndex, rowIndex, selected);
    }

    protected virtual void SetSelectedCellCore(int columnIndex, int rowIndex, bool selected)
    {
        if ((uint)columnIndex >= (uint)ColumnCount) throw new ArgumentOutOfRangeException(nameof(columnIndex));
        if ((uint)rowIndex >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        if (IsCellSelected(columnIndex, rowIndex) == selected) return;
        using var update = new SelectionUpdate(this);
        // Deselecting one cell in a header-selected band keeps the other cells selected.
        if (IsRowSelected(rowIndex))
        {
            SetSelectedRowCore(rowIndex, false);
            for (int c = 0; c < ColumnCount; c++)
                if (c != columnIndex) SetSelectedCellCore(c, rowIndex, true);
            return;
        }
        if (IsColumnSelected(columnIndex))
        {
            SetSelectedColumnCore(columnIndex, false);
            for (int r = 0; r < RowCount; r++)
                if (r != rowIndex) SetSelectedCellCore(columnIndex, r, true);
            return;
        }
        if (selected) _selectedCells.Add(CellIndex(columnIndex, rowIndex));
        else _selectedCells.Remove(CellIndex(columnIndex, rowIndex));
        if (CellStateChanged != null || GetType() != typeof(DataGridView))
            SelectionStateChanged(_rows[rowIndex].Cells[columnIndex]);
        else _selectionChanged = true;
    }

    internal void SetRowSelected(int rowIndex, bool selected)
    {
        if (!RowSelectionEnabled) return;
        using var update = new SelectionUpdate(this);
        if (selected && !MultiSelect) ClearSelectionExcept(-1, rowIndex);
        SetSelectedRowCore(rowIndex, selected);
    }

    protected virtual void SetSelectedRowCore(int rowIndex, bool selected)
    {
        if ((uint)rowIndex >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        if (!RowSelectionEnabled) return;
        using var update = new SelectionUpdate(this);
        if (_selectedCells.Count != 0)
            foreach (var cell in SelectedCellIndices())
                if (cell.Row == rowIndex) SetSelectedCellCore(cell.Column, rowIndex, false);
        if (selected ? _selectedRows.Add(rowIndex) : _selectedRows.Remove(rowIndex))
        {
            if (RowStateChanged != null || GetType() != typeof(DataGridView)) SelectionStateChanged(_rows[rowIndex]);
            else _selectionChanged = true;
        }
    }

    internal void SetColumnSelected(int columnIndex, bool selected)
    {
        if (!ColumnSelectionEnabled) return;
        using var update = new SelectionUpdate(this);
        if (selected && !MultiSelect) ClearSelectionExcept(columnIndex, -1);
        SetSelectedColumnCore(columnIndex, selected);
    }

    protected virtual void SetSelectedColumnCore(int columnIndex, bool selected)
    {
        if ((uint)columnIndex >= (uint)ColumnCount) throw new ArgumentOutOfRangeException(nameof(columnIndex));
        if (!ColumnSelectionEnabled) return;
        using var update = new SelectionUpdate(this);
        if (_selectedCells.Count != 0)
            foreach (var cell in SelectedCellIndices())
                if (cell.Column == columnIndex) SetSelectedCellCore(columnIndex, cell.Row, false);
        if (selected ? _selectedColumns.Add(columnIndex) : _selectedColumns.Remove(columnIndex))
            SelectionStateChanged(_columns[columnIndex]);
    }

    private IEnumerable<(int Column, int Row)> SelectedCellIndices()
    {
        int width = ColumnCount;
        if (width <= 0) yield break;
        foreach (long index in _selectedCells.NewestFirst())
            yield return ((int)(index % width), (int)(index / width));
    }

    private IEnumerable<(int Column, int Row)> OrderedSelection()
    {
        foreach (int row in _selectedRows.NewestFirst())
            for (int c = 0; c < ColumnCount; c++) yield return (c, row);
        foreach (int column in _selectedColumns.NewestFirst())
            for (int r = 0; r < RowCount; r++) yield return (column, r);
        foreach (var cell in SelectedCellIndices()) yield return cell;
    }

    [Browsable(false)]
    public DataGridViewSelectedCellCollection SelectedCells
    {
        get
        {
            var cells = new List<DataGridViewCell>(checked((int)SelectedCellCount));
            foreach (var (column, row) in OrderedSelection()) cells.Add(_rows[row].Cells[column]);
            return new DataGridViewSelectedCellCollection(cells);
        }
    }

    [Browsable(false)]
    public DataGridViewSelectedRowCollection SelectedRows
    {
        get
        {
            var rows = new List<DataGridViewRow>((int)_selectedRows.Count);
            foreach (int r in _selectedRows.NewestFirst()) rows.Add(_rows[r]);
            return new DataGridViewSelectedRowCollection(rows);
        }
    }

    [Browsable(false)]
    public DataGridViewSelectedColumnCollection SelectedColumns
    {
        get
        {
            var columns = new List<DataGridViewColumn>((int)_selectedColumns.Count);
            foreach (int c in _selectedColumns.NewestFirst()) columns.Add(_columns[c]);
            return new DataGridViewSelectedColumnCollection(columns);
        }
    }

    public void ClearSelection() => ClearSelectionExcept(-1, -1);

    private void ClearSelectionExcept(int column, int row)
    {
        using var update = new SelectionUpdate(this);
        if (CanBatchSelection)
        {
            _selectionChanged |= _selectedCells.ClearExcept(CellIndex(column, row));
            _selectionChanged |= _selectedRows.ClearExcept(column < 0 || SelectionMode == DataGridViewSelectionMode.FullRowSelect ? row : -1);
            _selectionChanged |= _selectedColumns.ClearExcept(row < 0 || SelectionMode == DataGridViewSelectionMode.FullColumnSelect ? column : -1);
            return;
        }
        foreach (var cell in SelectedCellIndices())
            if (cell != (column, row)) SetSelectedCellCore(cell.Column, cell.Row, false);
        foreach (int r in _selectedRows.NewestFirst())
            if (r != row || column >= 0 && SelectionMode != DataGridViewSelectionMode.FullRowSelect)
                SetSelectedRowCore(r, false);
        foreach (int c in _selectedColumns.NewestFirst())
            if (c != column || row >= 0 && SelectionMode != DataGridViewSelectionMode.FullColumnSelect)
                SetSelectedColumnCore(c, false);
    }

    public void SelectAll()
    {
        if (!MultiSelect) return;
        using var update = new SelectionUpdate(this);
        if (CanBatchSelection)
        {
            if (RowSelectionEnabled || ColumnSelectionEnabled)
            {
                _selectionChanged |= _selectedCells.ClearExcept(-1);
                _selectionChanged |= RowSelectionEnabled ? _selectedRows.Fill(RowCount) : _selectedColumns.Fill(ColumnCount);
            }
            else _selectionChanged |= _selectedCells.Fill((long)RowCount * ColumnCount);
            return;
        }
        if (RowSelectionEnabled)
        {
            for (int r = 0; r < RowCount; r++) SetSelectedRowCore(r, true);
        }
        else if (ColumnSelectionEnabled)
        {
            for (int c = 0; c < ColumnCount; c++) SetSelectedColumnCore(c, true);
        }
        else
        {
            for (int r = 0; r < RowCount; r++)
                for (int c = 0; c < ColumnCount; c++) SetSelectedCellCore(c, r, true);
        }
    }

    private void SelectOnlyCell(int column, int row)
    {
        using var update = new SelectionUpdate(this);
        ClearSelectionExcept(column, row);
        if (column < 0 && row >= 0) SetSelectedRowCore(row, true);
        else if (row < 0 && column >= 0) SetSelectedColumnCore(column, true);
        else if (row >= 0 && column >= 0) SetCellSelected(column, row, true);
    }

    private void SelectRangeTo(int column, int row)
    {
        if (_anchor.Column < 0 || _anchor.Row < 0)
        {
            SelectOnlyCell(column, row);
            return;
        }

        using var update = new SelectionUpdate(this);
        ClearSelection();
        int r1 = Math.Min(_anchor.Row, row), r2 = Math.Max(_anchor.Row, row);
        if (column == -1 || SelectionMode == DataGridViewSelectionMode.FullRowSelect)
        {
            for (int r = r1; r <= r2; r++) if (_rows.IsVisible(r)) SetSelectedRowCore(r, true);
            return;
        }

        int start = _columns[_anchor.Column].DisplayIndex, end = _columns[column].DisplayIndex;
        int c1 = Math.Min(start, end), c2 = Math.Max(start, end);
        if (row == -1 || SelectionMode == DataGridViewSelectionMode.FullColumnSelect)
        {
            for (int c = c1; c <= c2; c++)
            {
                var current = _columns.DisplayOrder[c];
                if (current.Visible) SetSelectedColumnCore(current.Index, true);
            }
            return;
        }

        for (int r = r1; r <= r2; r++)
        {
            if (!_rows.IsVisible(r)) continue;
            for (int c = c1; c <= c2; c++)
            {
                var current = _columns.DisplayOrder[c];
                if (current.Visible) SetSelectedCellCore(current.Index, r, true);
            }
        }
    }

    private void TrimSelection()
    {
        _selectedCells.Trim((long)RowCount * ColumnCount);
        _selectedRows.Trim(RowCount);
        _selectedColumns.Trim(ColumnCount);
    }

    internal void ShiftSelection(int index, int delta, bool columns)
    {
        int Shift(int value) => value < index ? value : delta < 0 && value == index ? -1 : value + delta;
        (columns ? _selectedColumns : _selectedRows).Shift(index, delta);
        if (columns) _selectedCells.Shift(index, delta, ColumnCount - delta);
        else _selectedCells.Shift((long)index * ColumnCount, (long)delta * ColumnCount);
        _anchor = columns ? (Shift(_anchor.Column), _anchor.Row) : (_anchor.Column, Shift(_anchor.Row));
    }
}
