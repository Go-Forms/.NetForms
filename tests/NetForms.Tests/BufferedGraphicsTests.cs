using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace NetForms.Tests;

public class BufferedGraphicsTests
{
    [Fact]
    public void BuffersRenderToPhysicalRectangleAndCanBeAllocatedWhileBusy()
    {
        using var bitmap = new Bitmap(120, 80);
        using var g = Graphics.FromImage(bitmap);
        using var context = new BufferedGraphicsContext();
        Assert.Equal(new Size(225, 96), context.MaximumBuffer);
        Assert.Throws<ArgumentException>(() => context.MaximumBuffer = Size.Empty);
        Assert.Same(BufferedGraphicsManager.Current, BufferedGraphicsManager.Current);
        g.Clear(Color.White);
        g.TranslateTransform(3, 5);
        g.SetClip(new Rectangle(0, 0, 1, 1));
        var rect = new Rectangle(10, 20, 20, 30);
        using (var buffer = context.Allocate(g, rect))
        {
            Assert.Equal((RectangleF)rect, buffer.Graphics.VisibleClipBounds);
            Assert.Equal(-10, buffer.Graphics.Transform.OffsetX);
            Assert.Throws<InvalidOperationException>(context.Dispose);
            buffer.Graphics.Clear(Color.Blue);
            buffer.Graphics.FillRectangle(Brushes.Red, 10, 20, 5, 5);
            using (var nested = context.Allocate(g, new Rectangle(8, 8, 40, 50)))
            {
                nested.Graphics.Clear(Color.Yellow);
            }
            Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(10, 20).ToArgb());
            buffer.Render();
            Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(10, 20).ToArgb());
            Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(29, 49).ToArgb());
            Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(30, 50).ToArgb());
            buffer.Render(null);
        }
        using (var again = context.Allocate(g, rect))
        {
            context.Invalidate();
            using var second = new Bitmap(40, 60);
            using var target = Graphics.FromImage(second);
            again.Render(target);
            Assert.Equal(Color.Red.ToArgb(), second.GetPixel(10, 20).ToArgb());
        }
        using var fresh = context.Allocate(g, rect);
        fresh.Render();
        Assert.Equal(Color.Black.ToArgb(), bitmap.GetPixel(10, 20).ToArgb());
    }

    [Fact]
    public void CachedBitmapOwnsSnapshotAndSupportsOnlyTranslation()
    {
        using var bitmap = new Bitmap(24, 24);
        using var g = Graphics.FromImage(bitmap);
        using var source = new Bitmap(4, 4);
        source.SetPixel(0, 0, Color.Orange);
        using var cached = new CachedBitmap(source, g);
        source.SetPixel(0, 0, Color.Blue);
        g.TranslateTransform(3, 5);
        g.DrawCachedBitmap(cached, 2, 2);
        Assert.Equal(Color.Orange.ToArgb(), bitmap.GetPixel(5, 7).ToArgb());
        g.ScaleTransform(2, 2);
        Assert.Throws<InvalidOperationException>(() => g.DrawCachedBitmap(cached, 0, 0));
        cached.Dispose();
        Assert.Throws<ArgumentException>(() => g.DrawCachedBitmap(cached, 0, 0));
    }

    [Fact]
    public void NativeHdcWritesBypassWorldTransformAndPreserveUnchangedPixels()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var bitmap = new Bitmap(40, 40);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Blue);
        g.TranslateTransform(3, 5);
        g.SetClip(new Rectangle(0, 0, 10, 10));
        Assert.Throws<ArgumentException>(g.ReleaseHdc);
        Assert.Throws<ArgumentNullException>(() => Graphics.FromHdc(IntPtr.Zero));
        var dc = g.GetHdc();
        Assert.Equal(10, GetObjectType(dc));
        Assert.Throws<InvalidOperationException>(() => g.GetHdc());
        Assert.Throws<InvalidOperationException>(() => g.Clear(Color.Red));
        Assert.Equal(0x0000FF, SetPixel(dc, 5, 7, 0x0000FF));
        Assert.Equal(0x00FF00, SetPixel(dc, 31, 34, 0x00FF00));
        using (var nested = Graphics.FromHdc(dc))
        {
            Assert.Equal(new RectangleF(0, 0, 40, 40), nested.VisibleClipBounds);
            nested.FillRectangle(Brushes.Yellow, 3, 5, 2, 2);
            nested.Flush();
            Assert.Equal(0xFFFF, GetPixel(dc, 3, 5));
        }
        g.ReleaseHdc(dc);
        Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(5, 7).ToArgb());
        Assert.Equal(Color.Lime.ToArgb(), bitmap.GetPixel(31, 34).ToArgb());
        Assert.Equal(Color.Yellow.ToArgb(), bitmap.GetPixel(3, 5).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(4, 4).ToArgb());
        Assert.Throws<ArgumentException>(() => g.ReleaseHdc(dc));
        Assert.Equal(5, GetObjectType(Graphics.GetHalftonePalette()));
        Assert.Equal(Graphics.GetHalftonePalette(), Graphics.GetHalftonePalette());
    }

    [Fact]
    public void BlittingFromMemoryDcSupportsSourceCopyAndXorWithoutReadingTheScreen()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var source = new Bitmap(20, 20);
        using var target = new Bitmap(20, 20);
        using var graphics = Graphics.FromImage(source);
        using var dest = Graphics.FromImage(target);
        dest.Clear(Color.Blue);
        IntPtr dc = graphics.GetHdc();
        try
        {
            using var context = new BufferedGraphicsContext();
            using (var buffer = context.Allocate(dc, new Rectangle(2, 3, 12, 12)))
            {
                buffer.Graphics.Clear(Color.Red);
                buffer.Render();
            }
            var rect = new Rectangle(5, 5, 4, 4);
            dest.CopyPixelsFromDC(dc, 4, 5, rect, CopyPixelOperation.SourceInvert);
            Assert.Equal(Color.Magenta.ToArgb(), target.GetPixel(6, 6).ToArgb());
            dest.CopyPixelsFromDC(dc, 4, 5, rect, CopyPixelOperation.SourceCopy);
            Assert.Equal(Color.Red.ToArgb(), target.GetPixel(6, 6).ToArgb());
            Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(4, 6).ToArgb());
        }
        finally { graphics.ReleaseHdc(); }
        Assert.Equal(Color.Red.ToArgb(), source.GetPixel(4, 5).ToArgb());
    }

    [DllImport("gdi32.dll")] private static extern int GetObjectType(IntPtr handle);
    [DllImport("gdi32.dll")] private static extern int SetPixel(IntPtr dc, int x, int y, int color);
    [DllImport("gdi32.dll")] private static extern int GetPixel(IntPtr dc, int x, int y);
}
