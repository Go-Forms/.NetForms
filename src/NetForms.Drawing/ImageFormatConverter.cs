using System;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Imaging;
using System.Globalization;
using System.Reflection;

namespace System.Drawing;

public class ImageFormatConverter : TypeConverter
{
    private static readonly ImageFormat[] s_formats =
    [
        ImageFormat.MemoryBmp, ImageFormat.Bmp, ImageFormat.Emf, ImageFormat.Wmf, ImageFormat.Gif, ImageFormat.Jpeg,
        ImageFormat.Png, ImageFormat.Tiff, ImageFormat.Exif, ImageFormat.Icon, ImageFormat.Heif, ImageFormat.Webp
    ];

    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is string text)
        {
            foreach (var format in s_formats)
                if (string.Equals(format.Name, text, StringComparison.OrdinalIgnoreCase)) return format;
            throw new FormatException($"Unknown image format '{text}'.");
        }
        return base.ConvertFrom(context, culture, value);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (value is ImageFormat format && destinationType == typeof(InstanceDescriptor))
        {
            var type = typeof(ImageFormat);
            if (format.Name != null)
            {
                var property = type.GetProperty(format.Name, BindingFlags.Public | BindingFlags.Static | BindingFlags.IgnoreCase);
                if (property != null) return new InstanceDescriptor(property, null);
            }
            return new InstanceDescriptor(type.GetConstructor([typeof(Guid)])!, new object[] { format.Guid });
        }
        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context) => new(s_formats);
    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
}
