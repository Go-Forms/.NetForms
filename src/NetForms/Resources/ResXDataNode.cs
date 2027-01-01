using System;
using System.ComponentModel.Design;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;

namespace System.Resources;

public sealed class ResXDataNode : ISerializable
{
    private string _name = null!;
    private string? _comment;
    private readonly object? _value;
    private readonly ResXValue? _raw;
    private readonly Point _position;
    private readonly Func<Type, string>? _converter;

    public ResXDataNode(string name, object? value) : this(name, value, null) { }

    public ResXDataNode(string name, object? value, Func<Type, string>? typeNameConverter)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        _name = name;
        _value = value;
        FileRef = value as ResXFileRef;
        _converter = typeNameConverter;
    }

    public ResXDataNode(string name, ResXFileRef fileRef) : this(name, fileRef, null) { }

    public ResXDataNode(string name, ResXFileRef fileRef, Func<Type, string>? typeNameConverter)
        : this(name, (object)fileRef, typeNameConverter) => ArgumentNullException.ThrowIfNull(fileRef);

    internal ResXDataNode(string name, string? comment, ResXValue raw, string? basePath, Point position)
    {
        _name = name;
        _comment = comment;
        _raw = raw;
        _position = position;
        if (raw.IsFile) FileRef = ResXFileRef.Parse(raw.Text, basePath);
    }

    public string Name { get => _name; set { ArgumentException.ThrowIfNullOrEmpty(value); _name = value; } }
    public string Comment { get => _comment ?? string.Empty; set => _comment = value; }
    public ResXFileRef? FileRef { get; }
    public Point GetNodePosition() => _position;
    public string? GetValueTypeName(ITypeResolutionService? typeResolver) => ValueTypeName(typeResolver, null);
    public string? GetValueTypeName(AssemblyName[]? names) => ValueTypeName(null, names);

    private string? ValueTypeName(ITypeResolutionService? service, AssemblyName[]? names)
    {
        if (_raw == null && FileRef == null)
            return _value == null ? null : _converter?.Invoke(_value.GetType()) ?? _value.GetType().AssemblyQualifiedName;
        string? typeName = FileRef?.TypeName ?? _raw?.ValueTypeName;
        if (typeName == null) return typeof(object).AssemblyQualifiedName;
        return ResXValue.Resolve(typeName, service, names)?.AssemblyQualifiedName ?? typeName;
    }

    public object? GetValue(ITypeResolutionService? typeResolver) => Value(typeResolver, null);
    public object? GetValue(AssemblyName[]? names) => Value(null, names);

    internal object? Value(ITypeResolutionService? service, AssemblyName[]? names)
    {
        if (FileRef is { } file) return file.Read(ResXValue.Resolve(file.TypeName, service, names) ?? throw Missing(file.TypeName));
        if (_raw is not { } raw) return _value;
        return raw.Decode(name => ResXValue.Resolve(name, service, names) ?? throw Missing(name));
    }

    private TypeLoadException Missing(string type) =>
        new($"Resource '{Name}' at line {_position.Y}, position {_position.X} has an unknown type '{type}'.");

    internal ResXValue Encode(string? basePath, Func<Type, string>? converter)
    {
        if (FileRef is { } file)
        {
            if (!string.IsNullOrEmpty(basePath) && Path.IsPathFullyQualified(file.FileName))
                file = new(Path.GetRelativePath(basePath, file.FileName), file.TypeName, file.TextFileEncoding);
            return ResXValue.Encode(file, _converter ?? converter);
        }
        // Save unrecognized values verbatim. Editing a comment or name never opens a file or loads its type.
        return _raw ?? ResXValue.Encode(_value, _converter ?? converter);
    }

    void ISerializable.GetObjectData(SerializationInfo si, StreamingContext context) =>
        throw new PlatformNotSupportedException("Use ResXResourceWriter to persist a resource node.");
}
