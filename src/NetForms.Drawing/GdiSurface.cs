using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SkiaSharp;

namespace System.Drawing;

/// <summary>A top-down 32-bit DIB for exchanging pixels with a borrowed Windows DC.</summary>
internal sealed class GdiSurface : IDisposable
{
    // GDI+ initializes a write-only image HDC with this sentinel colour. A GDI
    // operation changes the low 24 bits but normally leaves the high byte zero.
    private const uint Untouched = 0x000D0B0C;
    private IntPtr _dc, _bitmap, _old, _bits;
    private IntPtr? _window;
    private readonly int _pixels;
    private SKBitmap? _layer;
    internal SKBitmap Layer => _layer ?? throw new InvalidOperationException();
    internal IntPtr DC => _dc;
    internal IntPtr Target { get; private set; }
    internal Rectangle Bounds { get; }

    internal static void RequireWindows()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("GDI device contexts require Windows.");
    }

    internal static void ValidateDC(IntPtr dc)
    {
        if (dc == IntPtr.Zero) throw new ArgumentNullException("hdc");
        RequireWindows();
        if (GetObjectType(dc) is not (3 or 4 or 10 or 12)) throw new ArgumentException("Invalid device context.");
    }

    internal GdiSurface(Rectangle bounds, bool markUntouched)
    {
        RequireWindows();
        Bounds = bounds;
        if (bounds.Width < 1 || bounds.Height < 1) throw new ArgumentException("Invalid device dimensions.");
        _pixels = checked(bounds.Width * bounds.Height);
        _ = checked(_pixels * 4);
        try
        {
            _dc = WindowsBitmap.CreateCompatibleDC(IntPtr.Zero);
            if (_dc == IntPtr.Zero) throw new Win32Exception();
            var info = new WindowsBitmap.BitmapInfo(bounds.Width, -bounds.Height, 32);
            _bitmap = WindowsBitmap.CreateDIBSection(_dc, ref info, 0, out _bits, IntPtr.Zero, 0);
            if (_bitmap == IntPtr.Zero || _bits == IntPtr.Zero) throw new Win32Exception();
            _old = SelectObject(_dc, _bitmap);
            if (_old == IntPtr.Zero || _old == -1) throw new Win32Exception();
            if (markUntouched) Pixels.Fill(Untouched);
        }
        catch { Dispose(); throw; }
    }

    internal static GdiSurface ForWindow(IntPtr hwnd)
    {
        RequireWindows();
        IntPtr dc = GetDC(hwnd);
        if (dc == IntPtr.Zero) throw new Win32Exception();
        try
        {
            var surface = ForDC(dc);
            surface._window = hwnd;
            return surface;
        }
        catch { ReleaseDC(hwnd, dc); throw; }
    }

    internal static GdiSurface ForDC(IntPtr dc)
    {
        ValidateDC(dc);
        if (GetClipBox(dc, out var r) == 0) throw new Win32Exception();
        var bounds = new Rectangle(r.Left, r.Top, Math.Max(1, checked(r.Right - r.Left)), Math.Max(1, checked(r.Bottom - r.Top)));
        var surface = new GdiSurface(bounds, markUntouched: false);
        try
        {
            surface.Target = dc;
            surface._layer = new SKBitmap(bounds.Width, bounds.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            surface._layer.Erase(SKColors.Transparent);
            return surface;
        }
        catch { surface.Dispose(); throw; }
    }

    internal int DpiX => GetDeviceCaps(Target, 88);
    internal int DpiY => GetDeviceCaps(Target, 90);
    private unsafe Span<uint> Pixels => new((void*)_bits, _pixels);

    // Keep an initially transparent layer. FromHwnd/FromHdc therefore never need
    // to read pixels belonging to another window or redraw an unchanged background.
    internal void Present()
    {
        if (_layer == null || Target == IntPtr.Zero) return;
        var pixels = Pixels;
        var source = MemoryMarshal.Cast<byte, uint>(_layer.GetPixelSpan());
        if (!source.ContainsAnyExcept(0u)) return;
        source.CopyTo(pixels);
        const uint sourceOver = 0x01FF0000; // AC_SRC_OVER, opacity 255, AC_SRC_ALPHA
        if (!GdiAlphaBlend(Target, Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height,
            _dc, 0, 0, Bounds.Width, Bounds.Height, sourceOver)) throw new Win32Exception();
        GdiFlush();
        _layer.Erase(SKColors.Transparent);
    }

    internal void CopyFrom(IntPtr source, int x, int y, CopyPixelOperation operation, SKBitmap? destination)
    {
        // Raster operations such as XOR use the previous contents of the destination.
        if (operation != CopyPixelOperation.SourceCopy && destination != null)
        {
            var info = new SKImageInfo(Bounds.Width, Bounds.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var pixels = destination.PeekPixels();
            pixels.ReadPixels(info, _bits, info.RowBytes, Bounds.X, Bounds.Y);
        }
        CopyPixels(_dc, source, x, y, new Rectangle(Point.Empty, Bounds.Size), operation);
    }

    internal static void CopyPixels(IntPtr target, IntPtr source, int x, int y, Rectangle bounds, CopyPixelOperation operation)
    {
        if (!BitBlt(target, bounds.X, bounds.Y, bounds.Width, bounds.Height, source, x, y, (int)operation))
            throw new Win32Exception();
    }

    internal SKBitmap Snapshot(bool skipUntouched)
    {
        GdiFlush();
        var result = new SKBitmap(Bounds.Width, Bounds.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var dest = MemoryMarshal.Cast<byte, uint>(result.GetPixelSpan());
        var src = Pixels;
        for (int i = 0; i < src.Length; i++)
            dest[i] = skipUntouched && src[i] == Untouched ? 0u : src[i] | 0xFF000000;
        result.NotifyPixelsChanged();
        return result;
    }

    private sealed class PaletteHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        internal PaletteHandle() : base(true)
        {
            var dc = GetDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) throw new Win32Exception();
            try
            {
                SetHandle(CreateHalftonePalette(dc));
                if (IsInvalid) throw new Win32Exception();
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }
        }
        protected override bool ReleaseHandle() => WindowsBitmap.DeleteObject(handle);
    }

    private static readonly Lazy<PaletteHandle> s_palette = new(() => new());
    internal static IntPtr HalftonePalette
    {
        get { RequireWindows(); return s_palette.Value.DangerousGetHandle(); }
    }

    public void Dispose()
    {
        _layer?.Dispose();
        _layer = null;
        if (_old != IntPtr.Zero && _old != -1) SelectObject(_dc, _old);
        if (_bitmap != IntPtr.Zero) WindowsBitmap.DeleteObject(_bitmap);
        if (_dc != IntPtr.Zero) WindowsBitmap.DeleteDC(_dc);
        if (_window is IntPtr hwnd && Target != IntPtr.Zero) ReleaseDC(hwnd, Target);
        _old = _bitmap = _dc = _bits = Target = IntPtr.Zero;
        GC.SuppressFinalize(this);
    }

    ~GdiSurface() => Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", SetLastError = true)] internal static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int GetObjectType(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern int GetClipBox(IntPtr dc, out Rect bounds);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr dc, int index);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateHalftonePalette(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(IntPtr target, int x, int y,
        int width, int height, IntPtr source, int sx, int sy, int operation);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool GdiAlphaBlend(IntPtr target, int x, int y,
        int width, int height, IntPtr source, int sx, int sy, int sw, int sh, uint blend);
}
