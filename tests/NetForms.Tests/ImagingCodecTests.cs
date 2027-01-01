using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace NetForms.Tests;

public class ImagingCodecTests
{
    private static ImageCodecInfo Codec(string name) =>
        ImageCodecInfo.GetImageEncoders().Single(c => c.MimeType == "image/" + name);

    private static PropertyItem Property(int id, short type, byte[] bytes) =>
        new(id, type, bytes);

    [Fact]
    public void CodecAndFormatDescriptorsAreIndependentAndHaveStableIdentifiers()
    {
        Assert.Equal(8, ImageCodecInfo.GetImageDecoders().Length);
        Assert.Equal(5, ImageCodecInfo.GetImageEncoders().Length);
        var codec = Codec("png");
        Assert.Equal(ImageFormat.Png.Guid, codec.FormatID);
        Assert.Equal("557cf406-1a04-11d3-9a73-0000f81ef32e", codec.Clsid.ToString());
        codec.SignaturePatterns![0][0] = 0;
        Assert.Equal(137, Codec("png").SignaturePatterns![0][0]);
        Assert.Equal("1d5be4b5-fa4a-452d-9cdd-5db35105e7eb", Encoder.Quality.Guid.ToString());
        using var bitmap = new Bitmap(1, 1);
        using var list = bitmap.GetEncoderParameterList(Codec("jpeg").Clsid);
        Assert.Equal(5, list.Param.Length);
        Assert.Equal(Encoder.Quality.Guid, list.Param[1].Encoder.Guid);
        Assert.Equal(EncoderParameterValueType.ValueTypeLongRange, list.Param[1].ValueType);
        var converter = TypeDescriptor.GetConverter(typeof(ImageFormat));
        Assert.IsType<ImageFormatConverter>(converter);
        Assert.Equal(ImageFormat.Jpeg, converter.ConvertFromInvariantString("JPEG"));
        Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("jpg"));
        foreach (var format in new[] { ImageFormat.MemoryBmp, new ImageFormat(Guid.NewGuid()) })
        {
            var descriptor = Assert.IsType<InstanceDescriptor>(converter.ConvertTo(format, typeof(InstanceDescriptor)));
            Assert.Equal(format, descriptor.Invoke());
        }
    }

    [Fact]
    public void JpegQualityAndCopiedPointerParametersDriveTheActualEncoder()
    {
        using var bitmap = new Bitmap(144, 120);
        var rng = new Random(7);
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
                bitmap.SetPixel(x, y, Color.FromArgb(rng.Next(256), rng.Next(256), rng.Next(256)));
        using var low = new MemoryStream();
        using var high = new MemoryStream();
        using var settings = new EncoderParameters();
        var address = Marshal.AllocHGlobal(4);
        try
        {
            Marshal.WriteInt32(address, 5);
            settings.Param[0] = new EncoderParameter(Encoder.Quality, 1, EncoderParameterValueType.ValueTypeLong, address);
            Marshal.WriteInt32(address, 98);
        }
        finally { Marshal.FreeHGlobal(address); }
        bitmap.Save(low, Codec("jpeg"), settings);
        settings.Param[0].Dispose();
        settings.Param[0] = new EncoderParameter(Encoder.Quality, 98L);
        bitmap.Save(high, Codec("jpeg"), settings);
        Assert.True(high.Length > 2 * low.Length);
        low.Position = 0;
        using var decoded = Image.FromStream(low);
        Assert.Equal(ImageFormat.Jpeg, decoded.RawFormat);
        Assert.Equal(PixelFormat.Format24bppRgb, decoded.PixelFormat);
        Assert.Contains(0x5090, decoded.PropertyIdList);
        Assert.Throws<ArgumentException>(() => new EncoderParameter(Encoder.Quality, new int[1], new int[2]));
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    [InlineData("tiff")]
    public void ResolutionAndExifSurviveSavingAndClosingTheInput(string name)
    {
        using var image = new Bitmap(12, 9);
        image.SetResolution(72, 144);
        var orientation = Property(274, 3, [3, 0]);
        image.SetPropertyItem(orientation);
        image.SetPropertyItem(Property(270, 2, "NetForms\0"u8.ToArray()));
        orientation.Value![0] = 9;
        var stream = new MemoryStream();
        image.Save(stream, Codec(name), null);
        stream.Position = 0;
        using var copy = Image.FromStream(stream);
        stream.Dispose();
        Assert.InRange(copy.HorizontalResolution, 71.95f, 72.05f);
        Assert.InRange(copy.VerticalResolution, 143.95f, 144.05f);
        Assert.Equal(new byte[] { 3, 0 }, copy.GetPropertyItem(274)!.Value);
        copy.GetPropertyItem(274)!.Value![0] = 12;
        Assert.Equal(3, copy.GetPropertyItem(274)!.Value![0]);
        Assert.Equal("NetForms\0"u8.ToArray(), copy.GetPropertyItem(270)!.Value);
        using var clone = (Image)copy.Clone();
        copy.RemovePropertyItem(274);
        Assert.DoesNotContain(274, copy.PropertyIdList);
        Assert.Throws<ArgumentException>(() => copy.GetPropertyItem(274));
        Assert.Contains(274, clone.PropertyIdList);
    }

    [Theory]
    [InlineData("png")]
    [InlineData("bmp")]
    public void IndexedFilesPreserveOddWidthsAndDuplicateColors(string name)
    {
        using var original = new Bitmap(5, 2, PixelFormat.Format4bppIndexed);
        var palette = original.Palette;
        palette.Entries[2] = palette.Entries[3] = Color.Blue;
        original.Palette = palette;
        var bits = original.LockBits(new Rectangle(Point.Empty, original.Size), ImageLockMode.WriteOnly, original.PixelFormat);
        Marshal.Copy(new byte[] { 0x23, 0x32, 0x30, 0, 0x22, 0x22, 0x20, 0 }, 0, bits.Scan0, 8);
        original.UnlockBits(bits);
        using var data = new MemoryStream();
        original.Save(data, Codec(name), null);
        data.Position = 0;
        using var back = new Bitmap(data);
        Assert.Equal(original.PixelFormat, back.PixelFormat);
        palette = back.Palette;
        palette.Entries[2] = Color.Red;
        back.Palette = palette;
        Assert.Equal(Color.Red.ToArgb(), back.GetPixel(0, 0).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), back.GetPixel(1, 0).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), back.GetPixel(4, 0).ToArgb());
        Assert.Equal(Color.Red.ToArgb(), back.GetPixel(4, 1).ToArgb());
    }

    [Theory]
    [InlineData(EncoderValue.CompressionLZW)]
    [InlineData(EncoderValue.CompressionRle)]
    [InlineData(EncoderValue.CompressionNone)]
    public void TiffPagesHaveSeparateSizesPixelDataAndPropertyDirectories(EncoderValue method)
    {
        using var a = new Bitmap(139, 83);
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
                a.SetPixel(x, y, Color.FromArgb((x * 3 + y * 5) & 255, (x * 29 + y * 23) & 255, (x * 37 - y * 19) & 255));
        using var b = new Bitmap(4, 3, PixelFormat.Format24bppRgb);
        b.SetPixel(2, 1, Color.Green);
        b.SetResolution(72, 72);
        using var settings = new EncoderParameters(2);
        settings.Param[0] = new EncoderParameter(Encoder.Compression, (long)method);
        settings.Param[1] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
        using var data = new MemoryStream();
        a.Save(data, Codec("tiff"), settings);
        using var step = new EncoderParameters();
        step.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
        a.SaveAdd(b, step);
        step.Param[0].Dispose();
        step.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
        a.SaveAdd(step);
        Assert.Throws<ExternalException>(() => a.SaveAdd(step));
        data.Position = 0;
        using var decoded = new Bitmap(data);
        Assert.Equal(2, decoded.GetFrameCount(FrameDimension.Page));
        Assert.False(ImageAnimator.CanAnimate(decoded));
        Assert.Equal(0, decoded.SelectActiveFrame(FrameDimension.Page, 1));
        Assert.Equal(b.Size, decoded.Size);
        Assert.Equal(72, decoded.HorizontalResolution);
        Assert.Equal(Color.Green.ToArgb(), decoded.GetPixel(2, 1).ToArgb());
        // A regular save writes just the active page. Copying the original
        // compressed bytes here would silently drop the drawing operation.
        using (var graphics = Graphics.FromImage(decoded))
            graphics.Clear(Color.DarkMagenta);
        using var page = new MemoryStream();
        decoded.Save(page, ImageFormat.Tiff);
        page.Position = 0;
        using var saved = new Bitmap(page);
        Assert.Equal(1, saved.GetFrameCount(FrameDimension.Page));
        Assert.Equal(b.Size, saved.Size);
        Assert.Equal(Color.DarkMagenta.ToArgb(), saved.GetPixel(2, 1).ToArgb());
        using var converted = new MemoryStream((byte[])new ImageConverter().ConvertTo(decoded, typeof(byte[]))!);
        using var resource = new Bitmap(converted);
        Assert.Equal(ImageFormat.Tiff, resource.RawFormat);
        Assert.Equal(1, resource.GetFrameCount(FrameDimension.Page));
        Assert.Equal(saved.Size, resource.Size);
        Assert.Equal(saved.GetPixel(0, 0), resource.GetPixel(0, 0));
        Assert.Equal(0, decoded.SelectActiveFrame(FrameDimension.Page, 0));
        Assert.Equal(a.Size, decoded.Size);
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++) Assert.Equal(a.GetPixel(x, y), decoded.GetPixel(x, y));
    }
}
