using System;
using System.IO;
using System.Drawing.Imaging;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Bitmap : Image
{
    public Bitmap(int width, int height) : this(width, height, Imaging.PixelFormat.Format32bppArgb) { }

    public Bitmap(int width, int height, Imaging.PixelFormat format)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        SkBitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        InitializeFormat(format);
    }

    public Bitmap(Image original) : this(original, original.Size) { }

    public Bitmap(Image original, Size newSize) : this(original, newSize.Width, newSize.Height) { }

    public Bitmap(Image original, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (original is Imaging.Metafile)
        {
            SkBitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var graphics = Graphics.FromImage(this);
            graphics.DrawImage(original, 0, 0, width, height);
            return;
        }
        var src = original.SkBitmap ?? throw new ObjectDisposedException(nameof(original));
        SkBitmap = src.Resize(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            ?? throw new ArgumentException("Cannot resize image.");
    }

    public Bitmap(string filename) : this(filename, false) { }

    public Bitmap(Stream stream) : this(stream, false) { }

    internal Bitmap(byte[] encoded, bool useIcm, bool validate) => Decode(encoded, useIcm, validate);

    internal Bitmap(SKBitmap bitmap)
    {
        if (bitmap.ColorType == SKColorType.Bgra8888 && bitmap.AlphaType == SKAlphaType.Premul)
        {
            SkBitmap = bitmap;
            return;
        }
        using (bitmap)
        {
            SkBitmap = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(SkBitmap);
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(bitmap, 0, 0);
        }
    }

    /// <summary>The backing Skia bitmap (BGRA8888, premultiplied). Owned by this Bitmap.</summary>
    internal SKBitmap Skia => SkBitmap ?? throw new ObjectDisposedException(nameof(Bitmap));

    public Color GetPixel(int x, int y)
    {
        if ((uint)x >= (uint)Width) throw new ArgumentOutOfRangeException(nameof(x));
        if ((uint)y >= (uint)Height) throw new ArgumentOutOfRangeException(nameof(y));
        return ReadColor(x, y);
    }

    public void SetPixel(int x, int y, Color color)
    {
        if ((uint)x >= (uint)Width) throw new ArgumentOutOfRangeException(nameof(x));
        if ((uint)y >= (uint)Height) throw new ArgumentOutOfRangeException(nameof(y));
        if (IsIndexed) throw new InvalidOperationException("SetPixel is unavailable on an indexed image.");
        StoreColor(y * Width + x, color, PixelRow(y), x);
        Skia.NotifyPixelsChanged();
    }

    public void MakeTransparent() => MakeTransparent(GetPixel(0, Height - 1));

    public void MakeTransparent(Color transparentColor)
    {
        if (PixelFormat != PixelFormat.Format32bppArgb) ConvertFormat(PixelFormat.Format32bppArgb);
        var target = SkiaConvert.ToSK(transparentColor);
        var bmp = Skia;
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
                if (bmp.GetPixel(x, y) == target) SetPixel(x, y, Color.FromArgb(0));
    }

    public override object Clone()
    {
        var copy = new Bitmap(Skia.Copy());
        CopyImageState(copy);
        copy._straight = (uint[]?)_straight?.Clone();
        return copy;
    }

    public Bitmap Clone(Rectangle rect, Imaging.PixelFormat format)
    {
        ValidateRectangle(rect);
        using var dst = new SKBitmap();
        if (!Skia.ExtractSubset(dst, new SKRectI(rect.Left, rect.Top, rect.Right, rect.Bottom)))
            throw new ArgumentException("Rectangle is outside the bitmap.", nameof(rect));
        var result = new Bitmap(dst.Copy()) { HorizontalResolution = HorizontalResolution, VerticalResolution = VerticalResolution };
        if (_straight != null)
        {
            result._straight = new uint[checked(rect.Width * rect.Height)];
            for (int y = 0; y < rect.Height; y++)
                Array.Copy(_straight, (rect.Y + y) * Width + rect.X, result._straight, y * rect.Width, rect.Width);
        }
        if (format == PixelFormat && IsIndexed)
        {
            result.SetIndexData(format, Palette, CopyIndices(rect));
        }
        else if ((format & PixelFormat.Indexed) != 0)
        {
            var palette = format == PixelFormat.Format8bppIndexed ? new ColorPalette(PaletteType.FixedHalftone216) :
                ColorPalette.Default(format);
            result.ConvertFormat(format, DitherType.Solid, PaletteType.Custom, palette);
        }
        else if (format != PixelFormat.Undefined && format != result.PixelFormat) result.ConvertFormat(format);
        return result;
    }
}
