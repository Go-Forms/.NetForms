using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using static NetForms.Platform.Avalonia.TransferFormats;

namespace NetForms.Platform.Avalonia;

/// <summary>Translate WinForms format names to the desktop's native pasteboard or MIME formats.</summary>
internal sealed class DesktopClipboard(IClipboard clipboard, Func<IStorageProvider?> storage) : IPlatformClipboard
{
    private static readonly ConditionalWeakTable<IAsyncDataTransfer, PlatformClipboardData> s_owned = new();

    public void Write(PlatformClipboardData? data, bool copy) => AvaloniaPlatform.WaitOnUIThread(WriteAsync(data, copy));

    public PlatformClipboardData? Read(string? format, bool formatsOnly) =>
        AvaloniaPlatform.WaitOnUIThread(ReadAsync(format, formatsOnly));

    private async Task WriteAsync(PlatformClipboardData? data, bool copy)
    {
        if (data == null)
        {
            await clipboard.ClearAsync();
            return;
        }

        DataTransfer transfer = await CreateTransferAsync(data, storage);
        s_owned.Add(transfer, data);
        await clipboard.SetDataAsync(transfer);
        // Clipboard takes ownership on success. A flush may release it immediately.
        if (copy) await clipboard.FlushAsync();
    }

    internal static async Task<DataTransfer> CreateTransferAsync(PlatformClipboardData data, Func<IStorageProvider?> storage)
    {
        var transfer = new DataTransfer();
        var item = new DataTransferItem();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            foreach (var name in data.Formats)
            {
                var format = Canonical(name);
                if (seen.Contains(format)) continue;
                var value = data.GetValue?.Invoke(name);
                if (value == null) continue;
                if (format == "UnicodeText" && value is string text) item.SetText(text);
                else if (format == "Bitmap" && value is byte[] pixels)
                {
                    using var stream = new MemoryStream(pixels, false);
                    item.SetBitmap(new Bitmap(stream));
                }
                else if (format == "FileDrop" && value is string[] files && storage() is { } provider)
                {
                    foreach (string path in files)
                    {
                        if (!Path.IsPathFullyQualified(path)) continue;
                        var uri = new Uri(path);
                        IStorageItem? file = await provider.TryGetFileFromPathAsync(uri);
                        file ??= await provider.TryGetFolderFromPathAsync(uri);
                        if (file != null) transfer.Add(DataTransferItem.CreateFile(file));
                    }
                }
                else if (value is string or byte[])
                {
                    item.Set(DataFormat.CreateBytesPlatformFormat(NativeName(format)), Encode(format, value));
                }
                else continue;
                seen.Add(format);
            }
            if (item.Formats.Count != 0) transfer.Add(item);
            return transfer;
        }
        catch
        {
            ((IDisposable)transfer).Dispose();
            throw;
        }
    }

    private async Task<PlatformClipboardData?> ReadAsync(string? requested, bool formatsOnly)
    {
        var owned = await clipboard.TryGetInProcessDataAsync();
        if (owned != null && s_owned.TryGetValue(owned, out var ours)) return ours;
        using var transfer = await clipboard.TryGetDataAsync();
        if (transfer == null) return null;
        return await ReadTransferAsync(transfer, requested, formatsOnly);
    }

    internal static async Task<PlatformClipboardData> ReadTransferAsync(IAsyncDataTransfer transfer, string? requested, bool formatsOnly)
    {
        var entries = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var format in transfer.Formats)
        {
            string? name = ManagedName(format);
            if (name == null || entries.ContainsKey(name) || requested != null && Canonical(requested) != name) continue;
            if (formatsOnly)
            {
                entries.Add(name, null);
                continue;
            }

            object? value;
            if (format == DataFormat.Text) value = await transfer.TryGetTextAsync();
            else if (format == DataFormat.File)
            {
                var paths = new List<string>();
                foreach (var file in await transfer.TryGetFilesAsync() ?? [])
                {
                    if (file.TryGetLocalPath() is { Length: > 0 } path) paths.Add(path);
                }
                value = paths.ToArray();
            }
            else if (format == DataFormat.Bitmap)
            {
                var bitmap = await transfer.TryGetBitmapAsync();
                if (bitmap == null) continue;
                using var buffer = new MemoryStream();
                bitmap.Save(buffer, PngBitmapEncoderOptions.Default);
                value = buffer.ToArray();
            }
            else
            {
                value = null;
                foreach (var item in transfer.GetItems(format))
                    if ((value = await item.TryGetRawAsync(format)) != null) break;
                if (value is byte[] bytes && name is "Rich Text Format" or "HTML Format" or "Csv")
                    value = Decode(name, bytes, format.Identifier);
            }
            if (value != null) entries.Add(name, value);
        }
        return new PlatformClipboardData { Formats = [.. entries.Keys], GetValue = name => entries.GetValueOrDefault(name) };
    }
}
