using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace NetForms.Platform.Avalonia;

internal sealed partial class AvaloniaWindow
{
    private WindowFrameAppearance _appearance;

    public bool ContainsNativeChild(IntPtr handle) =>
        OperatingSystem.IsWindows() && NativeHandle != IntPtr.Zero && IsChild(NativeHandle, handle);

    public void SetFrameAppearance(WindowFrameAppearance appearance)
    {
        _appearance = appearance;
        ApplyClientTransparency(appearance);
        ApplyWindowsStyles(appearance);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || NativeHandle == IntPtr.Zero) return;

        // DWMWA_USE_IMMERSIVE_DARK_MODE. Explicit caption overrides still win.
        Apply(20, appearance.Dark ? 1u : 0u);
        // DWMWA_WINDOW_CORNER_PREFERENCE and the three COLORREF attributes, available on Windows 11.
        Apply(33, (uint)appearance.CornerPreference);
        Apply(34, ColorRef(appearance.Border));
        Apply(35, ColorRef(appearance.Caption));
        Apply(36, ColorRef(appearance.CaptionText));

        void Apply(int attribute, uint value) => DwmSetWindowAttribute(NativeHandle, attribute, ref value, sizeof(uint));
        static uint ColorRef(Color color) => color.IsEmpty ? uint.MaxValue : (uint)(color.R | color.G << 8 | color.B << 16);
    }

    public bool TrySetCaptureMode(WindowCaptureMode mode)
    {
        if (!OperatingSystem.IsWindows() || NativeHandle == IntPtr.Zero) return mode == WindowCaptureMode.Allow;
        if (mode == WindowCaptureMode.HideWindow && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)) return false;
        return SetWindowDisplayAffinity(NativeHandle, mode switch
        {
            WindowCaptureMode.HideContent => 0x01u,  // WDA_MONITOR
            WindowCaptureMode.HideWindow => 0x11u,   // WDA_EXCLUDEFROMCAPTURE
            _ => 0u
        });
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref uint value, int size);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsChild(IntPtr parent, IntPtr child);
}
