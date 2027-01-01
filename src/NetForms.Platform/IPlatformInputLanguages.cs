using System;
using System.Collections.Generic;
using System.Globalization;

namespace NetForms.Platform;

public readonly record struct PlatformInputLanguage(IntPtr Handle, CultureInfo Culture, string LayoutName);

/// <summary>Keyboard layout information for the calling UI thread.</summary>
public interface IPlatformInputLanguages
{
    PlatformInputLanguage Current { get; set; }
    PlatformInputLanguage Default { get; }
    IReadOnlyList<PlatformInputLanguage> Installed { get; }
}
