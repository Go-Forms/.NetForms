using System.Collections;
using System.ComponentModel.Design;
using System.Reflection;
using System.Resources;
using System.Text;
using System.Xml.Linq;
using NetForms.Design.Serialization;
using Xunit;

namespace NetForms.Tests;

public sealed class ResXCompatibilityTests
{
    private static string Write(Action<ResXResourceWriter> add)
    {
        using var buffer = new StringWriter();
        using (var writer = new ResXResourceWriter(buffer)) add(writer);
        return buffer.ToString();
    }

    private static Dictionary<string, object?> Read(IDictionaryEnumerator items)
    {
        Dictionary<string, object?> result = [];
        while (items.MoveNext()) result[(string)items.Key] = items.Value;
        return result;
    }

    [Fact]
    public void MetadataAndNodePositionsSurviveAliasesCommentsAndDuplicateValues()
    {
        string xml = Write(w =>
        {
            w.AddAlias("drawing", typeof(Size).Assembly.GetName());
            w.AddResource("title", "first");
            w.AddResource(new ResXDataNode("title", " Пример\r\nформы ") { Comment = "Заголовок" });
            w.AddResource("size", new Size(13, 14));
            w.AddResource("padding", new Padding(3, 5, 1, 2));
            w.AddResource("anchor", AnchorStyles.Bottom | AnchorStyles.Right);
            w.AddResource("empty", (object?)null);
            w.AddMetadata("tabOrder", 3);
            w.Generate();
            Assert.Throws<InvalidOperationException>(w.Generate);
            Assert.Throws<InvalidOperationException>(() => w.AddResource("extra", "text"));
        });

        using var raw = ResXResourceReader.FromFileContents(xml);
        raw.UseResXDataNodes = true;
        var nodes = Read(raw.GetEnumerator());
        Assert.Empty(Read(raw.GetMetadataEnumerator()));
        Assert.Equal(6, nodes.Count);
        var title = Assert.IsType<ResXDataNode>(nodes["title"]);
        Assert.Equal("Заголовок", title.Comment);
        Assert.True(title.GetNodePosition().Y > 1);
        Assert.Equal(" Пример\r\nформы ", title.GetValue((AssemblyName[]?)null));
        Assert.Equal(typeof(string).AssemblyQualifiedName, title.GetValueTypeName((ITypeResolutionService?)null));
        Assert.Throws<InvalidOperationException>(() => raw.UseResXDataNodes = false);
        Assert.Throws<InvalidOperationException>(() => raw.BasePath = ".");

        using var reader = ResXResourceReader.FromFileContents(xml);
        var values = Read(reader.GetEnumerator());
        Assert.DoesNotContain("tabOrder", values.Keys);
        Assert.Equal(3, Read(reader.GetMetadataEnumerator())["tabOrder"]);
        Assert.Equal(new Size(13, 14), values["size"]);
        Assert.Equal(new Padding(3, 5, 1, 2), values["padding"]);
        Assert.Equal(AnchorStyles.Bottom | AnchorStyles.Right, values["anchor"]);
        Assert.Null(values["empty"]);
    }

    [Fact]
    public void ResourceSetHandlesImageBytesAndStringsWithoutClosingReadersStream()
    {
        using var buffer = new MemoryStream();
        using var bitmap = new Bitmap(4, 4);
        bitmap.SetPixel(0, 3, Color.DarkRed);
        using (var writer = new ResXResourceWriter(buffer))
        {
            writer.AddResource("point", new Point(7, 42));
            writer.AddResource("Title", "форма");
            writer.AddResource("bytes", new byte[] { 1, 2, 255 });
            writer.AddResource("image", bitmap);
        }
        Assert.False(buffer.CanWrite);
        using var data = new MemoryStream(buffer.ToArray());
        using (var resources = new ResXResourceSet(data))
        {
            Assert.Equal(typeof(ResXResourceWriter), resources.GetDefaultWriter());
            Assert.Equal(typeof(ResXResourceReader), resources.GetDefaultReader());
            Assert.Equal("форма", resources.GetString("title", ignoreCase: true));
            Assert.Equal(new Point(7, 42), resources.GetObject("point"));
            Assert.Equal(new byte[] { 1, 2, 255 }, Assert.IsType<byte[]>(resources.GetObject("bytes")));
            using var image = Assert.IsType<Bitmap>(resources.GetObject("image"));
            Assert.Equal(Color.DarkRed.ToArgb(), image.GetPixel(0, 3).ToArgb());
        }
        Assert.True(data.CanRead);
    }

    [Fact]
    public void RelativeFileReferencesWithSemicolonsWorkInReaderAndDesigner()
    {
        string directory = Directory.CreateTempSubdirectory("netforms-rx").FullName;
        string path = Path.Combine(directory, "файл;часть.txt");
        try
        {
            var file = new ResXFileRef(path, typeof(string).AssemblyQualifiedName!, Encoding.Unicode);
            string xml = Write(w => { w.BasePath = directory; w.AddResource(new ResXDataNode("value", file)); });
            Assert.DoesNotContain(directory, xml);
            using var reader = ResXResourceReader.FromFileContents(xml);
            reader.UseResXDataNodes = true;
            reader.BasePath = directory;
            var node = Assert.IsType<ResXDataNode>(Read(reader.GetEnumerator())["value"]);
            Assert.Equal(path, node.FileRef!.FileName);
            Assert.Equal(Encoding.Unicode, node.FileRef.TextFileEncoding);
            Assert.Throws<FileNotFoundException>(() => node.GetValue((AssemblyName[]?)null));
            File.WriteAllText(path, "Новый текст", Encoding.Unicode);
            Assert.Equal("Новый текст", node.GetValue((ITypeResolutionService?)null));
            Assert.Equal("Новый текст", new ResXFileRef.Converter().ConvertFromInvariantString(file.ToString()));
            var resources = ResxResources.Parse(xml, Path.Combine(directory, "MainForm.resx"), _ => null);
            Assert.Equal("Новый текст", resources.GetString("value"));
        }
        finally { File.Delete(path); Directory.Delete(directory); }
    }

    [Fact]
    public void UnknownTypesAreKeptByNodeModeAndExternalEntitiesAreRejected()
    {
        string xml = Write(w => w.AddResource("value", 37));
        XDocument doc = XDocument.Parse(xml);
        doc.Root!.Element("data")!.SetAttributeValue("type", "Vendor.Custom, Vendor");
        using var reader = ResXResourceReader.FromFileContents(doc.ToString());
        reader.UseResXDataNodes = true;
        var node = Assert.IsType<ResXDataNode>(Read(reader.GetEnumerator())["value"]);
        Assert.Throws<TypeLoadException>(() => node.GetValue((ITypeResolutionService?)null));
        node.Name = "changed";
        Assert.Contains("Vendor.Custom, Vendor", Write(w => w.AddResource(node)));
        using var invalid = ResXResourceReader.FromFileContents("<!DOCTYPE root [<!ENTITY x 'one'>]><root>&x;</root>");
        Assert.IsType<System.Xml.XmlException>(Assert.Throws<ArgumentException>(() => invalid.GetEnumerator()).InnerException);
        using var missing = ResXResourceReader.FromFileContents("<root/>");
        Assert.Throws<ArgumentException>(() => missing.GetEnumerator());
    }

    [Fact]
    public void NrbfImageListsUseTheirDataArrayWithoutBinaryFormatter()
    {
        TestPlatform.Install();
        using var bitmap = new Bitmap(16, 16);
        using var list = new ImageList();
        list.Images.Add(bitmap);
        using var streamer = list.ImageStream!;
        string xml = Write(w => w.AddResource("images", streamer));
        using var reader = ResXResourceReader.FromFileContents(xml);
        using var restored = Assert.IsType<ImageListStreamer>(Read(reader.GetEnumerator())["images"]);
        using var copy = new ImageList { ImageStream = restored };
        Assert.Single(copy.Images);
    }
}
