using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;

namespace System.Windows.Forms;

public enum DataGridViewAutoSizeRowMode
{
    RowHeader = 1,
    AllCellsExceptHeader = 2,
    AllCells = 3
}

public enum DataGridViewAutoSizeRowsMode
{
    None = 0,
    AllHeaders = 5,
    AllCellsExceptHeaders = 6,
    AllCells = 7,
    DisplayedHeaders = 9,
    DisplayedCellsExceptHeaders = 10,
    DisplayedCells = 11
}

public enum DataGridViewRowHeadersWidthSizeMode
{
    EnableResizing = 0,
    DisableResizing = 1,
    AutoSizeToAllHeaders = 2,
    AutoSizeToDisplayedHeaders = 3,
    AutoSizeToFirstHeader = 4
}

public delegate void DataGridViewAutoSizeColumnModeEventHandler(object? sender, DataGridViewAutoSizeColumnModeEventArgs e);
public delegate void DataGridViewAutoSizeColumnsModeEventHandler(object? sender, DataGridViewAutoSizeColumnsModeEventArgs e);

public class DataGridViewAutoSizeColumnModeEventArgs : EventArgs
{
    public DataGridViewAutoSizeColumnModeEventArgs(DataGridViewColumn dataGridViewColumn, DataGridViewAutoSizeColumnMode previousMode)
    {
        Column = dataGridViewColumn;
        PreviousMode = previousMode;
    }

    public DataGridViewColumn Column { get; }
    public DataGridViewAutoSizeColumnMode PreviousMode { get; }
}

public class DataGridViewAutoSizeColumnsModeEventArgs : EventArgs
{
    public DataGridViewAutoSizeColumnsModeEventArgs(DataGridViewAutoSizeColumnMode[] previousModes) => PreviousModes = previousModes;
    public DataGridViewAutoSizeColumnMode[] PreviousModes { get; }
}

public partial class DataGridView
{
    private DataGridViewAutoSizeRowsMode _autoSizeRowsMode;
    private DataGridViewAutoSizeColumnsMode _autoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
    private DataGridViewRowHeadersWidthSizeMode _rowHeadersWidthSizeMode;
    private int _cachedRowHeadersWidth = 41;
    private bool _measuringBands;

    // Share a tiny drawing surface across a sizing pass, including calls to custom cells.
    private Bitmap? _measurementBitmap;
    private Graphics? _measurementGraphics;
    internal Graphics MeasurementGraphics => _measurementGraphics ??= Graphics.FromImage(_measurementBitmap ??= new Bitmap(1, 1));

    [Category("Layout")]
    [Description("Determines which cells set the heights of visible rows.")]
    [DefaultValue(DataGridViewAutoSizeRowsMode.None)]
    public DataGridViewAutoSizeRowsMode AutoSizeRowsMode
    {
        get => _autoSizeRowsMode;
        set
        {
            if (value == _autoSizeRowsMode) return;
            if (value != DataGridViewAutoSizeRowsMode.None) ValidateRowsMode(value);
            bool previous = _autoSizeRowsMode != DataGridViewAutoSizeRowsMode.None;
            _autoSizeRowsMode = value;
            InvalidateGridLayout();
            OnAutoSizeRowsModeChanged(new DataGridViewAutoSizeModeEventArgs(previous));
        }
    }

    [Category("Behavior")]
    [Description("Determines how the row header width is adjusted.")]
    [DefaultValue(DataGridViewRowHeadersWidthSizeMode.EnableResizing)]
    [RefreshProperties(RefreshProperties.All)]
    public DataGridViewRowHeadersWidthSizeMode RowHeadersWidthSizeMode
    {
        get => _rowHeadersWidthSizeMode;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewRowHeadersWidthSizeMode));
            if (value == _rowHeadersWidthSizeMode) return;
            bool previous = RowHeadersAutoSized;
            _rowHeadersWidthSizeMode = value;
            if (RowHeadersAutoSized)
            {
                if (!previous) _cachedRowHeadersWidth = _rowHeadersWidth;
                AutoResizeRowHeadersWidth(value);
            }
            else if (previous) RowHeadersWidth = _cachedRowHeadersWidth;
            InvalidateGridLayout();
            OnRowHeadersWidthSizeModeChanged(new DataGridViewAutoSizeModeEventArgs(previous));
        }
    }

    private bool RowHeadersAutoSized => _rowHeadersWidthSizeMode >= DataGridViewRowHeadersWidthSizeMode.AutoSizeToAllHeaders;

    [Category("Property Changed")]
    [Description("Occurs when the row header width changes.")]
    public event EventHandler? RowHeadersWidthChanged;
    protected virtual void OnRowHeadersWidthChanged(EventArgs e) => RowHeadersWidthChanged?.Invoke(this, e);

    [Category("Property Changed")]
    [Description("Occurs when the sizing mode of the row headers changes.")]
    public event DataGridViewAutoSizeModeEventHandler? RowHeadersWidthSizeModeChanged;
    protected virtual void OnRowHeadersWidthSizeModeChanged(DataGridViewAutoSizeModeEventArgs e) => RowHeadersWidthSizeModeChanged?.Invoke(this, e);

    [Category("Property Changed")]
    [Description("Occurs when the sizing mode of the rows changes.")]
    public event DataGridViewAutoSizeModeEventHandler? AutoSizeRowsModeChanged;
    protected virtual void OnAutoSizeRowsModeChanged(DataGridViewAutoSizeModeEventArgs e) => AutoSizeRowsModeChanged?.Invoke(this, e);

    [Category("Property Changed")]
    [Description("Occurs when the sizing mode of a column changes.")]
    public event DataGridViewAutoSizeColumnModeEventHandler? AutoSizeColumnModeChanged;
    protected virtual void OnAutoSizeColumnModeChanged(DataGridViewAutoSizeColumnModeEventArgs e) => AutoSizeColumnModeChanged?.Invoke(this, e);
    internal void NotifyAutoSizeColumnModeChanged(DataGridViewColumn column, DataGridViewAutoSizeColumnMode previous) =>
        OnAutoSizeColumnModeChanged(new DataGridViewAutoSizeColumnModeEventArgs(column, previous));

    [Category("Property Changed")]
    [Description("Occurs when the sizing mode of the columns changes.")]
    public event DataGridViewAutoSizeColumnsModeEventHandler? AutoSizeColumnsModeChanged;
    protected virtual void OnAutoSizeColumnsModeChanged(DataGridViewAutoSizeColumnsModeEventArgs e) => AutoSizeColumnsModeChanged?.Invoke(this, e);

    private IEnumerable<int> RowsToMeasure(bool displayedOnly)
    {
        if (!displayedOnly) return Enumerable.Range(0, _rows.Count);
        if (!Created) return Array.Empty<int>();
        EnsureLayout();
        return DisplayedRows();
    }

    private void ValidateColumnMode(DataGridViewAutoSizeColumnMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new InvalidEnumArgumentException(nameof(mode), (int)mode, typeof(DataGridViewAutoSizeColumnMode));
        if (mode is DataGridViewAutoSizeColumnMode.NotSet or DataGridViewAutoSizeColumnMode.None or DataGridViewAutoSizeColumnMode.Fill)
            throw new ArgumentException("Column measurement requires a cell or header sizing mode.");
        if (!ColumnHeadersVisible && mode == DataGridViewAutoSizeColumnMode.ColumnHeader)
            throw new InvalidOperationException("Column headers must be visible to size columns from headers alone.");
    }

    private void ValidateRowsMode(DataGridViewAutoSizeRowsMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new InvalidEnumArgumentException(nameof(mode), (int)mode, typeof(DataGridViewAutoSizeRowsMode));
        if (mode == DataGridViewAutoSizeRowsMode.None) throw new ArgumentException("Row measurement requires a cell or header sizing mode.");
        if (!RowHeadersVisible && mode is DataGridViewAutoSizeRowsMode.AllHeaders or DataGridViewAutoSizeRowsMode.DisplayedHeaders)
            throw new InvalidOperationException("Row headers must be visible to size rows from headers alone.");
    }

    internal int MeasureColumn(DataGridViewColumn column, DataGridViewAutoSizeColumnMode mode, bool fixedHeight)
    {
        ValidateColumnMode(mode);
        var graphics = MeasurementGraphics;
        int width = 0;
        if (ColumnHeadersVisible && ((int)mode & (int)DataGridViewAutoSizeColumnMode.ColumnHeader) != 0)
            width = column.HeaderCell.MeasurePreferredSize(graphics, fixedHeight ? new Size(0, ColumnHeadersHeight) : Size.Empty).Width;
        if (mode != DataGridViewAutoSizeColumnMode.ColumnHeader)
        {
            bool displayedOnly = mode is DataGridViewAutoSizeColumnMode.DisplayedCells or DataGridViewAutoSizeColumnMode.DisplayedCellsExceptHeader;
            foreach (int index in RowsToMeasure(displayedOnly))
            {
                var row = _rows.SharedRow(index);
                if (!row.VisibleCore || column.Index >= row.Cells.Count) continue;
                var constraint = fixedHeight ? new Size(0, row.HeightAt(index)) : Size.Empty;
                width = Math.Max(width, row.Cells[column.Index].MeasurePreferredSize(graphics, constraint, index).Width);
            }
        }
        return Math.Min(width, 65536);
    }

    internal int MeasureRow(DataGridViewRow row, int rowIndex, DataGridViewAutoSizeRowMode mode, bool fixedWidth)
    {
        if (!Enum.IsDefined(mode)) throw new InvalidEnumArgumentException(nameof(mode), (int)mode, typeof(DataGridViewAutoSizeRowMode));
        if (!RowHeadersVisible && mode == DataGridViewAutoSizeRowMode.RowHeader)
            throw new InvalidOperationException("Row headers must be visible to size rows from headers alone.");
        var graphics = MeasurementGraphics;
        int height = 0;
        if (RowHeadersVisible && mode != DataGridViewAutoSizeRowMode.AllCellsExceptHeader)
            height = row.HeaderCell.MeasurePreferredSize(graphics, fixedWidth ? new Size(RowHeadersWidth, 0) : Size.Empty, rowIndex).Height;
        if (mode != DataGridViewAutoSizeRowMode.RowHeader)
        {
            foreach (var column in _columns)
            {
                if (!column.Visible || column.Index >= row.Cells.Count) continue;
                var constraint = fixedWidth ? new Size(column.Width, 0) : Size.Empty;
                height = Math.Max(height, row.Cells[column.Index].MeasurePreferredSize(graphics, constraint, rowIndex).Height);
            }
        }
        return Math.Min(height, 65536);
    }

    public void AutoResizeColumn(int columnIndex) => AutoResizeColumn(columnIndex, DataGridViewAutoSizeColumnMode.AllCells);

    public void AutoResizeColumn(int columnIndex, DataGridViewAutoSizeColumnMode autoSizeColumnMode) =>
        AutoResizeColumn(columnIndex, autoSizeColumnMode, true);

    protected void AutoResizeColumn(int columnIndex, DataGridViewAutoSizeColumnMode autoSizeColumnMode, bool fixedHeight)
    {
        if ((uint)columnIndex >= (uint)ColumnCount) throw new ArgumentOutOfRangeException(nameof(columnIndex));
        ValidateColumnMode(autoSizeColumnMode);
        var column = _columns[columnIndex];
        if (column.Visible) column.Width = column.GetPreferredWidth(autoSizeColumnMode, fixedHeight);
    }

    public void AutoResizeColumns() => AutoResizeColumns(DataGridViewAutoSizeColumnsMode.AllCells);

    public void AutoResizeColumns(DataGridViewAutoSizeColumnsMode autoSizeColumnsMode) => AutoResizeColumns(autoSizeColumnsMode, true);

    protected void AutoResizeColumns(DataGridViewAutoSizeColumnsMode autoSizeColumnsMode, bool fixedHeight)
    {
        var mode = (DataGridViewAutoSizeColumnMode)autoSizeColumnsMode;
        ValidateColumnMode(mode);
        foreach (var column in _columns)
            if (column.Visible) column.Width = column.GetPreferredWidth(mode, fixedHeight);
    }

    public void AutoResizeRow(int rowIndex) => AutoResizeRow(rowIndex, DataGridViewAutoSizeRowMode.AllCells);

    public void AutoResizeRow(int rowIndex, DataGridViewAutoSizeRowMode autoSizeRowMode) =>
        AutoResizeRow(rowIndex, autoSizeRowMode, true);

    protected void AutoResizeRow(int rowIndex, DataGridViewAutoSizeRowMode autoSizeRowMode, bool fixedWidth)
    {
        if ((uint)rowIndex >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        var row = _rows[rowIndex];
        if (row.Visible) row.Height = row.GetPreferredHeight(rowIndex, autoSizeRowMode, fixedWidth);
    }

    public void AutoResizeRows() => AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCells);
    public void AutoResizeRows(DataGridViewAutoSizeRowsMode autoSizeRowsMode) => AutoResizeRows(autoSizeRowsMode, true);

    protected void AutoResizeRows(DataGridViewAutoSizeRowsMode autoSizeRowsMode, bool fixedWidth)
    {
        ValidateRowsMode(autoSizeRowsMode);
        var mode = (DataGridViewAutoSizeRowMode)((int)autoSizeRowsMode & 3);
        foreach (int index in RowsToMeasure(((int)autoSizeRowsMode & 8) != 0))
        {
            var row = _rows.SharedRow(index);
            if (!row.VisibleCore) continue;
            int height = row.GetPreferredHeight(index, mode, fixedWidth);
            if (height != row.HeightAt(index)) _rows[index].Height = height;
        }
    }

    protected void AutoResizeRows(int rowIndexStart, int rowsCount, DataGridViewAutoSizeRowMode autoSizeRowMode, bool fixedWidth)
    {
        if ((uint)rowIndexStart >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndexStart));
        if (rowsCount < 1 || rowsCount > RowCount - rowIndexStart) throw new ArgumentOutOfRangeException(nameof(rowsCount));
        for (int i = rowIndexStart; i < rowIndexStart + rowsCount; i++) AutoResizeRow(i, autoSizeRowMode, fixedWidth);
    }

    public void AutoResizeColumnHeadersHeight() => AutoResizeColumnHeadersHeight(true, true);

    public void AutoResizeColumnHeadersHeight(int columnIndex) => AutoResizeColumnHeadersHeight(columnIndex, true, true);

    protected void AutoResizeColumnHeadersHeight(bool fixedRowHeadersWidth, bool fixedColumnsWidth) =>
        ResizeColumnHeaders(null, fixedRowHeadersWidth, fixedColumnsWidth);

    protected void AutoResizeColumnHeadersHeight(int columnIndex, bool fixedRowHeadersWidth, bool fixedColumnWidth)
    {
        if ((uint)columnIndex >= (uint)ColumnCount) throw new ArgumentOutOfRangeException(nameof(columnIndex));
        ResizeColumnHeaders(_columns[columnIndex], fixedRowHeadersWidth, fixedColumnWidth);
    }

    private void ResizeColumnHeaders(DataGridViewColumn? only, bool fixedRowHeadersWidth, bool fixedColumnsWidth)
    {
        if (!ColumnHeadersVisible) return;
        var graphics = MeasurementGraphics;
        int height = 0;
        if (RowHeadersVisible && _topLeftHeaderCell != null)
            height = _topLeftHeaderCell.MeasurePreferredSize(graphics, fixedRowHeadersWidth ? new Size(RowHeadersWidth, 0) : Size.Empty).Height;
        foreach (var column in _columns)
        {
            if (!column.Visible || (only != null && column != only)) continue;
            var constraint = fixedColumnsWidth ? new Size(column.Width, 0) : Size.Empty;
            height = Math.Max(height, column.HeaderCell.MeasurePreferredSize(graphics, constraint).Height);
        }
        if (height == 0) height = TextRenderer.MeasureText("Ag", ColumnHeadersDefaultCellStyle.Font ?? Font).Height + 8;
        height = Math.Clamp(height, 4, 32768);
        if (height == _columnHeadersHeight) return;
        _columnHeadersHeight = height;
        InvalidateGridLayout();
        OnColumnHeadersHeightChanged(EventArgs.Empty);
    }

    public void AutoResizeRowHeadersWidth(DataGridViewRowHeadersWidthSizeMode rowHeadersWidthSizeMode) =>
        AutoResizeRowHeadersWidth(rowHeadersWidthSizeMode, true, true);

    public void AutoResizeRowHeadersWidth(int rowIndex, DataGridViewRowHeadersWidthSizeMode rowHeadersWidthSizeMode) =>
        AutoResizeRowHeadersWidth(rowIndex, rowHeadersWidthSizeMode, true, true);

    protected void AutoResizeRowHeadersWidth(DataGridViewRowHeadersWidthSizeMode rowHeadersWidthSizeMode,
        bool fixedColumnHeadersHeight, bool fixedRowsHeight) =>
        ResizeRowHeaders(null, rowHeadersWidthSizeMode, fixedColumnHeadersHeight, fixedRowsHeight);

    protected void AutoResizeRowHeadersWidth(int rowIndex, DataGridViewRowHeadersWidthSizeMode rowHeadersWidthSizeMode,
        bool fixedColumnHeadersHeight, bool fixedRowHeight)
    {
        if ((uint)rowIndex >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        ResizeRowHeaders(rowIndex, rowHeadersWidthSizeMode, fixedColumnHeadersHeight, fixedRowHeight);
    }

    private void ResizeRowHeaders(int? only, DataGridViewRowHeadersWidthSizeMode mode, bool fixedColumnHeadersHeight, bool fixedRowsHeight)
    {
        if (!Enum.IsDefined(mode)) throw new InvalidEnumArgumentException(nameof(mode), (int)mode, typeof(DataGridViewRowHeadersWidthSizeMode));
        if (mode is DataGridViewRowHeadersWidthSizeMode.DisableResizing or DataGridViewRowHeadersWidthSizeMode.EnableResizing)
            throw new ArgumentException("Specify a header sizing mode.", nameof(mode));
        if (!RowHeadersVisible) return;
        var graphics = MeasurementGraphics;
        int width = 0;
        if (ColumnHeadersVisible && _topLeftHeaderCell != null)
            width = _topLeftHeaderCell.MeasurePreferredSize(graphics, fixedColumnHeadersHeight ? new Size(0, ColumnHeadersHeight) : Size.Empty).Width;
        foreach (int index in RowsToMeasure(mode == DataGridViewRowHeadersWidthSizeMode.AutoSizeToDisplayedHeaders))
        {
            if (!_rows.IsVisible(index) || (only != null && index != only)) continue;
            var row = _rows.SharedRow(index);
            var constraint = fixedRowsHeight ? new Size(0, row.HeightAt(index)) : Size.Empty;
            width = Math.Max(width, row.HeaderCell.MeasurePreferredSize(graphics, constraint, index).Width);
            if (only != null || mode == DataGridViewRowHeadersWidthSizeMode.AutoSizeToFirstHeader) break;
        }
        if (width > 0) SetRowHeadersWidth(Math.Clamp(width, 4, 32768));
    }

    private void SetRowHeadersWidth(int width)
    {
        if (_rowHeadersWidth == width) return;
        _rowHeadersWidth = width;
        InvalidateGridLayout();
        OnRowHeadersWidthChanged(EventArgs.Empty);
    }
}
