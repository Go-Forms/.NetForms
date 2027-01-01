using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NetForms.Platform;
using System.Text;

namespace System.Windows.Forms;

/// <summary>System clipboard with optional multi-format support from the active platform.</summary>
public static class Clipboard
{
    private const int DefaultRetries = 10;
    private const int DefaultDelay = 100;

    // Legacy hosts can only exchange plain text. Keep their extra formats
    // scoped to that particular host and invalidate them on replacement.
    private static readonly ConditionalWeakTable<IPlatform, Fallback> s_fallback = new();
    private sealed record Fallback(string Text, IDataObject Data);

    public static void SetText(string text) => SetText(text, TextDataFormat.UnicodeText);

    public static void SetText(string text, TextDataFormat format)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        SetDataObject(new DataObject(TextFormat(format), text), true);
    }

    private static string TextFormat(TextDataFormat format)
    {
        if (!Enum.IsDefined(format)) throw new InvalidEnumArgumentException(nameof(format), (int)format, typeof(TextDataFormat));
        return DataObject.ConvertToDataFormats(format);
    }

    public static string GetText() => GetText(TextDataFormat.UnicodeText);

    public static string GetText(TextDataFormat format)
    {
        string name = TextFormat(format);
        var value = GetData(name);
        if (value is MemoryStream stream) value = DataObject.Decode(name, stream.ToArray());
        return value as string ?? string.Empty;
    }

    public static bool ContainsText() => ContainsText(TextDataFormat.UnicodeText);

    public static bool ContainsText(TextDataFormat format) => ContainsData(TextFormat(format));

    // Keyboard commands in a browser or an Android view cannot enter a
    // nested message loop. Start the request in the original input event.
    internal static bool TryAsyncText(string? write, Action<string?>? completed = null)
    {
        var host = Application.Platform;
        if (host.SupportsNestedMessageLoops || host is not IAsyncPlatformIO io) return false;
        _ = TransferAsync();
        return true;

        async Task TransferAsync()
        {
            string? read = null;
            try
            {
                if (write == null) read = await io.GetClipboardTextAsync();
                else await io.SetClipboardTextAsync(write);
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                // Denying clipboard access must not delete the cut selection.
                System.Diagnostics.Trace.TraceWarning("Clipboard operation failed ({0}).", ex.GetType().Name);
                return;
            }

            if (completed == null) return;
            void Finish()
            {
                if (ReferenceEquals(host, Application.PlatformIfCreated)) Application.Dispatch(() => completed(read));
            }
            if (host.IsUIThread) Finish();
            else host.Post(Finish);
        }
    }

    internal static void CopyTextFromControl(string text)
    {
        if (text.Length != 0 && !TryAsyncText(text)) SetText(text);
    }

    public static void Clear()
    {
        var platform = Application.Platform;
        s_fallback.Remove(platform);
        if (platform.Clipboard is { } clipboard) Retry(() => clipboard.Write(null, false), DefaultRetries, DefaultDelay);
        else platform.SetClipboardText(string.Empty);
    }

    public static void SetDataObject(object data) => SetDataObject(data, false);

    public static void SetDataObject(object data, bool copy) => SetDataObject(data, copy, DefaultRetries, DefaultDelay);

    public static void SetDataObject(object data, bool copy, int retryTimes, int retryDelay)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(retryTimes);
        ArgumentOutOfRangeException.ThrowIfNegative(retryDelay);
        var platform = Application.Platform;
        var source = data as DataObject ?? new DataObject(data);
        s_fallback.Remove(platform);
        if (platform.Clipboard is { } clipboard)
        {
            var transfer = new PlatformClipboardData
            {
                Source = source,
                Formats = source.GetFormats(),
                GetValue = name => Export(source, name)
            };
            Retry(() => clipboard.Write(transfer, copy), retryTimes, retryDelay);
        }
        else
        {
            var text = source.GetData(DataFormats.UnicodeText) as string ?? string.Empty;
            platform.SetClipboardText(text);
            s_fallback.AddOrUpdate(platform, new Fallback(text, source));
        }
    }

    private static object? Export(DataObject source, string format)
    {
        var value = source.GetData(format);
        return value switch
        {
            string or string[] or byte[] => value,
            DataObject.JsonData json => json.Json,
            System.Drawing.Image or Stream => DataObject.Encode(format, value),
            _ => null
        };
    }

    private static void Retry(Action operation, int retries, int delay)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { operation(); return; }
            catch (ExternalException ex) when (attempt < retries && (ex.HResult & 0xFFFFFFF0u) == 0x800401D0u)
            {
                // CLIPBRD_E_CANT_OPEN through CLIPBRD_E_BAD_DATA. An unrelated
                // failure must not block the UI for the whole retry interval.
                if (delay > 0) Thread.Sleep(delay);
            }
        }
    }

    public static IDataObject? GetDataObject() => Read(null, false);

    private static IDataObject? Read(string? format, bool formatsOnly)
    {
        var platform = Application.Platform;
        if (platform.Clipboard is { } clipboard)
        {
            PlatformClipboardData? transfer = null;
            Retry(() => transfer = clipboard.Read(format, formatsOnly), DefaultRetries, DefaultDelay);
            if (transfer == null) return null;
            if (transfer.Source is IDataObject original) return original;
            if (transfer.Source is System.Runtime.InteropServices.ComTypes.IDataObject native) return new DataObject(native);

            var result = new DataObject();
            foreach (var name in transfer.Formats)
            {
                var value = formatsOnly ? null : transfer.GetValue?.Invoke(name);
                if (value is byte[] bytes) value = DataObject.Decode(name, bytes);
                if (formatsOnly || value != null) result.SetData(name, value);
            }
            return result;
        }

        string? text = platform.GetClipboardText();
        if (s_fallback.TryGetValue(platform, out var item))
        {
            if ((text ?? string.Empty) == item.Text) return item.Data;
            s_fallback.Remove(platform);
        }
        return string.IsNullOrEmpty(text) ? null : new DataObject(DataFormats.UnicodeText, text);
    }

    public static void SetData(string format, object data) => SetDataObject(new DataObject(format, data), true);

    public static object? GetData(string format) => Read(format, false)?.GetData(format);

    public static bool ContainsData(string format) => Read(format, true)?.GetDataPresent(format) == true;

    public static void SetImage(System.Drawing.Image image)
    {
        ArgumentNullException.ThrowIfNull(image);
        SetData(DataFormats.Bitmap, image);
    }

    public static System.Drawing.Image? GetImage() => GetData(DataFormats.Bitmap) as System.Drawing.Image;

    public static bool ContainsImage() => ContainsData(DataFormats.Bitmap);

    public static void SetFileDropList(System.Collections.Specialized.StringCollection filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        var paths = new string[filePaths.Count];
        filePaths.CopyTo(paths, 0);
        SetData(DataFormats.FileDrop, paths);
    }

    public static System.Collections.Specialized.StringCollection GetFileDropList()
    {
        var result = new System.Collections.Specialized.StringCollection();
        if (GetData(DataFormats.FileDrop) is string[] paths) result.AddRange(paths);
        return result;
    }

    public static bool ContainsFileDropList() => ContainsData(DataFormats.FileDrop);

    public static void SetAudio(byte[] audioBytes) => SetAudio(new System.IO.MemoryStream(audioBytes ?? throw new ArgumentNullException(nameof(audioBytes))));

    public static void SetAudio(System.IO.Stream audioStream) => SetData(DataFormats.WaveAudio, audioStream ?? throw new ArgumentNullException(nameof(audioStream)));

    public static System.IO.Stream? GetAudioStream() => GetData(DataFormats.WaveAudio) as System.IO.Stream;

    public static bool ContainsAudio() => ContainsData(DataFormats.WaveAudio);

    // --- typed access (.NET 9+) ---------------------------------------------------------------------

    public static void SetDataAsJson<T>(string format, T data)
    {
        var dataObject = new DataObject();
        dataObject.SetDataAsJson(format, data);
        SetDataObject(dataObject, true);
    }

    public static bool TryGetData<T>([System.Diagnostics.CodeAnalysis.NotNullWhen(true), System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T data) =>
        TryGetData(typeof(T).FullName!, out data);

    public static bool TryGetData<T>(string format, [System.Diagnostics.CodeAnalysis.NotNullWhen(true), System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T data)
    {
        data = default;
        var dataObject = Read(format, false);
        if (dataObject == null) return false;
        return (dataObject as ITypedDataObject ?? new DataObject(dataObject)).TryGetData(format, out data);
    }

    public static bool TryGetData<T>(string format, Func<System.Reflection.Metadata.TypeName, Type?> resolver,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true), System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T data)
    {
        data = default;
        var dataObject = Read(format, false);
        if (dataObject == null) return false;
        return (dataObject as ITypedDataObject ?? new DataObject(dataObject)).TryGetData(format, resolver, autoConvert: true, out data);
    }
}

public enum TextDataFormat
{
    Text = 0,
    UnicodeText = 1,
    Rtf = 2,
    Html = 3,
    CommaSeparatedValue = 4,
}

public static class DataFormats
{
    public static readonly string Text = "Text";
    public static readonly string UnicodeText = "UnicodeText";
    public static readonly string StringFormat = "System.String";
    public static readonly string Rtf = "Rich Text Format";
    public static readonly string Html = "HTML Format";
    public static readonly string FileDrop = "FileDrop";
    public static readonly string Bitmap = "Bitmap";
    public static readonly string WaveAudio = "WaveAudio";
    public static readonly string CommaSeparatedValue = "Csv";
    public static readonly string Dib = "DeviceIndependentBitmap";
    public static readonly string Dif = "DataInterchangeFormat";
    public static readonly string EnhancedMetafile = "EnhancedMetafile";
    public static readonly string Locale = "Locale";
    public static readonly string MetafilePict = "MetaFilePict";
    public static readonly string OemText = "OEMText";
    public static readonly string Palette = "Palette";
    public static readonly string PenData = "PenData";
    public static readonly string Riff = "RiffAudio";
    public static readonly string Serializable = "PersistentObject";
    public static readonly string SymbolicLink = "SymbolicLink";
    public static readonly string Tiff = "TaggedImageFileFormat";

    /// <summary>A clipboard format: its name and its id - the Win32 CF_* number, or one registered from 0xC000 on.</summary>
    public class Format
    {
        public Format(string name, int id)
        {
            Name = name;
            Id = id;
        }

        public string Name { get; }

        public int Id { get; }
    }

    private static readonly object s_lock = new();
    private static readonly System.Collections.Generic.List<Format> s_formats = new()
    {
        new(Text, 1), new(Bitmap, 2), new(MetafilePict, 3), new(SymbolicLink, 4), new(Dif, 5), new(Tiff, 6), new(OemText, 7),
        new(Dib, 8), new(Palette, 9), new(PenData, 10), new(Riff, 11), new(WaveAudio, 12), new(UnicodeText, 13),
        new(EnhancedMetafile, 14), new(FileDrop, 15), new(Locale, 16),
    };
    private static int s_nextId = 0xC000;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegisterClipboardFormatW(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClipboardFormatNameW(int format, StringBuilder name, int capacity);

    /// <summary>The format named <paramref name="format"/> (case-insensitive, as RegisterClipboardFormat), registering it if new.</summary>
    public static Format GetFormat(string format)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        lock (s_lock)
        {
            foreach (var f in s_formats) if (string.Equals(f.Name, format, StringComparison.OrdinalIgnoreCase)) return f;
            int id = OperatingSystem.IsWindows() ? RegisterClipboardFormatW(format) : 0;
            if (id == 0) id = s_nextId++;
            var added = new Format(format, id);
            s_formats.Add(added);
            return added;
        }
    }

    /// <summary>The format with id <paramref name="id"/>; an unknown id gets a "Format{id}" entry, as WinForms does.</summary>
    public static Format GetFormat(int id)
    {
        lock (s_lock)
        {
            foreach (var f in s_formats) if (f.Id == (id & 0xFFFF)) return f;
            var name = new StringBuilder(256);
            if (OperatingSystem.IsWindows()) GetClipboardFormatNameW(id & 0xFFFF, name, name.Capacity);
            var added = new Format(name.Length != 0 ? name.ToString() : "Format" + id, id & 0xFFFF);
            s_formats.Add(added);
            return added;
        }
    }
}
