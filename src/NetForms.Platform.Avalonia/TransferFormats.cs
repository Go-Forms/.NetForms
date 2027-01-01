using System;
using System.Text;
using Avalonia.Input;

namespace NetForms.Platform.Avalonia;

internal static class TransferFormats
{
    internal static byte[] Encode(string name, object value)
    {
        byte[] bytes = value is byte[] binary ? binary : EncodingFor(name).GetBytes((string)value);
        // CF_HTML contains a byte-offset header. Other platforms expect the HTML document.
        if (name == "HTML Format" && !OperatingSystem.IsWindows() && bytes.AsSpan().StartsWith("Version:"u8))
        {
            int start = bytes.AsSpan().IndexOf((byte)'<');
            if (start > 0) bytes = bytes[start..];
        }
        return bytes;
    }

    private static Encoding EncodingFor(string name) =>
        OperatingSystem.IsWindows() && name is "Rich Text Format" or "Csv"
            ? CodePagesEncodingProvider.Instance.GetEncoding(0) ?? Encoding.UTF8
            : Encoding.UTF8;

    internal static string Decode(string name, byte[] bytes) => EncodingFor(name).GetString(bytes).TrimEnd('\0');

    internal static string Canonical(string name) => name switch
    {
        "Text" or "System.String" => "UnicodeText",
        "FileNameW" or "FileName" => "FileDrop",
        "System.Drawing.Bitmap" => "Bitmap",
        _ => name
    };

    internal static string NativeName(string format) => (format, OperatingSystem.IsMacOS(), OperatingSystem.IsWindows()) switch
    {
        (_, _, true) => format,
        ("Rich Text Format", true, _) => "public.rtf",
        ("HTML Format", true, _) => "public.html",
        ("Csv", true, _) => "public.comma-separated-values-text",
        ("WaveAudio", true, _) => "com.microsoft.waveform-audio",
        ("Rich Text Format", _, _) => "text/rtf",
        ("HTML Format", _, _) => "text/html",
        ("Csv", _, _) => "text/csv",
        ("WaveAudio", _, _) => "audio/wav",
        _ => format
    };

    internal static string? ManagedName(DataFormat format)
    {
        if (format == DataFormat.Text) return "UnicodeText";
        if (format == DataFormat.Bitmap) return "Bitmap";
        if (format == DataFormat.File) return "FileDrop";
        if (format.Kind != DataFormatKind.Platform) return null;
        return format.Identifier.Split(';', 2)[0] switch
        {
            "text/rtf" or "application/rtf" or "public.rtf" => "Rich Text Format",
            "text/html" or "public.html" => "HTML Format",
            "text/csv" or "public.comma-separated-values-text" => "Csv",
            "audio/wav" or "audio/x-wav" or "com.microsoft.waveform-audio" => "WaveAudio",
            _ => format.Identifier
        };
    }
}
