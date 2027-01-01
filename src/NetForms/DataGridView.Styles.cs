using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace System.Windows.Forms;

[Flags]
public enum DataGridViewCellStyleScopes
{
    None = 0,
    Cell = 1,
    Column = 2,
    Row = 4,
    DataGridView = 8,
    ColumnHeaders = 16,
    RowHeaders = 32,
    Rows = 64,
    AlternatingRows = 128,
}

public delegate void DataGridViewCellStyleContentChangedEventHandler(object? sender, DataGridViewCellStyleContentChangedEventArgs e);

public class DataGridViewCellStyleContentChangedEventArgs : EventArgs
{
    internal DataGridViewCellStyleContentChangedEventArgs(DataGridViewCellStyle cellStyle, DataGridViewCellStyleScopes scope) =>
        (CellStyle, CellStyleScope) = (cellStyle, scope);
    public DataGridViewCellStyle CellStyle { get; }
    public DataGridViewCellStyleScopes CellStyleScope { get; }
}

public delegate void DataGridViewCellStateChangedEventHandler(object? sender, DataGridViewCellStateChangedEventArgs e);

public class DataGridViewCellStateChangedEventArgs : EventArgs
{
    public DataGridViewCellStateChangedEventArgs(DataGridViewCell dataGridViewCell, DataGridViewElementStates stateChanged)
    {
        Cell = dataGridViewCell ?? throw new ArgumentNullException(nameof(dataGridViewCell));
        StateChanged = stateChanged;
    }

    public DataGridViewCell Cell { get; }
    public DataGridViewElementStates StateChanged { get; }
}

public delegate void DataGridViewColumnStateChangedEventHandler(object? sender, DataGridViewColumnStateChangedEventArgs e);

public class DataGridViewColumnStateChangedEventArgs : EventArgs
{
    public DataGridViewColumnStateChangedEventArgs(DataGridViewColumn dataGridViewColumn, DataGridViewElementStates stateChanged)
    {
        Column = dataGridViewColumn ?? throw new ArgumentNullException(nameof(dataGridViewColumn));
        StateChanged = stateChanged;
    }

    public DataGridViewColumn Column { get; }
    public DataGridViewElementStates StateChanged { get; }
}

public delegate void DataGridViewRowStateChangedEventHandler(object? sender, DataGridViewRowStateChangedEventArgs e);

public class DataGridViewRowStateChangedEventArgs : EventArgs
{
    public DataGridViewRowStateChangedEventArgs(DataGridViewRow dataGridViewRow, DataGridViewElementStates stateChanged)
    {
        Row = dataGridViewRow ?? throw new ArgumentNullException(nameof(dataGridViewRow));
        StateChanged = stateChanged;
    }

    public DataGridViewRow Row { get; }
    public DataGridViewElementStates StateChanged { get; }
}

public partial class DataGridViewCellStyle
{
    // One style may be shared by many cells, rows or grids. Count uses per scope
    // and notify each live grid once, without retaining disposed controls.
    private sealed class Usage(DataGridView owner)
    {
        public readonly WeakReference<DataGridView> Grid = new(owner);
        public readonly Dictionary<DataGridViewCellStyleScopes, int> Counts = new();
        public DataGridViewCellStyleScopes Scope;
    }

    private List<Usage>? _uses;

    internal void Attach(DataGridView? grid, DataGridViewCellStyleScopes scope)
    {
        if (grid == null) return;
        _uses ??= new List<Usage>();
        _uses.RemoveAll(use => !use.Grid.TryGetTarget(out var g) || g.IsDisposed);
        var usage = _uses.Find(use => use.Grid.TryGetTarget(out var g) && g == grid);
        if (usage == null) _uses.Add(usage = new Usage(grid));
        usage.Scope |= scope;
        usage.Counts[scope] = usage.Counts.GetValueOrDefault(scope) + 1;
    }

    internal void Detach(DataGridView? grid, DataGridViewCellStyleScopes scope)
    {
        if (_uses == null || grid == null) return;
        var usage = _uses.Find(use => use.Grid.TryGetTarget(out var g) && g == grid);
        if (usage == null || !usage.Counts.TryGetValue(scope, out int count)) return;
        if (count > 1) usage.Counts[scope] = count - 1;
        else
        {
            usage.Counts.Remove(scope);
            usage.Scope &= ~scope;
            if (usage.Counts.Count == 0) _uses.Remove(usage);
        }
    }

    private void Change<T>(ref T storage, T value)
    {
        if (EqualityComparer<T>.Default.Equals(storage, value)) return;
        storage = value;
        if (_uses == null) return;
        foreach (var use in _uses.ToArray())
            if (use.Grid.TryGetTarget(out var grid) && !grid.IsDisposed)
                grid.StyleContentChanged(this, use.Scope);
    }
}

public partial class DataGridView
{
    [Category("Property Changed")]
    [Description("Occurs when a cell is assigned a different style.")]
    public event DataGridViewCellEventHandler? CellStyleChanged;

    [Category("Property Changed")]
    [Description("Occurs when a property of a cell style changes.")]
    public event DataGridViewCellStyleContentChangedEventHandler? CellStyleContentChanged;

    [Category("Behavior")]
    [Description("Occurs when the state of a cell changes.")]
    public event DataGridViewCellStateChangedEventHandler? CellStateChanged;

    [Category("Behavior")]
    [Description("Occurs when the state of a column changes.")]
    public event DataGridViewColumnStateChangedEventHandler? ColumnStateChanged;

    [Category("Behavior")]
    [Description("Occurs when the state of a row changes.")]
    public event DataGridViewRowStateChangedEventHandler? RowStateChanged;

    protected virtual void OnCellStyleChanged(DataGridViewCellEventArgs e) => CellStyleChanged?.Invoke(this, e);
    protected virtual void OnCellStyleContentChanged(DataGridViewCellStyleContentChangedEventArgs e) => CellStyleContentChanged?.Invoke(this, e);
    protected virtual void OnCellStateChanged(DataGridViewCellStateChangedEventArgs e) => CellStateChanged?.Invoke(this, e);
    protected virtual void OnColumnStateChanged(DataGridViewColumnStateChangedEventArgs e) => ColumnStateChanged?.Invoke(this, e);
    protected virtual void OnRowStateChanged(int rowIndex, DataGridViewRowStateChangedEventArgs e) => RowStateChanged?.Invoke(this, e);

    internal void StyleContentChanged(DataGridViewCellStyle style, DataGridViewCellStyleScopes scope)
    {
        InvalidateGridLayout();
        if (scope.HasFlag(DataGridViewCellStyleScopes.DataGridView)) OnDefaultCellStyleChanged(EventArgs.Empty);
        if (scope.HasFlag(DataGridViewCellStyleScopes.ColumnHeaders)) OnColumnHeadersDefaultCellStyleChanged(EventArgs.Empty);
        if (scope.HasFlag(DataGridViewCellStyleScopes.RowHeaders)) OnRowHeadersDefaultCellStyleChanged(EventArgs.Empty);
        if (scope.HasFlag(DataGridViewCellStyleScopes.Rows)) OnRowsDefaultCellStyleChanged(EventArgs.Empty);
        if (scope.HasFlag(DataGridViewCellStyleScopes.AlternatingRows)) OnAlternatingRowsDefaultCellStyleChanged(EventArgs.Empty);
        OnCellStyleContentChanged(new DataGridViewCellStyleContentChangedEventArgs(style, scope));
    }

    private bool ReplaceStyle(ref DataGridViewCellStyle current, DataGridViewCellStyle next, DataGridViewCellStyleScopes scope)
    {
        if (ReferenceEquals(current, next)) return false;
        bool changed = !current.IsEquivalentTo(next);
        current.Detach(this, scope);
        current = next;
        current.Attach(this, scope);
        if (changed) InvalidateGridLayout();
        return changed;
    }

    internal void NotifyCellStyleChanged(DataGridViewCell cell)
    {
        InvalidateGridLayout();
        OnCellStyleChanged(CellArgs(cell));
    }

    internal void NotifyStateChanged(DataGridViewElement element, DataGridViewElementStates state)
    {
        switch (element)
        {
            case DataGridViewCell cell:
                OnCellStateChanged(new DataGridViewCellStateChangedEventArgs(cell, state));
                break;
            case DataGridViewRow row:
                OnRowStateChanged(row.Index, new DataGridViewRowStateChangedEventArgs(row, state));
                break;
            case DataGridViewColumn column:
                OnColumnStateChanged(new DataGridViewColumnStateChangedEventArgs(column, state));
                break;
        }
    }
}
