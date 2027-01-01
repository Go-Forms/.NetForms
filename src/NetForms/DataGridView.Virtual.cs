using System;
using System.ComponentModel;

namespace System.Windows.Forms;

public delegate void DataGridViewBindingCompleteEventHandler(object? sender, DataGridViewBindingCompleteEventArgs e);

public class DataGridViewBindingCompleteEventArgs : EventArgs
{
    public DataGridViewBindingCompleteEventArgs(ListChangedType listChangedType) => ListChangedType = listChangedType;
    public ListChangedType ListChangedType { get; }
}

public delegate void DataGridViewCellErrorTextNeededEventHandler(object? sender, DataGridViewCellErrorTextNeededEventArgs e);

public class DataGridViewCellErrorTextNeededEventArgs : DataGridViewCellEventArgs
{
    internal DataGridViewCellErrorTextNeededEventArgs(int columnIndex, int rowIndex) : base(columnIndex, rowIndex) { }

    public string? ErrorText { get; set; }
}

public delegate void DataGridViewCellToolTipTextNeededEventHandler(object? sender, DataGridViewCellToolTipTextNeededEventArgs e);

public class DataGridViewCellToolTipTextNeededEventArgs : DataGridViewCellEventArgs
{
    internal DataGridViewCellToolTipTextNeededEventArgs(int columnIndex, int rowIndex) : base(columnIndex, rowIndex) { }

    public string? ToolTipText { get; set; }
}

public delegate void DataGridViewCellContextMenuStripNeededEventHandler(object? sender, DataGridViewCellContextMenuStripNeededEventArgs e);

public class DataGridViewCellContextMenuStripNeededEventArgs : DataGridViewCellEventArgs
{
    public DataGridViewCellContextMenuStripNeededEventArgs(int columnIndex, int rowIndex) : base(columnIndex, rowIndex) { }

    public ContextMenuStrip? ContextMenuStrip { get; set; }
}

public delegate void DataGridViewRowErrorTextNeededEventHandler(object? sender, DataGridViewRowErrorTextNeededEventArgs e);

public class DataGridViewRowErrorTextNeededEventArgs : EventArgs
{
    internal DataGridViewRowErrorTextNeededEventArgs(int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rowIndex, -1);
        RowIndex = rowIndex;
    }

    public int RowIndex { get; }
    public string? ErrorText { get; set; }
}

public delegate void DataGridViewRowContextMenuStripNeededEventHandler(object? sender, DataGridViewRowContextMenuStripNeededEventArgs e);

public class DataGridViewRowContextMenuStripNeededEventArgs : EventArgs
{
    public DataGridViewRowContextMenuStripNeededEventArgs(int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rowIndex, -1);
        RowIndex = rowIndex;
    }

    public int RowIndex { get; }
    public ContextMenuStrip? ContextMenuStrip { get; set; }
}

public delegate void DataGridViewRowHeightInfoNeededEventHandler(object? sender, DataGridViewRowHeightInfoNeededEventArgs e);

public class DataGridViewRowHeightInfoNeededEventArgs : EventArgs
{
    private int _height, _minimum;
    internal DataGridViewRowHeightInfoNeededEventArgs(int rowIndex, int height, int minimumHeight) =>
        (RowIndex, _height, _minimum) = (rowIndex, height, minimumHeight);

    public int RowIndex { get; }

    public int Height
    {
        get => _height;
        set
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 65536);
            _height = Math.Max(value, _minimum);
        }
    }

    public int MinimumHeight
    {
        get => _minimum;
        set
        {
            if (value is < 2 or > 65536) throw new ArgumentOutOfRangeException(nameof(value));
            _minimum = value;
            _height = Math.Max(_height, value);
        }
    }
}

public delegate void DataGridViewRowHeightInfoPushedEventHandler(object? sender, DataGridViewRowHeightInfoPushedEventArgs e);

public class DataGridViewRowHeightInfoPushedEventArgs : HandledEventArgs
{
    internal DataGridViewRowHeightInfoPushedEventArgs(int rowIndex, int height, int minimumHeight) =>
        (RowIndex, Height, MinimumHeight) = (rowIndex, height, minimumHeight);

    public int RowIndex { get; }
    public int Height { get; }
    public int MinimumHeight { get; }
}

public partial class DataGridView
{
    [Category("Data")]
    [Description("Occurs when a data binding operation finishes.")]
    public event DataGridViewBindingCompleteEventHandler? DataBindingComplete;

    [Category("Data")]
    [Description("Requests the error text for a bound or virtual cell.")]
    public event DataGridViewCellErrorTextNeededEventHandler? CellErrorTextNeeded;

    [Category("Behavior")]
    [Description("Requests the tool tip for a bound or virtual cell.")]
    public event DataGridViewCellToolTipTextNeededEventHandler? CellToolTipTextNeeded;

    [Category("Data")]
    [Description("Requests the error text for a bound or virtual row.")]
    public event DataGridViewRowErrorTextNeededEventHandler? RowErrorTextNeeded;

    [Category("Behavior")]
    [Description("Requests the context menu for a bound or virtual cell.")]
    public event DataGridViewCellContextMenuStripNeededEventHandler? CellContextMenuStripNeeded;

    [Category("Data")]
    [Description("Requests the context menu for a bound or virtual row.")]
    public event DataGridViewRowContextMenuStripNeededEventHandler? RowContextMenuStripNeeded;

    [Category("Action")]
    [Description("Occurs when the context menu assigned to a cell changes.")]
    public event DataGridViewCellEventHandler? CellContextMenuStripChanged;

    [Category("Property Changed")]
    [Description("Occurs when the error text of a cell changes.")]
    public event DataGridViewCellEventHandler? CellErrorTextChanged;

    [Category("Property Changed")]
    [Description("Occurs when the tool tip of a cell changes.")]
    public event DataGridViewCellEventHandler? CellToolTipTextChanged;

    [Category("Property Changed")]
    [Description("Occurs when the error text of a row changes.")]
    public event DataGridViewRowEventHandler? RowErrorTextChanged;

    [Category("Data")]
    [Description("Requests the height and minimum height of a row.")]
    public event DataGridViewRowHeightInfoNeededEventHandler? RowHeightInfoNeeded;

    [Category("Data")]
    [Description("Occurs when the user resizes a virtual row.")]
    public event DataGridViewRowHeightInfoPushedEventHandler? RowHeightInfoPushed;

    protected virtual void OnDataBindingComplete(DataGridViewBindingCompleteEventArgs e) => DataBindingComplete?.Invoke(this, e);
    protected virtual void OnCellErrorTextNeeded(DataGridViewCellErrorTextNeededEventArgs e) => CellErrorTextNeeded?.Invoke(this, e);
    protected virtual void OnCellToolTipTextNeeded(DataGridViewCellToolTipTextNeededEventArgs e) => CellToolTipTextNeeded?.Invoke(this, e);
    protected virtual void OnRowErrorTextNeeded(DataGridViewRowErrorTextNeededEventArgs e) => RowErrorTextNeeded?.Invoke(this, e);
    protected virtual void OnCellContextMenuStripNeeded(DataGridViewCellContextMenuStripNeededEventArgs e) => CellContextMenuStripNeeded?.Invoke(this, e);
    protected virtual void OnRowContextMenuStripNeeded(DataGridViewRowContextMenuStripNeededEventArgs e) => RowContextMenuStripNeeded?.Invoke(this, e);
    protected virtual void OnCellContextMenuStripChanged(DataGridViewCellEventArgs e) => CellContextMenuStripChanged?.Invoke(this, e);
    protected virtual void OnCellErrorTextChanged(DataGridViewCellEventArgs e) => CellErrorTextChanged?.Invoke(this, e);
    protected virtual void OnCellToolTipTextChanged(DataGridViewCellEventArgs e) => CellToolTipTextChanged?.Invoke(this, e);
    protected virtual void OnRowErrorTextChanged(DataGridViewRowEventArgs e) => RowErrorTextChanged?.Invoke(this, e);
    protected virtual void OnRowHeightInfoNeeded(DataGridViewRowHeightInfoNeededEventArgs e) => RowHeightInfoNeeded?.Invoke(this, e);
    protected virtual void OnRowHeightInfoPushed(DataGridViewRowHeightInfoPushedEventArgs e) => RowHeightInfoPushed?.Invoke(this, e);

    private bool NeedsCellData => VirtualMode || IsBound;

    internal void NotifyCellContextMenuChanged(DataGridViewCell cell) => OnCellContextMenuStripChanged(CellArgs(cell));
    internal void NotifyCellToolTipChanged(DataGridViewCell cell) => OnCellToolTipTextChanged(CellArgs(cell));

    internal void NotifyCellErrorChanged(DataGridViewCell cell)
    {
        OnCellErrorTextChanged(CellArgs(cell));
        if (ShowCellErrors) Invalidate();
    }

    internal void NotifyRowErrorChanged(DataGridViewRow row)
    {
        OnRowErrorTextChanged(new DataGridViewRowEventArgs(row));
        if (ShowRowErrors) Invalidate();
    }

    internal string GetCellToolTip(int column, int row, string text)
    {
        if (!NeedsCellData) return text;
        var args = new DataGridViewCellToolTipTextNeededEventArgs(column, row) { ToolTipText = text };
        OnCellToolTipTextNeeded(args);
        return args.ToolTipText ?? string.Empty;
    }

    internal string GetCellError(int column, int row, string text)
    {
        if (!NeedsCellData) return text;
        if (text.Length == 0 && GetBoundItem(row) is IDataErrorInfo error && PropertyFor(column) is { } property)
            text = error[property.Name] ?? string.Empty;
        var args = new DataGridViewCellErrorTextNeededEventArgs(column, row) { ErrorText = text };
        OnCellErrorTextNeeded(args);
        return args.ErrorText ?? string.Empty;
    }

    internal string GetRowError(int row, string text)
    {
        if (!NeedsCellData) return text;
        if (text.Length == 0 && GetBoundItem(row) is IDataErrorInfo error) text = error.Error ?? string.Empty;
        var args = new DataGridViewRowErrorTextNeededEventArgs(row) { ErrorText = text };
        OnRowErrorTextNeeded(args);
        return args.ErrorText ?? string.Empty;
    }

    internal ContextMenuStrip? GetCellMenu(int column, int row, ContextMenuStrip? menu)
    {
        if (!NeedsCellData) return menu;
        var args = new DataGridViewCellContextMenuStripNeededEventArgs(column, row) { ContextMenuStrip = menu };
        OnCellContextMenuStripNeeded(args);
        return args.ContextMenuStrip;
    }

    internal ContextMenuStrip? GetRowMenu(int row, ContextMenuStrip? menu)
    {
        if (!NeedsCellData) return menu;
        var args = new DataGridViewRowContextMenuStripNeededEventArgs(row) { ContextMenuStrip = menu };
        OnRowContextMenuStripNeeded(args);
        return args.ContextMenuStrip;
    }

    private bool _readingHeight;
    internal (int Height, int Minimum) GetRowHeight(int row, int height, int minimum)
    {
        if (!NeedsCellData || row < 0 || _readingHeight || AutoSizeRowsMode != DataGridViewAutoSizeRowsMode.None ||
            (RowHeightInfoNeeded == null && GetType() == typeof(DataGridView)))
            return (height, minimum);
        var args = new DataGridViewRowHeightInfoNeededEventArgs(row, height, minimum);
        _readingHeight = true;
        try { OnRowHeightInfoNeeded(args); }
        finally { _readingHeight = false; }
        return (args.Height, args.MinimumHeight);
    }

    internal bool PushRowHeight(DataGridViewRow row, int newHeight)
    {
        if (!NeedsCellData || row.Index < 0 || AutoSizeRowsMode != DataGridViewAutoSizeRowsMode.None) return false;
        var args = new DataGridViewRowHeightInfoPushedEventArgs(row.Index, newHeight, row.MinimumHeight);
        OnRowHeightInfoPushed(args);
        if (args.Handled) InvalidateGridLayout();
        return args.Handled;
    }

    public void UpdateCellValue(int columnIndex, int rowIndex)
    {
        if ((uint)columnIndex >= (uint)ColumnCount) throw new ArgumentOutOfRangeException(nameof(columnIndex));
        if ((uint)rowIndex >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        InvalidateGridLayout();
    }

    public void UpdateCellErrorText(int columnIndex, int rowIndex) => InvalidateCell(columnIndex, rowIndex);

    public void UpdateRowErrorText(int rowIndex) => InvalidateRow(rowIndex);

    public void UpdateRowErrorText(int rowIndexStart, int rowIndexEnd)
    {
        if ((uint)rowIndexStart >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndexStart));
        if (rowIndexEnd < rowIndexStart || rowIndexEnd >= RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndexEnd));
        Invalidate();
    }

    public void UpdateRowHeightInfo(int rowIndex, bool updateToEnd)
    {
        if ((uint)rowIndex >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        if (!NeedsCellData || AutoSizeRowsMode != DataGridViewAutoSizeRowsMode.None) return;
        InvalidateGridLayout();
        if (IsHandleCreated) EnsureLayout();
    }
}
