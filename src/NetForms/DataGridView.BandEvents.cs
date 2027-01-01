using System;
using System.ComponentModel;

namespace System.Windows.Forms;

public delegate void DataGridViewColumnEventHandler(object? sender, DataGridViewColumnEventArgs e);

public class DataGridViewColumnEventArgs : EventArgs
{
    public DataGridViewColumnEventArgs(DataGridViewColumn dataGridViewColumn) =>
        Column = dataGridViewColumn ?? throw new ArgumentNullException(nameof(dataGridViewColumn));

    public DataGridViewColumn Column { get; }
}

public partial class DataGridView
{
    [Category("Action")]
    [Description("Occurs when a column is added.")]
    public event DataGridViewColumnEventHandler? ColumnAdded;
    protected virtual void OnColumnAdded(DataGridViewColumnEventArgs e) => ColumnAdded?.Invoke(this, e);
    internal void NotifyColumnAdded(DataGridViewColumn column) => OnColumnAdded(new DataGridViewColumnEventArgs(column));

    [Category("Action")]
    [Description("Occurs when a column is removed.")]
    public event DataGridViewColumnEventHandler? ColumnRemoved;
    protected virtual void OnColumnRemoved(DataGridViewColumnEventArgs e) => ColumnRemoved?.Invoke(this, e);
    internal void NotifyColumnRemoved(DataGridViewColumn column) => OnColumnRemoved(new DataGridViewColumnEventArgs(column));

    [Category("Property Changed")]
    [Description("Occurs when ColumnDisplayIndex changes.")]
    public event DataGridViewColumnEventHandler? ColumnDisplayIndexChanged;
    protected virtual void OnColumnDisplayIndexChanged(DataGridViewColumnEventArgs e) => ColumnDisplayIndexChanged?.Invoke(this, e);
    internal void NotifyColumnDisplayIndexChanged(DataGridViewColumn column) => OnColumnDisplayIndexChanged(new DataGridViewColumnEventArgs(column));

    [Category("Property Changed")]
    [Description("Occurs when ColumnHeaderCell changes.")]
    public event DataGridViewColumnEventHandler? ColumnHeaderCellChanged;
    protected virtual void OnColumnHeaderCellChanged(DataGridViewColumnEventArgs e) => ColumnHeaderCellChanged?.Invoke(this, e);
    internal void NotifyColumnHeaderCellChanged(DataGridViewColumn column) => OnColumnHeaderCellChanged(new DataGridViewColumnEventArgs(column));

    [Category("Action")]
    [Description("Occurs when ColumnWidth changes.")]
    public event DataGridViewColumnEventHandler? ColumnWidthChanged;
    protected virtual void OnColumnWidthChanged(DataGridViewColumnEventArgs e) => ColumnWidthChanged?.Invoke(this, e);
    internal void NotifyColumnWidthChanged(DataGridViewColumn column) => OnColumnWidthChanged(new DataGridViewColumnEventArgs(column));

    [Category("Property Changed")]
    [Description("Occurs when ColumnMinimumWidth changes.")]
    public event DataGridViewColumnEventHandler? ColumnMinimumWidthChanged;
    protected virtual void OnColumnMinimumWidthChanged(DataGridViewColumnEventArgs e) => ColumnMinimumWidthChanged?.Invoke(this, e);
    internal void NotifyColumnMinimumWidthChanged(DataGridViewColumn column) => OnColumnMinimumWidthChanged(new DataGridViewColumnEventArgs(column));

    [Category("Property Changed")]
    [Description("Occurs when ColumnToolTipText changes.")]
    public event DataGridViewColumnEventHandler? ColumnToolTipTextChanged;
    protected virtual void OnColumnToolTipTextChanged(DataGridViewColumnEventArgs e) => ColumnToolTipTextChanged?.Invoke(this, e);
    internal void NotifyColumnToolTipTextChanged(DataGridViewColumn column) => OnColumnToolTipTextChanged(new DataGridViewColumnEventArgs(column));

    [Category("Property Changed")]
    [Description("Occurs when ColumnName changes.")]
    public event DataGridViewColumnEventHandler? ColumnNameChanged;
    protected virtual void OnColumnNameChanged(DataGridViewColumnEventArgs e) => ColumnNameChanged?.Invoke(this, e);
    internal void NotifyColumnNameChanged(DataGridViewColumn column) => OnColumnNameChanged(new DataGridViewColumnEventArgs(column));

    [Category("Property Changed")]
    [Description("Occurs when ColumnDataPropertyName changes.")]
    public event DataGridViewColumnEventHandler? ColumnDataPropertyNameChanged;
    protected virtual void OnColumnDataPropertyNameChanged(DataGridViewColumnEventArgs e) => ColumnDataPropertyNameChanged?.Invoke(this, e);
    internal void NotifyColumnDataPropertyNameChanged(DataGridViewColumn column) => OnColumnDataPropertyNameChanged(new DataGridViewColumnEventArgs(column));

    [Category("Behavior")]
    [Description("Occurs when ColumnSortMode changes.")]
    public event DataGridViewColumnEventHandler? ColumnSortModeChanged;
    protected virtual void OnColumnSortModeChanged(DataGridViewColumnEventArgs e) => ColumnSortModeChanged?.Invoke(this, e);
    internal void NotifyColumnSortModeChanged(DataGridViewColumn column) => OnColumnSortModeChanged(new DataGridViewColumnEventArgs(column));

    [Category("Property Changed")]
    [Description("Occurs when ColumnDefaultCellStyle changes.")]
    public event DataGridViewColumnEventHandler? ColumnDefaultCellStyleChanged;
    protected virtual void OnColumnDefaultCellStyleChanged(DataGridViewColumnEventArgs e) => ColumnDefaultCellStyleChanged?.Invoke(this, e);
    internal void NotifyColumnDefaultCellStyleChanged(DataGridViewColumn column) => OnColumnDefaultCellStyleChanged(new DataGridViewColumnEventArgs(column));

    [Category("Property Changed")]
    [Description("Occurs when ColumnContextMenuStrip changes.")]
    public event DataGridViewColumnEventHandler? ColumnContextMenuStripChanged;
    protected virtual void OnColumnContextMenuStripChanged(DataGridViewColumnEventArgs e) => ColumnContextMenuStripChanged?.Invoke(this, e);
    internal void NotifyColumnContextMenuStripChanged(DataGridViewColumn column) => OnColumnContextMenuStripChanged(new DataGridViewColumnEventArgs(column));

    [Category("Property Changed")]
    [Description("Occurs when ColumnDividerWidth changes.")]
    public event DataGridViewColumnEventHandler? ColumnDividerWidthChanged;
    protected virtual void OnColumnDividerWidthChanged(DataGridViewColumnEventArgs e) => ColumnDividerWidthChanged?.Invoke(this, e);
    internal void NotifyColumnDividerWidthChanged(DataGridViewColumn column) => OnColumnDividerWidthChanged(new DataGridViewColumnEventArgs(column));

    [Category("Property Changed")]
    [Description("Occurs when RowHeaderCell changes.")]
    public event DataGridViewRowEventHandler? RowHeaderCellChanged;
    protected virtual void OnRowHeaderCellChanged(DataGridViewRowEventArgs e) => RowHeaderCellChanged?.Invoke(this, e);
    internal void NotifyRowHeaderCellChanged(DataGridViewRow row) => OnRowHeaderCellChanged(new DataGridViewRowEventArgs(row));

    [Category("Property Changed")]
    [Description("Occurs when RowHeight changes.")]
    public event DataGridViewRowEventHandler? RowHeightChanged;
    protected virtual void OnRowHeightChanged(DataGridViewRowEventArgs e) => RowHeightChanged?.Invoke(this, e);
    internal void NotifyRowHeightChanged(DataGridViewRow row) => OnRowHeightChanged(new DataGridViewRowEventArgs(row));

    [Category("Property Changed")]
    [Description("Occurs when RowMinimumHeight changes.")]
    public event DataGridViewRowEventHandler? RowMinimumHeightChanged;
    protected virtual void OnRowMinimumHeightChanged(DataGridViewRowEventArgs e) => RowMinimumHeightChanged?.Invoke(this, e);
    internal void NotifyRowMinimumHeightChanged(DataGridViewRow row) => OnRowMinimumHeightChanged(new DataGridViewRowEventArgs(row));

    [Category("Appearance")]
    [Description("Occurs when RowDividerHeight changes.")]
    public event DataGridViewRowEventHandler? RowDividerHeightChanged;
    protected virtual void OnRowDividerHeightChanged(DataGridViewRowEventArgs e) => RowDividerHeightChanged?.Invoke(this, e);
    internal void NotifyRowDividerHeightChanged(DataGridViewRow row) => OnRowDividerHeightChanged(new DataGridViewRowEventArgs(row));

    [Category("Property Changed")]
    [Description("Occurs when RowDefaultCellStyle changes.")]
    public event DataGridViewRowEventHandler? RowDefaultCellStyleChanged;
    protected virtual void OnRowDefaultCellStyleChanged(DataGridViewRowEventArgs e) => RowDefaultCellStyleChanged?.Invoke(this, e);
    internal void NotifyRowDefaultCellStyleChanged(DataGridViewRow row) => OnRowDefaultCellStyleChanged(new DataGridViewRowEventArgs(row));

    [Category("Property Changed")]
    [Description("Occurs when RowContextMenuStrip changes.")]
    public event DataGridViewRowEventHandler? RowContextMenuStripChanged;
    protected virtual void OnRowContextMenuStripChanged(DataGridViewRowEventArgs e) => RowContextMenuStripChanged?.Invoke(this, e);
    internal void NotifyRowContextMenuStripChanged(DataGridViewRow row) => OnRowContextMenuStripChanged(new DataGridViewRowEventArgs(row));

    [Category("Property Changed")]
    [Description("Occurs when AllowUserToResizeColumns changes.")]
    public event EventHandler? AllowUserToResizeColumnsChanged;
    protected virtual void OnAllowUserToResizeColumnsChanged(EventArgs e) => AllowUserToResizeColumnsChanged?.Invoke(this, e);

    [Category("Property Changed")]
    [Description("Occurs when AllowUserToResizeRows changes.")]
    public event EventHandler? AllowUserToResizeRowsChanged;
    protected virtual void OnAllowUserToResizeRowsChanged(EventArgs e) => AllowUserToResizeRowsChanged?.Invoke(this, e);

    [Category("Property Changed")]
    [Description("Occurs when AllowUserToOrderColumns changes.")]
    public event EventHandler? AllowUserToOrderColumnsChanged;
    protected virtual void OnAllowUserToOrderColumnsChanged(EventArgs e) => AllowUserToOrderColumnsChanged?.Invoke(this, e);

    [Browsable(false)]
    [Description("Occurs when AutoGenerateColumns changes.")]
    public event EventHandler? AutoGenerateColumnsChanged;
    protected virtual void OnAutoGenerateColumnsChanged(EventArgs e) => AutoGenerateColumnsChanged?.Invoke(this, e);
}
