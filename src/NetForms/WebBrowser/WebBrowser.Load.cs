using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace System.Windows.Forms;

public partial class WebBrowser
{
    private readonly CookieContainer _cookies = new();
    // Cookie state belongs to this browser, not to all controls sharing a connection pool.
    private static readonly Lazy<HttpClient> s_client = new(() => OperatingSystem.IsBrowser()
        ? new HttpClient()
        : new HttpClient(new HttpClientHandler
        {
            UseCookies = false, AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
        }));

    internal string GetCookies(Uri url)
    {
        if (url.Scheme is not ("http" or "https")) return string.Empty;
        return string.Join("; ", _cookies.GetCookies(url).Cast<Cookie>().Where(c => !c.HttpOnly)
            .Select(c => c.Name + "=" + c.Value));
    }

    internal void SetCookie(Uri url, string value)
    {
        if (url.Scheme is "http" or "https") _cookies.SetCookies(url, value);
    }

    private async Task LoadAsync(int id, Uri url, byte[]? postData, string? headers, HtmlWindow? frame, bool replace,
        CancellationToken token)
    {
        Visit? result;
        try
        {
            result = url.Scheme switch
            {
                "data" => ReadInline(url),
                "file" when !OperatingSystem.IsBrowser() => await ReadFileAsync(id, url, token).ConfigureAwait(false),
                "http" or "https" => await ReadHttpAsync(id, url, postData, headers, token).ConfigureAwait(false),
                _ => throw new NotSupportedException($"Unsupported document scheme '{url.Scheme}'.")
            };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Application.Post(() =>
            {
                if (!IsCurrent(id)) return;
                _request?.Dispose();
                _request = null;
                IsBusy = false;
                ReadyState = Document == null ? WebBrowserReadyState.Uninitialized : WebBrowserReadyState.Complete;
                SetStatus(ex.Message);
                _window?.ReportError(ex.Message, url);
                if (IsCurrent(id)) OnProgressChanged(new WebBrowserProgressChangedEventArgs(-1, 0));
            });
            return;
        }

        Application.Post(() =>
        {
            if (!IsCurrent(id)) return;
            if (result == null)
            {
                Stop();
                OnFileDownload(EventArgs.Empty);
            }
            else CompleteVisit(id, result, frame, null, replace);
        });
    }

    private static Visit ReadInline(Uri url)
    {
        string data = url.OriginalString;
        int split = data.IndexOf(',');
        if (split < 5) throw new FormatException("Invalid data URI.");
        var metadata = data[5..split].Split(';');
        string body = Uri.UnescapeDataString(data[(split + 1)..]);
        string type = metadata[0].Length == 0 ? "text/plain" : metadata[0].ToLowerInvariant();
        if (metadata.Contains("base64", StringComparer.OrdinalIgnoreCase))
        {
            string? charset = metadata.FirstOrDefault(m => m.StartsWith("charset=", StringComparison.OrdinalIgnoreCase));
            body = Decode(Convert.FromBase64String(body), charset?[8..], out _);
        }
        return new Visit(url, AsHtml(body, type), "utf-8", type);
    }

    private static string AsHtml(string text, string type) => type switch
    {
        "text/html" or "application/xhtml+xml" => text,
        _ => "<pre>" + WebUtility.HtmlEncode(text) + "</pre>"
    };

    private static string Decode(byte[] data, string? charset, out string encoding)
    {
        Encoding codec = Encoding.UTF8;
        if (!string.IsNullOrWhiteSpace(charset))
        {
            try { codec = HtmlDocument.TextEncoding(charset.Trim(' ', '"', '\'')); }
            catch (Exception ex) when (ex is NotSupportedException or ArgumentException) { }
        }
        using var buffer = new MemoryStream(data, writable: false);
        using var reader = new StreamReader(buffer, codec, detectEncodingFromByteOrderMarks: true);
        string text = reader.ReadToEnd();
        encoding = reader.CurrentEncoding.WebName;
        return text;
    }

    private async Task<Visit> ReadFileAsync(int id, Uri url, CancellationToken token)
    {
        await using var file = new FileStream(url.LocalPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            16384, FileOptions.Asynchronous | FileOptions.SequentialScan);
        string type = Path.GetExtension(url.LocalPath).ToLowerInvariant() switch
        {
            ".txt" or ".log" or ".json" or ".csv" or ".xml" => "text/plain",
            _ => "text/html"
        };
        return await ReadVisitAsync(id, url, file, file.Length, type, null, token).ConfigureAwait(false);
    }

    private async Task<Visit?> ReadHttpAsync(int id, Uri url, byte[]? data, string? headers, CancellationToken token)
    {
        for (int redirects = 0; redirects < 12; redirects++)
        {
            using var request = new HttpRequestMessage(data == null ? HttpMethod.Get : HttpMethod.Post, url);
            if (data != null)
            {
                request.Content = new ByteArrayContent(data);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");
            }
            if (!string.IsNullOrEmpty(headers))
            {
                foreach (string line in headers.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    int split = line.IndexOf(':');
                    if (split < 1) continue;
                    string key = line[..split].Trim(), value = line[(split + 1)..].Trim();
                    if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) && request.Content != null)
                        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(value);
                    else request.Headers.Add(key, value);
                }
            }

            if (!OperatingSystem.IsBrowser() && _cookies.GetCookieHeader(url) is { Length: > 0 } cookies)
                request.Headers.Add("Cookie", cookies);

            using var response = await s_client.Value.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
            if (response.Headers.TryGetValues("Set-Cookie", out var set))
                foreach (string cookie in set)
                {
                    try { SetCookie(url, cookie); }
                    catch (CookieException) { }
                }
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location)
            {
                var next = new Uri(url, location);
                if (next.Scheme is not ("http" or "https")) throw new HttpRequestException("Unsupported redirect.");
                if (next.GetLeftPart(UriPartial.Authority) != url.GetLeftPart(UriPartial.Authority)) headers = null;
                if ((int)response.StatusCode is 301 or 302 or 303) data = null;
                url = next;
                continue;
            }

            var info = response.Content.Headers;
            string mime = info.ContentType?.MediaType?.ToLowerInvariant() ?? "text/html";
            if (info.ContentDisposition?.DispositionType == "attachment" ||
                !mime.StartsWith("text/", StringComparison.Ordinal) &&
                mime is not ("application/xml" or "application/json" or "application/xhtml+xml")) return null;
            using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            return await ReadVisitAsync(id, response.RequestMessage?.RequestUri ?? url, stream, info.ContentLength,
                mime, info.ContentType?.CharSet, token).ConfigureAwait(false);
        }
        throw new HttpRequestException("Too many redirects.");
    }

    private async Task<Visit> ReadVisitAsync(int id, Uri url, Stream input, long? size, string mime, string? charset,
        CancellationToken token)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[32768];
        while (true)
        {
            int read = await input.ReadAsync(chunk.AsMemory(), token).ConfigureAwait(false);
            if (read == 0) break;
            buffer.Write(chunk, 0, read);
            long count = buffer.Length;
            Application.Post(() =>
            {
                if (IsCurrent(id) && IsBusy) OnProgressChanged(new(count, size ?? -1));
            });
        }
        token.ThrowIfCancellationRequested();
        string text = Decode(buffer.ToArray(), charset, out var encoding);
        return new Visit(url, AsHtml(text, mime), encoding, mime);
    }
}
