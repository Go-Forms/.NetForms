using System;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Bitmap
{
    // A premultiplied surface cannot recover RGB at alpha=0, or all the low
    // bits at intermediate alpha. Allocate the straight values only on demand.
    // A canvas can also paint the surface: use a saved value only while its
    // premultiplied pixel still matches the surface.
    private uint[]? _straight;

    private static void CheckFormat(PixelFormat format)
    {
        if (format is not (PixelFormat.Format1bppIndexed or PixelFormat.Format4bppIndexed or PixelFormat.Format8bppIndexed
            or PixelFormat.Format16bppRgb555 or PixelFormat.Format16bppRgb565 or PixelFormat.Format16bppArgb1555
            or PixelFormat.Format24bppRgb or PixelFormat.Format32bppRgb or PixelFormat.Format32bppArgb
            or PixelFormat.Format32bppPArgb or PixelFormat.Format48bppRgb or PixelFormat.Format64bppArgb
            or PixelFormat.Format64bppPArgb))
            throw new ArgumentException("Invalid bitmap pixel format.");
    }

    private void InitializeFormat(PixelFormat format)
    {
        CheckFormat(format);
        PixelFormat = format;
        Flags = IsIndexed || IsAlphaPixelFormat(format) ? (int)ImageFlags.HasAlpha : 0;
        if (IsIndexed) SetIndexData(format, ColorPalette.Default(format), new byte[checked(Width * Height)]);
        else Skia.Erase(IsAlphaPixelFormat(format) ? SKColors.Transparent : SKColors.Black);
    }

    internal static uint Premultiply(Color c)
    {
        uint a = c.A;
        if (a == 255) return (uint)c.ToArgb();
        return a << 24 | (c.R * a + 127) / 255 << 16 | (c.G * a + 127) / 255 << 8 | (c.B * a + 127) / 255;
    }

    private static byte Expand5(int v) => (byte)(v << 3 | (v & 31) >> 2);
    private static byte Expand6(int v) => (byte)(v << 2 | (v & 63) >> 4);

    private static Color Quantize(Color c, PixelFormat format)
    {
        if (GetPixelFormatSize(format) == 16)
            return Color.FromArgb(format == PixelFormat.Format16bppArgb1555 && c.A < 128 ? 0 : 255,
                Expand5(c.R >> 3), format == PixelFormat.Format16bppRgb565 ? Expand6(c.G >> 2) : Expand5(c.G >> 3),
                Expand5(c.B >> 3));
        return IsAlphaPixelFormat(format) || c.A == 255 ? c : Color.FromArgb(255, c);
    }

    private Color ReadColor(int x, int y)
    {
        int i = y * Width + x;
        if (Indices != null) return IndexColor(Indices[i]);
        var bmp = Skia;
        if (bmp.ColorType != SKColorType.Bgra8888 || bmp.AlphaType != SKAlphaType.Premul)
            return Quantize(SkiaConvert.ToColor(bmp.GetPixel(x, y)), PixelFormat);
        uint pixel = MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan())[y * (bmp.RowBytes / 4) + x];
        if (_straight is not null && _straight[i] != 0)
        {
            Color saved = Color.FromArgb((int)_straight[i]);
            if (Premultiply(saved) == pixel) return saved;
        }
        // GDI+ truncates the result of unpremultiplication after drawing.
        int a = (byte)(pixel >> 24);
        Color color = a is 0 or 255 ? Color.FromArgb((int)pixel) : Color.FromArgb(a,
            Math.Min(255, (byte)(pixel >> 16) * 255 / a),
            Math.Min(255, (byte)(pixel >> 8) * 255 / a),
            Math.Min(255, (byte)pixel * 255 / a));
        return Quantize(color, PixelFormat);
    }

    private void StoreColor(int index, Color color, Span<uint> row, int x)
    {
        var c = Quantize(color, PixelFormat);
        row[x] = Premultiply(c);
        if (c.A != 255 && (PixelFormat & PixelFormat.PAlpha) == 0 && c.ToArgb() != 0)
            (_straight ??= new uint[checked(Width * Height)])[index] = (uint)c.ToArgb();
        else if (_straight != null) _straight[index] = 0;
    }

    private Span<uint> PixelRow(int y)
    {
        var bmp = Skia;
        return MemoryMarshal.Cast<byte, uint>(bmp.GetPixelSpan().Slice(y * bmp.RowBytes, bmp.Width * 4));
    }

    internal void RotateStraightPixels(int w, int h, int turns, bool flipX)
    {
        if (_straight != null) _straight = RotateArray(_straight, w, h, turns, flipX);
    }

    public void ConvertFormat(PixelFormat format)
    {
        if ((format & PixelFormat.Indexed) != 0)
        {
            CheckFormat(format);
            var palette = ColorPalette.CreateOptimalPalette(1 << GetPixelFormatSize(format), false, this);
            ConvertFormat(format, DitherType.ErrorDiffusion, palette: palette);
        }
        else ConvertFormat(format, DitherType.None);
    }

    public void ConvertFormat(PixelFormat format, DitherType ditherType, PaletteType paletteType = PaletteType.Custom,
        ColorPalette? palette = null, float alphaThresholdPercent = 0)
    {
        CheckFormat(format);
        if (_lock != null) throw new InvalidOperationException("The bitmap is locked.");
        if (ditherType is < DitherType.None or > DitherType.ErrorDiffusion ||
            !(alphaThresholdPercent >= 0 && alphaThresholdPercent <= 100))
            throw new ArgumentException("Invalid conversion settings.");
        if ((format & PixelFormat.Indexed) != 0)
        {
            if (palette is null || palette.Entries.Length == 0 || palette.Entries.Length > (1 << GetPixelFormatSize(format))
                || (paletteType == PaletteType.Custom && ditherType is not (DitherType.Solid or DitherType.ErrorDiffusion)))
                throw new ArgumentException("Invalid palette or dithering mode.");
            var indices = new PaletteMapper(palette, ditherType, alphaThresholdPercent).Map(this);
            _straight = null;
            SetIndexData(format, palette, indices);
            return;
        }

        // Recreate pixels before swapping: indexed input still needs its old palette,
        // and a second canvas may still refer to the current backing store.
        using var target = new Bitmap(Width, Height, format);
        for (int y = 0; y < Height; y++)
        {
            var row = target.PixelRow(y);
            for (int x = 0; x < row.Length; x++)
                target.StoreColor(y * row.Length + x, ReadColor(x, y), row, x);
        }
        target.Skia.NotifyPixelsChanged();
        (SkBitmap, target.SkBitmap) = (target.SkBitmap, SkBitmap);
        _straight = target._straight;
        ResetPalette(format);
    }
}
