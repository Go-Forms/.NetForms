using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace NetForms.Platform.Avalonia;

internal sealed partial class AvaloniaWindow
{
    private bool _restoringMenu;
    private bool _modalFrameAdded;
    private bool _applyingStyles;

    public void SetIcon(byte[]? icon)
    {
        if (icon == null)
        {
            _window.Icon = null;
            return;
        }
        using var stream = new System.IO.MemoryStream(icon, writable: false);
        _window.Icon = new WindowIcon(stream);
    }

    private void ApplyClientTransparency(WindowFrameAppearance appearance)
    {
        bool transparent = !appearance.TransparencyKey.IsEmpty;
        if (transparent != !_surface.TransparencyKey.IsEmpty)
        {
            if (transparent)
            {
                _window.Background = global::Avalonia.Media.Brushes.Transparent;
                _window.TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
            }
            else
            {
                _window.ClearValue(Window.BackgroundProperty);
                _window.ClearValue(TopLevel.TransparencyLevelHintProperty);
            }
        }
        _surface.TransparencyKey = appearance.TransparencyKey;
    }

    private void ApplyWindowsStyles(WindowFrameAppearance appearance)
    {
        if (!OperatingSystem.IsWindows() || NativeHandle == IntPtr.Zero || _applyingStyles) return;
        // WS_SYSMENU, WS_EX_DLGMODALFRAME and WS_EX_CONTEXTHELP. Only restore bits removed
        // or added here. Avalonia has its own decoration policy for borderless popups.
        const int menu = 0x80000, frame = 0x1, help = 0x400;
        var hwnd = NativeHandle;
        int original = GetWindowLongW(hwnd, -16), style = original;
        int extended = GetWindowLongW(hwnd, -20), next = extended;
        if (appearance.HideControlBox)
        {
            _restoringMenu |= (style & menu) != 0;
            style &= ~menu;
        }
        else if (_restoringMenu)
        {
            if (_decorations) style |= menu;
            _restoringMenu = false;
        }
        if (appearance.HideIcon && _decorations)
        {
            _modalFrameAdded |= (extended & frame) == 0;
            next |= frame;
        }
        else if (_modalFrameAdded)
        {
            next &= ~frame;
            _modalFrameAdded = false;
        }
        next = appearance.HelpButton ? next | help : next & ~help;
        if (style == original && extended == next) return;
        _applyingStyles = true;
        try
        {
            if (style != original) SetWindowLongW(hwnd, -16, style);
            if (extended != next) SetWindowLongW(hwnd, -20, next);
            // SWP_FRAMECHANGED without moving, resizing, activating or reordering the window.
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0037);
        }
        finally { _applyingStyles = false; }
    }

    private bool TransparentHit(IntPtr hwnd, IntPtr lParam)
    {
        if (_surface.TransparencyKey.IsEmpty) return false;
        NativePoint point = new() { X = (short)lParam, Y = (short)(lParam >> 16) };
        return ScreenToClient(hwnd, ref point) && _surface.IsTransparentPixel(point.X, point.Y);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        internal int X, Y;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowLongW(IntPtr hwnd, int index);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int SetWindowLongW(IntPtr hwnd, int index, int style);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, int flags);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool ScreenToClient(IntPtr hwnd, ref NativePoint point);
}
