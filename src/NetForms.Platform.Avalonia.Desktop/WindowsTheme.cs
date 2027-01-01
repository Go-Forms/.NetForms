using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace NetForms.Platform.Avalonia;

[SupportedOSPlatform("windows")]
internal sealed class WindowsTheme : SafeHandleZeroOrMinusOneIsInvalid
{
    private WindowsTheme() : base(true) { }

    internal static WindowsTheme? Open(string className)
    {
        var theme = OpenThemeData(IntPtr.Zero, className);
        if (!theme.IsInvalid) return theme;
        theme.Dispose();
        return null;
    }

    protected override bool ReleaseHandle() => CloseThemeData(handle) >= 0;

    [DllImport("uxtheme.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern WindowsTheme OpenThemeData(IntPtr hwnd, string pszClassList);

    [DllImport("uxtheme.dll", ExactSpelling = true)]
    private static extern int CloseThemeData(IntPtr theme);
}
