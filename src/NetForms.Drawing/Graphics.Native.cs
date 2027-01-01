using System;
using System.ComponentModel;
using SkiaSharp;

namespace System.Drawing;

public enum CopyPixelOperation
{
    Blackness = 0x00000042, CaptureBlt = 0x40000000, DestinationInvert = 0x00550009,
    MergeCopy = 0x00C000CA, MergePaint = 0x00BB0226, NoMirrorBitmap = unchecked((int)0x80000000),
    NotSourceCopy = 0x00330008, NotSourceErase = 0x001100A6, PatCopy = 0x00F00021,
    PatInvert = 0x005A0049, PatPaint = 0x00FB0A09, SourceAnd = 0x008800C6,
    SourceCopy = 0x00CC0020, SourceErase = 0x00440328, SourceInvert = 0x00660046,
    SourcePaint = 0x00EE0086, Whiteness = 0x00FF0062
}

public sealed partial class Graphics
{
    private GdiSurface? _targetDC, _temporaryDC;
    private IntPtr _acquiredDC;

    public static Graphics FromHdc(IntPtr hdc) => FromHdcInternal(hdc);

    public static Graphics FromHdc(IntPtr hdc, IntPtr hdevice) => FromHdcInternal(hdc);

    public static Graphics FromHdcInternal(IntPtr hdc) => FromDevice(GdiSurface.ForDC(hdc));

    public static Graphics FromHwnd(IntPtr hwnd) => FromHwndInternal(hwnd);

    public static Graphics FromHwndInternal(IntPtr hwnd) => FromDevice(GdiSurface.ForWindow(hwnd));

    private static Graphics FromDevice(GdiSurface target)
    {
        try
        {
            var canvas = new SKCanvas(target.Layer);
            canvas.Translate(-target.Bounds.Left, -target.Bounds.Top);
            var graphics = new Graphics(canvas, ownsCanvas: true) { _targetDC = target };
            graphics.SetDpi(target.DpiX, target.DpiY);
            return graphics;
        }
        catch { target.Dispose(); throw; }
    }

    public static IntPtr GetHalftonePalette() => GdiSurface.HalftonePalette;

    public IntPtr GetHdc()
    {
        CheckAvailable();
        if (!OperatingSystem.IsWindows()) return IntPtr.Zero;
        Flush();
        if (_targetDC != null) return _acquiredDC = _targetDC.Target;
        var bounds = new Rectangle(0, 0, Math.Max(1, _deviceBounds.Width), Math.Max(1, _deviceBounds.Height));
        _temporaryDC = new GdiSurface(bounds, markUntouched: true);
        return _acquiredDC = _temporaryDC.DC;
    }

    public void ReleaseHdc() => ReleaseHdcInternal(_acquiredDC);

    public void ReleaseHdc(IntPtr hdc) => ReleaseHdcInternal(hdc);

    public void ReleaseHdcInternal(IntPtr hdc)
    {
        if (!OperatingSystem.IsWindows() && hdc == IntPtr.Zero) return;
        if (_acquiredDC == IntPtr.Zero || _acquiredDC != hdc)
            throw new ArgumentException("This graphics object did not acquire the device context.");
        _acquiredDC = IntPtr.Zero;
        if (_temporaryDC == null) return;
        using var surface = _temporaryDC;
        _temporaryDC = null;
        using var overlay = new Bitmap(surface.Snapshot(skipUntouched: true));
        CopyBuffer(overlay, surface.Bounds);
    }

    public void CopyFromScreen(Point upperLeftSource, Point upperLeftDestination, Size blockRegionSize) =>
        CopyFromScreen(upperLeftSource, upperLeftDestination, blockRegionSize, CopyPixelOperation.SourceCopy);

    public void CopyFromScreen(int sourceX, int sourceY, int destinationX, int destinationY, Size blockRegionSize) =>
        CopyFromScreen(sourceX, sourceY, destinationX, destinationY, blockRegionSize, CopyPixelOperation.SourceCopy);

    public void CopyFromScreen(Point upperLeftSource, Point upperLeftDestination, Size blockRegionSize, CopyPixelOperation copyPixelOperation) =>
        CopyFromScreen(upperLeftSource.X, upperLeftSource.Y, upperLeftDestination.X, upperLeftDestination.Y, blockRegionSize, copyPixelOperation);

    public void CopyFromScreen(int sourceX, int sourceY, int destinationX, int destinationY, Size blockRegionSize, CopyPixelOperation copyPixelOperation)
    {
        if (!Enum.IsDefined(copyPixelOperation))
            throw new InvalidEnumArgumentException(nameof(copyPixelOperation), (int)copyPixelOperation, typeof(CopyPixelOperation));
        CheckAvailable();
        if (blockRegionSize.Width <= 0 || blockRegionSize.Height <= 0) return;
        GdiSurface.RequireWindows();
        IntPtr screen = GdiSurface.GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) throw new Win32Exception();
        try
        {
            CopyPixelsFromDC(screen, sourceX, sourceY, new Rectangle(new Point(destinationX, destinationY), blockRegionSize), copyPixelOperation);
        }
        finally { GdiSurface.ReleaseDC(IntPtr.Zero, screen); }
    }

    internal void CopyPixelsFromDC(IntPtr source, int x, int y, Rectangle bounds, CopyPixelOperation operation)
    {
        Flush();
        if (_targetDC != null)
        {
            GdiSurface.CopyPixels(_targetDC.Target, source, x, y, bounds, operation);
            return;
        }
        using var surface = new GdiSurface(bounds, markUntouched: false);
        surface.CopyFrom(source, x, y, operation, _raster);
        using var block = new Bitmap(surface.Snapshot(skipUntouched: false));
        CopyBuffer(block, bounds);
    }
}
