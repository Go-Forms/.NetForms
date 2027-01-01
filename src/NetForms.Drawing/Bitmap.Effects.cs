using System;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;

namespace System.Drawing;

public sealed partial class Bitmap
{
    public void ApplyEffect(Effect effect, Rectangle area = default)
    {
        ArgumentNullException.ThrowIfNull(effect);
        effect.EnsureAvailable();
        if (_lock != null) throw new InvalidOperationException("The bitmap is locked.");
        var bounds = new Rectangle(0, 0, Skia.Width, Skia.Height);
        if (area == default) area = bounds;
        else area.Intersect(bounds);
        if (area.Width <= 0 || area.Height <= 0) return;
        if (!effect.TryNative(this, area)) ApplyPortable(effect, area);
    }

    internal void ImportEffect(Rectangle area, IntPtr source, int stride) =>
        CopyIn(new PixelLock(new BitmapData(), area, PixelFormat.Format32bppArgb,
            ImageLockMode.UserInputBuffer | ImageLockMode.WriteOnly, stride, source));

    internal void ApplyPortable(Effect effect, Rectangle area)
    {
        using var filtered = effect.Filter(this, area);
        var mapper = IsIndexed ? new PaletteMapper(Palette, DitherType.Solid, 50) : null;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            var row = PixelRow(y);
            for (int x = area.Left; x < area.Right; x++)
            {
                Color color = ReadColor(x, y);
                color = filtered == null ? effect.Transform(color) : effect.Combine(color, filtered.ReadColor(x - area.X, y - area.Y));
                int index = y * row.Length + x;
                if (mapper != null) Indices![index] = mapper.Nearest(color);
                else StoreColor(index, color, row, x);
            }
        }
        if (IsIndexed) ExpandIndices(area);
        else Skia.NotifyPixelsChanged();
    }
}

public sealed partial class Graphics
{
    public void DrawImage(Image image, Effect effect) => DrawImage(image, effect, default);

    public void DrawImage(Image image, Effect effect, RectangleF srcRect = default, Drawing2D.Matrix? transform = null,
        GraphicsUnit srcUnit = GraphicsUnit.Pixel, ImageAttributes? imageAttr = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(effect);
        var source = srcRect == default ? new RectangleF(PointF.Empty, image.Size) : SourcePixels(image, srcRect, srcUnit);
        // Crop before filtering. The kernel and the scaled draw must both
        // sample only the requested area, including at a subpixel boundary.
        source.Intersect(new RectangleF(PointF.Empty, image.Size));
        if (source.Width <= 0 || source.Height <= 0) return;
        var region = Rectangle.FromLTRB((int)Math.Floor(source.Left), (int)Math.Floor(source.Top),
            (int)Math.Ceiling(source.Right), (int)Math.Ceiling(source.Bottom));
        using var raster = image is Bitmap ? null : new Bitmap(image);
        var bitmap = (Bitmap?)raster ?? (Bitmap)image;
        using var copy = bitmap.Clone(region, PixelFormat.Format32bppArgb);
        copy.ApplyEffect(effect);
        var sample = source;
        sample.Offset(-region.X, -region.Y);
        int state = Canvas.Save();
        try
        {
            if (transform != null) Canvas.Concat(transform.Skia);
            DrawImageCore(copy, source, sample, imageAttr);
        }
        finally { Canvas.RestoreToCount(state); }
    }
}
