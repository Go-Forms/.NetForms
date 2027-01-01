using System;
using System.IO;
using System.Threading.Tasks;

namespace NetForms.Platform.Avalonia;

// A download never grants access to the user's files. It has no readable path or overwrite mode.
internal sealed class Download : IPlatformFile
{
    private Action<string, byte[]>? _send;
    public string Name { get; }

    public Download(FileDialogOptions options, Action<string, byte[]> send)
    {
        _send = send;
        var name = Path.GetFileName(options.FileName?.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(name) || name is "." or "..") name = "download";
        if (!Path.HasExtension(name) && options.GetDefaultExtension() is { Length: > 0 } ext &&
            !ext.Contains('/') && !ext.Contains('\\'))
            name = name.TrimEnd('.') + "." + ext.TrimStart('.');
        Name = name;
    }

    public Task<Stream> OpenReadAsync() => throw new NotSupportedException("Downloads are write-only.");
    public Task<Stream> OpenWriteAsync()
    {
        ObjectDisposedException.ThrowIf(_send == null, this);
        return Task.FromResult<Stream>(new DownloadStream(Name, _send));
    }

    public void Dispose() => _send = null;

    private sealed class DownloadStream(string name, Action<string, byte[]> send) : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            bool deliver = disposing && CanWrite;
            base.Dispose(disposing);
            if (deliver) send(name, ToArray());
        }
    }
}
