using System;
using System.IO;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing;

/// <summary>An icon: a bitmap with a nominal size, decoded from .ico/.png files or drawn by <see cref="SystemIcons"/>.</summary>
[System.ComponentModel.TypeConverter(typeof(IconConverter))]
public sealed partial class Icon : MarshalByRefObject, ICloneable, IDisposable, System.Runtime.Serialization.ISerializable
{
    private readonly Bitmap _bitmap;
    private WindowsBitmap.IconHandle? _handle;
    private bool _disposed;

    public Icon(string fileName) : this(fileName, new Size(32, 32)) { }

    public Icon(string fileName, int width, int height) : this(fileName, new Size(width, height)) { }

    public Icon(string fileName, Size size)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        using var stream = File.OpenRead(WindowsPath.ForReading(fileName));
        _bitmap = Decode(stream, size);
    }

    public Icon(Type type, string resource)
    {
        using var stream = System.Drawing.Bitmap.OpenResource(type, resource);
        _bitmap = Decode(stream, new Size(32, 32));
    }

    public Icon(Stream stream) : this(stream, new Size(32, 32)) { }

    public Icon(Stream stream, int width, int height) : this(stream, new Size(width, height)) { }

    public Icon(Stream stream, Size size)
    {
        ArgumentNullException.ThrowIfNull(stream);
        _bitmap = Decode(stream, size);
    }

    public Icon(Icon original, Size size) : this(original, size.Width, size.Height) { }

    public Icon(Icon original, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(original);
        _bitmap = new Bitmap(original._bitmap, width, height);
    }

    internal Icon(Bitmap bitmap) => _bitmap = bitmap;

    internal Bitmap Bitmap => _bitmap;

    private static Bitmap Decode(Stream stream, Size size)
    {
        var decoded = SKBitmap.Decode(stream) ?? throw new ArgumentException("Not an icon or image stream.");
        if (size.Width > 0 && size.Height > 0 && (decoded.Width != size.Width || decoded.Height != size.Height))
        {
            var resized = decoded.Resize(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            decoded.Dispose();
            decoded = resized;
        }
        return new Bitmap(decoded);
    }

    public int Width => _bitmap.Width;
    public int Height => _bitmap.Height;
    public Size Size => _bitmap.Size;
    public IntPtr Handle
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return IntPtr.Zero;
            ObjectDisposedException.ThrowIf(_disposed, this);
            _handle ??= new WindowsBitmap.IconHandle(_bitmap.GetHicon(), ownsHandle: true);
            return _handle.DangerousGetHandle();
        }
    }

    public Bitmap ToBitmap() => (Bitmap)_bitmap.Clone();

    public static Icon? ExtractAssociatedIcon(string filePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        filePath = Path.GetFullPath(WindowsPath.ForReading(filePath));
        if (!File.Exists(filePath)) throw new FileNotFoundException(null, filePath);
        if (!OperatingSystem.IsWindows())
            return Path.GetExtension(filePath).Equals(".ico", StringComparison.OrdinalIgnoreCase) ? new Icon(filePath) : null;
        var result = SHGetFileInfoW(filePath, 0, out var info, (uint)Marshal.SizeOf<ShellFileInfo>(), 0x100);
        return result == IntPtr.Zero || info.Icon == IntPtr.Zero ? null : Wrap(info.Icon, ownsHandle: true);
    }

    public static Icon? ExtractIcon(string filePath, int id, bool smallIcon = false) =>
        Extract(filePath, id, 0, smallIcon);

    public static Icon? ExtractIcon(string filePath, int id, int size)
    {
        if (size <= 0 || size > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(size));
        return Extract(filePath, id, size, false);
    }

    private static Icon? Extract(string filePath, int id, int size, bool smallIcon)
    {
        ArgumentNullException.ThrowIfNull(filePath);
        filePath = WindowsPath.ForReading(filePath);
        if (!File.Exists(filePath)) throw new IOException("The icon file could not be opened.");
        if (!OperatingSystem.IsWindows())
        {
            if (id != 0 || !Path.GetExtension(filePath).Equals(".ico", StringComparison.OrdinalIgnoreCase)) return null;
            if (size == 0) size = smallIcon ? 16 : 32;
            return new Icon(filePath, size, size);
        }
        int hr = SHDefExtractIconW(filePath, id, 0, out var handle, IntPtr.Zero, (uint)size);
        if (hr < 0) throw new IOException("The icon could not be extracted.", hr);
        if (handle == IntPtr.Zero) return null;
        var result = Wrap(handle, ownsHandle: true);
        if (size == 0 || result.Size == new Size(size, size)) return result;
        using (result) return new Icon(result, size, size);
    }

    public static Icon FromHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero) throw new ArgumentException("Invalid icon handle.", nameof(handle));
        return Wrap(handle, ownsHandle: false);
    }

    private static Icon Wrap(IntPtr handle, bool ownsHandle)
    {
        var native = new WindowsBitmap.IconHandle(handle, ownsHandle);
        try { return new Icon(Bitmap.FromHicon(handle)) { _handle = native }; }
        catch { native.Dispose(); throw; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public IntPtr Icon;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr SHGetFileInfoW(string path, uint attributes, out ShellFileInfo info, uint size, uint flags);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHDefExtractIconW(string path, int index, uint flags, out IntPtr large, IntPtr small, uint size);

    public void Save(Stream outputStream)
    {
        ArgumentNullException.ThrowIfNull(outputStream);
        using var buffer = new MemoryStream();
        using var scaled = Width > 256 || Height > 256 ? new Bitmap(_bitmap, Math.Min(Width, 256), Math.Min(Height, 256)) : null;
        var image = scaled ?? _bitmap;
        image.Save(buffer, Imaging.ImageFormat.Png);
        // A single PNG image with an ICO directory entry. Zero in a dimension byte encodes 256.
        using var writer = new BinaryWriter(outputStream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)1);
        writer.Write((byte)image.Width);
        writer.Write((byte)image.Height);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write((uint)buffer.Length);
        writer.Write(22u);
        buffer.WriteTo(outputStream);
    }

    public object Clone() => new Icon((Bitmap)_bitmap.Clone());

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _handle?.Dispose();
        _bitmap.Dispose();
        GC.SuppressFinalize(this);
    }

    public override string ToString() => "(Icon)";
}

/// <summary>The stock icons (Information, Warning, Error, Question, ...), drawn as vector art at 32×32.</summary>
public static class SystemIcons
{
    private static Icon? s_information, s_warning, s_error, s_question, s_application, s_shield;

    public static Icon Information => s_information ??= Draw(Kind.Information);
    public static Icon Asterisk => Information;
    public static Icon Warning => s_warning ??= Draw(Kind.Warning);
    public static Icon Exclamation => Warning;
    public static Icon Error => s_error ??= Draw(Kind.Error);
    public static Icon Hand => Error;
    public static Icon Question => s_question ??= Draw(Kind.Question);
    public static Icon Application => s_application ??= Draw(Kind.Application);
    public static Icon WinLogo => Application;
    public static Icon Shield => s_shield ??= Draw(Kind.Shield);

    /// <summary>
    /// A shell stock icon. NetForms draws the dialog ones (information, warning, error, help, shield); the
    /// others come back as the application icon (decision 116), at the size asked for.
    /// </summary>
    public static Icon GetStockIcon(StockIconId stockIcon, StockIconOptions options = StockIconOptions.Default) =>
        GetStockIcon(stockIcon, (options & StockIconOptions.SmallIcon) != 0 ? 16 : 32);

    public static Icon GetStockIcon(StockIconId stockIcon, int size)
    {
        var icon = stockIcon switch
        {
            StockIconId.Info => Information,
            StockIconId.Warning => Warning,
            StockIconId.Error => Error,
            StockIconId.Help => Question,
            StockIconId.Shield => Shield,
            _ => Application,
        };
        return new Icon(icon, size, size);
    }

    private enum Kind { Information, Warning, Error, Question, Application, Shield }

    private static Icon Draw(Kind kind)
    {
        const int size = 32;
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
        using var white = new SolidBrush(Color.White);
        using var glyphFont = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var box = new RectangleF(1, 1, size - 2, size - 2);

        switch (kind)
        {
            case Kind.Information:
                using (var b = new SolidBrush(Color.FromArgb(0x1E, 0x90, 0xFF))) g.FillEllipse(b, box);
                g.FillEllipse(white, 14, 7, 4, 4);
                g.FillRectangle(white, 14, 13, 4, 12);
                break;
            case Kind.Question:
                using (var b = new SolidBrush(Color.FromArgb(0x1E, 0x90, 0xFF))) g.FillEllipse(b, box);
                using (var f = new Font("Segoe UI", 20f, FontStyle.Bold, GraphicsUnit.Pixel))
                    g.DrawString("?", f, white, new RectangleF(0, 0, size, size), format);
                break;
            case Kind.Warning:
                using (var b = new SolidBrush(Color.FromArgb(0xF7, 0xB5, 0x00)))
                    g.FillPolygon(b, new[] { new PointF(16, 2), new PointF(31, 29), new PointF(1, 29) });
                using (var dark = new SolidBrush(Color.FromArgb(0x30, 0x30, 0x30)))
                {
                    g.FillRectangle(dark, 14, 10, 4, 11);
                    g.FillEllipse(dark, 14, 23, 4, 4);
                }
                break;
            case Kind.Error:
                using (var b = new SolidBrush(Color.FromArgb(0xE8, 0x11, 0x23))) g.FillEllipse(b, box);
                using (var p = new Pen(Color.White, 3.5f))
                {
                    g.DrawLine(p, 10, 10, 22, 22);
                    g.DrawLine(p, 22, 10, 10, 22);
                }
                break;
            case Kind.Shield:
                using (var b = new SolidBrush(Color.FromArgb(0x1E, 0x6F, 0xC4)))
                    g.FillClosedCurve(b, new[] { new PointF(16, 2), new PointF(30, 7), new PointF(27, 22), new PointF(16, 30), new PointF(5, 22), new PointF(2, 7) }, Drawing2D.FillMode.Alternate, 0.2f);
                using (var y = new SolidBrush(Color.FromArgb(0xF7, 0xB5, 0x00)))
                    g.FillRectangle(y, 16, 6, 11, 12);
                break;
            default:
                using (var b = new SolidBrush(Color.FromArgb(0x33, 0x99, 0xFF))) g.FillRectangle(b, 3, 3, 26, 26);
                using (var t = new SolidBrush(Color.FromArgb(0x1E, 0x6F, 0xC4))) g.FillRectangle(t, 3, 3, 26, 6);
                break;
        }
        return new Icon(bmp);
    }
}
