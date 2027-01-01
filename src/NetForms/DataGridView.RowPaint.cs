using System;
using System.ComponentModel;
using System.Drawing;
using Parts = System.Windows.Forms.DataGridViewPaintParts;

namespace System.Windows.Forms;

public delegate void DataGridViewRowPrePaintEventHandler(object? sender, DataGridViewRowPrePaintEventArgs e);

public class DataGridViewRowPrePaintEventArgs : HandledEventArgs
{
    private readonly DataGridView _grid;

    public DataGridViewRowPrePaintEventArgs(DataGridView dataGridView, Graphics graphics,
        Rectangle clipBounds, Rectangle rowBounds, int rowIndex, DataGridViewElementStates rowState,
        string? errorText, DataGridViewCellStyle inheritedRowStyle, bool isFirstDisplayedRow, bool isLastVisibleRow)
    {
        _grid = dataGridView ?? throw new ArgumentNullException(nameof(dataGridView));
        Graphics = graphics ?? throw new ArgumentNullException(nameof(graphics));
        ClipBounds = clipBounds;
        RowBounds = rowBounds;
        RowIndex = rowIndex;
        State = rowState;
        ErrorText = errorText;
        InheritedRowStyle = inheritedRowStyle ?? throw new ArgumentNullException(nameof(inheritedRowStyle));
        IsFirstDisplayedRow = isFirstDisplayedRow;
        IsLastVisibleRow = isLastVisibleRow;
    }

    public Graphics Graphics { get; }
    public Rectangle ClipBounds { get; set; }
    public Rectangle RowBounds { get; }
    public int RowIndex { get; }
    public DataGridViewElementStates State { get; }
    public string? ErrorText { get; }
    public DataGridViewCellStyle InheritedRowStyle { get; }
    public bool IsFirstDisplayedRow { get; }
    public bool IsLastVisibleRow { get; }

    public Parts PaintParts
    {
        get;
        set
        {
            if ((value & ~Parts.All) != 0) throw new ArgumentException("Invalid paint parts.", nameof(value));
            field = value;
        }
    } = Parts.All;

    private DataGridViewRow Row => (uint)RowIndex < (uint)_grid.RowCount ? _grid.Rows.SharedRow(RowIndex)
        : throw new InvalidOperationException("The row is no longer in the grid.");

    public void DrawFocus(Rectangle bounds, bool cellsPaintSelectionBackground) =>
        Row.DrawFocus(Graphics, ClipBounds, bounds, RowIndex, State, InheritedRowStyle, cellsPaintSelectionBackground);

    public void PaintCells(Rectangle clipBounds, Parts paintParts) => Row.PaintCells(Graphics, clipBounds,
        RowBounds, RowIndex, State, IsFirstDisplayedRow, IsLastVisibleRow, paintParts);

    public void PaintCellsBackground(Rectangle clipBounds, bool cellsPaintSelectionBackground) =>
        PaintCells(clipBounds, Parts.Background | Parts.Border |
            (cellsPaintSelectionBackground ? Parts.SelectionBackground : Parts.None));

    public void PaintCellsContent(Rectangle clipBounds) =>
        PaintCells(clipBounds, Parts.ContentBackground | Parts.ContentForeground | Parts.ErrorIcon);

    public void PaintHeader(bool paintSelectionBackground) =>
        PaintHeader(paintSelectionBackground ? Parts.All : Parts.All & ~Parts.SelectionBackground);

    public void PaintHeader(Parts paintParts) =>
        Row.PaintHeader(Graphics, ClipBounds, RowBounds, RowIndex, State, IsFirstDisplayedRow, IsLastVisibleRow, paintParts);
}

public delegate void DataGridViewRowPostPaintEventHandler(object? sender, DataGridViewRowPostPaintEventArgs e);

public class DataGridViewRowPostPaintEventArgs : EventArgs
{
    private readonly DataGridView _grid;

    public DataGridViewRowPostPaintEventArgs(DataGridView dataGridView, Graphics graphics,
        Rectangle clipBounds, Rectangle rowBounds, int rowIndex, DataGridViewElementStates rowState,
        string? errorText, DataGridViewCellStyle inheritedRowStyle, bool isFirstDisplayedRow, bool isLastVisibleRow)
    {
        _grid = dataGridView ?? throw new ArgumentNullException(nameof(dataGridView));
        Graphics = graphics ?? throw new ArgumentNullException(nameof(graphics));
        ClipBounds = clipBounds;
        RowBounds = rowBounds;
        RowIndex = rowIndex;
        State = rowState;
        ErrorText = errorText;
        InheritedRowStyle = inheritedRowStyle ?? throw new ArgumentNullException(nameof(inheritedRowStyle));
        IsFirstDisplayedRow = isFirstDisplayedRow;
        IsLastVisibleRow = isLastVisibleRow;
    }

    public Graphics Graphics { get; }
    public Rectangle ClipBounds { get; set; }
    public Rectangle RowBounds { get; }
    public int RowIndex { get; }
    public DataGridViewElementStates State { get; }
    public string? ErrorText { get; }
    public DataGridViewCellStyle InheritedRowStyle { get; }
    public bool IsFirstDisplayedRow { get; }
    public bool IsLastVisibleRow { get; }

    private DataGridViewRow Row => (uint)RowIndex < (uint)_grid.RowCount ? _grid.Rows.SharedRow(RowIndex)
        : throw new InvalidOperationException("The row is no longer in the grid.");

    public void DrawFocus(Rectangle bounds, bool cellsPaintSelectionBackground) =>
        Row.DrawFocus(Graphics, ClipBounds, bounds, RowIndex, State, InheritedRowStyle, cellsPaintSelectionBackground);

    public void PaintCells(Rectangle clipBounds, Parts paintParts) => Row.PaintCells(Graphics, clipBounds,
        RowBounds, RowIndex, State, IsFirstDisplayedRow, IsLastVisibleRow, paintParts);

    public void PaintCellsBackground(Rectangle clipBounds, bool cellsPaintSelectionBackground) =>
        PaintCells(clipBounds, Parts.Background | Parts.Border |
            (cellsPaintSelectionBackground ? Parts.SelectionBackground : Parts.None));

    public void PaintCellsContent(Rectangle clipBounds) =>
        PaintCells(clipBounds, Parts.ContentBackground | Parts.ContentForeground | Parts.ErrorIcon);

    public void PaintHeader(bool paintSelectionBackground) =>
        PaintHeader(paintSelectionBackground ? Parts.All : Parts.All & ~Parts.SelectionBackground);

    public void PaintHeader(Parts paintParts) =>
        Row.PaintHeader(Graphics, ClipBounds, RowBounds, RowIndex, State, IsFirstDisplayedRow, IsLastVisibleRow, paintParts);
}

public partial class DataGridView
{
    [Category("Display")]
    [Description("Occurs before a row is painted.")]
    public event DataGridViewRowPrePaintEventHandler? RowPrePaint;

    [Category("Display")]
    [Description("Occurs after a row has been painted.")]
    public event DataGridViewRowPostPaintEventHandler? RowPostPaint;

    protected internal virtual void OnRowPrePaint(DataGridViewRowPrePaintEventArgs e) => RowPrePaint?.Invoke(this, e);
    protected internal virtual void OnRowPostPaint(DataGridViewRowPostPaintEventArgs e) => RowPostPaint?.Invoke(this, e);
}

public partial class DataGridViewRow
{
    protected internal virtual void Paint(Graphics graphics, Rectangle clipBounds, Rectangle rowBounds,
        int rowIndex, DataGridViewElementStates rowState, bool isFirstDisplayedRow, bool isLastVisibleRow)
    {
        if (DataGridView is not { } grid) return;
        var style = IsShared ? StyleAt(rowIndex) : InheritedStyle;
        var error = GetErrorText(rowIndex);
        var pre = new DataGridViewRowPrePaintEventArgs(grid, graphics, clipBounds, rowBounds, rowIndex,
            rowState, error, style, isFirstDisplayedRow, isLastVisibleRow);
        grid.OnRowPrePaint(pre);
        if (pre.Handled || DataGridView != grid) return;

        if (grid.RowHeadersVisible)
            PaintHeader(graphics, pre.ClipBounds, rowBounds, rowIndex, rowState, isFirstDisplayedRow, isLastVisibleRow, pre.PaintParts);
        PaintCells(graphics, pre.ClipBounds, rowBounds, rowIndex, rowState, isFirstDisplayedRow, isLastVisibleRow, pre.PaintParts);
        grid.OnRowPostPaint(new DataGridViewRowPostPaintEventArgs(grid, graphics, pre.ClipBounds, rowBounds,
            rowIndex, rowState, error, style, isFirstDisplayedRow, isLastVisibleRow));
    }

    protected internal virtual void PaintCells(Graphics graphics, Rectangle clipBounds, Rectangle rowBounds, int rowIndex,
        DataGridViewElementStates rowState, bool isFirstDisplayedRow, bool isLastVisibleRow, Parts paintParts) =>
        DataGridView?.PaintRowCells(graphics, clipBounds, this, rowBounds, rowIndex, isFirstDisplayedRow, paintParts);

    protected internal virtual void PaintHeader(Graphics graphics, Rectangle clipBounds, Rectangle rowBounds, int rowIndex,
        DataGridViewElementStates rowState, bool isFirstDisplayedRow, bool isLastVisibleRow, Parts paintParts)
    {
        if (DataGridView is not { RowHeadersVisible: true } grid) return;
        var bounds = new Rectangle(rowBounds.X, rowBounds.Y, grid.RowHeadersWidth, rowBounds.Height);
        if (!bounds.IntersectsWith(clipBounds)) return;
        var border = AdjustRowHeaderBorderStyle(grid.AdvancedRowHeadersBorderStyle, new(),
            false, !grid.ColumnHeadersVisible, isFirstDisplayedRow, isLastVisibleRow);
        grid.PaintHeaderCell(graphics, clipBounds, HeaderCell, bounds, rowState, border, paintParts, rowIndex);
    }

    protected internal virtual void DrawFocus(Graphics graphics, Rectangle clipBounds, Rectangle bounds, int rowIndex,
        DataGridViewElementStates rowState, DataGridViewCellStyle cellStyle, bool cellsPaintSelectionBackground)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(cellStyle);
        bool selected = cellsPaintSelectionBackground && (rowState & DataGridViewElementStates.Selected) != 0;
        var state = graphics.Save();
        try
        {
            graphics.IntersectClip(clipBounds);
            ControlPaint.DrawFocusRectangle(graphics, bounds, selected ? cellStyle.SelectionForeColor : cellStyle.ForeColor,
                selected ? cellStyle.SelectionBackColor : cellStyle.BackColor);
        }
        finally { graphics.Restore(state); }
    }
}
