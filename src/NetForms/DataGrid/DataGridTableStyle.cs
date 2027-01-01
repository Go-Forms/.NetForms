using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;

namespace System.Windows.Forms;

public partial class DataGridTableStyle : Component, IDataGridEditingService
{
    public static readonly DataGridTableStyle DefaultTableStyle = new(true);
    internal bool IsDefault { get; }

    public DataGridTableStyle() : this(false) { }
    public DataGridTableStyle(bool isDefaultTableStyle)
    {
        IsDefault = isDefaultTableStyle;
        GridColumnStyles = new GridColumnStylesCollection(this);
    }

    public DataGridTableStyle(CurrencyManager listManager) : this()
    {
        ArgumentNullException.ThrowIfNull(listManager);
        MappingName = listManager.GetListName();
        GenerateColumns(listManager.GetItemProperties());
    }

    [Browsable(false)]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public virtual GridColumnStylesCollection GridColumnStyles { get; }

    [Browsable(false)]
    public virtual DataGrid? DataGrid
    {
        get;
        set
        {
            if (value == field) return;
            if (field != null && field.TableStyles.Contains(this))
                throw new InvalidOperationException("Remove the table style from its current DataGrid first.");
            field = value;
            foreach (DataGridColumnStyle column in GridColumnStyles) column.Connect(value);
        }
    }

    public bool BeginEdit(DataGridColumnStyle gridColumn, int rowNumber) =>
        DataGrid?.BeginEdit(gridColumn, rowNumber) == true;

    public bool EndEdit(DataGridColumnStyle gridColumn, int rowNumber, bool shouldAbort) =>
        DataGrid?.EndEdit(gridColumn, rowNumber, shouldAbort) == true;

    internal static bool IsRelation(PropertyDescriptor prop) =>
        prop.PropertyType != typeof(byte[]) && (typeof(IList).IsAssignableFrom(prop.PropertyType)
            || typeof(IListSource).IsAssignableFrom(prop.PropertyType));

    internal static DataGridColumnStyle NewColumn(PropertyDescriptor prop, bool isDefault) =>
        (Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType) == typeof(bool)
            ? new DataGridBoolColumn(prop, isDefault) : new DataGridTextBoxColumn(prop, isDefault);

    protected internal virtual DataGridColumnStyle CreateGridColumn(PropertyDescriptor prop, bool isDefault) =>
        isDefault ? NewColumn(prop, true) : CreateGridColumn(prop);

    protected internal virtual DataGridColumnStyle CreateGridColumn(PropertyDescriptor prop) => NewColumn(prop, false);

    internal void GenerateColumns(PropertyDescriptorCollection properties,
        Func<PropertyDescriptor, bool, DataGridColumnStyle>? factory = null)
    {
        var columns = new List<DataGridColumnStyle>();
        foreach (PropertyDescriptor property in properties)
        {
            if (!property.IsBrowsable || IsRelation(property)) continue;
            var column = factory == null ? CreateGridColumn(property, IsDefault) : factory(property, IsDefault);
            column.MappingName = property.Name;
            column.HeaderText = property.DisplayName;
            column.PropertyDescriptor = property;
            if (property.IsReadOnly) column.ReadOnly = true;
            columns.Add(column);
        }
        GridColumnStyles.AddRange(columns.ToArray());
    }

    internal void ColumnsChanged() => DataGrid?.StylesChanged();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DataGrid?.TableStyles.Remove(this);
            DataGrid = null;
            while (GridColumnStyles.Count > 0)
            {
                var column = GridColumnStyles[GridColumnStyles.Count - 1];
                GridColumnStyles.RemoveAt(GridColumnStyles.Count - 1);
                column.Dispose();
            }
        }
        base.Dispose(disposing);
    }
}

public sealed class GridTablesFactory
{
    private GridTablesFactory() { }

    public static DataGridTableStyle[] CreateGridTables(DataGridTableStyle gridTable, object dataSource,
        string? dataMember, BindingContext bindingManager)
    {
        ArgumentNullException.ThrowIfNull(gridTable);
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(bindingManager);
        if (bindingManager[dataSource, dataMember ?? string.Empty] is not CurrencyManager source) return [];
        var tables = new List<DataGridTableStyle>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<PropertyDescriptor[]>();
        queue.Enqueue([]);
        while (queue.TryDequeue(out var path))
        {
            string name = path.Length == 0 ? source.GetListName() : ListBindingHelper.GetListName(source.List, path);
            if (string.IsNullOrEmpty(name) && path.Length != 0) name = path[^1].Name;
            if (!seen.Add(name)) continue;
            var properties = path.Length == 0 ? source.GetItemProperties()
                : ListBindingHelper.GetListItemProperties(source.List, path);
            var style = path.Length == 0 ? gridTable : new DataGridTableStyle();
            if (style.MappingName.Length == 0) style.MappingName = name;
            if (style.GridColumnStyles.Count == 0) style.GenerateColumns(properties);
            tables.Add(style);
            foreach (PropertyDescriptor property in properties)
                if (DataGridTableStyle.IsRelation(property) && !Array.Exists(path, p => p.Equals(property)))
                    queue.Enqueue([.. path, property]);
        }
        return tables.ToArray();
    }
}
