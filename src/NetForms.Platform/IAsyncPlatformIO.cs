using System;
using System.IO;
using System.Threading.Tasks;

namespace NetForms.Platform;

/// <summary>A picked file is a capability, not a local path (Android content URIs, browser files).</summary>
public interface IPlatformFile : IDisposable
{
    string Name { get; }
    Task<Stream> OpenReadAsync();
    Task<Stream> OpenWriteAsync();
}

public interface IAsyncPlatformIO
{
    Task<IPlatformFile?> OpenFileAsync(IPlatformWindow? owner, FileDialogOptions options);
    Task<IPlatformFile?> SaveFileAsync(IPlatformWindow? owner, FileDialogOptions options);
    Task<string?> GetClipboardTextAsync();
    Task SetClipboardTextAsync(string text);
}
