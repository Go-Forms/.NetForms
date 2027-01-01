using System;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace System.Windows.Forms;

public class ColumnHeaderConverter : ExpandableObjectConverter
{
    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType != typeof(InstanceDescriptor) || value is not ColumnHeader column)
            return base.ConvertTo(context, culture, value, destinationType);
        if (!string.IsNullOrEmpty(column.ImageKey))
            return new InstanceDescriptor(typeof(ColumnHeader).GetConstructor([typeof(string)]), new object[] { column.ImageKey }, false);
        if (column.ImageIndex >= 0)
            return new InstanceDescriptor(typeof(ColumnHeader).GetConstructor([typeof(int)]), new object[] { column.ImageIndex }, false);
        return new InstanceDescriptor(typeof(ColumnHeader).GetConstructor(Type.EmptyTypes), null, false);
    }
}

public class ListViewItemConverter : ExpandableObjectConverter
{
    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType != typeof(InstanceDescriptor) || value is not ListViewItem item)
            return base.ConvertTo(context, culture, value, destinationType);

        // A styled sub-item needs its own object. Plain sub-items need only their strings.
        object image = !string.IsNullOrEmpty(item.ImageKey) ? item.ImageKey : item.ImageIndex;
        var subItems = item.SubItems.Cast<ListViewItem.ListViewSubItem>().ToArray();
        if (subItems.Skip(1).Any(s => s.HasCustomStyle))
            return Descriptor([typeof(ListViewItem.ListViewSubItem[]), image.GetType()], [subItems, image]);
        if (item.HasCustomStyle || subItems.Length > 1)
        {
            string[] texts = Array.ConvertAll(subItems, s => s.Text);
            if (item.HasCustomStyle)
                return Descriptor([typeof(string[]), image.GetType(), typeof(Color), typeof(Color), typeof(Font)],
                    [texts, image, item.RawForeColor, item.RawBackColor, item.RawFont]);
            return Descriptor([typeof(string[]), image.GetType()], [texts, image]);
        }
        if (image is int index && index < 0) return Descriptor([typeof(string)], [item.Text]);
        return Descriptor([typeof(string), image.GetType()], [item.Text, image]);

        static InstanceDescriptor Descriptor(Type[] parameters, object?[] values) =>
            new(typeof(ListViewItem).GetConstructor(parameters), values, isComplete: false);
    }
}

public class ListViewItemStateImageIndexConverter : ImageIndexConverter
{
    protected override bool IncludeNoneAsStandardValue => false;

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
    {
        if (context?.Instance is ListViewItem { ListView.StateImageList: { } images })
            return new StandardValuesCollection(Enumerable.Range(0, images.Images.Count).ToArray());
        return base.GetStandardValues(context);
    }
}
