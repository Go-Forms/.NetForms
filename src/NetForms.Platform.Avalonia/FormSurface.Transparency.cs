using System;
using System.Drawing;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace NetForms.Platform.Avalonia;

internal sealed partial class FormSurface
{
    private Color _transparencyKey;

    internal Color TransparencyKey
    {
        get => _transparencyKey;
        set
        {
            if (_transparencyKey == value) return;
            _transparencyKey = value;
            Invalidate(null);
        }
    }

    // The device clip already includes the DPI transform. Key the fully composited pixels,
    // including owner-drawn children, without allocating a copy or reprocessing the rest.
    internal static void ApplyColorKey(SKBitmap image, SKRectI deviceClip, Color key)
    {
        if (key.IsEmpty) return;
        int left = Math.Max(0, deviceClip.Left), right = Math.Min(image.Width, deviceClip.Right);
        int bottom = Math.Min(image.Height, deviceClip.Bottom);
        if (right <= left) return;
        uint match = (uint)(key.ToArgb() | unchecked((int)0xFF000000));
        if (image.ColorType == SKColorType.Rgba8888)
            match = (match & 0xFF00FF00u) | (match & 0xFF) << 16 | (match >> 16 & 0xFF);
        var pixels = MemoryMarshal.Cast<byte, uint>(image.GetPixelSpan());
        int stride = image.RowBytes / 4;
        for (int y = Math.Max(deviceClip.Top, 0); y < bottom; y++)
        {
            var row = pixels.Slice(y * stride + left, right - left);
            for (int x = 0; x < row.Length; x++)
                if (row[x] == match) row[x] = 0;
        }
        image.NotifyPixelsChanged();
    }

    internal bool IsTransparentPixel(int x, int y) =>
        !_transparencyKey.IsEmpty && _backBuffer is { } pixels &&
        (uint)x < pixels.Width && (uint)y < pixels.Height && pixels.GetPixel(x, y).Alpha == 0;
}
