using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class DataGridView
{
    private ToolTip? _cellToolTip;
    private bool _throughMouseClick;

    protected virtual DataGridViewColumnCollection CreateColumnsInstance() => new(this);
    protected virtual DataGridViewRowCollection CreateRowsInstance() => new(this);

    protected virtual void AccessibilityNotifyCurrentCellChanged(Point cellAddress)
    {
        if (cellAddress.X < 0 || cellAddress.Y < 0 || !IsHandleCreated) return;
        int child = cellAddress.Y + (ColumnHeadersVisible ? 1 : 0);
        AccessibilityNotifyClients(AccessibleEvents.Focus, child);
        AccessibilityNotifyClients(AccessibleEvents.Selection, child);
    }

    protected virtual bool SetCurrentCellAddressCore(int columnIndex, int rowIndex, bool setAnchorCellAddress,
        bool validateCurrentCell, bool throughMouseClick)
    {
        if (columnIndex < -1 || columnIndex >= ColumnCount || rowIndex == -1 && columnIndex >= 0)
            throw new ArgumentOutOfRangeException(nameof(columnIndex));
        if (rowIndex < -1 || rowIndex >= RowCount || columnIndex == -1 && rowIndex >= 0)
            throw new ArgumentOutOfRangeException(nameof(rowIndex));
        var cell = columnIndex == -1 ? null : this[columnIndex, rowIndex];
        if (cell != null && (!cell.OwningColumn!.Visible || !cell.OwningRow!.Visible))
            throw new InvalidOperationException("The current cell cannot be in a hidden row or column.");

        bool previous = _throughMouseClick;
        _throughMouseClick = throughMouseClick;
        try
        {
            if (!MoveToCell(cell, validateCurrentCell)) return false;
            if (setAnchorCellAddress) _anchor = (columnIndex, rowIndex);
            return true;
        }
        finally { _throughMouseClick = previous; }
    }

    private bool SetCurrentCell(DataGridViewCell? cell, bool validate = true, bool throughMouseClick = false) =>
        SetCurrentCellAddressCore(cell?.ColumnIndex ?? -1, cell?.RowIndex ?? -1, false, validate, throughMouseClick);

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (_currentCell is { } cell) cell.DispatchKeyUp(e, cell.RowIndex);
        base.OnKeyUp(e);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (_currentCell is { } cell) cell.DispatchKeyPress(e, cell.RowIndex);
        base.OnKeyPress(e);
    }

    protected bool ProcessUpKey(Keys keyData) => MoveCurrentCell(Keys.Up, keyData & Keys.Modifiers);
    protected bool ProcessDownKey(Keys keyData) => MoveCurrentCell(Keys.Down, keyData & Keys.Modifiers);
    protected bool ProcessLeftKey(Keys keyData) => MoveCurrentCell(Keys.Left, keyData & Keys.Modifiers);
    protected bool ProcessRightKey(Keys keyData) => MoveCurrentCell(Keys.Right, keyData & Keys.Modifiers);
    protected bool ProcessHomeKey(Keys keyData) => MoveCurrentCell(Keys.Home, keyData & Keys.Modifiers);
    protected bool ProcessEndKey(Keys keyData) => MoveCurrentCell(Keys.End, keyData & Keys.Modifiers);
    protected bool ProcessNextKey(Keys keyData) => MoveCurrentCell(Keys.PageDown, keyData & Keys.Modifiers);
    protected bool ProcessPriorKey(Keys keyData) => MoveCurrentCell(Keys.PageUp, keyData & Keys.Modifiers);

    protected bool ProcessF3Key(Keys keyData)
    {
        if ((keyData & (Keys.Alt | Keys.Control)) != 0 ||
            _currentCell?.OwningColumn is not { SortMode: DataGridViewColumnSortMode.Automatic } column)
            return false;
        SortByColumn(column);
        return true;
    }

    private void SortByColumn(DataGridViewColumn column)
    {
        if (IsBound && (_boundList is not IBindingList { SupportsSorting: true } || !IsBoundColumn(column.Index))) return;
        var direction = _sortedColumn == column && _sortOrder == SortOrder.Ascending
            ? ListSortDirection.Descending : ListSortDirection.Ascending;
        Sort(column, direction);
    }

    protected bool ProcessSpaceKey(Keys keyData)
    {
        var cell = _currentCell;
        if (cell == null) return false;
        if ((keyData & Keys.Modifiers) == Keys.Shift)
        {
            if (SelectionMode == DataGridViewSelectionMode.FullColumnSelect) SetColumnSelected(cell.ColumnIndex, true);
            else if (ColumnSelectionEnabled) SelectOnlyCell(cell.ColumnIndex, -1);
            else if (RowSelectionEnabled) SelectOnlyCell(-1, cell.RowIndex);
            else return false;
            return true;
        }
        if ((keyData & Keys.Modifiers) != 0 || cell is not (DataGridViewCheckBoxCell or DataGridViewButtonCell or DataGridViewLinkCell))
            return false;
        var args = CellArgs(cell);
        RaiseCellClick(args);
        if (cell.DataGridView == this) RaiseCellContentClick(args);
        return true;
    }

    protected bool ProcessControlShiftF10Keys(Keys keyData)
    {
        if ((keyData & Keys.Modifiers) != (Keys.Control | Keys.Shift) || _currentCell is not { } cell) return false;
        string? text = cell.ToolTipText;
        if (string.IsNullOrEmpty(text) && ShowCellErrors) text = cell.ErrorText;
        if (string.IsNullOrEmpty(text)) text = cell.FormattedValue?.ToString();
        ShowCellTip(cell, cell.RowIndex, text);
        return true;
    }

    private void ShowCellTip(DataGridViewCell cell, int rowIndex, string? text)
    {
        if (!ShowCellToolTips || cell.DataGridView != this || !Visible || string.IsNullOrEmpty(text)) return;
        var rect = GetCellDisplayRectangle(cell.ColumnIndex, rowIndex, true);
        if (rect.IsEmpty) return;
        _cellToolTip ??= new ToolTip();
        _cellToolTip.Show(text, this, new Point(rect.Left, rect.Bottom), _cellToolTip.AutoPopDelay);
    }

    protected bool ProcessAKey(Keys keyData)
    {
        if ((keyData & Keys.Modifiers) != Keys.Control || !MultiSelect || IsCurrentCellInEditMode) return false;
        SelectAll();
        return true;
    }

    protected bool ProcessDeleteKey(Keys keyData)
    {
        if (IsCurrentCellInEditMode || !AllowUserToDeleteRows || IsBound && !CanRemoveBoundRows || SelectedRows.Count == 0) return false;
        DeleteSelectedRows();
        return true;
    }

    protected bool ProcessInsertKey(Keys keyData)
    {
        if ((keyData & Keys.Modifiers) != Keys.Control || IsCurrentCellInEditMode ||
            ClipboardCopyMode == DataGridViewClipboardCopyMode.Disable) return false;
        if (GetClipboardContent() is { } data && !Clipboard.TryAsyncText(data.GetText())) Clipboard.SetDataObject(data, true);
        return true;
    }

    protected bool ProcessZeroKey(Keys keyData)
    {
        if ((keyData & Keys.Modifiers) != Keys.Control || _currentCell is not { ReadOnly: false } cell) return false;
        if (!IsCurrentCellInEditMode && !BeginEditInternal(selectAll: true)) return false;
        object? nullValue = cell.InheritedStyle.NullValue;
        if (_editingControl is IDataGridViewEditingControl editor)
            editor.EditingControlFormattedValue = nullValue ?? string.Empty;
        else if (cell is IDataGridViewEditingCell editingCell)
            editingCell.EditingCellFormattedValue = nullValue;
        else return false;
        NotifyCurrentCellDirty(true);
        return true;
    }
}
