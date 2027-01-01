using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace System.Resources;

public class ResXResourceWriter : IResourceWriter
{
    public static readonly string BinSerializedObjectMimeType = "application/x-microsoft.net.object.binary.base64";
    public static readonly string SoapSerializedObjectMimeType = "application/x-microsoft.net.object.soap.base64";
    public static readonly string DefaultSerializedObjectMimeType = BinSerializedObjectMimeType;
    public static readonly string ByteArraySerializedObjectMimeType = "application/x-microsoft.net.object.bytearray.base64";
    public static readonly string ResMimeType = "text/microsoft-resx";
    public static readonly string Version = "2.0";
    public static readonly string ResourceSchema = Schema;

    private readonly string? _file;
    private readonly Stream? _stream;
    private readonly TextWriter? _text;
    private readonly Func<Type, string>? _converter;
    private readonly Dictionary<string, string> _aliases = new(StringComparer.OrdinalIgnoreCase);
    private XmlWriter? _writer;
    private bool _generated, _disposed;

    public ResXResourceWriter(string fileName) : this(fileName, null) { }
    public ResXResourceWriter(string fileName, Func<Type, string>? typeNameConverter)
    {
        _file = fileName ?? throw new ArgumentNullException(nameof(fileName));
        _converter = typeNameConverter;
    }

    public ResXResourceWriter(Stream stream) : this(stream, null) { }
    public ResXResourceWriter(Stream stream, Func<Type, string>? typeNameConverter)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _converter = typeNameConverter;
    }

    public ResXResourceWriter(TextWriter textWriter) : this(textWriter, null) { }
    public ResXResourceWriter(TextWriter textWriter, Func<Type, string>? typeNameConverter)
    {
        _text = textWriter ?? throw new ArgumentNullException(nameof(textWriter));
        _converter = typeNameConverter;
    }

    public string? BasePath { get; set; }

    private XmlWriter Writer()
    {
        if (_generated || _disposed) throw new InvalidOperationException("The resource file has already been generated.");
        if (_writer != null) return _writer;
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false), Indent = true, CloseOutput = true, NewLineHandling = NewLineHandling.Entitize
        };
        _writer = _file != null ? XmlWriter.Create(_file, settings) :
            _stream != null ? XmlWriter.Create(_stream, settings) : XmlWriter.Create(_text!, settings);
        _writer.WriteStartDocument();
        _writer.WriteStartElement("root");
        XElement.Parse(Schema).WriteTo(_writer);
        Header("resmimetype", ResMimeType);
        Header("version", Version);
        Header("reader", ResXValue.Qualified(typeof(ResXResourceReader), _converter));
        Header("writer", ResXValue.Qualified(typeof(ResXResourceWriter), _converter));
        return _writer;

        void Header(string name, string value)
        {
            _writer.WriteStartElement("resheader");
            _writer.WriteAttributeString("name", name);
            _writer.WriteElementString("value", value);
            _writer.WriteEndElement();
        }
    }

    public virtual void AddAlias(string aliasName, AssemblyName assemblyName)
    {
        ArgumentException.ThrowIfNullOrEmpty(aliasName);
        ArgumentNullException.ThrowIfNull(assemblyName);
        var writer = Writer();
        _aliases[assemblyName.Name ?? assemblyName.FullName] = aliasName;
        writer.WriteStartElement("assembly");
        writer.WriteAttributeString("alias", aliasName);
        writer.WriteAttributeString("name", assemblyName.FullName);
        writer.WriteEndElement();
    }

    public void AddResource(string name, string? value) => AddResource(name, (object?)value);
    public void AddResource(string name, byte[]? value) => AddResource(name, (object?)value);
    public void AddResource(string name, object? value) => Add("data", new(name, value));
    public void AddResource(ResXDataNode node) => Add("data", node);
    public void AddMetadata(string name, string? value) => AddMetadata(name, (object?)value);
    public void AddMetadata(string name, byte[]? value) => AddMetadata(name, (object?)value);
    public void AddMetadata(string name, object? value) => Add("metadata", new(name, value));

    private void Add(string tag, ResXDataNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var writer = Writer();
        var entry = node.Encode(BasePath, _converter);
        string? typeName = entry.TypeName;
        if (typeName != null && _aliases.Count != 0)
        {
            string[] parts = typeName.Split(',', 3);
            if (parts.Length > 1 && _aliases.TryGetValue(parts[1].Trim(), out var alias))
                typeName = parts[0] + ", " + alias;
        }
        writer.WriteStartElement(tag);
        writer.WriteAttributeString("name", node.Name);
        if (typeName != null) writer.WriteAttributeString("type", typeName);
        if (entry.Mime != null) writer.WriteAttributeString("mimetype", entry.Mime);
        if (typeName == null && entry.Mime == null)
            writer.WriteAttributeString("xml", "space", XNamespace.Xml.NamespaceName, "preserve");
        writer.WriteElementString("value", entry.Text);
        if (node.Comment.Length != 0) writer.WriteElementString("comment", node.Comment);
        writer.WriteEndElement();
    }

    public void Generate()
    {
        var writer = Writer();
        writer.WriteEndElement();
        writer.WriteEndDocument();
        writer.Flush();
        _generated = true;
    }

    public void Close() => Dispose();
    public virtual void Dispose() { Dispose(true); GC.SuppressFinalize(this); }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || _disposed) return;
        try { if (!_generated) Generate(); }
        finally
        {
            _disposed = true;
            _writer?.Dispose();
            _writer = null;
        }
    }

    ~ResXResourceWriter() => Dispose(false);

    internal const string Schema = """
  <xsd:schema id="root" xmlns="" xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:msdata="urn:schemas-microsoft-com:xml-msdata">
    <xsd:import namespace="http://www.w3.org/XML/1998/namespace" />
    <xsd:element name="root" msdata:IsDataSet="true">
      <xsd:complexType>
        <xsd:choice maxOccurs="unbounded">
          <xsd:element name="metadata">
            <xsd:complexType>
              <xsd:sequence>
                <xsd:element name="value" type="xsd:string" minOccurs="0" />
              </xsd:sequence>
              <xsd:attribute name="name" use="required" type="xsd:string" />
              <xsd:attribute name="type" type="xsd:string" />
              <xsd:attribute name="mimetype" type="xsd:string" />
              <xsd:attribute ref="xml:space" />
            </xsd:complexType>
          </xsd:element>
          <xsd:element name="assembly">
            <xsd:complexType>
              <xsd:attribute name="alias" type="xsd:string" />
              <xsd:attribute name="name" type="xsd:string" />
            </xsd:complexType>
          </xsd:element>
          <xsd:element name="data">
            <xsd:complexType>
              <xsd:sequence>
                <xsd:element name="value" type="xsd:string" minOccurs="0" msdata:Ordinal="1" />
                <xsd:element name="comment" type="xsd:string" minOccurs="0" msdata:Ordinal="2" />
              </xsd:sequence>
              <xsd:attribute name="name" type="xsd:string" use="required" msdata:Ordinal="1" />
              <xsd:attribute name="type" type="xsd:string" msdata:Ordinal="3" />
              <xsd:attribute name="mimetype" type="xsd:string" msdata:Ordinal="4" />
              <xsd:attribute ref="xml:space" />
            </xsd:complexType>
          </xsd:element>
          <xsd:element name="resheader">
            <xsd:complexType>
              <xsd:sequence>
                <xsd:element name="value" type="xsd:string" minOccurs="0" msdata:Ordinal="1" />
              </xsd:sequence>
              <xsd:attribute name="name" type="xsd:string" use="required" />
            </xsd:complexType>
          </xsd:element>
        </xsd:choice>
      </xsd:complexType>
    </xsd:element>
  </xsd:schema>
""";
}
