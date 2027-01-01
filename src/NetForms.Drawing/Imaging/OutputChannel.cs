using System;
using System.Runtime.InteropServices;

namespace System.Drawing.Imaging;

/// <summary>CMYK separation. On Windows use the same print profile as GDI+; other hosts
/// use device CMYK, without a system printer profile.</summary>
internal sealed class OutputChannel : IDisposable
{
    private readonly ColorChannelFlag _channel;
    private readonly GdiPlusSession _session;
    private IntPtr _attributes;
    private readonly int[] _buffer = new int[258];

    internal OutputChannel(ColorChannelFlag channel, string? profile)
    {
        _channel = channel;
        if (!OperatingSystem.IsWindows())
        {
            if (profile != null) throw new PlatformNotSupportedException("Printer color profiles require the Windows color system.");
            return;
        }
        _session = new GdiPlusSession();
        try
        {
            GdiPlusSession.Check(GdipCreateImageAttributes(out _attributes));
            if (profile != null)
            {
                int status = GdipSetImageAttributesOutputChannelColorProfile(_attributes, ColorAdjustType.Bitmap, 1, profile);
                if (status != 0) throw new ExternalException("Unable to load the specified printer color profile.");
            }
            GdiPlusSession.Check(GdipSetImageAttributesOutputChannel(_attributes, ColorAdjustType.Bitmap, 1, channel));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Convert(Span<Color> colors)
    {
        if (_attributes == IntPtr.Zero)
        {
            for (int i = 0; i < colors.Length; i++)
            {
                var c = colors[i];
                int max = Math.Max(c.R, Math.Max(c.G, c.B));
                int component = _channel switch
                {
                    ColorChannelFlag.ColorChannelC => c.R,
                    ColorChannelFlag.ColorChannelM => c.G,
                    _ => c.B
                };
                int gray = _channel == ColorChannelFlag.ColorChannelK ? max : max == 0 ? 255 : component * 255 / max;
                colors[i] = Color.FromArgb(c.A, gray, gray, gray);
            }
            return;
        }

        // A native ColorPalette has flags, count, then packed ARGB entries.
        // Batch a scanline in blocks instead of calling GDI+ for each pixel.
        while (!colors.IsEmpty)
        {
            int length = Math.Min(256, colors.Length);
            _buffer[0] = 0;
            _buffer[1] = length;
            for (int i = 0; i < length; i++) _buffer[i + 2] = colors[i].ToArgb();
            GdiPlusSession.Check(GdipGetImageAttributesAdjustedPalette(_attributes, _buffer, ColorAdjustType.Bitmap));
            for (int i = 0; i < length; i++) colors[i] = Color.FromArgb(_buffer[i + 2]);
            colors = colors[length..];
        }
    }

    public void Dispose()
    {
        if (_attributes != IntPtr.Zero) GdipDisposeImageAttributes(_attributes);
        _attributes = IntPtr.Zero;
        _session.Dispose();
    }

    private const string Library = "gdiplus.dll";
    [DllImport(Library)] private static extern int GdipCreateImageAttributes(out IntPtr attributes);
    [DllImport(Library)] private static extern int GdipDisposeImageAttributes(IntPtr attributes);
    [DllImport(Library)] private static extern int GdipSetImageAttributesOutputChannel(IntPtr attributes, ColorAdjustType type, int enable, ColorChannelFlag channel);
    [DllImport(Library, CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GdipSetImageAttributesOutputChannelColorProfile(IntPtr attributes, ColorAdjustType type, int enable, string filename);
    [DllImport(Library)] private static extern int GdipGetImageAttributesAdjustedPalette(IntPtr attributes, [In, Out] int[] palette, ColorAdjustType type);
}
