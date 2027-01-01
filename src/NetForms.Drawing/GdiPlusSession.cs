using System;
using System.Runtime.InteropServices;

namespace System.Drawing;

/// <summary>Scopes the lifetime of GDI+ to the Windows interop operation using it.</summary>
internal readonly struct GdiPlusSession : IDisposable
{
    private readonly IntPtr _token;
    private const string Library = "gdiplus.dll";

    public GdiPlusSession()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("GDI+ requires Windows.");
        var startup = new Startup { Version = 1 };
        Check(GdiplusStartup(out _token, ref startup, IntPtr.Zero));
    }

    public void Dispose()
    {
        if (_token != IntPtr.Zero) GdiplusShutdown(_token);
    }

    internal static void Check(int status)
    {
        if (status == 0) return;
        throw status switch
        {
            2 or 13 or 14 or 15 or 16 => new ArgumentException($"Invalid GDI+ parameter or format ({status})."),
            3 => new OutOfMemoryException(),
            4 or 8 => new InvalidOperationException("GDI+ object is busy or in an invalid state."),
            7 => new ExternalException("GDI+ encountered a Windows error.", Marshal.GetHRForLastWin32Error()),
            10 => new System.IO.FileNotFoundException(),
            11 => new OverflowException(),
            12 => new UnauthorizedAccessException(),
            _ => new ExternalException($"GDI+ returned status {status}.")
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Startup
    {
        internal uint Version;
        internal IntPtr Debug;
        internal int SuppressThread, SuppressCodecs;
    }

    [DllImport(Library)] private static extern int GdiplusStartup(out IntPtr token, ref Startup input, IntPtr output);
    [DllImport(Library)] private static extern void GdiplusShutdown(IntPtr token);
}
