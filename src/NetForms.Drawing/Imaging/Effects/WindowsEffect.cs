using System;
using System.Runtime.InteropServices;

namespace System.Drawing.Imaging.Effects;

/// <summary>Use the system's GDI+ 1.1 curves and kernels when they are available.
/// The managed implementation remains usable without the Windows entry points.</summary>
internal static class WindowsEffect
{
    internal static readonly Guid Blur = new("633C80A4-1843-482B-9EF2-BE2834C5FDD4");
    internal static readonly Guid Sharpen = new("63CBF3EE-C526-402C-8F71-62C540BF5142");
    internal static readonly Guid BrightnessContrast = new("D3A1DBE1-8EC4-4C17-9F4C-EA97AD1C343D");
    internal static readonly Guid Levels = new("99C354EC-2A31-4F3A-8C34-17A803B33A25");
    internal static readonly Guid Tint = new("1077AF00-2848-4441-9489-44AD4C2D7A2C");
    internal static readonly Guid Curve = new("DD6A0022-58E4-4A67-9D9B-D48EB881A53D");
    private static bool s_unavailable;

    internal static bool Apply(Bitmap target, Rectangle area, Guid kind, params ReadOnlySpan<int> parameters)
    {
        if (!OperatingSystem.IsWindows() || s_unavailable) return false;
        using var session = new GdiPlusSession();
        IntPtr effect = IntPtr.Zero;
        try
        {
            if (GdipCreateEffect(kind, out effect) != 0 || effect == IntPtr.Zero) return false;
            unsafe
            {
                fixed (int* p = parameters)
                    if (GdipSetEffectParameters(effect, (IntPtr)p, parameters.Length * sizeof(int)) != 0) return false;
            }
            return Render(target, area, effect);
        }
        catch (EntryPointNotFoundException)
        {
            s_unavailable = true;
            return false;
        }
        finally
        {
            if (effect != IntPtr.Zero) GdipDeleteEffect(effect);
        }
    }

    private static bool Render(Bitmap target, Rectangle area, IntPtr effect)
    {
        // GDI+ operates on straight ARGB. Only write the selected area back;
        // outside pixels can have a different format or duplicate palette entries.
        var data = target.LockBits(new Rectangle(Point.Empty, target.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            if (GdipCreateBitmapFromScan0(data.Width, data.Height, data.Stride, data.PixelFormat, data.Scan0, out bitmap) != 0)
                return false;
            int[] roi = [area.Left, area.Top, area.Right, area.Bottom];
            if (GdipBitmapApplyEffect(bitmap, effect, roi, 0, IntPtr.Zero, IntPtr.Zero) != 0) return false;
            target.ImportEffect(area, data.Scan0 + area.Top * data.Stride + area.Left * 4, data.Stride);
            return true;
        }
        finally
        {
            if (bitmap != IntPtr.Zero) GdipDisposeImage(bitmap);
            target.UnlockBits(data);
        }
    }

    private const string Library = "gdiplus.dll";
    [DllImport(Library)] private static extern int GdipCreateEffect(Guid guid, out IntPtr effect);
    [DllImport(Library)] private static extern int GdipSetEffectParameters(IntPtr effect, IntPtr parameters, int size);
    [DllImport(Library)] private static extern int GdipDeleteEffect(IntPtr effect);
    [DllImport(Library)] private static extern int GdipCreateBitmapFromScan0(int width, int height, int stride, PixelFormat format, IntPtr scan0, out IntPtr image);
    [DllImport(Library)] private static extern int GdipBitmapApplyEffect(IntPtr image, IntPtr effect, int[] area, int useAuxData, IntPtr auxData, IntPtr dataSize);
    [DllImport(Library)] private static extern int GdipDisposeImage(IntPtr image);
}
