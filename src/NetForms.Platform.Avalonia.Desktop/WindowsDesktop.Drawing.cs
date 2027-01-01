using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NetForms.Platform.Avalonia;

[SupportedOSPlatform("windows")]
internal sealed partial class WindowsDesktop
{
    public bool TryDrawReversible(ReversibleShape shape, Point start, Point end, Color background)
    {
        start = ToPhysical(start);
        end = ToPhysical(end);
        var dc = GetDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        try { return DrawReversible(dc, shape, start, end, background); }
        finally { ReleaseDC(IntPtr.Zero, dc); }
    }

    // Kept independent of the desktop DC so callers can verify the raster
    // operation and GDI object ownership using a private memory bitmap.
    internal static bool DrawReversible(IntPtr dc, ReversibleShape shape, Point start, Point end, Color background)
    {
        const int Transparent = 1, XorPen = 7, NullBrush = 5, Solid = 0, Dotted = 2;
        const uint PatInvert = 0x005a0049;
        var state = SaveDC(dc);
        if (state == 0) return false;
        IntPtr resource = IntPtr.Zero;
        try
        {
            // XOR against the complement on a dark background is equivalent
            // to R2_NOTXORPEN. The same mask works with PATINVERT for a fill.
            uint mask = (uint)(background.R | (background.G << 8) | (background.B << 16));
            if (background.GetBrightness() < 0.5f) mask ^= 0xffffff;
            int left = Math.Min(start.X, end.X), top = Math.Min(start.Y, end.Y);
            int right = Math.Max(start.X, end.X), bottom = Math.Max(start.Y, end.Y);
            if (shape == ReversibleShape.Fill)
            {
                resource = CreateSolidBrush(mask);
                return resource != IntPtr.Zero && SelectObject(dc, resource) != IntPtr.Zero &&
                    PatBlt(dc, left, top, right - left, bottom - top, PatInvert);
            }

            resource = CreatePen(shape == ReversibleShape.DashedFrame ? Dotted : Solid,
                shape == ReversibleShape.ThickFrame ? 2 : 1, mask);
            if (resource == IntPtr.Zero || SelectObject(dc, resource) == IntPtr.Zero ||
                SetROP2(dc, XorPen) == 0 || SetBkMode(dc, Transparent) == 0) return false;
            if (shape == ReversibleShape.Line)
                return MoveToEx(dc, start.X, start.Y, IntPtr.Zero) && LineTo(dc, end.X, end.Y);
            return SelectObject(dc, GetStockObject(NullBrush)) != IntPtr.Zero &&
                GdiRectangle(dc, left, top, right, bottom);
        }
        finally
        {
            RestoreDC(dc, state);
            if (resource != IntPtr.Zero) DeleteObject(resource);
        }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int SaveDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool RestoreDC(IntPtr dc, int state);
    [DllImport("gdi32.dll")] private static extern int SetROP2(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern IntPtr GetStockObject(int index);
    [DllImport("gdi32.dll")] private static extern IntPtr CreatePen(int style, int width, uint color);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool MoveToEx(IntPtr dc, int x, int y, IntPtr previous);
    [DllImport("gdi32.dll")] private static extern bool LineTo(IntPtr dc, int x, int y);
    [DllImport("gdi32.dll", EntryPoint = "Rectangle")] private static extern bool GdiRectangle(IntPtr dc, int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool PatBlt(IntPtr dc, int x, int y, int width, int height, uint rop);
}
