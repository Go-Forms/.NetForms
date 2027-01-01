using System;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.Formats.Nrbf;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace System.Resources;

/// <summary>A resource's original fields, kept separate from the object until conversion is requested.</summary>
internal readonly record struct ResXValue(string? TypeName, string? Mime, string Text)
{
    internal const string Forms = "System.Windows.Forms";
    internal const string NullRef = "System.Resources.ResXNullRef";
    private string? SimpleType => TypeName?.Split(',', 2)[0].Trim();
    internal bool IsFile => SimpleType == typeof(ResXFileRef).FullName;
    internal string? ValueTypeName => SimpleType == NullRef ? null :
        TypeName ?? (Mime == ResXResourceWriter.BinSerializedObjectMimeType ? Binary().TypeName.AssemblyQualifiedName :
            Mime == ResXResourceWriter.ByteArraySerializedObjectMimeType ? typeof(byte[]).AssemblyQualifiedName :
            typeof(string).AssemblyQualifiedName);

    internal static Type? Resolve(string typeName, ITypeResolutionService? resolver, AssemblyName[]? names)
    {
        if (resolver?.GetType(typeName, false) is { } resolved) return resolved;
        string type = typeName.Split(',', 2)[0].Trim();
        if (typeName != type && resolver?.GetType(type, false) is { } unqualified) return unqualified;

        // A Windows .resx names the framework's assemblies even when our implementation lives in NetForms.
        var known = typeof(object).Assembly.GetType(type) ?? typeof(Control).Assembly.GetType(type)
            ?? typeof(Image).Assembly.GetType(type) ?? typeof(Color).Assembly.GetType(type)
            ?? typeof(Uri).Assembly.GetType(type);
        if (known != null) return known;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic) continue;
            if (names != null && !Array.Exists(names, a => AssemblyName.ReferenceMatchesDefinition(a, assembly.GetName())))
                continue;
            if (assembly.GetType(type) is { IsVisible: true } match) return match;
        }
        // Only load assemblies the caller supplied explicitly.
        if (names != null)
            foreach (var name in names)
                if (Assembly.Load(name).GetType(type) is { } match) return match;
        return null;
    }

    internal static string Qualified(Type type, Func<Type, string>? converter)
    {
        if (converter?.Invoke(type) is string name) return name;
        string? assembly = type.Assembly == typeof(Control).Assembly ? Forms :
            type.Assembly == typeof(Image).Assembly ? "System.Drawing.Common" :
            type.Assembly == typeof(Color).Assembly ? "System.Drawing" :
            type.Assembly == typeof(object).Assembly ? "mscorlib" : type.Assembly.GetName().Name;
        return type.FullName + ", " + assembly;
    }

    internal static ResXValue Encode(object? value, Func<Type, string>? converter)
    {
        if (value is null) return new(NullRef + ", " + Forms, null, "");
        if (value is string text) return new(null, null, text);
        string type = Qualified(value.GetType(), converter);
        if (value is ResXFileRef file) return new(type, null, file.ToString());
        if (value is byte[] data) return new(type, null, Convert.ToBase64String(data));
        if (value is ImageListStreamer or AxHost.State)
        {
            byte[] binary = value is ImageListStreamer streamer ? streamer.Serialize() : ((AxHost.State)value).Serialize();
            return new(null, ResXResourceWriter.BinSerializedObjectMimeType,
                Convert.ToBase64String(BinaryRecord(binary, value.GetType().FullName!)));
        }
        var adapter = TypeDescriptor.GetConverter(value);
        if (value is not (Image or Icon or Cursor { IsCustom: true }) && adapter.CanConvertFrom(typeof(string)) &&
            adapter.CanConvertTo(typeof(string)) && adapter.ConvertToInvariantString(value) is { } converted)
            return new(type, null, converted);
        if (adapter.CanConvertFrom(typeof(byte[])) && adapter.CanConvertTo(typeof(byte[])) &&
            adapter.ConvertTo(null, CultureInfo.InvariantCulture, value, typeof(byte[])) is byte[] bytes)
            return new(type, ResXResourceWriter.ByteArraySerializedObjectMimeType, Convert.ToBase64String(bytes));
        throw new NotSupportedException($"Cannot convert {type} to a resource value.");
    }

    internal object? Decode(Func<string, Type> resolve)
    {
        if (SimpleType == NullRef) return null;
        if (Mime == ResXResourceWriter.BinSerializedObjectMimeType) return ReadBinary();
        if (Mime == ResXResourceWriter.SoapSerializedObjectMimeType)
            throw new NotSupportedException("SOAP-serialized resources are not supported.");
        if (Mime == ResXResourceWriter.ByteArraySerializedObjectMimeType || SimpleType == "System.Byte[]")
            return FromBytes(TypeName == null ? typeof(byte[]) : resolve(TypeName), Convert.FromBase64String(Text));
        if (!string.IsNullOrEmpty(Mime)) throw new NotSupportedException($"Unsupported resource format '{Mime}'.");
        if (TypeName == null || SimpleType == "System.String") return Text;
        var type = resolve(TypeName);
        if (type == typeof(ResXFileRef)) return ResXFileRef.Parse(Text);
        var adapter = TypeDescriptor.GetConverter(type);
        return adapter.CanConvertFrom(typeof(string)) ? adapter.ConvertFromInvariantString(Text) :
            throw new NotSupportedException($"Cannot convert a string to {type.FullName}.");
    }

    internal static object? FromBytes(Type type, byte[] bytes)
    {
        if (type == typeof(byte[])) return bytes;
        if (type == typeof(MemoryStream) || type == typeof(Stream)) return new MemoryStream(bytes);
        var converter = TypeDescriptor.GetConverter(type);
        return converter.CanConvertFrom(typeof(byte[])) ? converter.ConvertFrom(null, CultureInfo.InvariantCulture, bytes) :
            throw new NotSupportedException($"Cannot convert bytes to {type.FullName}.");
    }

    private ClassRecord Binary()
    {
        using var buffer = new MemoryStream(Convert.FromBase64String(Text));
        return NrbfDecoder.Decode(buffer) as ClassRecord ??
            throw new NotSupportedException("The binary resource does not contain a supported class.");
    }

    // Only decode the Data byte array. A resource must never activate arbitrary serialized objects.
    private object ReadBinary()
    {
        var record = Binary();
        string name = record.TypeName.FullName;
        if (name is not ("System.Windows.Forms.ImageListStreamer" or "System.Windows.Forms.AxHost+State"
            or "System.Drawing.Bitmap" or "System.Drawing.Icon") ||
            record.GetArrayRecord("Data") is not SZArrayRecord<byte> bytes || bytes.Length > 256 * 1024 * 1024)
            throw new NotSupportedException($"Unsupported binary resource '{name}'.");
        var value = bytes.GetArray();
        return name switch
        {
            "System.Windows.Forms.ImageListStreamer" => new ImageListStreamer(value),
            "System.Windows.Forms.AxHost+State" => new AxHost.State(value),
            "System.Drawing.Icon" => new Icon(new MemoryStream(value)),
            _ => new Bitmap(new MemoryStream(value))
        };
    }

    internal static byte[] BinaryRecord(byte[] data, string typeName)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream, Encoding.UTF8);
        w.Write((byte)0); w.Write(1); w.Write(-1); w.Write(1); w.Write(0);              // SerializedStreamHeader
        w.Write((byte)12); w.Write(2); w.Write("System.Windows.Forms, Culture=neutral, PublicKeyToken=b77a5c561934e089"); // BinaryLibrary
        w.Write((byte)5); w.Write(1); w.Write(typeName);                             // ClassWithMembersAndTypes
        w.Write(1); w.Write("Data");
        w.Write((byte)7);                                                                    // BinaryType: PrimitiveArray
        w.Write((byte)2);                                                                    // PrimitiveType: Byte
        w.Write(2);                                                                          // library id
        w.Write((byte)9); w.Write(3);                                                        // MemberReference → 3
        w.Write((byte)15); w.Write(3); w.Write(data.Length); w.Write((byte)2); w.Write(data); // ArraySinglePrimitive
        w.Write((byte)11);                                                                   // MessageEnd
        w.Flush();
        return stream.ToArray();
    }
}
