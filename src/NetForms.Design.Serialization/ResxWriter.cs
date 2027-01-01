using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Linq;

namespace NetForms.Design.Serialization;

/// <summary>
/// Writes the form's <c>.resx</c> as Visual Studio does: a picture or an icon as the bytes of its file
/// (<c>type="System.Drawing.Bitmap, System.Drawing"</c>, <c>bytearray.base64</c> - what its TypeConverter makes and
/// reads back), an <see cref="ImageListStreamer"/> as the BinaryFormatter record VS writes (<c>binary.base64</c>,
/// written here without BinaryFormatter: one class with one byte array). An existing file keeps everything it has;
/// an entry is replaced in place, a new one goes at the end, an entry no longer used is taken out.
/// </summary>
public static class ResxWriter
{
    private const string DrawingAlias = "System.Drawing";
    private const string DrawingAssembly = "System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a";

    internal static string SetLocalizable(string? resx, bool enabled)
    {
        const string key = "$this.Localizable";
        const string entry = "<metadata name=\"$this.Localizable\" type=\"System.Boolean, mscorlib\"><value>True</value></metadata>";
        var source = resx ?? NewFile + Environment.NewLine + "</root>";
        var entries = Entries(ref source, out int end, out _, "metadata");
        if (entries.TryGetValue(key, out var range))
        {
            var old = XElement.Parse(source[range.Start..range.End], LoadOptions.PreserveWhitespace);
            old.SetElementValue("value", enabled.ToString());
            return source.Remove(range.Start, range.End - range.Start).Insert(range.Start, old.ToString(SaveOptions.DisableFormatting));
        }
        string nl = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return enabled ? source.Insert(LineStart(source, end), "  " + entry + nl) : source;
    }

    /// <summary>
    /// <paramref name="resx"/> (null: a new file) with the entries of <paramref name="put"/> written and those of
    /// <paramref name="remove"/> taken out. Returns null when there is no file and nothing to put.
    /// </summary>
    public static string? Update(string? resx, IReadOnlyDictionary<string, object> put, IEnumerable<string> remove, string newLine = "\r\n")
    {
        if (resx == null && put.Count == 0) return null;
        string nl = resx != null && !resx.Contains("\r\n", StringComparison.Ordinal) ? "\n" : resx != null ? "\r\n" : newLine;
        var deletions = new HashSet<string>(remove, StringComparer.Ordinal);
        if (put.Count == 0 && deletions.Count == 0) return resx;
        var s = resx ?? NewFile.Replace("\r\n", "\n").Replace("\n", nl) + nl + "</root>";
        var existing = Entries(ref s, out int close, out bool drawingDeclared);
        var edits = new List<(int Start, int Length, string Text)>();
        var added = new StringBuilder();
        foreach (var (name, range) in existing)
        {
            if (put.ContainsKey(name) || !deletions.Contains(name)) continue;
            int start = LineStart(s, range.Start);
            int end = range.End;
            if (s.AsSpan(end).StartsWith(nl)) end += nl.Length;
            edits.Add((start, end - start, ""));
        }
        foreach (var (name, value) in put)
        {
            string element = Element(name, value, nl, out bool drawing);
            if (existing.TryGetValue(name, out var range))
            {
                string original = s[range.Start..range.End];
                var previous = XElement.Parse(original, LoadOptions.PreserveWhitespace);
                var replacement = XElement.Parse(element, LoadOptions.PreserveWhitespace);
                if (previous.Element("value") is { } oldValue && replacement.Element("value") is { } newValue)
                {
                    // Keep the translator's comment, attributes and the original qualified type name.
                    if (SimpleType(previous) != SimpleType(replacement)
                        || (string?)previous.Attribute("mimetype") != (string?)replacement.Attribute("mimetype"))
                    {
                        previous.SetAttributeValue("type", (string?)replacement.Attribute("type"));
                        previous.SetAttributeValue("mimetype", (string?)replacement.Attribute("mimetype"));
                    }
                    if (value is string) previous.SetAttributeValue(XNamespace.Xml + "space", "preserve");
                    oldValue.ReplaceWith(newValue);
                    var xml = new StringBuilder();
                    using (var writer = XmlWriter.Create(xml, new XmlWriterSettings
                    {
                        OmitXmlDeclaration = true,
                        NewLineHandling = NewLineHandling.Entitize,
                    })) previous.WriteTo(writer);
                    element = xml.ToString().Replace("\n", nl, StringComparison.Ordinal);
                }
                edits.Add((range.Start, original.Length, element.TrimStart()));
            }
            else
            {
                if (drawing && !drawingDeclared)
                {
                    added.Append("  <assembly alias=\"").Append(DrawingAlias).Append("\" name=\"").Append(DrawingAssembly).Append("\" />").Append(nl);
                    drawingDeclared = true;
                }
                added.Append(element).Append(nl);
            }
        }
        if (added.Length > 0) edits.Add((LineStart(s, close), 0, added.ToString()));
        var result = new StringBuilder(s);
        foreach (var (start, length, text) in edits.OrderByDescending(e => e.Start))
            result.Remove(start, length).Insert(start, text);
        return result.ToString();

        static string? SimpleType(XElement data) => ((string?)data.Attribute("type"))?.Split(',')[0].Trim();
    }

    /// <summary>Whether the designer can keep <paramref name="value"/> in the .resx (and so set it from a file).</summary>
    public static bool CanWrite(object? value) => value is Image or Icon or ImageListStreamer or
        Cursor { IsCustom: true } or AxHost.State;

    internal static bool CanWriteProperty(object value)
    {
        if (CanWrite(value) || value is string) return true;
        var converter = TypeDescriptor.GetConverter(value);
        return converter.CanConvertFrom(typeof(string)) && converter.CanConvertTo(typeof(string));
    }

    /// <summary>The names <c>resources.GetObject("...")</c> asks for in a designer file.</summary>
    public static HashSet<string> ReferencedNames(string source)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(source, "resources\\.GetObject\\(\"((?:[^\"\\\\]|\\\\.)*)\"\\)")) names.Add(Regex.Unescape(m.Groups[1].Value));
        return names;
    }

    // XML line information lets us splice just the edited entries into the original document.
    // The schema, CDATA, comments, other languages' metadata and unrelated base64 data stay byte-for-byte intact.
    private static Dictionary<string, (int Start, int End)> Entries(ref string source, out int close, out bool drawingDeclared,
        string element = "data")
    {
        close = -1;
        drawingDeclared = false;
        var lines = new List<int> { 0 };
        for (int i = 0; i < source.Length; i++)
            if (source[i] == '\n' || source[i] == '\r' && (i + 1 == source.Length || source[i + 1] != '\n')) lines.Add(i + 1);
        var entries = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        using var reader = XmlReader.Create(new StringReader(source), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var pos = (IXmlLineInfo)reader;
        int Offset() => lines[pos.LineNumber - 1] + pos.LinePosition - 1;
        while (reader.Read())
        {
            if (reader.Depth == 0 && reader.NodeType == XmlNodeType.Element && reader.Name == "root" && reader.IsEmptyElement)
            {
                // A satellite can start with just <root />. Preserve the declaration,
                // comments and root attributes when making room for the first entry.
                string nl = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
                int slash = StartTagEnd(source, Offset()) - 1;
                source = source.Remove(slash, 2).Insert(slash, ">" + nl + "</root>");
                close = slash + 1 + nl.Length;
            }
            if (reader.Depth == 0 && reader.NodeType == XmlNodeType.EndElement && reader.Name == "root") close = Offset() - 2;
            if (reader.Depth != 1 || reader.NodeType != XmlNodeType.Element) continue;
            if (reader.Name == "assembly" && reader.GetAttribute("alias") == DrawingAlias) drawingDeclared = true;
            if (reader.Name != element || reader.GetAttribute("name") is not string key) continue;
            int start = Offset() - 1;
            if (!reader.IsEmptyElement)
                while (reader.Read() && !(reader.Depth == 1 && reader.NodeType == XmlNodeType.EndElement)) { }
            int end = reader.IsEmptyElement ? StartTagEnd(source, Offset()) + 1
                : source.IndexOf('>', Offset()) + 1;
            if (!entries.TryAdd(key, (start, end))) throw new NotSupportedException($"Duplicate .resx key '{key}'.");
        }
        if (close < 0) throw new NotSupportedException("The .resx has no </root>.");
        return entries;
    }

    private static int StartTagEnd(string source, int index)
    {
        // XmlReader has validated the start tag. A quoted attribute can itself contain '>'.
        for (; source[index] != '>'; index++)
            if (source[index] is '"' or '\'') index = source.IndexOf(source[index], index + 1);
        return index;
    }

    private static string EscapeValue(string text) => System.Security.SecurityElement.Escape(XmlConvert.VerifyXmlChars(text))!
        .Replace("\r", "&#xD;", StringComparison.Ordinal);

    private static int LineStart(string s, int index)
    {
        int i = index;
        while (i > 0 && s[i - 1] is ' ' or '\t') i--;
        return i;
    }

    private static string Element(string name, object value, string nl, out bool drawing)
    {
        drawing = false;
        string attributes;
        byte[] bytes;
        switch (value)
        {
            case AxHost.State state:
                attributes = "mimetype=\"application/x-microsoft.net.object.binary.base64\"";
                bytes = BinaryRecord(state.Serialize(), "System.Windows.Forms.AxHost+State");
                break;
            case Cursor { IsCustom: true } cursor:
                attributes = "type=\"System.Windows.Forms.Cursor, System.Windows.Forms\" mimetype=\"application/x-microsoft.net.object.bytearray.base64\"";
                bytes = cursor.Source;
                break;
            case ImageListStreamer streamer:
                attributes = "mimetype=\"application/x-microsoft.net.object.binary.base64\"";
                bytes = BinaryRecord(streamer.Serialize());
                break;
            case Icon or Image:
                drawing = true;
                var typeName = value switch
                {
                    Icon => "System.Drawing.Icon",
                    System.Drawing.Imaging.Metafile => "System.Drawing.Imaging.Metafile",
                    _ => "System.Drawing.Bitmap"
                };
                attributes = $"type=\"{typeName}, {DrawingAlias}\" mimetype=\"application/x-microsoft.net.object.bytearray.base64\"";
                bytes = (byte[])TypeDescriptor.GetConverter(value).ConvertTo(value, typeof(byte[]))!;
                break;
            default:
                if (!CanWriteProperty(value))
                    throw new NotSupportedException($"The designer cannot keep a {value.GetType().Name} in the .resx.");
                string key = System.Security.SecurityElement.Escape(name)!;
                if (value is string text)
                    return $"  <data name=\"{key}\" xml:space=\"preserve\"><value>{EscapeValue(text)}</value></data>";
                var type = value.GetType();
                drawing = type.Namespace == "System.Drawing";
                string assembly = drawing ? DrawingAlias : type.Namespace == "System.Windows.Forms" ? "System.Windows.Forms"
                    : type.Assembly == typeof(int).Assembly ? "mscorlib" : type.Assembly.GetName().Name!;
                string qualified = System.Security.SecurityElement.Escape($"{type.FullName}, {assembly}")!;
                string converted = TypeDescriptor.GetConverter(value).ConvertToInvariantString(value)
                    ?? throw new NotSupportedException($"The designer cannot convert '{name}' to text.");
                return $"  <data name=\"{key}\" type=\"{qualified}\"><value>{EscapeValue(converted)}</value></data>";
        }
        var b = new StringBuilder();
        b.Append("  <data name=\"").Append(System.Security.SecurityElement.Escape(name)).Append("\" ").Append(attributes).Append('>').Append(nl);
        b.Append("    <value>").Append(nl);
        var base64 = Convert.ToBase64String(bytes);
        for (int i = 0; i < base64.Length; i += 80)
            b.Append("        ").Append(base64, i, Math.Min(80, base64.Length - i)).Append(nl);
        b.Append("</value>").Append(nl);
        b.Append("  </data>");
        return b.ToString();
    }

    /// <summary>
    /// The BinaryFormatter (NRBF) record of an ImageListStreamer, as WinForms writes it: the header, the library
    /// System.Windows.Forms, the class with its one member Data (a byte array), the array, the end. System.Resources.
    /// Extensions reads it back into the type without BinaryFormatter (decision 123).
    /// </summary>
    public static byte[] BinaryRecord(byte[] data) => BinaryRecord(data, "System.Windows.Forms.ImageListStreamer");

    private static byte[] BinaryRecord(byte[] data, string typeName) =>
        System.Resources.ResXValue.BinaryRecord(data, typeName);

    /// <summary>The head of a new .resx, as Visual Studio starts one.</summary>
    private const string NewFile = $"""
<?xml version="1.0" encoding="utf-8"?>
<root>
  <!--
    Microsoft ResX Schema

    Version 2.0

    The primary goals of this format is to allow a simple XML format
    that is mostly human readable. The generation and parsing of the
    various data types are done through the TypeConverter classes
    associated with the data types.
  -->
{System.Resources.ResXResourceWriter.Schema}
  <resheader name="resmimetype">
    <value>text/microsoft-resx</value>
  </resheader>
  <resheader name="version">
    <value>2.0</value>
  </resheader>
  <resheader name="reader">
    <value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>
  </resheader>
  <resheader name="writer">
    <value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>
  </resheader>
""";
}
