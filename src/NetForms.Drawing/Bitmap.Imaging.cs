using System;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Buffers.Binary;

namespace System.Drawing;

/// <summary>
/// Raw pixel access and the remaining constructors (Ф6.К). A NetForms bitmap keeps its pixels as Skia's
/// premultiplied BGRA; <see cref="LockBits(Rectangle, ImageLockMode, PixelFormat)"/> hands out a buffer in
/// the format asked for, laid out as GDI+ lays it out (rows padded to 4 bytes, BGR(A) byte order), and
/// <see cref="UnlockBits"/> writes it back unless the lock was read-only.
/// </summary>
public sealed partial class Bitmap
{
    public Bitmap(int width, int height, Graphics g) : this(width, height)
    {
        ArgumentNullException.ThrowIfNull(g);
        SetResolution(g.DpiX, g.DpiY);
    }

    public Bitmap(Stream stream, bool useIcm) => Decode(ReadRemaining(stream), useIcm);

    public Bitmap(string filename, bool useIcm)
    {
        ArgumentNullException.ThrowIfNull(filename);
        var path = WindowsPath.ForReading(filename);
        if (!File.Exists(path)) throw new ArgumentException($"Cannot decode image '{filename}'.");
        Decode(File.ReadAllBytes(path), useIcm);
    }

    /// <summary>A bitmap embedded in <paramref name="type"/>'s assembly, named relative to the type's namespace.</summary>
    public Bitmap(Type type, string resource)
    {
        using var stream = OpenResource(type, resource);
        Decode(ReadRemaining(stream));
    }

    /// <summary>A bitmap over the caller's pixels. GDI+ keeps using that memory; NetForms copies it once.</summary>
    public Bitmap(int width, int height, int stride, PixelFormat format, IntPtr scan0) : this(width, height, format)
    {
        if (scan0 == IntPtr.Zero) return;
        ValidateBuffer(stride, width, format);
        CopyIn(new PixelLock(new BitmapData(), new Rectangle(0, 0, width, height), format,
            ImageLockMode.WriteOnly | ImageLockMode.UserInputBuffer, stride, scan0));
    }

    internal static Stream OpenResource(Type type, string resource)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(resource);
        return type.Module.Assembly.GetManifestResourceStream(type, resource)
            ?? throw new ArgumentException($"Resource '{resource}' cannot be found in class '{type.FullName}'.");
    }

    public Bitmap Clone(RectangleF rect, PixelFormat format) => Clone(Rectangle.Truncate(rect), format);

    public void SetResolution(float xDpi, float yDpi)
    {
        if (!(xDpi > 0 && yDpi > 0)) throw new ArgumentException("The resolution must be positive.");
        HorizontalResolution = xDpi;
        VerticalResolution = yDpi;
    }

    public BitmapData LockBits(Rectangle rect, ImageLockMode flags, PixelFormat format) => LockBits(rect, flags, format, new BitmapData());

    private sealed record PixelLock(BitmapData View, Rectangle Rect, PixelFormat Format,
        ImageLockMode Mode, int Stride, IntPtr Address)
    {
        internal void Release()
        {
            if ((Mode & ImageLockMode.UserInputBuffer) == 0) Marshal.FreeHGlobal(Address);
            View.Scan0 = IntPtr.Zero;
            System.Threading.Volatile.Write(ref View.Locked, 0);
        }

        internal unsafe Span<byte> Row(int y) =>
            new((byte*)Address + checked((nint)y * Stride), RowLength(Rect.Width, Format));
    }

    private PixelLock? _lock;

    private void ValidateRectangle(Rectangle rect)
    {
        if (rect.X < 0 || rect.Y < 0 || rect.Width <= 0 || rect.Height <= 0
            || rect.X > Width - rect.Width || rect.Y > Height - rect.Height)
            throw new ArgumentException("Parameter is not valid.", nameof(rect));
    }

    private static int RowLength(int width, PixelFormat format) =>
        checked((int)(((long)width * GetPixelFormatSize(format) + 7) / 8));

    private static void ValidateBuffer(int stride, int width, PixelFormat format)
    {
        if (Math.Abs((long)stride) < RowLength(width, format))
            throw new ArgumentException("The stride is too small for a row of pixels.");
    }

    public BitmapData LockBits(Rectangle rect, ImageLockMode flags, PixelFormat format, BitmapData bitmapData)
    {
        ArgumentNullException.ThrowIfNull(bitmapData);
        if (_lock != null) throw new InvalidOperationException("The bitmap is locked.");
        ValidateRectangle(rect);
        CheckFormat(format);
        bool callerBuffer = (flags & ImageLockMode.UserInputBuffer) != 0;
        int stride = checked(RowLength(rect.Width, format) + 3) & ~3;
        if (callerBuffer)
        {
            if (bitmapData.Scan0 == IntPtr.Zero) throw new ArgumentException("The pixel buffer is missing.");
            stride = bitmapData.Stride;
            ValidateBuffer(stride, rect.Width, format);
        }
        if (System.Threading.Interlocked.CompareExchange(ref bitmapData.Locked, 1, 0) != 0)
            throw new InvalidOperationException("This pixel buffer is already in use.");
        IntPtr address = IntPtr.Zero;
        try
        {
            if (callerBuffer) address = bitmapData.Scan0;
            else
            {
                int bytes = checked(stride * rect.Height);
                address = Marshal.AllocHGlobal(bytes);
                unsafe { new Span<byte>((void*)address, bytes).Clear(); }
            }
            var lease = new PixelLock(bitmapData, rect, format, flags, stride, address);
            if ((flags & ImageLockMode.ReadOnly) != 0) CopyOut(lease);
            bitmapData.Width = rect.Width;
            bitmapData.Height = rect.Height;
            bitmapData.PixelFormat = format;
            bitmapData.Stride = stride;
            bitmapData.Scan0 = address;
            _lock = lease;
            return bitmapData;
        }
        catch
        {
            if (!callerBuffer && address != IntPtr.Zero) Marshal.FreeHGlobal(address);
            System.Threading.Volatile.Write(ref bitmapData.Locked, 0);
            throw;
        }
    }

    public void UnlockBits(BitmapData bitmapdata)
    {
        ArgumentNullException.ThrowIfNull(bitmapdata);
        var lease = _lock;
        if (lease == null || !ReferenceEquals(lease.View, bitmapdata))
            throw new ArgumentException("The buffer does not belong to this bitmap.", nameof(bitmapdata));
        // BitmapData is mutable. Only the original rectangle, address and stride
        // are valid for copying back and releasing the allocated memory.
        try
        {
            if ((lease.Mode & ImageLockMode.WriteOnly) != 0) CopyIn(lease);
        }
        finally
        {
            _lock = null;
            lease.Release();
        }
    }

    protected override void Dispose(bool disposing)
    {
        var lease = _lock;
        _lock = null;
        lease?.Release();
        _straight = null;
        base.Dispose(disposing);
    }

    private static void Pack(Span<byte> row, int x, int bits, byte index)
    {
        if (bits == 8) { row[x] = index; return; }
        int shift = 8 - bits - (x * bits & 7);
        int mask = ((1 << bits) - 1) << shift;
        ref byte dest = ref row[x * bits >> 3];
        dest = (byte)((dest & ~mask) | ((index << shift) & mask));
    }

    private static byte Unpack(ReadOnlySpan<byte> row, int x, int bits)
    {
        int shift = 8 - bits - (x * bits & 7);
        return (byte)((row[x * bits >> 3] >> shift) & ((1 << bits) - 1));
    }

    private void CopyOut(PixelLock data)
    {
        var rect = data.Rect;
        int bits = GetPixelFormatSize(data.Format);
        var mapper = bits <= 8 && data.Format != PixelFormat
            ? new PaletteMapper(ColorPalette.Default(data.Format), DitherType.Solid, 0) : null;
        for (int y = 0; y < rect.Height; y++)
        {
            var row = data.Row(y);
            if (data.Format == PixelFormat.Format32bppPArgb)
            {
                MemoryMarshal.AsBytes(PixelRow(y + rect.Y).Slice(rect.X, rect.Width)).CopyTo(row);
                continue;
            }
            int start = (rect.Y + y) * Width + rect.X;
            for (int x = 0; x < rect.Width; x++)
            {
                if (bits <= 8)
                {
                    byte index = mapper == null ? Indices![start + x] : mapper.Nearest(ReadColor(rect.X + x, rect.Y + y));
                    Pack(row, x, bits, index);
                }
                else WritePixel(row.Slice(x * (bits / 8)), data.Format, ReadColor(rect.X + x, rect.Y + y));
            }
        }
    }

    private void CopyIn(PixelLock data)
    {
        var rect = data.Rect;
        int bits = GetPixelFormatSize(data.Format);
        var source = bits <= 8 && data.Format != PixelFormat ? ColorPalette.Default(data.Format).Entries : null;
        var mapper = IsIndexed && data.Format != PixelFormat ? new PaletteMapper(Palette, DitherType.Solid, 50) : null;
        for (int y = 0; y < rect.Height; y++)
        {
            var row = data.Row(y);
            int start = (rect.Y + y) * Width + rect.X;
            var dest = PixelRow(rect.Y + y).Slice(rect.X, rect.Width);
            if (data.Format == PixelFormat.Format32bppPArgb && PixelFormat == data.Format)
            {
                row.CopyTo(MemoryMarshal.AsBytes(dest));
                continue;
            }
            for (int x = 0; x < rect.Width; x++)
            {
                Color color;
                if (bits <= 8)
                {
                    byte index = Unpack(row, x, bits);
                    if (source == null) { Indices![start + x] = index; continue; }
                    color = source[index];
                }
                else color = ReadPixel(row.Slice(x * (bits / 8)), data.Format);
                if (mapper != null) Indices![start + x] = mapper.Nearest(color);
                else StoreColor(start + x, color, dest, x);
            }
        }
        if (IsIndexed) ExpandIndices(rect);
        else Skia.NotifyPixelsChanged();
    }

    // GDI+ high-depth RGB components are linear values in [0,8192].
    private static class Linear
    {
        internal static readonly int[] Values = Create();
        private static int[] Create()
        {
            var values = new int[256];
            for (int i = 0; i < values.Length; i++)
            {
                double v = i / 255.0;
                values[i] = (int)Math.Round(8192 * (v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4)));
            }
            return values;
        }

        internal static int ToByte(int value)
        {
            int index = Array.BinarySearch(Values, value);
            if (index >= 0) return index;
            index = ~index;
            if (index == 0) return 0;
            if (index == Values.Length) return 255;
            return Values[index] - value < value - Values[index - 1] ? index : index - 1;
        }
    }

    private static void WritePixel(Span<byte> dest, PixelFormat format, Color c)
    {
        switch (GetPixelFormatSize(format))
        {
            case 16:
                int rgb = format == PixelFormat.Format16bppRgb565
                    ? (c.R >> 3) << 11 | (c.G >> 2) << 5 | c.B >> 3
                    : (c.R >> 3) << 10 | (c.G >> 3) << 5 | c.B >> 3;
                if (format == PixelFormat.Format16bppArgb1555 && c.A >= 128) rgb |= 0x8000;
                BinaryPrimitives.WriteUInt16LittleEndian(dest, (ushort)rgb);
                return;
            case 24:
            case 32:
                dest[0] = c.B;
                dest[1] = c.G;
                dest[2] = c.R;
                if (format != PixelFormat.Format24bppRgb)
                    dest[3] = format == PixelFormat.Format32bppRgb ? (byte)255 : c.A;
                return;
            default:
                int a = (c.A * 8192 + 127) / 255;
                int mul = format == PixelFormat.Format64bppPArgb ? a : 8192;
                BinaryPrimitives.WriteUInt16LittleEndian(dest, (ushort)(Linear.Values[c.B] * mul >> 13));
                BinaryPrimitives.WriteUInt16LittleEndian(dest[2..], (ushort)(Linear.Values[c.G] * mul >> 13));
                BinaryPrimitives.WriteUInt16LittleEndian(dest[4..], (ushort)(Linear.Values[c.R] * mul >> 13));
                if (format != PixelFormat.Format48bppRgb) BinaryPrimitives.WriteUInt16LittleEndian(dest[6..], (ushort)a);
                return;
        }
    }

    private static Color ReadPixel(ReadOnlySpan<byte> src, PixelFormat format)
    {
        switch (GetPixelFormatSize(format))
        {
            case 16:
                int rgb = BinaryPrimitives.ReadUInt16LittleEndian(src);
                if (format == PixelFormat.Format16bppRgb565)
                    return Color.FromArgb(Expand5(rgb >> 11), Expand6(rgb >> 5), Expand5(rgb));
                return Color.FromArgb(format == PixelFormat.Format16bppArgb1555 && rgb < 32768 ? 0 : 255,
                    Expand5(rgb >> 10), Expand5(rgb >> 5), Expand5(rgb));
            case 24:
            case 32:
                int alpha = IsAlphaPixelFormat(format) ? src[3] : 255;
                if (format == PixelFormat.Format32bppPArgb && alpha is > 0 and < 255)
                    return Color.FromArgb(alpha, Math.Min(255, (src[2] * 255 + alpha / 2) / alpha),
                        Math.Min(255, (src[1] * 255 + alpha / 2) / alpha), Math.Min(255, (src[0] * 255 + alpha / 2) / alpha));
                return Color.FromArgb(alpha, src[2], src[1], src[0]);
            default:
                int a = IsAlphaPixelFormat(format) ? Math.Min(8192, (int)BinaryPrimitives.ReadUInt16LittleEndian(src[6..])) : 8192;
                int div = format == PixelFormat.Format64bppPArgb ? Math.Max(1, a) : 8192;
                return Color.FromArgb((a * 255 + 4096) >> 13,
                    Linear.ToByte(BinaryPrimitives.ReadUInt16LittleEndian(src[4..]) * 8192 / div),
                    Linear.ToByte(BinaryPrimitives.ReadUInt16LittleEndian(src[2..]) * 8192 / div),
                    Linear.ToByte(BinaryPrimitives.ReadUInt16LittleEndian(src) * 8192 / div));
        }
    }
}
