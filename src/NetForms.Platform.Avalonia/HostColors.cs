using System;
using Avalonia.Platform;

namespace NetForms.Platform.Avalonia;

internal static class HostColors
{
    internal static PlatformColors? Read()
    {
        if (global::Avalonia.Application.Current?.PlatformSettings?.GetColorValues() is not { } values)
            return null;
        return new PlatformColors(values.ThemeVariant == PlatformThemeVariant.Dark,
            values.ContrastPreference == ColorContrastPreference.High,
            OperatingSystem.IsWindows() && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000));
    }
}
