using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace System.Drawing;

public abstract partial class Image
{
    public static Bitmap FromHbitmap(IntPtr hbitmap) => FromHbitmap(hbitmap, IntPtr.Zero);

    public static Bitmap FromHbitmap(IntPtr hbitmap, IntPtr hpalette) =>
        WindowsBitmap.Read(hbitmap, hpalette);
}

public sealed partial class Bitmap
{
    /// <summary>Creates a new GDI bitmap. The caller releases it with DeleteObject.</summary>
    public IntPtr GetHbitmap() => GetHbitmap(Color.LightGray);
    public IntPtr GetHbitmap(Color background) => WindowsBitmap.Create(this, background);

    /// <summary>Creates a new icon. The caller releases it with DestroyIcon.</summary>
    public IntPtr GetHicon() => WindowsBitmap.CreateIcon(this);
    public static Bitmap FromHicon(IntPtr hicon) => WindowsBitmap.ReadIcon(hicon);
}

/// <summary>Conversion at the GDI boundary. The drawing surface always remains owned by Skia.</summary>
internal static class WindowsBitmap
{
    private static void CheckPlatform()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("GDI bitmap handles require Windows.");
    }

    // One bit per pixel, most significant bit first. Device bitmaps align each scanline to a WORD.
    internal static IntPtr TransparencyMask(Bitmap bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        CheckPlatform();
        int width = bitmap.Width, height = bitmap.Height;
        int stride = checked((width + 15) / 16 * 2);
        var bits = new byte[checked(stride * height)];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (bitmap.GetPixel(x, y).A == 0) bits[y * stride + x / 8] |= (byte)(0x80 >> (x & 7));
        IntPtr handle = CreateBitmap(width, height, 1, 1, bits);
        return handle != IntPtr.Zero ? handle : throw new Win32Exception();
    }

    internal static IntPtr Create(Bitmap bitmap, Color background, bool rgb555 = false, IntPtr mask = default)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        CheckPlatform();
        int width = bitmap.Width, height = bitmap.Height;
        int stride = checked((width * (rgb555 ? 2 : 4) + 3) & ~3);
        byte[]? maskPixels = null;
        int maskWidth = 0, maskHeight = 0;
        if (mask != IntPtr.Zero)
            maskPixels = Pixels(mask, IntPtr.Zero, out maskWidth, out maskHeight);
        var header = new BitmapInfo(width, height, rgb555 ? (ushort)16 : (ushort)32);
        var handle = CreateDIBSection(IntPtr.Zero, ref header, 0, out var address, IntPtr.Zero, 0);
        if (handle == IntPtr.Zero) throw new Win32Exception();
        try
        {
            // A positive DIB height stores the bottom scanline first. Padding is zeroed.
            var row = new byte[stride];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (maskPixels != null && x < maskWidth && y < maskHeight && maskPixels[(y * maskWidth + x) * 4] != 0)
                    {
                        Array.Clear(row, x * 4, 4);
                        continue;
                    }
                    var pixel = bitmap.GetPixel(x, y);
                    int a = pixel.A;
                    int r = Blend(pixel.R, background.R, a);
                    int g = Blend(pixel.G, background.G, a);
                    int b = Blend(pixel.B, background.B, a);
                    if (rgb555)
                    {
                        // WinForms uses an ordered 4x4 dither for RGB555. Truncation alone
                        // loses the lower three bits in every pixel of a gradient.
                        ReadOnlySpan<byte> dither = [0, 4, 1, 5, 6, 2, 7, 3, 1, 5, 0, 4, 7, 3, 6, 2];
                        int bias = dither[(y & 3) * 4 + (x & 3)];
                        int packed = Quantize(r, bias) << 10 | Quantize(g, bias) << 5 | Quantize(b, bias);
                        row[x * 2] = (byte)packed;
                        row[x * 2 + 1] = (byte)(packed >> 8);
                    }
                    else
                    {
                        int offset = 4 * x;
                        row[offset] = (byte)b;
                        row[offset + 1] = (byte)g;
                        row[offset + 2] = (byte)r;
                        row[offset + 3] = (byte)a;
                    }
                }
                Marshal.Copy(row, 0, address + checked((height - 1 - y) * stride), stride);
            }
            return handle;
        }
        catch
        {
            DeleteObject(handle);
            throw;
        }

        static int Blend(int channel, int back, int alpha) =>
            (channel * alpha + back * (255 - alpha) + 127) / 255;
        static int Quantize(int channel, int bias) => Math.Min(31, (channel + bias) >> 3);
    }

    internal static Bitmap Read(IntPtr hbitmap, IntPtr palette)
    {
        CheckPlatform();
        byte[] buffer = Pixels(hbitmap, palette, out int width, out int height);
        // FromHbitmap imports an opaque GDI surface, even for a 32-bit DIB.
        for (int i = 3; i < buffer.Length; i += 4) buffer[i] = 255;
        return Import(buffer, width, height);
    }

    private static Bitmap Import(byte[] buffer, int width, int height)
    {
        var bitmap = new Bitmap(width, height);
        Marshal.Copy(buffer, 0, bitmap.Skia.GetPixels(), checked(width * height * 4));
        bitmap.Skia.NotifyPixelsChanged();
        return bitmap;
    }

    private static byte[] Pixels(IntPtr bitmap, IntPtr palette, out int width, out int height)
    {
        if (GetObjectW(bitmap, Marshal.SizeOf<DeviceBitmap>(), out var data) == 0 ||
            data.Width <= 0 || data.Height <= 0)
            throw new ExternalException("Invalid bitmap handle.");
        width = data.Width;
        height = data.Height;
        var pixels = new byte[checked(width * height * 4)];
        var info = new BitmapInfo(width, -height, 32);
        var dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) throw new Win32Exception();
        try
        {
            if (palette != IntPtr.Zero) SelectPalette(dc, palette, false);
            if (GetDIBits(dc, bitmap, 0, height, pixels, ref info, 0) != height)
                throw new Win32Exception();
        }
        finally { DeleteDC(dc); }
        return pixels;
    }

    internal static IntPtr CreateIcon(Bitmap bitmap, Point? cursorHotSpot = null)
    {
        CheckPlatform();
        var info = new IconInfo
        {
            IsIcon = cursorHotSpot == null ? 1 : 0,
            HotX = cursorHotSpot?.X ?? 0,
            HotY = cursorHotSpot?.Y ?? 0,
            Mask = TransparencyMask(bitmap)
        };
        try
        {
            info.Color = Create(bitmap, Color.Black);
            var icon = CreateIconIndirect(ref info);
            return icon != IntPtr.Zero ? icon : throw new Win32Exception();
        }
        finally
        {
            if (info.Color != IntPtr.Zero) DeleteObject(info.Color);
            DeleteObject(info.Mask);
        }
    }

    internal static Bitmap ReadIcon(IntPtr handle) => ReadIcon(handle, out _);

    internal static Bitmap ReadIcon(IntPtr handle, out Point hotSpot)
    {
        CheckPlatform();
        if (!GetIconInfo(handle, out var icon)) throw new ArgumentException("Invalid icon handle.");
        hotSpot = new Point(icon.HotX, icon.HotY);
        try
        {
            byte[] mask = Pixels(icon.Mask, IntPtr.Zero, out int maskWidth, out int maskHeight);
            if (icon.Color == IntPtr.Zero)
            {
                // In a monochrome icon the AND mask sits above the XOR image.
                int half = mask.Length / 2;
                for (int i = 0; i < half; i += 4)
                {
                    byte value = mask[i + half];
                    byte alpha = mask[i] == 0 ? (byte)255 : (byte)0;
                    mask[i] = mask[i + 1] = mask[i + 2] = (byte)(value & alpha);
                    mask[i + 3] = alpha;
                }
                return Import(mask, maskWidth, maskHeight / 2);
            }
            byte[] color = Pixels(icon.Color, IntPtr.Zero, out int width, out int height);
            bool alphaPresent = false;
            for (int i = 3; i < color.Length; i += 4)
                if (color[i] != 0) { alphaPresent = true; break; }
            if (!alphaPresent)
            {
                for (int i = 0; i < color.Length; i += 4)
                    if (i < mask.Length && mask[i] != 0) Array.Clear(color, i, 4);
                    else color[i + 3] = 255;
            }
            return Import(color, width, height);
        }
        finally
        {
            if (icon.Color != IntPtr.Zero) DeleteObject(icon.Color);
            if (icon.Mask != IntPtr.Zero) DeleteObject(icon.Mask);
        }
    }

    internal sealed class IconHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        internal IconHandle(IntPtr value, bool ownsHandle) : base(ownsHandle) => SetHandle(value);
        protected override bool ReleaseHandle() => DestroyIcon(handle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceBitmap
    {
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, BitsPerPixel;
        public IntPtr Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfo
    {
        public int Size, Width, Height;
        public ushort Planes, BitsPerPixel;
        public int Compression, ImageSize, XPels, YPels, ColorsUsed, ColorsImportant;

        public BitmapInfo(int width, int height, ushort bits)
        {
            Size = Marshal.SizeOf<BitmapInfo>();
            Width = width;
            Height = height;
            Planes = 1;
            BitsPerPixel = bits;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int IsIcon, HotX, HotY;
        public IntPtr Mask, Color;
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, byte[] bits);
    [DllImport("gdi32.dll", SetLastError = true)]
    internal static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int GetObjectW(IntPtr bitmap, int size, out DeviceBitmap data);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, int first, int count, [Out] byte[] bits, ref BitmapInfo info, uint usage);
    [DllImport("gdi32.dll", SetLastError = true)]
    internal static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    internal static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    internal static extern bool DeleteObject(IntPtr handle);
    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectPalette(IntPtr dc, IntPtr palette, bool background);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconIndirect(ref IconInfo info);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetIconInfo(IntPtr handle, out IconInfo info);
    [DllImport("user32.dll")]
    internal static extern bool DestroyIcon(IntPtr handle);
}
