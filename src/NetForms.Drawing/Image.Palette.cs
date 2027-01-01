using System;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing;

public abstract partial class Image
{
    // Skia renders the expanded pixels. Indices must survive duplicate colours,
    // recolouring, cropping and locks that start partway through a packed byte.
    private ColorPalette? _palette;
    internal byte[]? Indices { get; private set; }
    internal bool IsIndexed => (PixelFormat & PixelFormat.Indexed) != 0;

    public ColorPalette Palette
    {
        get => _palette?.Copy() ?? ColorPalette.Default(PixelFormat);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Entries.Length == 0) throw new ArgumentException("The palette is empty.");
            _palette = CopyPalette(value);
            if (IsIndexed) ExpandIndices(new Rectangle(Point.Empty, Size));
        }
    }

    private static ColorPalette CopyPalette(ColorPalette value) =>
        new(value.Flags, Array.ConvertAll(value.Entries, static c => Color.FromArgb(c.ToArgb())));

    internal void SetIndexData(PixelFormat format, ColorPalette palette, byte[] indices)
    {
        if (indices.Length != checked(Width * Height)) throw new ArgumentException(nameof(indices));
        PixelFormat = format;
        Indices = indices;
        Palette = palette;
    }

    internal void ResetPalette(PixelFormat format)
    {
        PixelFormat = format;
        _palette = new ColorPalette();
        Indices = null;
    }

    internal Color IndexColor(int index) => _palette is not null && index < _palette.Entries.Length
        ? _palette.Entries[index] : Color.FromArgb(0);

    internal void ExpandIndices(Rectangle rect)
    {
        var target = SkBitmap ?? throw new ObjectDisposedException(nameof(Image));
        Span<uint> table = stackalloc uint[256];
        for (int i = 0; i < table.Length; i++) table[i] = Bitmap.Premultiply(IndexColor(i));
        var pixels = MemoryMarshal.Cast<byte, uint>(target.GetPixelSpan());
        int stride = target.RowBytes / 4;
        for (int y = rect.Top; y < rect.Bottom; y++)
        {
            var row = pixels.Slice(y * stride + rect.X, rect.Width);
            var indices = Indices.AsSpan(y * Width + rect.X, rect.Width);
            for (int x = 0; x < row.Length; x++) row[x] = table[indices[x]];
        }
        target.NotifyPixelsChanged();
    }

    internal byte[] CopyIndices(Rectangle rect)
    {
        var result = new byte[checked(rect.Width * rect.Height)];
        for (int y = 0; y < rect.Height; y++)
            Array.Copy(Indices!, (rect.Y + y) * Width + rect.X, result, y * rect.Width, rect.Width);
        return result;
    }

    internal void CopyImageState(Image copy)
    {
        copy.HorizontalResolution = HorizontalResolution;
        copy.VerticalResolution = VerticalResolution;
        copy.PixelFormat = PixelFormat;
        copy.RawFormat = RawFormat;
        copy.Flags = Flags;
        copy.Frames = Frames;
        copy.ActiveFrame = ActiveFrame;
        if (_properties != null)
            foreach (var item in _properties.Values) copy.SetPropertyItem(item);
        copy._palette = _palette?.Copy();
        copy.Indices = (byte[]?)Indices?.Clone();
    }

    internal static T[] RotateArray<T>(T[] data, int w, int h, int turns, bool flipX)
    {
        var rotated = new T[data.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int index = turns switch
                {
                    1 => x * h + (flipX ? y : h - 1 - y),
                    2 => (h - 1 - y) * w + (flipX ? x : w - 1 - x),
                    3 => (w - 1 - x) * h + (flipX ? h - 1 - y : y),
                    _ => y * w + (flipX ? w - 1 - x : x)
                };
                rotated[index] = data[y * w + x];
            }
        return rotated;
    }

    private void RotateIndices(int w, int h, int turns, bool flipX)
    {
        if (Indices != null) Indices = RotateArray(Indices, w, h, turns, flipX);
        if (this is Bitmap bitmap) bitmap.RotateStraightPixels(w, h, turns, flipX);
    }
}
