using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace NetForms.Tests;

public class ImagingPaletteTests
{
    [Fact]
    public void RotateThenMirrorSwapsDpiAndPreservesStraightArgbAndPaletteIndices()
    {
        using var image = new Bitmap(3, 2);
        image.SetResolution(72, 144);
        var first = Color.FromArgb(8, 77, 42, 99);
        image.SetPixel(0, 0, first);
        image.SetPixel(1, 1, Color.Blue);
        image.RotateFlip(RotateFlipType.Rotate90FlipX);
        Assert.Equal(new Size(2, 3), image.Size);
        Assert.Equal(144, image.HorizontalResolution);
        Assert.Equal(72, image.VerticalResolution);
        Assert.Equal(first, image.GetPixel(0, 0));
        Assert.Equal(Color.Blue.ToArgb(), image.GetPixel(1, 1).ToArgb());
        Assert.Throws<ArgumentException>(() => image.RotateFlip((RotateFlipType)8));
        Assert.Throws<ArgumentException>(() => image.Palette = new ColorPalette());

        using var indices = new Bitmap(3, 2, PixelFormat.Format8bppIndexed);
        indices.Palette = new ColorPalette(Color.Black, Color.Green);
        var bits = indices.LockBits(new Rectangle(Point.Empty, indices.Size), ImageLockMode.ReadWrite, indices.PixelFormat);
        Marshal.WriteByte(bits.Scan0, 1, 1);
        indices.UnlockBits(bits);
        indices.RotateFlip(RotateFlipType.Rotate270FlipX);
        Assert.Equal(Color.Green.ToArgb(), indices.GetPixel(1, 1).ToArgb());
        Assert.Equal(Color.Black.ToArgb(), indices.GetPixel(0, 1).ToArgb());
    }

    [Fact]
    public void TwoPaletteEntriesWithTheSameColorKeepTheirOwnIndices()
    {
        using var bitmap = new Bitmap(7, 2, PixelFormat.Format4bppIndexed);
        Assert.Equal(16, bitmap.Palette.Entries.Length);
        Assert.Throws<InvalidOperationException>(() => bitmap.SetPixel(0, 0, Color.Blue));
        Assert.Throws<ArgumentException>(() => Graphics.FromImage(bitmap));
        bitmap.Palette = new ColorPalette(Color.White, Color.Red, Color.Red);
        var data = bitmap.LockBits(new Rectangle(1, 0, 5, 1), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        Assert.Equal(4, data.Stride);
        Marshal.Copy(new byte[] { 0x12, 0x21, 0x20 }, 0, data.Scan0, 3);
        bitmap.UnlockBits(data);
        using var clone = (Bitmap)bitmap.Clone();
        var palette = bitmap.Palette;
        palette.Entries[2] = Color.Blue;
        Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(2, 0).ToArgb());
        bitmap.Palette = palette;
        palette.Entries[2] = Color.Green;
        Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(2, 0).ToArgb());
        Assert.Equal(Color.Red.ToArgb(), clone.GetPixel(2, 0).ToArgb());
        Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(6, 0).ToArgb());
        using var sub = bitmap.Clone(new Rectangle(1, 0, 5, 2), bitmap.PixelFormat);
        var row = sub.LockBits(new Rectangle(Point.Empty, sub.Size), ImageLockMode.ReadOnly, sub.PixelFormat);
        Assert.Equal(0x12, Marshal.ReadByte(row.Scan0));
        Assert.Equal(0x21, Marshal.ReadByte(row.Scan0, 1));
        sub.UnlockBits(row);
        sub.RotateFlip(RotateFlipType.Rotate90FlipNone);
        Assert.Equal(new Size(2, 5), sub.Size);
        sub.Palette = new ColorPalette(Color.White, Color.Lime, Color.MediumBlue);
        Assert.Equal(Color.MediumBlue.ToArgb(), sub.GetPixel(1, 1).ToArgb());
        Assert.Equal(Color.Lime.ToArgb(), sub.GetPixel(1, 3).ToArgb());
        Assert.Equal(Color.White.ToArgb(), sub.GetPixel(0, 1).ToArgb());
    }

    [Fact]
    public void UserBufferCanHaveBottomUpRowsAndLocksUseTheOriginalDescriptor()
    {
        var address = Marshal.AllocHGlobal(8);
        try
        {
            Marshal.Copy(new byte[] { 0x40, 0x80, 0, 0, 0xA0, 0, 0, 0 }, 0, address, 8);
            using var bitmap = new Bitmap(9, 2, -4, PixelFormat.Format1bppIndexed, address + 4);
            Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
            Assert.Equal(Color.Black.ToArgb(), bitmap.GetPixel(1, 0).ToArgb());
            Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(8, 1).ToArgb());
            var view = new BitmapData { Stride = -4, Scan0 = address + 4 };
            var rect = new Rectangle(0, 0, 9, 2);
            var mode = ImageLockMode.ReadWrite | ImageLockMode.UserInputBuffer;
            Assert.Same(view, bitmap.LockBits(rect, mode, bitmap.PixelFormat, view));
            Assert.Throws<InvalidOperationException>(() => bitmap.LockBits(rect, ImageLockMode.ReadOnly, bitmap.PixelFormat));
            Assert.Throws<ArgumentException>(() => bitmap.UnlockBits(new BitmapData()));
            Marshal.WriteByte(address, 0xA0);
            view.Stride = 0;
            view.Scan0 = IntPtr.Zero;
            view.Width = 4;
            bitmap.UnlockBits(view);
            Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(0, 1).ToArgb());
            Assert.Equal(Color.Black.ToArgb(), bitmap.GetPixel(1, 1).ToArgb());
            Assert.Throws<ArgumentException>(() => bitmap.UnlockBits(view));
            Assert.Throws<ArgumentException>(() => bitmap.LockBits(rect, mode, bitmap.PixelFormat,
                new BitmapData { Stride = 1, Scan0 = address }));
            Assert.Throws<ArgumentException>(() => bitmap.LockBits(new Rectangle(int.MaxValue, 0, 9, 1), mode, bitmap.PixelFormat));
        }
        finally { Marshal.FreeHGlobal(address); }
    }

    [Fact]
    public void PixelLayoutsAgreeWithTheWindowsHighDepthSamples()
    {
        using var bitmap = new Bitmap(4, 1);
        bitmap.SetPixel(0, 0, Color.FromArgb(128, 128, 64, 200));
        bitmap.SetPixel(1, 0, Color.White);
        bitmap.SetPixel(2, 0, Color.FromArgb(32, 32, 32, 32));
        bitmap.SetPixel(3, 0, Color.Black);
        void Check(PixelFormat format, params short[] expected)
        {
            var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, format);
            var words = new short[data.Stride / 2];
            Marshal.Copy(data.Scan0, words, 0, words.Length);
            bitmap.UnlockBits(data);
            Assert.Equal(expected, words);
        }
        Check(PixelFormat.Format16bppRgb555, 16665, 32767, 4228, 0);
        Check(PixelFormat.Format16bppRgb565, -32231, -1, 8452, 0);
        Check(PixelFormat.Format16bppArgb1555, -16103, -1, 4228, -32768);
        Check(PixelFormat.Format48bppRgb, 4732, 420, 1768, 8192, 8192, 8192, 118, 118, 118, 0, 0, 0);
        Check(PixelFormat.Format64bppArgb, 4732, 420, 1768, 4112, 8192, 8192, 8192, 8192, 118, 118, 118, 1028, 0, 0, 0, 8192);
        Check(PixelFormat.Format64bppPArgb, 2375, 210, 887, 4112, 8192, 8192, 8192, 8192, 14, 14, 14, 1028, 0, 0, 0, 8192);
        using var copy = new Bitmap(4, 1);
        var high = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format64bppArgb);
        var dest = copy.LockBits(new Rectangle(Point.Empty, copy.Size), ImageLockMode.UserInputBuffer | ImageLockMode.WriteOnly,
            high.PixelFormat, new BitmapData { Scan0 = high.Scan0, Stride = high.Stride });
        copy.UnlockBits(dest);
        bitmap.UnlockBits(high);
        for (int x = 0; x < 4; x++) Assert.Equal(bitmap.GetPixel(x, 0), copy.GetPixel(x, 0));
    }

    [Fact]
    public void QuantizationRespectsAlphaAndConversionToRgbDropsIt()
    {
        using var bitmap = new Bitmap(4, 1);
        bitmap.SetPixel(0, 0, Color.FromArgb(120, 71, 23, 169));
        bitmap.SetPixel(1, 0, Color.Navy);
        bitmap.SetPixel(2, 0, Color.Red);
        bitmap.SetPixel(3, 0, Color.White);
        using var clone = (Bitmap)bitmap.Clone();
        clone.ConvertFormat(PixelFormat.Format24bppRgb);
        Assert.Equal(Color.FromArgb(71, 23, 169), clone.GetPixel(0, 0));
        var palette = new ColorPalette(Color.Red, Color.Blue, Color.White, Color.FromArgb(0));
        Assert.Throws<ArgumentException>(() => bitmap.ConvertFormat(PixelFormat.Format1bppIndexed, DitherType.Solid, palette: palette));
        bitmap.ConvertFormat(PixelFormat.Format8bppIndexed, DitherType.Solid, palette: palette, alphaThresholdPercent: 50);
        Assert.Equal(0, bitmap.GetPixel(0, 0).A);
        Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(1, 0).ToArgb());
        Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(2, 0).ToArgb());
        bitmap.ConvertFormat(PixelFormat.Format32bppArgb);
        bitmap.SetPixel(0, 0, Color.FromArgb(0, 90, 60, 40));
        Assert.Equal(Color.FromArgb(0, 90, 60, 40), bitmap.GetPixel(0, 0));
        using (var graphics = Graphics.FromImage(bitmap)) graphics.Clear(Color.Green);
        Assert.Equal(Color.Green.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
    }

    [Fact]
    public void PalettesIdentifyExactColorsAndDitherLargerImages()
    {
        using var source = new Bitmap(32, 4);
        source.SetPixel(0, 0, Color.Lime);
        source.SetPixel(4, 0, Color.Red);
        var exact = ColorPalette.CreateOptimalPalette(16, true, source);
        Assert.Equal(4, exact.Entries.Length);
        Assert.Equal(0, exact.Entries[^1].A);
        for (int x = 0; x < source.Width; x++)
            for (int y = 0; y < source.Height; y++)
                source.SetPixel(x, y, Color.FromArgb(x * 8, y * 60, 125));
        Assert.Equal(8, ColorPalette.CreateOptimalPalette(8, false, source).Entries.Length);
        var bw = new ColorPalette(PaletteType.FixedBlackAndWhite);
        using (var g = Graphics.FromImage(source)) g.Clear(Color.Gray);
        foreach (var mode in new[] { DitherType.ErrorDiffusion, DitherType.Ordered8x8, DitherType.DualSpiral4x4 })
        {
            using var copy = (Bitmap)source.Clone();
            copy.ConvertFormat(PixelFormat.Format1bppIndexed, mode, PaletteType.FixedBlackAndWhite, bw);
            int white = 0;
            for (int x = 0; x < copy.Width; x++)
                for (int y = 0; y < copy.Height; y++)
                    if (copy.GetPixel(x, y).R == 255) white++;
            Assert.InRange(white, 58, 70);
        }
    }
}
