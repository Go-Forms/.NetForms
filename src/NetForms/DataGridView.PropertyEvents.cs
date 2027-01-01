using System;
using System.ComponentModel;

namespace System.Windows.Forms;

public partial class DataGridView
{
    [Category("Property Changed")]
    [Description("Occurs when the AllowUserToAddRows property changes.")]
    public event EventHandler? AllowUserToAddRowsChanged;

    [Category("Property Changed")]
    [Description("Occurs when the AllowUserToDeleteRows property changes.")]
    public event EventHandler? AllowUserToDeleteRowsChanged;

    [Category("Property Changed")]
    [Description("Occurs when the AlternatingRowsDefaultCellStyle property changes.")]
    public event EventHandler? AlternatingRowsDefaultCellStyleChanged;

    [Category("Property Changed")]
    [Description("Occurs when the BackgroundColor property changes.")]
    public event EventHandler? BackgroundColorChanged;

    [Category("Property Changed")]
    [Description("Occurs when the BorderStyle property changes.")]
    public event EventHandler? BorderStyleChanged;

    [Category("Property Changed")]
    [Description("Occurs when the CellBorderStyle property changes.")]
    public event EventHandler? CellBorderStyleChanged;

    [Category("Property Changed")]
    [Description("Occurs when the ColumnHeadersBorderStyle property changes.")]
    public event EventHandler? ColumnHeadersBorderStyleChanged;

    [Category("Property Changed")]
    [Description("Occurs when the ColumnHeadersDefaultCellStyle property changes.")]
    public event EventHandler? ColumnHeadersDefaultCellStyleChanged;

    [Category("Property Changed")]
    [Description("Occurs when the DataMember property changes.")]
    public event EventHandler? DataMemberChanged;

    [Category("Property Changed")]
    [Description("Occurs when the DataSource property changes.")]
    public event EventHandler? DataSourceChanged;

    [Category("Property Changed")]
    [Description("Occurs when the DefaultCellStyle property changes.")]
    public event EventHandler? DefaultCellStyleChanged;

    [Category("Property Changed")]
    [Description("Occurs when the GridColor property changes.")]
    public event EventHandler? GridColorChanged;

    [Category("Property Changed")]
    [Description("Occurs when the MultiSelect property changes.")]
    public event EventHandler? MultiSelectChanged;

    [Category("Property Changed")]
    [Description("Occurs when the ReadOnly property changes.")]
    public event EventHandler? ReadOnlyChanged;

    [Category("Property Changed")]
    [Description("Occurs when the RowHeadersBorderStyle property changes.")]
    public event EventHandler? RowHeadersBorderStyleChanged;

    [Category("Property Changed")]
    [Description("Occurs when the RowHeadersDefaultCellStyle property changes.")]
    public event EventHandler? RowHeadersDefaultCellStyleChanged;

    [Category("Property Changed")]
    [Description("Occurs when the RowsDefaultCellStyle property changes.")]
    public event EventHandler? RowsDefaultCellStyleChanged;

    protected virtual void OnAllowUserToAddRowsChanged(EventArgs e) => AllowUserToAddRowsChanged?.Invoke(this, e);
    protected virtual void OnAllowUserToDeleteRowsChanged(EventArgs e) => AllowUserToDeleteRowsChanged?.Invoke(this, e);
    protected virtual void OnAlternatingRowsDefaultCellStyleChanged(EventArgs e) => AlternatingRowsDefaultCellStyleChanged?.Invoke(this, e);
    protected virtual void OnBackgroundColorChanged(EventArgs e) => BackgroundColorChanged?.Invoke(this, e);
    protected virtual void OnBorderStyleChanged(EventArgs e) => BorderStyleChanged?.Invoke(this, e);
    protected virtual void OnCellBorderStyleChanged(EventArgs e) => CellBorderStyleChanged?.Invoke(this, e);
    protected virtual void OnColumnHeadersBorderStyleChanged(EventArgs e) => ColumnHeadersBorderStyleChanged?.Invoke(this, e);
    protected virtual void OnColumnHeadersDefaultCellStyleChanged(EventArgs e) => ColumnHeadersDefaultCellStyleChanged?.Invoke(this, e);
    protected virtual void OnDataMemberChanged(EventArgs e) => DataMemberChanged?.Invoke(this, e);
    protected virtual void OnDataSourceChanged(EventArgs e) => DataSourceChanged?.Invoke(this, e);
    protected virtual void OnDefaultCellStyleChanged(EventArgs e) => DefaultCellStyleChanged?.Invoke(this, e);
    protected virtual void OnGridColorChanged(EventArgs e) => GridColorChanged?.Invoke(this, e);
    protected virtual void OnMultiSelectChanged(EventArgs e) => MultiSelectChanged?.Invoke(this, e);
    protected virtual void OnReadOnlyChanged(EventArgs e) => ReadOnlyChanged?.Invoke(this, e);
    protected virtual void OnRowHeadersBorderStyleChanged(EventArgs e) => RowHeadersBorderStyleChanged?.Invoke(this, e);
    protected virtual void OnRowHeadersDefaultCellStyleChanged(EventArgs e) => RowHeadersDefaultCellStyleChanged?.Invoke(this, e);
    protected virtual void OnRowsDefaultCellStyleChanged(EventArgs e) => RowsDefaultCellStyleChanged?.Invoke(this, e);
}
