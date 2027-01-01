using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;

namespace NetForms.Platform.Avalonia;

[SupportedOSPlatform("windows")]
internal sealed class WindowsInputLanguages : IPlatformInputLanguages
{
    internal static readonly WindowsInputLanguages Instance = new();

    public PlatformInputLanguage Current
    {
        get => Describe(GetKeyboardLayout(0));
        set
        {
            if (ActivateKeyboardLayout(value.Handle, 0) == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    public PlatformInputLanguage Default =>
        SystemParametersInfoW(0x0059, 0, out var layout, 0) && layout != IntPtr.Zero ? Describe(layout) : Current;

    public IReadOnlyList<PlatformInputLanguage> Installed
    {
        get
        {
            int count = GetKeyboardLayoutList(0, null);
            if (count <= 0) return [Current];
            var handles = new IntPtr[count];
            count = Math.Min(count, GetKeyboardLayoutList(count, handles));
            var result = new PlatformInputLanguage[count];
            for (int i = 0; i < count; i++) result[i] = Describe(handles[i]);
            return result;
        }
    }

    internal static PlatformInputLanguage Describe(IntPtr handle)
    {
        int language = (int)(handle.ToInt64() & 0xffff);
        CultureInfo culture;
        try { culture = CultureInfo.GetCultureInfo(language); }
        catch (CultureNotFoundException) { culture = CultureInfo.CurrentCulture; }

        // Standard layouts repeat the locale ID in both words. Variants carry
        // a separate layout ID in the high word.
        int layout = (int)((handle.ToInt64() >> 16) & 0xffff);
        string? name = null;
        if (layout == language || layout == 0)
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Keyboard Layouts\" + language.ToString("X8", CultureInfo.InvariantCulture));
            if (key?.GetValue("Layout Display Name") is string resource && resource.StartsWith('@'))
            {
                var buffer = new StringBuilder(512);
                if (SHLoadIndirectString(resource, buffer, buffer.Capacity, IntPtr.Zero) == 0) name = buffer.ToString();
            }
            name ??= key?.GetValue("Layout Text") as string;
        }
        return new PlatformInputLanguage(handle, culture, name ?? culture.DisplayName);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetKeyboardLayout(uint thread);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetKeyboardLayoutList(int count, [Out] IntPtr[]? layouts);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr ActivateKeyboardLayout(IntPtr layout, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoW(uint action, uint param, out IntPtr value, uint flags);

    [DllImport("shlwapi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string source, StringBuilder output, int capacity, IntPtr reserved);
}

internal sealed partial class AvaloniaWindow
{
    private IntPtr OnPlatformMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (!OperatingSystem.IsWindows() || handled || _closed) return IntPtr.Zero;
        if (message == 0x0084 && TransparentHit(hwnd, lParam)) // WM_NCHITTEST
        {
            handled = true;
            return -1; // HTTRANSPARENT
        }
        if (message == 0x0050) // WM_INPUTLANGCHANGEREQUEST
            handled = _host.InputLanguageChanging(WindowsInputLanguages.Describe(lParam), (wParam & 1) != 0);
        else if (message == 0x0051) // WM_INPUTLANGCHANGE
            _host.InputLanguageChanged(WindowsInputLanguages.Describe(lParam), (byte)wParam);
        return IntPtr.Zero;
    }
}
