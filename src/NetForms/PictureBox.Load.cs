using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace System.Windows.Forms;

public partial class PictureBox
{
    private static readonly Lazy<HttpClient> s_client = new(() => new HttpClient());
    private static readonly Lazy<Image> s_initial = new(() => CreatePlaceholder(false));
    private static readonly Lazy<Image> s_error = new(() => CreatePlaceholder(true));
    private Image? _initialImage;
    private Image? _errorImage;
    private bool _initialChanged;
    private bool _errorChanged;
    private string? _imageLocation;
    private bool _initializing;
    private bool _loadOnPaint;
    private bool _fromLocation;
    private bool _placeholder;
    private CancellationTokenSource? _activeLoad;

    [Category("Asynchronous")]
    [Description("Occurs after an image has loaded, failed or been cancelled.")]
    public event AsyncCompletedEventHandler? LoadCompleted;

    [Category("Asynchronous")]
    [Description("Reports the proportion of image data read.")]
    public event ProgressChangedEventHandler? LoadProgressChanged;

    protected virtual void OnLoadCompleted(AsyncCompletedEventArgs e) => LoadCompleted?.Invoke(this, e);
    protected virtual void OnLoadProgressChanged(ProgressChangedEventArgs e) => LoadProgressChanged?.Invoke(this, e);

    private static Image CreatePlaceholder(bool error)
    {
        var bitmap = new Bitmap(16, 16);
        using var graphics = Graphics.FromImage(bitmap);
        using var border = new Pen(SystemColors.ControlDark);
        graphics.DrawRectangle(border, 0, 0, 15, 15);
        using var pen = new Pen(error ? Color.Firebrick : SystemColors.Highlight, 2);
        if (error)
        {
            graphics.DrawLine(pen, 4, 4, 11, 11);
            graphics.DrawLine(pen, 4, 11, 11, 4);
        }
        else
        {
            graphics.DrawLine(pen, 3, 11, 7, 6);
            graphics.DrawLine(pen, 7, 6, 12, 11);
        }
        return bitmap;
    }

    private void InstallImage(Image? image, bool fromLocation, bool placeholder = false)
    {
        _image = image;
        UpdateAnimation();
        _fromLocation = fromLocation;
        _placeholder = placeholder;
        if (!placeholder && _sizeMode == PictureBoxSizeMode.AutoSize) AdjustToImage();
        Invalidate();
    }

    private void SetLocation(string? value, bool explicitLoad)
    {
        AbandonLoad();
        _imageLocation = value;
        _loadOnPaint = !string.IsNullOrEmpty(value) && !explicitLoad;
        if (string.IsNullOrEmpty(value) && _fromLocation) InstallImage(null, false);
        if (_loadOnPaint && WaitOnLoad && !_initializing) Load();
        else Invalidate();
    }

    private void AbandonLoad()
    {
        var source = Interlocked.Exchange(ref _activeLoad, null);
        CancelLoad(source);
    }

    private static void CancelLoad(CancellationTokenSource? source)
    {
        // An external host can finish the request on its dispatcher during cancellation.
        try { source?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private string RequiredLocation() => string.IsNullOrEmpty(_imageLocation)
        ? throw new InvalidOperationException("Set ImageLocation before loading an image.")
        : _imageLocation;

    private static Uri? ResolveLocation(string location)
    {
        if (!Uri.TryCreate(location, UriKind.Absolute, out var uri)) return null;
        if (uri.IsFile || uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) return uri;
        throw new NotSupportedException($"Unsupported image URI scheme '{uri.Scheme}'.");
    }

    private IFileReaderService? SourceReader(string location) =>
        !Path.IsPathRooted(location) && !Uri.TryCreate(location, UriKind.Absolute, out _)
            ? GetService(typeof(IFileReaderService)) as IFileReaderService : null;

    public void Load(string url)
    {
        SetLocation(url, explicitLoad: true);
        Load();
    }

    public void Load()
    {
        string location = RequiredLocation();
        AbandonLoad();
        _loadOnPaint = false;
        var uri = ResolveLocation(location);
        Image image;
        if (uri == null && SourceReader(location) is { } reader)
        {
            using var stream = reader.OpenFileFromSource(location);
            image = Image.FromStream(stream);
        }
        else if (uri == null || uri.IsFile) image = Image.FromFile(uri?.LocalPath ?? location);
        else
        {
            if (OperatingSystem.IsBrowser()) throw new PlatformNotSupportedException("Use LoadAsync for remote images in a browser.");
            using var stream = new MemoryStream(s_client.Value.GetByteArrayAsync(uri).GetAwaiter().GetResult(), writable: false);
            image = Image.FromStream(stream);
        }
        InstallImage(image, true);
    }

    public void LoadAsync(string url)
    {
        SetLocation(url, explicitLoad: true);
        LoadAsync();
    }

    public void LoadAsync()
    {
        string location = RequiredLocation();
        if (_activeLoad != null) return;
        _loadOnPaint = false;
        var source = new CancellationTokenSource();
        _activeLoad = source;
        if (_image == null || _placeholder) InstallImage(InitialImage, true, placeholder: true);
        _ = LoadImageAsync(location, source);
    }

    public void CancelAsync() => CancelLoad(Volatile.Read(ref _activeLoad));

    private async Task LoadImageAsync(string location, CancellationTokenSource source)
    {
        Image? result = null;
        Exception? error = null;
        try
        {
            var reader = SourceReader(location);
            // Complete asynchronously even for a tiny local file. Awaited I/O also works
            // in the single-threaded browser host, without a nested message loop.
            await Task.Yield();
            var token = source.Token;
            token.ThrowIfCancellationRequested();
            var uri = ResolveLocation(location);
            if (reader != null)
            {
                using var input = reader.OpenFileFromSource(location);
                result = await ReadImageAsync(input, input.CanSeek ? input.Length - input.Position : null, source).ConfigureAwait(false);
            }
            else if (uri == null || uri.IsFile)
            {
                string path = WindowsPath.ForReading(uri?.LocalPath ?? location);
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                result = await ReadImageAsync(file, file.Length, source).ConfigureAwait(false);
            }
            else
            {
                using var response = await s_client.Value.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                result = await ReadImageAsync(stream, response.Content.Headers.ContentLength, source).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception ex) when (!ex.IsCriticalException()) { error = ex; }

        Application.Post(() =>
        {
            // A newer location, a manually assigned image or disposal supersedes this request.
            bool current = ReferenceEquals(Interlocked.CompareExchange(ref _activeLoad, null, source), source);
            bool cancelled = source.IsCancellationRequested;
            source.Dispose();
            if (!current || IsDisposed || Disposing)
            {
                result?.Dispose();
                return;
            }

            if (cancelled) result?.Dispose();
            else if (error != null) InstallImage(ErrorImage, true, placeholder: true);
            else InstallImage(result, true);
            OnLoadCompleted(new AsyncCompletedEventArgs(cancelled ? null : error, cancelled, null));
        });
    }

    private async Task<Image> ReadImageAsync(Stream input, long? length, CancellationTokenSource source)
    {
        var token = source.Token;
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int previous = -1;
        void Progress(int percentage)
        {
            if (percentage <= previous) return;
            previous = percentage;
            Application.Post(() =>
            {
                if (ReferenceEquals(_activeLoad, source) && !token.IsCancellationRequested && !IsDisposed)
                    OnLoadProgressChanged(new ProgressChangedEventArgs(percentage, null));
            });
        }

        while (true)
        {
            int read = await input.ReadAsync(chunk.AsMemory(), token).ConfigureAwait(false);
            if (read == 0) break;
            buffer.Write(chunk, 0, read);
            if (length > 0) Progress((int)Math.Min(100, buffer.Length * 100 / length.Value));
        }
        Progress(100);
        token.ThrowIfCancellationRequested();
        buffer.Position = 0;
        return Image.FromStream(buffer);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopAnimation();
            AbandonLoad();
        }
        base.Dispose(disposing);
    }
}
