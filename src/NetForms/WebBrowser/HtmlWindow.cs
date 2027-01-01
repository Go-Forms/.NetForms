using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using AngleSharp.Dom;

namespace System.Windows.Forms;

public sealed class HtmlHistory : IDisposable
{
    private WebBrowser? _browser;
    internal HtmlHistory(WebBrowser browser) => _browser = browser;
    private WebBrowser Browser => _browser ?? throw new ObjectDisposedException(nameof(HtmlHistory));
    public int Length => Browser.HistoryLength;
    public object DomHistory => Browser.HistoryAddresses;
    public void Back(int numberBack)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numberBack);
        Go(-numberBack);
    }
    public void Forward(int numberForward)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numberForward);
        Go(numberForward);
    }
    public void Go(int relativePosition) => Browser.GoRelative(relativePosition);
    public void Go(string urlString) => Browser.Navigate(urlString);
    public void Go(Uri url) => Browser.Navigate(url);
    public void Dispose() => _browser = null;
}

public sealed partial class HtmlWindow
{
    private readonly Dictionary<IElement, HtmlWindow> _frames = new();
    private bool _closed;
    private Point _position;
    private Size? _size;

    internal WebBrowser Browser { get; }
    internal HtmlWindow(WebBrowser browser, Uri url, string markup, string encoding, HtmlElement? frame = null)
    {
        Browser = browser;
        WindowFrameElement = frame;
        Parent = frame?.Document.Window;
        Document = new HtmlDocument(this, url, markup, encoding);
        Frames = new HtmlWindowCollection(this);
        History = new HtmlHistory(browser);
        Name = frame?.Name ?? string.Empty;
        Opener = browser.Opener;
    }

    public HtmlDocument Document { get; private set; }
    public object DomWindow => (object?)Document.Dom.DefaultView ?? this;
    public HtmlWindowCollection Frames { get; }
    public HtmlHistory History { get; }
    public HtmlElement? WindowFrameElement { get; }
    public HtmlWindow? Opener { get; }
    public HtmlWindow? Parent { get; }
    public bool IsClosed => _closed || Browser.IsDisposed;
    public Uri Url => Document.Url;
    public string Name { get; set; }
    public Point Position => Parent == null ? Browser.FindForm()?.Location ?? Browser.Location : _position;
    public Size Size
    {
        get => Parent == null ? Browser.ClientSize : _size ?? WindowFrameElement!.ClientRectangle.Size;
        set => ResizeTo(value);
    }

    public string StatusBarText
    {
        get => Browser.StatusText;
        set => Browser.SetStatus(value);
    }

    internal IReadOnlyList<HtmlWindow> ChildWindows()
    {
        var result = new List<HtmlWindow>();
        foreach (var node in Document.Dom.QuerySelectorAll("iframe,frame"))
        {
            if (!_frames.TryGetValue(node, out var frame))
            {
                string html = node.GetAttribute("srcdoc") ?? string.Empty;
                var url = Document.ResolveLink(node.GetAttribute("src")) ?? WebBrowser.Blank;
                _frames[node] = frame = new HtmlWindow(Browser, url, html, "utf-8", Document.Wrap(node));
            }
            if (!frame.IsClosed) result.Add(frame);
        }
        if (_frames.Count > result.Count)
            foreach (var node in new List<IElement>(_frames.Keys))
                if (!Document.Dom.Contains(node)) _frames.Remove(node);
        return result;
    }

    internal void DocumentLoaded() => Fire(new("load", Document.Body));
    internal void ReportError(string description, Uri url) => Error?.Invoke(this, new HtmlElementErrorEventArgs(description, 0, url));

    internal void CloseDocument()
    {
        if (_closed) return;
        _closed = true;
        foreach (var child in _frames.Values) child.CloseDocument();
        _frames.Clear();
        Fire(new("unload", Document.Body));
    }

    internal HtmlDocument OpenDocument(bool replace)
    {
        if (Parent == null) return Browser.OpenBlankDocument(replace);
        Document = new HtmlDocument(this, WebBrowser.Blank, string.Empty, "utf-8");
        return Document;
    }

    internal void LoadFrame(Uri url, string markup, string encoding)
    {
        Fire(new("unload", Document.Body));
        Document = new HtmlDocument(this, url, markup, encoding);
        DocumentLoaded();
    }

    public void Alert(string message) => MessageBox.Show(Browser, message, Document.Title);
    public bool Confirm(string message) =>
        MessageBox.Show(Browser, message, Document.Title, MessageBoxButtons.OKCancel) == DialogResult.OK;

    public string? Prompt(string message, string? defaultInputValue)
    {
        using var form = new Form
        {
            ClientSize = new Size(360, 140), Text = Document.Title, FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false
        };
        var input = new TextBox { Bounds = new Rectangle(12, 57, 336, 25), Text = defaultInputValue ?? string.Empty };
        var ok = new Button { Bounds = new Rectangle(188, 100, 76, 26), Text = SystemStrings.Get("OK"), DialogResult = DialogResult.OK };
        var cancel = new Button { Bounds = new Rectangle(272, 100, 76, 26), Text = SystemStrings.Get("Cancel"), DialogResult = DialogResult.Cancel };
        form.Controls.AddRange(input, ok, cancel, new Label { Text = message, Bounds = new Rectangle(12, 8, 336, 46) });
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        return form.ShowDialog(Browser) == DialogResult.OK ? input.Text : null;
    }

    public void Close()
    {
        if (IsClosed) return;
        CloseDocument();
        if (Document.IsCurrent) Browser.CloseWindow();
    }

    public void Focus() => Document.Focus();
    public void RemoveFocus() => Document.SetActive(null);
    public void MoveTo(int x, int y) => MoveTo(new Point(x, y));
    public void MoveTo(Point point)
    {
        if (Parent != null) _position = point;
        else if (Browser.FindForm() is { } host) host.Location = point;
        else Browser.Location = point;
    }
    public void ResizeTo(int width, int height) => ResizeTo(new Size(width, height));
    public void ResizeTo(Size size)
    {
        if (Parent != null) _size = size;
        else if (Browser is { Dock: DockStyle.Fill } && Browser.FindForm() is { } host) host.ClientSize = size;
        else Browser.Size = size;
    }
    public void ScrollTo(int x, int y) => ScrollTo(new Point(x, y));
    public void ScrollTo(Point point) { if (Document.IsCurrent) Browser.ScrollDocument(point); }
    public void Navigate(Uri url) => Browser.Navigate(url, Parent == null ? string.Empty : Name);
    public void Navigate(string urlString) => Navigate(Document.ResolveLink(urlString) ?? throw new UriFormatException());
    public HtmlWindow? OpenNew(string urlString, string windowOptions) => Open(urlString, "_blank", windowOptions, false);
    public HtmlWindow? OpenNew(Uri url, string windowOptions) => Open(url, "_blank", windowOptions, false);
    public HtmlWindow? Open(string urlString, string target, string windowOptions, bool replaceEntry) =>
        Open(Document.ResolveLink(urlString) ?? throw new UriFormatException(), target, windowOptions, replaceEntry);
    public HtmlWindow? Open(Uri url, string target, string windowOptions, bool replaceEntry) =>
        Browser.OpenTarget(url, target, replaceEntry, windowOptions);

    public static bool operator ==(HtmlWindow? left, HtmlWindow? right) => ReferenceEquals(left, right);
    public static bool operator !=(HtmlWindow? left, HtmlWindow? right) => !ReferenceEquals(left, right);
    public override bool Equals(object? obj) => ReferenceEquals(this, obj);
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}
