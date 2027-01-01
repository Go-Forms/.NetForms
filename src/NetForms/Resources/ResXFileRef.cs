using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;

namespace System.Resources;

[TypeConverter(typeof(ResXFileRef.Converter))]
public class ResXFileRef
{
    public ResXFileRef(string fileName, string typeName) : this(fileName, typeName, null) { }

    public ResXFileRef(string fileName, string typeName, Encoding? textFileEncoding)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(typeName);
        FileName = fileName;
        TypeName = typeName;
        TextFileEncoding = textFileEncoding;
    }

    public string FileName { get; }
    public string TypeName { get; }
    public Encoding? TextFileEncoding { get; }

    public override string ToString()
    {
        string path = FileName.Contains(';') || FileName.Trim().Length != FileName.Length ? '"' + FileName + '"' : FileName;
        return path + ";" + TypeName + (TextFileEncoding == null ? "" : ";" + TextFileEncoding.WebName);
    }

    internal static ResXFileRef Parse(string stringValue, string? basePath = null)
    {
        string text = stringValue.Trim();
        int split = text.StartsWith('"') ? text.IndexOf("\";", StringComparison.Ordinal) : text.IndexOf(';');
        if (split < 0) throw new ArgumentException("Expected a file name followed by a type.", nameof(stringValue));
        string path = text.StartsWith('"') ? text[1..split] : text[..split].Trim();
        var parts = text[(split + (text.StartsWith('"') ? 2 : 1))..].Split(';', 2);
        if (parts[0].Trim().Length == 0) throw new ArgumentException("A resource type is required.", nameof(stringValue));
        if (Path.DirectorySeparatorChar != '\\') path = path.Replace('\\', Path.DirectorySeparatorChar);
        if (!string.IsNullOrEmpty(basePath)) path = Path.Combine(basePath, path);
        var encoding = parts.Length == 2 && parts[1].Trim().Length != 0 ? Encoding.GetEncoding(parts[1].Trim()) : null;
        return new ResXFileRef(path, parts[0].Trim(), encoding);
    }

    internal object? Read(Type type)
    {
        if (type == typeof(string)) return File.ReadAllText(FileName, TextFileEncoding ?? Encoding.UTF8);
        return ResXValue.FromBytes(type, File.ReadAllBytes(FileName));
    }

    public class Converter : TypeConverter
    {
        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
            sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
            destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

        public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
        {
            if (destinationType == typeof(string) && value is ResXFileRef file) return file.ToString();
            return base.ConvertTo(context, culture, value, destinationType);
        }

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        {
            if (value is not string text) return base.ConvertFrom(context, culture, value);
            var file = Parse(text);
            return file.Read(ResXValue.Resolve(file.TypeName, null, null) ?? throw new TypeLoadException(file.TypeName));
        }
    }
}
