using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace System.Windows.Forms;

public partial class DataGrid
{
    private DataGridColumnStyle? _editing;
    private int _editRow = -1;
    private bool _committing;

    internal void ColumnDisconnecting(DataGridColumnStyle column)
    {
        if (_editing == column) CancelEditing();
    }

    protected internal virtual void ColumnStartedEditing(Rectangle bounds) => Invalidate(bounds);
    protected internal virtual void ColumnStartedEditing(Control editingControl) => ColumnStartedEditing(editingControl.Bounds);
    internal void NotifyEditing(Control control) => ColumnStartedEditing(control);

    public bool BeginEdit(DataGridColumnStyle gridColumn, int rowNumber) => StartEdit(gridColumn, rowNumber, null);
    private bool StartEdit(DataGridColumnStyle column, int row, string? displayText)
    {
        int c = _columns.IndexOf(column);
        if (c < 0 || (uint)row >= (uint)RowCount || _manager == null || !_manager.AllowEdit ||
            ReadOnly || _style?.ReadOnly == true || column.ReadOnly || column.PropertyDescriptor?.IsReadOnly == true) return false;
        if (_editing == column && _editRow == row) return true;
        if (!MoveTo(row, c)) return false;
        _editing = column;
        _editRow = row;
        var bounds = Rectangle.Intersect(CellRect(row, c), _cells);
        try { column.Edit(_manager, row, bounds, false, displayText, bounds.Width > 3 && bounds.Height > 3); }
        catch
        {
            _editing = null;
            _editRow = -1;
            throw;
        }
        Invalidate();
        return true;
    }

    public bool EndEdit(DataGridColumnStyle gridColumn, int rowNumber, bool shouldAbort)
    {
        if (_editing == null || _editing != gridColumn || rowNumber != _editRow || _manager == null || _committing)
            return false;
        _committing = true;
        bool hadFocus = ContainsFocus;
        try
        {
            if (shouldAbort) gridColumn.Abort(rowNumber);
            else if (!gridColumn.Commit(_manager, rowNumber)) return false;
            _editing = null;
            _editRow = -1;
            gridColumn.ConcedeFocus();
            if (hadFocus && !_disposing && !Focused) Focus();
            Invalidate();
            return true;
        }
        finally { _committing = false; }
    }

    private bool FinishEdit() => _editing == null || EndEdit(_editing, _editRow, false);

    protected virtual void CancelEditing()
    {
        if (_editing != null) EndEdit(_editing, _editRow, true);
    }

    private bool Toggle(DataGridBoolColumn column, int row)
    {
        if (!BeginEdit(column, row)) return false;
        column.Toggle();
        ColumnStartedEditing(GetCurrentCellBounds());
        return EndEdit(column, row, false);
    }

    protected virtual string GetOutputTextDelimiter() => "\t";
    private void CopySelection()
    {
        if (_selected.Count == 0)
        {
            if (_current.RowNumber >= 0) Clipboard.CopyTextFromControl(Convert.ToString(this[_current]) ?? string.Empty);
            return;
        }

        var rows = new List<int>(_selected);
        rows.Sort();
        string delimiter = GetOutputTextDelimiter();
        var result = new StringBuilder();
        foreach (int row in rows)
        {
            if (row != rows[0]) result.AppendLine();
            for (int c = 0; c < ColumnCount; c++)
            {
                if (c > 0) result.Append(delimiter);
                result.Append(this[row, c]);
            }
        }
        Clipboard.CopyTextFromControl(result.ToString());
    }

    protected bool ProcessTabKey(Keys keyData)
    {
        if (_current.RowNumber < 0 || !FinishEdit()) return _editing != null;
        int direction = (keyData & Keys.Shift) == 0 ? 1 : -1;
        int col = _current.ColumnNumber + direction, row = _current.RowNumber;
        if (col >= ColumnCount) { row++; col = 0; }
        if (col < 0) { row--; col = ColumnCount - 1; }
        return MoveTo(row, col);
    }

    protected bool ProcessGridKey(KeyEventArgs ke)
    {
        int row = CurrentRowIndex, col = CurrentCell.ColumnNumber;
        if (ke.Alt && ke.KeyCode == Keys.Left && _parents.Count > 0) { NavigateBack(); return true; }
        if (row < 0 || col < 0) return false;
        var column = _columns[col];
        switch (ke.KeyCode)
        {
            case Keys.F2: return BeginEdit(column, row);
            case Keys.Escape:
                if (_editing == null) return false;
                CancelEditing();
                return true;
            case Keys.Tab: return ProcessTabKey(ke.KeyData);
            case Keys.Return:
                if (!FinishEdit()) return true;
                row += ke.Shift ? -1 : 1;
                break;
            case Keys.Space when ke.Shift: Select(row); return true;
            case Keys.Space when column is DataGridBoolColumn check: return Toggle(check, row);
            case Keys.D0 when ke.Control:
            case Keys.NumPad0 when ke.Control:
                if (!BeginEdit(column, row)) return false;
                column.EnterNullValue();
                return EndEdit(column, row, false);
            case Keys.Delete when _selected.Count > 0 && !ReadOnly && _style?.ReadOnly != true && _manager!.AllowRemove:
                if (!FinishEdit()) return true;
                var removing = new List<int>(_selected);
                removing.Sort();
                for (int i = removing.Count - 1; i >= 0; i--) _manager.RemoveAt(removing[i]);
                if (_manager.List is not System.ComponentModel.IBindingList) _manager.Refresh();
                return true;
            case Keys.C when ke.Control: CopySelection(); return true;
            case Keys.A when ke.Control:
                for (int i = 0; i < RowCount; i++) _selected.Add(i);
                Invalidate();
                return true;
            case Keys.Add when ke.Control: Expand(row); return true;
            case Keys.Subtract when ke.Control: Collapse(row); return true;
            case Keys.Home: col = 0; if (ke.Control) row = 0; break;
            case Keys.End: col = ColumnCount - 1; if (ke.Control) row = RowCount - 1; break;
            case Keys.Left: col += Mirrored ? 1 : -1; break;
            case Keys.Right: col += Mirrored ? -1 : 1; break;
            case Keys.Up: row--; break;
            case Keys.Down: row++; break;
            case Keys.PageUp: row -= Math.Max(1, VisibleRowCount - 1); break;
            case Keys.PageDown: row += Math.Max(1, VisibleRowCount - 1); break;
            default: return false;
        }
        row = Math.Clamp(row, 0, RowCount - 1);
        col = Math.Clamp(col, 0, ColumnCount - 1);
        if (ke.Shift && ke.KeyCode != Keys.Return)
        {
            for (int i = Math.Min(row, CurrentRowIndex); i <= Math.Max(row, CurrentRowIndex); i++) _selected.Add(i);
        }
        else _selected.Clear();
        MoveTo(row, col);
        return true;
    }

    internal bool EditorKey(Keys key) => ProcessGridKey(new KeyEventArgs(key));
    internal void EditorWheel(MouseEventArgs e) => OnMouseWheel(e);

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if ((keyData & Keys.KeyCode) is Keys.Tab or Keys.Return or Keys.Escape or Keys.Up or Keys.Down or Keys.Left or Keys.Right)
            if (EditorKey(keyData)) return true;
        return base.ProcessDialogKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && ProcessGridKey(e)) e.Handled = true;
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (!e.Handled && !char.IsControl(e.KeyChar) && _current.RowNumber >= 0 && _editing == null &&
            _columns[_current.ColumnNumber] is DataGridTextBoxColumn text)
            e.Handled = StartEdit(text, CurrentRowIndex, e.KeyChar.ToString());
    }

    protected override void OnLeave(EventArgs e)
    {
        if (!_committing && !ContainsFocus) FinishEdit();
        base.OnLeave(e);
    }
}
