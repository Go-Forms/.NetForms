using System;
using System.ComponentModel;
using System.Globalization;

namespace System.Windows.Forms;

public struct DataGridCell(int r, int c)
{
    public int ColumnNumber { get; set; } = c;
    public int RowNumber { get; set; } = r;

    public override readonly bool Equals(object? o) =>
        o is DataGridCell other && ColumnNumber == other.ColumnNumber && RowNumber == other.RowNumber;
    public override readonly int GetHashCode() => HashCode.Combine(RowNumber, ColumnNumber);
    public override readonly string ToString() => $"DataGridCell {{RowNumber = {RowNumber}, ColumnNumber = {ColumnNumber}}}";
}

public enum DataGridLineStyle { None, Solid }
public enum DataGridParentRowsLabelStyle { None, TableName, ColumnName, Both }

public interface IDataGridColumnStyleEditingNotificationService
{
    void ColumnStartedEditing(Control editingControl);
}

public interface IDataGridEditingService
{
    bool BeginEdit(DataGridColumnStyle gridColumn, int rowNumber);
    bool EndEdit(DataGridColumnStyle gridColumn, int rowNumber, bool shouldAbort);
}

public class DataGridPreferredColumnWidthTypeConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(int) || sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(int) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is int) return value;
        if (value is string text)
            return string.Equals(text.Trim(), "AutoColumnResize (-1)", StringComparison.OrdinalIgnoreCase)
                ? -1 : int.Parse(text, culture);
        return base.ConvertFrom(context, culture, value);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (value is int width)
        {
            if (destinationType == typeof(int)) return width;
            if (destinationType == typeof(string)) return width == -1 ? "AutoColumnResize (-1)" : width.ToString(culture);
        }
        return base.ConvertTo(context, culture, value, destinationType);
    }
}
