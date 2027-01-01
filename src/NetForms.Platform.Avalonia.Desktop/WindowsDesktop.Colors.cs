using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NetForms.Platform.Avalonia;

internal sealed partial class WindowsDesktop
{
    // SetColorMode normally runs before the first window and Avalonia setup.
    internal static PlatformColors InitialColors()
    {
        var info = new HighContrast { Size = Marshal.SizeOf<HighContrast>() };
        bool highContrast = SystemParametersInfoW(0x0042, info.Size, ref info, 0) && (info.Flags & 1) != 0;
        bool dark = false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            dark = key?.GetValue("AppsUseLightTheme") is 0;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { }
        return new PlatformColors(dark, highContrast, !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HighContrast
    {
        public int Size, Flags;
        public IntPtr DefaultScheme;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SystemParametersInfoW(int action, int size, ref HighContrast data, int flags);
}
