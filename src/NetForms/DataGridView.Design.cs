using System;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Globalization;

namespace System.Windows.Forms;

[TypeConverter(typeof(DataGridViewCellStyleConverter))]
public partial class DataGridViewCellStyle { }

public class DataGridViewCellStyleConverter : TypeConverter
{
    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (value is DataGridViewCellStyle && destinationType == typeof(InstanceDescriptor))
            return new InstanceDescriptor(typeof(DataGridViewCellStyle).GetConstructor(Type.EmptyTypes), null, false);
        return base.ConvertTo(context, culture, value, destinationType);
    }
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class DataGridViewColumnDesignTimeVisibleAttribute : Attribute
{
    public static readonly DataGridViewColumnDesignTimeVisibleAttribute Yes = new(true);
    public static readonly DataGridViewColumnDesignTimeVisibleAttribute No = new(false);
    public static readonly DataGridViewColumnDesignTimeVisibleAttribute Default = Yes;

    public DataGridViewColumnDesignTimeVisibleAttribute() { }
    public DataGridViewColumnDesignTimeVisibleAttribute(bool visible) => Visible = visible;
    public bool Visible { get; }

    public override bool Equals(object? obj) =>
        obj is DataGridViewColumnDesignTimeVisibleAttribute other && other.Visible == Visible;
    public override int GetHashCode() => HashCode.Combine(typeof(DataGridViewColumnDesignTimeVisibleAttribute), Visible);
    public override bool IsDefaultAttribute() => Visible == Default.Visible;
}
