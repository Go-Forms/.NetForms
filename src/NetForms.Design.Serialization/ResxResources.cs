using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Resources;
using System.Xml.Linq;

namespace NetForms.Design.Serialization;

/// <summary>
/// The <c>ComponentResourceManager</c> the designer gives <c>InitializeComponent</c> in place of the real
/// one: its resources come straight from the form's <c>.resx</c> next to the designer file (the project is
/// never compiled, so there is no embedded <c>.resources</c> to read). Values are made the way the
/// runtime makes them: strings as they are, base64 bytes and typed strings through the named type's
/// <see cref="TypeConverter"/>, <c>ResXFileRef</c> files read from disk.
/// </summary>
public sealed class ResxResources : ComponentResourceManager
{
    private readonly ResourceSet _set;
    private readonly string[] _keys;

    /// <summary>The path of the .resx that was read.</summary>
    public string Path { get; }

    /// <summary>Whether the form is localizable (<c>$this.Localizable</c> metadata): its properties live in the .resx.</summary>
    public bool Localizable { get; }

    internal IReadOnlyCollection<string> Names => _keys;

    private ResxResources(string path, Dictionary<string, object?> values, bool localizable)
    {
        Path = path;
        // ComponentResourceManager applies keys in ordinal order. In particular Size must
        // be assigned before SplitterDistance, otherwise a resize moves the splitter.
        _keys = values.Keys.Order(StringComparer.Ordinal).ToArray();
        Localizable = localizable;
        _set = new ResourceSet(new Reader(values));
    }

    /// <summary>The .resx of a designer file: <c>MainForm.Designer.cs</c> → <c>MainForm.resx</c>.</summary>
    public static string? ResxPathOf(string designerPath)
    {
        var name = System.IO.Path.GetFileName(designerPath);
        if (!name.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase)) return null;
        return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(designerPath) ?? "", name[..^".Designer.cs".Length] + ".resx");
    }

    /// <summary>Reads <paramref name="path"/>; <paramref name="resolveType"/> maps a .resx type name to a type (null: unknown).</summary>
    public static ResxResources Load(string path, Func<string, Type?> resolveType) => FromDocument(XDocument.Load(path), path, resolveType);

    /// <summary>A .resx given as text; <paramref name="path"/> is where it lives (file references are relative to it).</summary>
    public static ResxResources Parse(string text, string path, Func<string, Type?> resolveType) => FromDocument(XDocument.Parse(text), path, resolveType);

    private static ResxResources FromDocument(XDocument document, string path, Func<string, Type?> resolveType)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        // An alias can be declared twice (VS writes one per edit session); as ResXResourceReader, the last wins.
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var a in document.Root!.Elements("assembly").Where(a => a.Attribute("alias") != null && a.Attribute("name") != null))
            aliases[(string)a.Attribute("alias")!] = (string)a.Attribute("name")!;
        foreach (var data in document.Root.Elements("data"))
        {
            var name = (string?)data.Attribute("name");
            if (name == null) continue;
            values[name] = new Pending(name, (string?)data.Attribute("type"), (string?)data.Attribute("mimetype"),
                data.Element("value")?.Value ?? "", path, aliases, resolveType);
        }
        bool localizable = document.Root.Elements("metadata")
            .Any(m => (string?)m.Attribute("name") == "$this.Localizable" && string.Equals(m.Element("value")?.Value?.Trim(), "True", StringComparison.OrdinalIgnoreCase));
        return new ResxResources(path, values, localizable);
    }

    protected override ResourceSet InternalGetResourceSet(CultureInfo culture, bool createIfNotExists, bool tryParents) => _set;

    public override ResourceSet GetResourceSet(CultureInfo culture, bool createIfNotExists, bool tryParents) => _set;

    public override object? GetObject(string name) => GetObject(name, null);

    public override object? GetObject(string name, CultureInfo? culture) => Materialize(_set.GetObject(name));

    public override string? GetString(string name) => GetString(name, null);

    /// <summary>
    /// A localizable form's <c>resources.ApplyResources(button1, "button1")</c>: every <c>button1.Xxx</c>
    /// resource set on the object's property <c>Xxx</c> (the base class would hand the properties the
    /// unconverted entries).
    /// </summary>
    public override void ApplyResources(object value, string objectName, CultureInfo? culture)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(objectName);
        var properties = TypeDescriptor.GetProperties(value);
        string prefix = objectName + ".";
        int first = Array.BinarySearch(_keys, prefix, StringComparer.Ordinal);
        for (int i = first < 0 ? ~first : first; i < _keys.Length; i++)
        {
            string key = _keys[i];
            if (!key.StartsWith(prefix, StringComparison.Ordinal)) break;
            var property = properties[key[prefix.Length..]];
            if (property == null || property.IsReadOnly) continue;
            property.SetValue(value, GetObject(key));
        }
    }

    public override string? GetString(string name, CultureInfo? culture) => Materialize(_set.GetObject(name)) as string;

    /// <summary>A value is converted when it is asked for, so one resource the designer cannot read fails only where it is used.</summary>
    private static object? Materialize(object? value) => value is Pending pending ? pending.Value : value;

    private sealed class Pending
    {
        private readonly string _name, _mimeType, _text, _resxPath;
        private readonly string? _type;
        private readonly IReadOnlyDictionary<string, string> _aliases;
        private readonly Func<string, Type?> _resolve;
        private object? _value;
        private bool _done;

        public Pending(string name, string? type, string? mimeType, string text, string resxPath,
            IReadOnlyDictionary<string, string> aliases, Func<string, Type?> resolve)
        {
            (_name, _type, _mimeType, _text, _resxPath, _aliases, _resolve) = (name, type, mimeType ?? "", text, resxPath, aliases, resolve);
        }

        public object? Value
        {
            get
            {
                if (!_done) { _value = Make(); _done = true; }
                return _value;
            }
        }

        private object? Make()
        {
            string? typeName = ResXResourceReader.ExpandAlias(_type, _aliases);
            var value = new ResXValue(typeName, _mimeType, _text);
            if (value.IsFile)
            {
                var file = ResXFileRef.Parse(_text, System.IO.Path.GetDirectoryName(_resxPath));
                return file.Read(Resolve(file.TypeName));
            }
            return value.Decode(Resolve);
        }

        private Type Resolve(string typeName)
        {
            var full = typeName.Split(',', 2)[0].Trim();
            return _resolve(full) ?? Type.GetType(full) ?? throw new NotSupportedException(
                $"The resource '{_name}' has a type the designer does not know: {typeName}.");
        }
    }

    private sealed class Reader : IResourceReader
    {
        private readonly Dictionary<string, object?> _values;
        public Reader(Dictionary<string, object?> values) => _values = values;
        public IDictionaryEnumerator GetEnumerator() => new Hashtable(_values).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void Close() { }
        public void Dispose() { }
    }
}
