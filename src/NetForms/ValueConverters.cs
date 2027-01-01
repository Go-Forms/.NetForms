using System;
using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Globalization;

namespace System.Windows.Forms;

public class OpacityConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is not string text) return base.ConvertFrom(context, culture, value);
        culture ??= CultureInfo.CurrentCulture;
        string number = text.Replace("%", "", StringComparison.Ordinal).Trim();
        if (!double.TryParse(number, NumberStyles.Float, culture, out double opacity) ||
            !double.IsFinite(opacity) || opacity < 0 || opacity > 100)
            throw new FormatException($"'{text}' is not an opacity between 0% and 100%.");
        return opacity > 1 || text.Contains('%') ? opacity / 100d : opacity;
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType == typeof(string) && value is double d)
            return ((int)(d * 100)).ToString(culture) + "%";
        return base.ConvertTo(context, culture, value, destinationType);
    }
}

internal static class RangeText
{
    internal static string[] Split(string text, CultureInfo culture)
    {
        var parts = text.Split(culture.TextInfo.ListSeparator, StringSplitOptions.TrimEntries);
        if (parts.Length != 2) throw new ArgumentException($"Expected two values separated by '{culture.TextInfo.ListSeparator}'.");
        return parts;
    }

    internal static (int Start, int Length) ReadLink(string text, CultureInfo culture)
    {
        var parts = Split(text, culture);
        var converter = TypeDescriptor.GetConverter(typeof(int));
        return ((int)converter.ConvertFrom(null, culture, parts[0])!, (int)converter.ConvertFrom(null, culture, parts[1])!);
    }

    internal static string Link(int start, int length, CultureInfo culture) =>
        start.ToString(culture) + culture.TextInfo.ListSeparator + " " + length.ToString(culture);
}

public class LinkConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is not string text) return base.ConvertFrom(context, culture, value);
        if (string.IsNullOrWhiteSpace(text)) return null;
        var (start, length) = RangeText.ReadLink(text, culture ?? CultureInfo.CurrentCulture);
        return new LinkLabel.Link(start, length);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (value is LinkLabel.Link link)
        {
            if (destinationType == typeof(string))
                return RangeText.Link(link.Start, link.Length, culture ?? CultureInfo.CurrentCulture);
            if (destinationType == typeof(InstanceDescriptor))
            {
                if (link.LinkData == null)
                    return new InstanceDescriptor(typeof(LinkLabel.Link).GetConstructor([typeof(int), typeof(int)]), new object[] { link.Start, link.Length });
                return new InstanceDescriptor(typeof(LinkLabel.Link).GetConstructor([typeof(int), typeof(int), typeof(object)]),
                    new[] { (object)link.Start, link.Length, link.LinkData });
            }
        }
        return base.ConvertTo(context, culture, value, destinationType);
    }
}

public partial struct LinkArea
{
    public class LinkAreaConverter : TypeConverter
    {
        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
            sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
            destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        {
            if (value is not string text) return base.ConvertFrom(context, culture, value);
            if (string.IsNullOrWhiteSpace(text)) return null;
            var (start, length) = RangeText.ReadLink(text, culture ?? CultureInfo.CurrentCulture);
            return new LinkArea(start, length);
        }

        public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
        {
            if (value is LinkArea area)
            {
                if (destinationType == typeof(string))
                    return RangeText.Link(area.Start, area.Length, culture ?? CultureInfo.CurrentCulture);
                if (destinationType == typeof(InstanceDescriptor))
                    return new InstanceDescriptor(typeof(LinkArea).GetConstructor([typeof(int), typeof(int)]), new object[] { area.Start, area.Length });
            }
            return base.ConvertTo(context, culture, value, destinationType);
        }

        public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context) => true;
        public override object CreateInstance(ITypeDescriptorContext? context, IDictionary propertyValues)
        {
            ArgumentNullException.ThrowIfNull(propertyValues);
            if (propertyValues["Start"] is not int start || propertyValues["Length"] is not int length)
                throw new ArgumentException("Expected integer Start and Length properties.", nameof(propertyValues));
            return new LinkArea(start, length);
        }

        public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;
        public override PropertyDescriptorCollection GetProperties(ITypeDescriptorContext? context, object value, Attribute[]? attributes) =>
            TypeDescriptor.GetProperties(typeof(LinkArea), attributes).Sort(["Start", "Length"]);
    }
}

public class SelectionRangeConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is not string text) return base.ConvertFrom(context, culture, value);
        if (string.IsNullOrWhiteSpace(text)) return new SelectionRange(DateTime.Today, DateTime.Today);
        culture ??= CultureInfo.CurrentCulture;
        var parts = RangeText.Split(text, culture);
        var converter = TypeDescriptor.GetConverter(typeof(DateTime));
        return new SelectionRange((DateTime)converter.ConvertFrom(null, culture, parts[0])!,
            (DateTime)converter.ConvertFrom(null, culture, parts[1])!);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (value is SelectionRange range)
        {
            if (destinationType == typeof(string))
            {
                culture ??= CultureInfo.CurrentCulture;
                var converter = TypeDescriptor.GetConverter(typeof(DateTime));
                return converter.ConvertToString(null, culture, range.Start) + culture.TextInfo.ListSeparator + " "
                    + converter.ConvertToString(null, culture, range.End);
            }
            if (destinationType == typeof(InstanceDescriptor))
                return new InstanceDescriptor(typeof(SelectionRange).GetConstructor([typeof(DateTime), typeof(DateTime)]),
                    new object[] { range.Start, range.End });
        }
        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context) => true;
    public override object CreateInstance(ITypeDescriptorContext? context, IDictionary propertyValues)
    {
        if (propertyValues?["Start"] is not DateTime start || propertyValues["End"] is not DateTime end)
            throw new ArgumentException("Expected Start and End dates.");
        return new SelectionRange(start, end);
    }

    public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;
    public override PropertyDescriptorCollection GetProperties(ITypeDescriptorContext? context, object value, Attribute[]? attributes) =>
        TypeDescriptor.GetProperties(typeof(SelectionRange), attributes).Sort(["Start", "End"]);
}
