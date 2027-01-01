using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace System.Windows.Forms;

/// <summary>A portable HTML document viewer. It does not host Internet Explorer or run page scripts.</summary>
[DefaultEvent(nameof(DocumentCompleted))]
[DefaultProperty(nameof(Url))]
public partial class WebBrowser : WebBrowserBase
{
    protected class WebBrowserSite : WebBrowserSiteBase
    {
        private WebBrowser? _host;
        public WebBrowserSite(WebBrowser host) => _host = host ?? throw new ArgumentNullException(nameof(host));

        protected override void Dispose(bool disposing)
        {
            _host = null;
            base.Dispose(disposing);
        }
    }

    protected override WebBrowserSiteBase CreateWebBrowserSiteBase() => new WebBrowserSite(this);

    internal static readonly Uri Blank = new("about:blank");
    private sealed record Visit(Uri Address, string Markup, string Encoding, string ContentType);
    private readonly List<Visit> _history = new();
    private int _historyIndex = -1;
    private HtmlWindow? _window;
    private string _title = string.Empty, _status = string.Empty;
    private Uri? _url;
    private int _navigation;
    private CancellationTokenSource? _request;
    private bool _disposing;
    internal bool IsPreview { get; set; }
    internal HtmlWindow? Opener { get; private set; }

    public WebBrowser()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        InitializeView();
    }

    protected override Size DefaultSize => new(250, 250);

    [Category("Behavior")]
    [Description("Allows navigation away from the initial document.")]
    [DefaultValue(true)]
    public bool AllowNavigation { get; set; } = true;

    [Category("Behavior")]
    [Description("Allows links and documents to be dropped on the browser.")]
    [DefaultValue(true)]
    public bool AllowWebBrowserDrop { get; set; } = true;

    [Category("Behavior")]
    [Description("Suppresses script error dialogs.")]
    [DefaultValue(false)]
    public bool ScriptErrorsSuppressed { get; set; }

    [Category("Behavior")]
    [Description("Enables the browser's standard keyboard shortcuts.")]
    [DefaultValue(true)]
    public bool WebBrowserShortcutsEnabled { get; set; } = true;

    [Category("Behavior")]
    [Description("Displays the browser's default context menu.")]
    [DefaultValue(true)]
    public bool IsWebBrowserContextMenuEnabled { get; set; } = true;

    [Category("Behavior")]
    [Description("Displays scroll bars when the document is larger than the control.")]
    [DefaultValue(true)]
    public bool ScrollBarsEnabled
    {
        get;
        set
        {
            if (value == field) return;
            field = value;
            InvalidateDocument();
        }
    } = true;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? ObjectForScripting { get; set; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Padding Padding { get => base.Padding; set => base.Padding = value; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanGoBack => _historyIndex > 0;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanGoForward => _historyIndex >= 0 && _historyIndex < _history.Count - 1;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public HtmlDocument? Document => _window?.Document;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Stream? DocumentStream
    {
        get
        {
            if (Document is not { } document) return null;
            var codec = HtmlDocument.TextEncoding(document.Encoding);
            string html = document.Markup;
            int prefix = codec.Preamble.Length;
            var buffer = new byte[prefix + codec.GetByteCount(html)];
            codec.Preamble.CopyTo(buffer);
            codec.GetBytes(html.AsSpan(), buffer.AsSpan(prefix));
            return new MemoryStream(buffer, false);
        }
        set
        {
            if (value == null) { DocumentText = string.Empty; return; }
            using var reader = new StreamReader(value, Encoding.UTF8, true, leaveOpen: true);
            string text = reader.ReadToEnd();
            NavigateCore(Blank, visit: new Visit(Blank, text, reader.CurrentEncoding.WebName, "text/html"));
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string DocumentText
    {
        get => Document?.Markup ?? string.Empty;
        set => NavigateCore(Blank, visit: new Visit(Blank, value ?? string.Empty, "utf-8", "text/html"));
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string DocumentTitle => _title;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string DocumentType { get; private set; } = string.Empty;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public WebBrowserEncryptionLevel EncryptionLevel { get; private set; } = WebBrowserEncryptionLevel.Unknown;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsBusy { get; private set; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsOffline => false;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public WebBrowserReadyState ReadyState { get; private set; } = WebBrowserReadyState.Uninitialized;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual string StatusText => _status;

    [Category("Behavior")]
    [Description("The location of the document displayed by the browser.")]
    [DefaultValue(null)]
    public Uri? Url
    {
        get => _url;
        set
        {
            if (value?.IsAbsoluteUri == false) throw new ArgumentException("An absolute URI is required.", nameof(value));
            if (IsPreview || DesignMode) { _url = value; Invalidate(); }
            else Navigate(value ?? Blank);
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Version Version => typeof(AngleSharp.Html.Parser.HtmlParser).Assembly.GetName().Version!;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override bool Focused => base.Focused || _input?.Focused == true;

    internal int HistoryLength => _history.Count;
    internal IReadOnlyList<Uri> HistoryAddresses => _history.Select(v => v.Address).ToArray();

    internal void SetStatus(string? value)
    {
        value ??= string.Empty;
        if (_status == value) return;
        _status = value;
        OnStatusTextChanged(EventArgs.Empty);
    }

    internal void DocumentChanged()
    {
        InvalidateDocument();
        string title = Document?.Title ?? string.Empty;
        if (_title == title) return;
        _title = title;
        OnDocumentTitleChanged(EventArgs.Empty);
    }

    public bool GoBack() => GoRelative(-1);
    public bool GoForward() => GoRelative(1);
    public void GoHome()
    {
        if (_history.Count == 0) Navigate(Blank);
        else GoRelative(-_historyIndex);
    }
    public void GoSearch() => Navigate("https://www.bing.com/");

    internal bool GoRelative(int delta)
    {
        long index = (long)_historyIndex + delta;
        if (index < 0 || index >= _history.Count) return false;
        var visit = _history[(int)index];
        return NavigateCore(visit.Address, visit: visit, position: (int)index);
    }

    private static Uri ParseAddress(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Blank;
        if (Uri.TryCreate(text, UriKind.Absolute, out var address)) return address;
        return new Uri("https://" + text);
    }

    public void Navigate(Uri url) => NavigateCore(url);
    public void Navigate(string urlString) => Navigate(ParseAddress(urlString));
    public void Navigate(Uri url, string? targetFrameName) => NavigateCore(url, targetFrameName);
    public void Navigate(string urlString, string? targetFrameName) => Navigate(ParseAddress(urlString), targetFrameName);
    public void Navigate(Uri url, bool newWindow) => NavigateCore(url, newWindow ? "_blank" : null);
    public void Navigate(string urlString, bool newWindow) => Navigate(ParseAddress(urlString), newWindow);
    public void Navigate(Uri url, string? targetFrameName, byte[]? postData, string? additionalHeaders) =>
        NavigateCore(url, targetFrameName, postData, additionalHeaders);
    public void Navigate(string urlString, string? targetFrameName, byte[]? postData, string? additionalHeaders) =>
        Navigate(ParseAddress(urlString), targetFrameName, postData, additionalHeaders);

    internal void Follow(HtmlDocument origin, Uri destination, string target, byte[]? postData = null)
    {
        if (origin != Document || !AllowNavigation || destination.IsFile && !origin.Url.IsFile) return;
        if (destination.Scheme is not ("file" or "http" or "https" or "about" or "data")) return;
        NavigateCore(destination, target, postData);
    }

    internal HtmlWindow? OpenTarget(Uri url, string? target, bool replace, string? options)
    {
        if (!string.Equals(target, "_blank", StringComparison.OrdinalIgnoreCase))
        {
            NavigateCore(url, target, replace: replace);
            return string.IsNullOrEmpty(target) ? _window : _window?.Frames[target] ?? _window;
        }
        return NewBrowserWindow(url, options, null, null);
    }

    private HtmlWindow? NewBrowserWindow(Uri url, string? options, byte[]? data, string? headers)
    {
        if (IsPreview || DesignMode || _disposing) return null;
        var args = new CancelEventArgs();
        OnNewWindow(args);
        if (args.Cancel) return null;
        var host = new Form { ClientSize = new Size(800, 600), Text = url.ToString() };
        if (options != null)
            foreach (string pair in options.Split(','))
            {
                string[] parts = pair.Split('=', 2);
                if (parts.Length != 2 || !int.TryParse(parts[1], out int extent)) continue;
                if (parts[0].Trim() == "width") host.Width = Math.Clamp(extent, 100, 8192);
                if (parts[0].Trim() == "height") host.Height = Math.Clamp(extent, 100, 8192);
            }
        var viewer = new WebBrowser { Opener = _window, Dock = DockStyle.Fill };
        host.Controls.Add(viewer);
        viewer.DocumentTitleChanged += (_, _) => host.Text = viewer.DocumentTitle;
        viewer.OpenBlankDocument(false);
        host.Show(FindForm());
        viewer.NavigateCore(url, postData: data, additionalHeaders: headers, replace: true);
        return viewer._window;
    }

    internal void CloseWindow()
    {
        if (Opener != null) FindForm()?.Close();
        else Navigate(Blank);
    }

    internal HtmlDocument OpenBlankDocument(bool replace)
    {
        AbortRequest();
        var visit = new Visit(Blank, string.Empty, "utf-8", "text/html");
        CompleteVisit(++_navigation, visit, null, null, replace);
        return Document!;
    }

    private bool NavigateCore(Uri url, string? target = null, byte[]? postData = null,
        string? additionalHeaders = null, Visit? visit = null, int? position = null, bool replace = false)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!url.IsAbsoluteUri) throw new ArgumentException("An absolute URI is required.", nameof(url));
        if (_disposing || IsDisposed) return false;
        target ??= string.Empty;
        if ((IsPreview || DesignMode) && visit == null) { _url = url; Invalidate(); return false; }
        if (Document != null && !AllowNavigation && (visit == null || position.HasValue)) return false;
        if (string.Equals(target, "_blank", StringComparison.OrdinalIgnoreCase))
            return NewBrowserWindow(url, null, postData, additionalHeaders) != null;

        var frame = target.Length == 0 || target.StartsWith('_') ? null : _window?.Frames[target];
        int before = _navigation;
        var args = new WebBrowserNavigatingEventArgs(url, target);
        OnNavigating(args);
        if (args.Cancel || _navigation != before || IsDisposed) return false;
        bool anchor = frame == null && visit == null && postData == null && _url != null && Document != null &&
            url.Fragment.Length != 0 && url.GetLeftPart(UriPartial.Query) == _url.GetLeftPart(UriPartial.Query);
        if (anchor) visit = new Visit(url, Document!.Markup, Document.Encoding, DocumentType);
        AbortRequest();
        int id = ++_navigation;
        IsBusy = true;
        ReadyState = WebBrowserReadyState.Loading;
        if (visit != null || url.Scheme == "about")
        {
            visit ??= new Visit(url, string.Empty, "utf-8", "text/html");
            // Queue completion on a running UI loop. Handlers attached later in the same
            // constructor can then observe DocumentCompleted, just as on Windows.
            Application.Post(() => CompleteVisit(id, visit, frame, position, replace, anchor));
        }
        else
        {
            var cancellation = _request = new CancellationTokenSource();
            _ = LoadAsync(id, url, postData, additionalHeaders, frame, replace, cancellation.Token);
        }
        return true;
    }

    private bool IsCurrent(int id) => id == _navigation && !_disposing && !IsDisposed;
    private void CompleteVisit(int id, Visit visit, HtmlWindow? frame, int? position, bool replace, bool anchor = false)
    {
        if (!IsCurrent(id)) return;
        _request?.Dispose();
        _request = null;
        bool back = CanGoBack, forward = CanGoForward;
        if (frame == null)
        {
            var next = anchor ? _window! : new HtmlWindow(this, visit.Address, visit.Markup, visit.Encoding);
            if (!anchor)
            {
                _window?.CloseDocument();
                if (!IsCurrent(id)) return;
                _window = next;
                ResetView();
            }
            else next.Document.SetAddress(visit.Address);

            _url = visit.Address;
            DocumentType = visit.ContentType;
            if (position.HasValue) _historyIndex = position.Value;
            else if (replace && _historyIndex >= 0) _history[_historyIndex] = visit;
            else
            {
                if (CanGoForward) _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
                _history.Add(visit);
                if (_history.Count > 100) _history.RemoveAt(0);
                _historyIndex = _history.Count - 1;
            }
        }
        else frame.LoadFrame(visit.Address, visit.Markup, visit.Encoding);
        ReadyState = WebBrowserReadyState.Loaded;
        OnNavigated(new WebBrowserNavigatedEventArgs(visit.Address));
        if (!IsCurrent(id)) return;
        if (back != CanGoBack) OnCanGoBackChanged(EventArgs.Empty);
        if (forward != CanGoForward) OnCanGoForwardChanged(EventArgs.Empty);
        if (!IsCurrent(id)) return;
        var security = visit.Address.Scheme == "http" ? WebBrowserEncryptionLevel.Insecure : WebBrowserEncryptionLevel.Unknown;
        if (EncryptionLevel != security) { EncryptionLevel = security; OnEncryptionLevelChanged(EventArgs.Empty); }
        if (!IsCurrent(id)) return;
        ReadyState = WebBrowserReadyState.Interactive;
        DocumentChanged();
        if (!IsCurrent(id)) return;
        if (frame == null && visit.Address.Fragment.Length > 1)
        {
            var name = Uri.UnescapeDataString(visit.Address.Fragment[1..]);
            (Document?.GetElementById(name) ?? Document?.All[name])?.ScrollIntoView(true);
        }
        ReadyState = WebBrowserReadyState.Complete;
        IsBusy = false;
        SetStatus(string.Empty);
        if (!IsCurrent(id)) return;
        if (frame == null && !anchor) _window?.DocumentLoaded();
        if (!IsCurrent(id)) return;
        OnProgressChanged(new WebBrowserProgressChangedEventArgs(-1, 0));
        if (IsCurrent(id)) OnDocumentCompleted(new WebBrowserDocumentCompletedEventArgs(visit.Address));
    }

    public override void Refresh() => Refresh(WebBrowserRefreshOption.Normal);
    public void Refresh(WebBrowserRefreshOption opt)
    {
        if (!Enum.IsDefined(opt)) throw new InvalidEnumArgumentException(nameof(opt), (int)opt, typeof(WebBrowserRefreshOption));
        if (_url == null || _historyIndex < 0) { base.Refresh(); return; }
        var visit = _history[_historyIndex];
        NavigateCore(_url, visit: _url.Scheme == "about" ? visit : null, replace: true);
    }

    private void AbortRequest()
    {
        var request = Interlocked.Exchange(ref _request, null);
        request?.Cancel();
        request?.Dispose();
    }

    public void Stop()
    {
        if (!IsBusy) return;
        _navigation++;
        AbortRequest();
        IsBusy = false;
        ReadyState = Document == null ? WebBrowserReadyState.Uninitialized : WebBrowserReadyState.Complete;
        Document?.Fire(new("stop", Document.Body));
        OnProgressChanged(new WebBrowserProgressChangedEventArgs(-1, 0));
        SetStatus(string.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposing)
        {
            _disposing = true;
            _navigation++;
            AbortRequest();
            _window?.CloseDocument();
            _window = null;
            _history.Clear();
            _historyIndex = -1;
            DisposeView();
        }
        base.Dispose(disposing);
    }
}
