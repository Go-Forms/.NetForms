using System;
using SkiaSharp;

namespace System.Drawing.Imaging;

/// <summary>An immutable, device-ready snapshot used by Graphics.DrawCachedBitmap.</summary>
public sealed class CachedBitmap : IDisposable
{
    private SKBitmap? _snapshot;

    public CachedBitmap(Bitmap bitmap, Graphics graphics)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentNullException.ThrowIfNull(graphics);
        _snapshot = bitmap.Skia.Copy() ?? throw new ArgumentException("Could not cache bitmap.", nameof(bitmap));
    }

    internal SKBitmap Snapshot => _snapshot ?? throw new ArgumentException("The cached bitmap was disposed.");

    public void Dispose()
    {
        _snapshot?.Dispose();
        _snapshot = null;
        GC.SuppressFinalize(this);
    }

    ~CachedBitmap() => _snapshot?.Dispose();
}
