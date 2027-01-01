using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace NetForms.Tests;

public sealed class ImagingMetafileTests
{
    private static byte[] Record(EmfType type, Action<Graphics> draw)
    {
        using var bitmap = new Bitmap(100, 60);
        using var target = Graphics.FromImage(bitmap);
        using var stream = new MemoryStream();
        var dc = target.GetHdc();
        try
        {
            using var image = new Metafile(stream, dc, new Rectangle(0, 0, 100, 60), MetafileFrameUnit.Pixel, type, "Sample");
            using (var graphics = Graphics.FromImage(image)) draw(graphics);
            Assert.Equal((MetafileType)type, image.GetMetafileHeader().Type);
            Assert.Equal(image.GetMetafileHeader().MetafileSize, stream.Length);
            Assert.True(stream.CanWrite);
            Assert.Equal(new Size(100, 60), image.Size);
        }
        finally { if (dc != IntPtr.Zero) target.ReleaseHdc(dc); }
        return stream.ToArray();
    }

    private static void Draw(Graphics g)
    {
        g.FillRectangle(Brushes.Red, 2, 3, 18, 11);
        g.DrawLine(Pens.Blue, 2, 20, 69, 20);
        g.FillEllipse(Brushes.Lime, 50, 5, 20, 33);
        g.AddMetafileComment([1, 2, 3, 4, 5]);
    }

    [Theory]
    [InlineData(EmfType.EmfOnly)]
    [InlineData(EmfType.EmfPlusOnly)]
    [InlineData(EmfType.EmfPlusDual)]
    public void EmfRecordedToStreamCanBeReopenedEnumeratedClonedAndScaled(EmfType type)
    {
        var data = Record(type, Draw);
        var header = Metafile.GetMetafileHeader(new MemoryStream(data));
        Assert.Equal(type != EmfType.EmfOnly, header.IsEmfPlus());
        Assert.Throws<ArgumentException>(() => header.WmfHeader);
        using var mf = Assert.IsType<Metafile>(Image.FromStream(new MemoryStream(data)));
        Assert.Equal(ImageFormat.Emf, mf.RawFormat);
        using var target = new Bitmap(200, 120);
        using var g = Graphics.FromImage(target);
        var records = new List<EmfPlusRecordType>();
        g.EnumerateMetafile(mf, new Rectangle(0, 0, 100, 60), (type, flags, size, ptr, callback) =>
        {
            Assert.Null(callback);
            records.Add(type);
            var buffer = new byte[size];
            if (size > 0) Marshal.Copy(ptr, buffer, 0, size);
            if (type == EmfPlusRecordType.Comment)
                Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, buffer[..(size - flags)]);
            mf.PlayRecord(type, flags, size, buffer);
            return true;
        });
        Assert.Equal(EmfPlusRecordType.EmfHeader, records[0]);
        Assert.Equal(EmfPlusRecordType.EmfEof, records[^1]);
        if (header.IsEmfPlus())
        {
            Assert.Contains(EmfPlusRecordType.FillRects, records);
            Assert.Contains(EmfPlusRecordType.DrawLines, records);
            Assert.Contains(EmfPlusRecordType.FillEllipse, records);
            Assert.Contains(EmfPlusRecordType.Comment, records);
            Assert.DoesNotContain(EmfPlusRecordType.EmfStretchDIBits, records);
        }
        Assert.Equal(Color.Red.ToArgb(), target.GetPixel(6, 7).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(20, 20).ToArgb());
        Assert.Equal(Color.Lime.ToArgb(), target.GetPixel(59, 10).ToArgb());
        using var clone = (Metafile)mf.Clone();
        mf.Dispose();
        g.Clear(Color.White);
        g.DrawImage(clone, new Rectangle(0, 0, 200, 120));
        Assert.Equal(Color.Lime.ToArgb(), target.GetPixel(118, 20).ToArgb());
        using var copy = new MemoryStream();
        clone.Save(copy, ImageFormat.Emf);
        Assert.Equal(data, copy.ToArray());
    }

    [Fact]
    public void TransformedDrawingAndImagesKeepTheirCoordinatesOnDisk()
    {
        var data = Record(EmfType.EmfPlusDual, g =>
        {
            g.Clear(Color.White);
            g.TranslateTransform(30, 8);
            using var mark = new Bitmap(15, 15);
            using (var graphics = Graphics.FromImage(mark)) graphics.Clear(Color.DarkGreen);
            g.DrawImage(mark, 2, 3);
            g.FillRectangle(Brushes.Red, 40, 4, 20, 13);
        });
        using var file = new MemoryStream(data);
        using var image = new Bitmap(file);
        Assert.Equal(Color.DarkGreen.ToArgb(), image.GetPixel(35, 18).ToArgb());
        Assert.Equal(Color.Red.ToArgb(), image.GetPixel(78, 16).ToArgb());
        Assert.Equal(Color.White.ToArgb(), image.GetPixel(8, 8).ToArgb());
    }

    [Fact]
    public void PlayPlaceableWmfAndStopEnumerationWithoutDrawingRemainingRecords()
    {
        // Placeable header, extent, red brush, select, rectangle, EOF.
        byte[] wmf = Convert.FromBase64String("183GmgAAAAAAAGQAPABgAAAAAAApVwEACQAAAygAAAABAAcAAAAAAAUAAAALAgAAAAAFAAAADAI8AGQABwAAAPwCAAD/AAAAAAAEAAAALQEAAAcAAAAbBC0AUAAKAAUAAwAAAAAA");
        using var file = new Metafile(new MemoryStream(wmf));
        var h = file.GetMetafileHeader();
        Assert.True(h.IsWmfPlaceable());
        Assert.True(h.IsWmf());
        Assert.Equal(96, h.DpiX);
        Assert.Equal(40, h.WmfHeader.Size);
        Assert.Equal(80, h.MetafileSize);
        using var view = new Bitmap(file);
        Assert.Equal(Color.Red.ToArgb(), view.GetPixel(10, 15).ToArgb());
        using var graphics = Graphics.FromImage(view);
        int count = 0;
        graphics.EnumerateMetafile(file, Point.Empty, (_, _, _, _, _) => ++count < 2);
        Assert.Equal(2, count);
        Assert.Throws<ArgumentException>(() => file.PlayRecord(EmfPlusRecordType.Clear, 0, 4, [1, 2, 3, 4]));
    }

    [Fact]
    public void InvalidRecordLengthsAreRejectedAndRawHandlesHaveIndependentLifetimes()
    {
        byte[] data = Record(EmfType.EmfPlusOnly, Draw);
        using var image = new Metafile(new MemoryStream(data));
        if (OperatingSystem.IsWindows())
        {
            IntPtr handle = image.GetHenhmetafile();
            Assert.Equal(image.Size, Metafile.GetMetafileHeader(handle).Bounds.Size);
            using var again = new Metafile(handle, deleteEmf: true);
            Assert.True(again.GetMetafileHeader().IsEmfPlusOnly());
            Assert.Throws<ArgumentException>(() => Metafile.GetMetafileHeader(handle));
        }
        Assert.Throws<ArgumentException>(() => new Metafile(new MemoryStream(data[..^4])));
        int first = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(first + 4), int.MaxValue);
        Assert.Throws<ArgumentException>(() => new Metafile(new MemoryStream(data)));
    }
}
