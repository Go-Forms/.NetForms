using System;
using System.Collections.Generic;

namespace NetForms.Platform;

/// <summary>Optional synchronous clipboard service for desktop backends.</summary>
public interface IPlatformClipboard
{
    /// <summary>Capture the requested format, or the whole clipboard for GetDataObject.</summary>
    PlatformClipboardData? Read(string? format, bool formatsOnly);

    /// <summary>Replace the clipboard, or empty it when data is null.</summary>
    void Write(PlatformClipboardData? data, bool copy);
}

/// <summary>
/// A data object in one or more WinForms formats. A host that recognizes the original
/// object can use it directly, for example to transfer an OLE IDataObject. Portable
/// values are strings, arrays of file paths, encoded image bytes or other binary data.
/// </summary>
public sealed class PlatformClipboardData
{
    public object? Source { get; init; }
    public IReadOnlyList<string> Formats { get; init; } = Array.Empty<string>();
    public Func<string, object?>? GetValue { get; init; }
}
