using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public class HandledMouseEventArgs : MouseEventArgs
{
    public HandledMouseEventArgs(MouseButtons button, int clicks, int x, int y, int delta)
        : this(button, clicks, x, y, delta, false) { }

    public HandledMouseEventArgs(MouseButtons button, int clicks, int x, int y, int delta, bool defaultHandledValue)
        : base(button, clicks, x, y, delta) => Handled = defaultHandledValue;

    public bool Handled { get; set; }
}

public delegate void DataGridViewColumnDividerDoubleClickEventHandler(object? sender, DataGridViewColumnDividerDoubleClickEventArgs e);

public class DataGridViewColumnDividerDoubleClickEventArgs : HandledMouseEventArgs
{
    public DataGridViewColumnDividerDoubleClickEventArgs(int columnIndex, HandledMouseEventArgs e)
        : base(e.Button, e.Clicks, e.X, e.Y, e.Delta, e.Handled)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(columnIndex, -1);
        ColumnIndex = columnIndex;
    }

    public int ColumnIndex { get; }
}

public delegate void DataGridViewRowDividerDoubleClickEventHandler(object? sender, DataGridViewRowDividerDoubleClickEventArgs e);

public class DataGridViewRowDividerDoubleClickEventArgs : HandledMouseEventArgs
{
    public DataGridViewRowDividerDoubleClickEventArgs(int rowIndex, HandledMouseEventArgs e)
        : base(e.Button, e.Clicks, e.X, e.Y, e.Delta, e.Handled)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rowIndex, -1);
        RowIndex = rowIndex;
    }

    public int RowIndex { get; }
}

public partial class DataGridView
{
    [Category("Mouse")]
    [Description("Occurs when the user double-clicks the content of a cell.")]
    public event DataGridViewCellEventHandler? CellContentDoubleClick;

    [Category("Mouse")]
    [Description("Occurs when the user presses a mouse button over a cell.")]
    public event DataGridViewCellMouseEventHandler? CellMouseDown;

    [Category("Mouse")]
    [Description("Occurs when the user releases a mouse button over a cell.")]
    public event DataGridViewCellMouseEventHandler? CellMouseUp;

    [Category("Mouse")]
    [Description("Occurs when the pointer enters a cell.")]
    public event DataGridViewCellEventHandler? CellMouseEnter;

    [Category("Mouse")]
    [Description("Occurs when the pointer leaves a cell.")]
    public event DataGridViewCellEventHandler? CellMouseLeave;

    [Category("Mouse")]
    [Description("Occurs when the pointer moves within a cell.")]
    public event DataGridViewCellMouseEventHandler? CellMouseMove;

    [Category("Mouse")]
    [Description("Occurs when the user double-clicks a cell with the mouse.")]
    public event DataGridViewCellMouseEventHandler? CellMouseDoubleClick;

    [Category("Mouse")]
    [Description("Occurs when the user double-clicks a column header.")]
    public event DataGridViewCellMouseEventHandler? ColumnHeaderMouseDoubleClick;

    [Category("Mouse")]
    [Description("Occurs when the user clicks a row header.")]
    public event DataGridViewCellMouseEventHandler? RowHeaderMouseClick;

    [Category("Mouse")]
    [Description("Occurs when the user double-clicks a row header.")]
    public event DataGridViewCellMouseEventHandler? RowHeaderMouseDoubleClick;

    [Category("Mouse")]
    [Description("Occurs when the user double-clicks a column divider.")]
    public event DataGridViewColumnDividerDoubleClickEventHandler? ColumnDividerDoubleClick;

    [Category("Mouse")]
    [Description("Occurs when the user double-clicks a row divider.")]
    public event DataGridViewRowDividerDoubleClickEventHandler? RowDividerDoubleClick;

    [Category("Behavior")]
    [Description("Occurs when a row needs its own state.")]
    public event DataGridViewRowEventHandler? RowUnshared;

    protected virtual void OnCellContentDoubleClick(DataGridViewCellEventArgs e) => CellContentDoubleClick?.Invoke(this, e);
    protected virtual void OnCellMouseDown(DataGridViewCellMouseEventArgs e) => CellMouseDown?.Invoke(this, e);
    protected virtual void OnCellMouseUp(DataGridViewCellMouseEventArgs e) => CellMouseUp?.Invoke(this, e);
    protected virtual void OnCellMouseEnter(DataGridViewCellEventArgs e) => CellMouseEnter?.Invoke(this, e);
    protected virtual void OnCellMouseLeave(DataGridViewCellEventArgs e) => CellMouseLeave?.Invoke(this, e);
    protected virtual void OnCellMouseMove(DataGridViewCellMouseEventArgs e) => CellMouseMove?.Invoke(this, e);
    protected virtual void OnCellMouseDoubleClick(DataGridViewCellMouseEventArgs e) => CellMouseDoubleClick?.Invoke(this, e);
    protected virtual void OnColumnHeaderMouseDoubleClick(DataGridViewCellMouseEventArgs e) => ColumnHeaderMouseDoubleClick?.Invoke(this, e);
    protected virtual void OnRowHeaderMouseClick(DataGridViewCellMouseEventArgs e) => RowHeaderMouseClick?.Invoke(this, e);
    protected virtual void OnRowHeaderMouseDoubleClick(DataGridViewCellMouseEventArgs e) => RowHeaderMouseDoubleClick?.Invoke(this, e);
    protected virtual void OnColumnDividerDoubleClick(DataGridViewColumnDividerDoubleClickEventArgs e) => ColumnDividerDoubleClick?.Invoke(this, e);
    protected virtual void OnRowDividerDoubleClick(DataGridViewRowDividerDoubleClickEventArgs e) => RowDividerDoubleClick?.Invoke(this, e);
    protected virtual void OnRowUnshared(DataGridViewRowEventArgs e) => RowUnshared?.Invoke(this, e);

    internal bool HasRowUnsharedHandlers => RowUnshared != null || GetType() != typeof(DataGridView);
    internal void NotifyRowUnshared(DataGridViewRow row) => OnRowUnshared(new DataGridViewRowEventArgs(row));
}
