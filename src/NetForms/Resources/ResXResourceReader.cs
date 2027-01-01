using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel.Design;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;

namespace System.Resources;

public class ResXResourceReader : IResourceReader
{
    private readonly string? _file;
    private readonly Stream? _stream;
    private readonly TextReader? _reader;
    private readonly ITypeResolutionService? _resolver;
    private readonly AssemblyName[]? _names;
    private string? _basePath;
    private bool _nodes, _started;
    private OrderedDictionary? _data, _metadata;

    public ResXResourceReader(string fileName) => _file = fileName ?? throw new ArgumentNullException(nameof(fileName));
    public ResXResourceReader(string fileName, ITypeResolutionService? typeResolver) : this(fileName) => _resolver = typeResolver;
    public ResXResourceReader(string fileName, AssemblyName[]? assemblyNames) : this(fileName) => _names = assemblyNames;
    public ResXResourceReader(TextReader reader) => _reader = reader ?? throw new ArgumentNullException(nameof(reader));
    public ResXResourceReader(TextReader reader, ITypeResolutionService? typeResolver) : this(reader) => _resolver = typeResolver;
    public ResXResourceReader(TextReader reader, AssemblyName[]? assemblyNames) : this(reader) => _names = assemblyNames;
    public ResXResourceReader(Stream stream) => _stream = stream ?? throw new ArgumentNullException(nameof(stream));
    public ResXResourceReader(Stream stream, ITypeResolutionService? typeResolver) : this(stream) => _resolver = typeResolver;
    public ResXResourceReader(Stream stream, AssemblyName[]? assemblyNames) : this(stream) => _names = assemblyNames;

    public static ResXResourceReader FromFileContents(string fileContents) => new(new StringReader(fileContents));
    public static ResXResourceReader FromFileContents(string fileContents, ITypeResolutionService? typeResolver) =>
        new(new StringReader(fileContents), typeResolver);
    public static ResXResourceReader FromFileContents(string fileContents, AssemblyName[]? assemblyNames) =>
        new(new StringReader(fileContents), assemblyNames);

    public string? BasePath { get => _basePath; set { CheckSettings(); _basePath = value; } }
    public bool UseResXDataNodes { get => _nodes; set { CheckSettings(); _nodes = value; } }

    private void CheckSettings()
    {
        if (_started) throw new InvalidOperationException("Set reader options before enumerating resources.");
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public IDictionaryEnumerator GetEnumerator() { Read(); return _data!.GetEnumerator(); }
    public IDictionaryEnumerator GetMetadataEnumerator() { Read(); return _metadata!.GetEnumerator(); }

    private void Read()
    {
        if (_data != null) return;
        _started = true;
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = false };
        XDocument document;
        try
        {
            using var file = _file != null ? File.OpenRead(_file) : null;
            using var reader = _reader != null ? XmlReader.Create(_reader, settings) : XmlReader.Create(file ?? _stream!, settings);
            document = XDocument.Load(reader, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex) { throw new ArgumentException("Invalid .resx document.", ex); }

        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var root = document.Root;
        if (root?.Name != "root") throw InvalidHeader();
        foreach (var tag in root.Elements())
        {
            string? name = (string?)tag.Attribute("name");
            if (name == null) continue;
            if (tag.Name == "resheader") headers[name] = (tag.Element("value")?.Value ?? tag.Value).Trim();
            if (tag.Name == "assembly" && tag.Attribute("alias")?.Value is { } key) aliases[key] = name;
        }

        if (headers.GetValueOrDefault("resmimetype") != ResXResourceWriter.ResMimeType ||
            headers.GetValueOrDefault("reader")?.Split(',', 2)[0] != typeof(ResXResourceReader).FullName ||
            headers.GetValueOrDefault("writer")?.Split(',', 2)[0] != typeof(ResXResourceWriter).FullName)
            throw InvalidHeader();

        var data = new OrderedDictionary(StringComparer.Ordinal);
        var metadata = new OrderedDictionary(StringComparer.Ordinal);
        foreach (var element in root.Elements())
        {
            bool isMeta = element.Name == "metadata";
            if (!isMeta && element.Name != "data") continue;
            string name = (string?)element.Attribute("name") ?? throw new ArgumentException("A resource name is required.");
            string? type = ExpandAlias((string?)element.Attribute("type"), aliases);
            string? mime = (string?)element.Attribute("mimetype");
            string text = element.Element("value")?.Value ?? (element.HasElements ? "" : element.Value);
            var position = (IXmlLineInfo)element;
            var node = new ResXDataNode(name, element.Element("comment")?.Value, new(type, mime, text),
                _basePath, new Point(position.LinePosition, position.LineNumber));
            if (_nodes) data[name] = node;
            else (isMeta ? metadata : data)[name] = node.Value(_resolver, _names);
        }
        _data = data;
        _metadata = metadata;
    }

    internal static string? ExpandAlias(string? name, IReadOnlyDictionary<string, string> aliases)
    {
        if (name == null) return null;
        int split = name.IndexOf(',');
        return split >= 0 && aliases.TryGetValue(name[(split + 1)..].Trim(), out var full)
            ? name[..split] + ", " + full : name;
    }

    private static ArgumentException InvalidHeader() => new("The .resx file has an invalid or missing resource header.");

    public void Close() { Dispose(true); GC.SuppressFinalize(this); }
    void IDisposable.Dispose() => Close();
    protected virtual void Dispose(bool disposing)
    {
        // The stream passed to the reader remains the caller's. A TextReader is owned by the resource reader.
        if (disposing) _reader?.Dispose();
    }

    ~ResXResourceReader() => Dispose(false);
}

public class ResXResourceSet : ResourceSet
{
    public ResXResourceSet(string fileName) : base(new ResXResourceReader(fileName)) { }
    public ResXResourceSet(Stream stream) : base(new ResXResourceReader(stream)) { }
    public override Type GetDefaultReader() => typeof(ResXResourceReader);
    public override Type GetDefaultWriter() => typeof(ResXResourceWriter);
}
