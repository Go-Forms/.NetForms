using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace System.Windows.Forms;

public sealed partial class HtmlDocument
{
    private readonly ConditionalWeakTable<IElement, HtmlElement> _wrappers = new();
    private HtmlElement? _active;
    private string? _domain;
    private string _encoding;
    private string? _written;
    private bool _changingFocus;

    internal HtmlDocument(HtmlWindow window, Uri url, string html, string encoding)
    {
        Window = window;
        Url = url;
        _encoding = encoding;
        Dom = new HtmlParser().ParseDocument(html);
    }

    internal IHtmlDocument Dom { get; private set; }
    internal WebBrowser Browser => Window.Browser;
    internal bool IsCurrent => Browser.Document == this;
    internal HtmlElement? Wrap(IElement? element) => element == null ? null : _wrappers.GetValue(element, n => new HtmlElement(this, n));
    public object DomDocument => Dom;
    public HtmlWindow Window { get; }
    public Uri Url { get; private set; }
    internal void SetAddress(Uri address) => Url = address;
    public HtmlElement? Body => Wrap(Dom.Body);
    public HtmlElement? ActiveElement => _active ?? Body;
    public bool Focused => IsCurrent && Browser.ContainsFocus;
    public string DefaultEncoding => CodePagesEncodingProvider.Instance.GetEncoding(0)?.WebName ?? "utf-8";
    internal static Encoding TextEncoding(string name) =>
        CodePagesEncodingProvider.Instance.GetEncoding(name) ?? System.Text.Encoding.GetEncoding(name);
    public string Encoding
    {
        get => _encoding;
        set => _encoding = TextEncoding(value).WebName;
    }

    public string Domain
    {
        get => _domain ?? Url.Host;
        set
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            string domain = value.TrimStart('.');
            if (domain.Length == 0 || !string.Equals(Url.Host, domain, StringComparison.OrdinalIgnoreCase)
                && !Url.Host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The domain must match the document host.", nameof(value));
            _domain = domain;
        }
    }

    public string Title
    {
        get => Dom.Title ?? string.Empty;
        set { Dom.Title = value ?? string.Empty; Changed(); }
    }

    public bool RightToLeft
    {
        get => string.Equals(Dom.Body?.GetAttribute("dir") ?? Dom.DocumentElement?.GetAttribute("dir"),
            "rtl", StringComparison.OrdinalIgnoreCase);
        set { Dom.Body?.SetAttribute("dir", value ? "rtl" : "ltr"); Changed(); }
    }

    public string Cookie
    {
        get => Browser.GetCookies(Url);
        set => Browser.SetCookie(Url, value);
    }

    internal static Color ParseColor(string? text, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        try
        {
            if (text.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) && text.EndsWith(')'))
            {
                var components = text[4..^1].Split(',');
                if (components.Length == 3 && byte.TryParse(components[0], out byte r) && byte.TryParse(components[1], out byte g)
                    && byte.TryParse(components[2], out byte b)) return Color.FromArgb(r, g, b);
            }
            var value = ColorTranslator.FromHtml(text.Trim());
            return value.IsEmpty ? fallback : value;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or NotSupportedException or OverflowException)
        { return fallback; }
    }

    private Color BodyColor(string name, Color fallback) => ParseColor(Dom.Body?.GetAttribute(name), fallback);
    private void BodyColor(string name, int rgb)
    {
        Dom.Body?.SetAttribute(name, $"#{rgb & 0xFFFFFF:X6}");
        Changed();
    }

    public Color BackColor { get => BodyColor("bgcolor", Color.White); set => BodyColor("bgcolor", value.ToArgb()); }
    public Color ForeColor { get => BodyColor("text", Color.Black); set => BodyColor("text", value.ToArgb()); }
    public Color LinkColor { get => BodyColor("link", Color.Blue); set => BodyColor("link", value.ToArgb()); }
    public Color ActiveLinkColor { get => BodyColor("alink", Color.Red); set => BodyColor("alink", value.ToArgb()); }
    public Color VisitedLinkColor { get => BodyColor("vlink", Color.Purple); set => BodyColor("vlink", value.ToArgb()); }

    public HtmlElementCollection All => new(this, () => Dom.All);
    public HtmlElementCollection Links => new(this, () => Dom.Links);
    public HtmlElementCollection Images => new(this, () => Dom.Images);
    public HtmlElementCollection Forms => new(this, () => Dom.Forms);
    public HtmlElement? GetElementById(string id) => Wrap(Dom.GetElementById(id));
    public HtmlElement? GetElementFromPoint(Point point) => IsCurrent ? Browser.ElementAt(point) : null;
    public HtmlElementCollection GetElementsByTagName(string tagName)
    {
        ArgumentNullException.ThrowIfNull(tagName);
        return new(this, () => Dom.GetElementsByTagName(tagName));
    }

    public HtmlElement CreateElement(string elementTag) => Wrap(Dom.CreateElement(elementTag))!;

    public void Focus()
    {
        if (IsCurrent) Browser.Focus();
    }

    internal void SetActive(HtmlElement? element)
    {
        if (_changingFocus || _active == element) return;
        _changingFocus = true;
        try
        {
            var old = _active;
            element?.Dispatch(new("focusin", element, from: old, to: element));
            old?.Dispatch(new("focusout", old, from: old, to: element));
            old?.Dispatch(new("blur", old, from: old, to: element), false);
            _active = element;
            element?.Dispatch(new("focus", element, from: old, to: element), false);
            if (IsCurrent) Browser.ActiveChanged();
        }
        finally { _changingFocus = false; }
    }

    internal void Changed()
    {
        if (_active != null && !Dom.Contains(_active.Node)) SetActive(null);
        if (IsCurrent) Browser.DocumentChanged();
    }

    internal Rectangle ClientBounds(HtmlElement element) => IsCurrent ? Browser.ElementBounds(element) : Rectangle.Empty;
    internal Size ContentSize => IsCurrent ? Browser.ContentSize : Size.Empty;
    internal Point ScrollOffset => IsCurrent ? Browser.ScrollOffset : Point.Empty;
    internal void ScrollIntoView(HtmlElement element, bool top)
    {
        if (!IsCurrent) return;
        var bounds = ClientBounds(element);
        Window.ScrollTo(ScrollOffset.X, ScrollOffset.Y + (top ? bounds.Y : bounds.Bottom - Browser.ClientSize.Height));
    }

    internal Uri? ResolveLink(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return Url;
        var baseAddress = Dom.QuerySelector("base[href]")?.GetAttribute("href");
        var origin = Uri.TryCreate(Url, baseAddress, out var fromBase) ? fromBase : Url;
        if (address.StartsWith('#')) return new Uri(origin.GetLeftPart(UriPartial.Query) + address);
        return Uri.TryCreate(origin, address, out var to) ? to : null;
    }

    public HtmlDocument OpenNew(bool replaceInHistory) => Window.OpenDocument(replaceInHistory);

    public void Write(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        // Keep the wrapper returned by OpenNew alive, including event subscriptions,
        // even when a write changes the head, title or complete body.
        _written += text;
        Dom = new HtmlParser().ParseDocument(_written);
        Changed();
    }

    internal string Markup => (Dom.Doctype == null ? "" : "<!DOCTYPE " + Dom.Doctype.Name + ">") +
        (Dom.DocumentElement?.OuterHtml ?? string.Empty);

    public void ExecCommand(string command, bool showUI, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(command);
        if (!IsCurrent) return;
        switch (command.ToLowerInvariant())
        {
            case "selectall": Browser.SelectDocumentText(Body); break;
            case "unselect": Browser.SelectDocumentText(null); break;
            case "copy": Browser.CopySelection(); break;
            case "cut": Browser.CutSelection(); break;
            case "paste": Browser.PasteSelection(); break;
            case "inserttext": Browser.InsertText(value?.ToString() ?? string.Empty); break;
            case "print": if (showUI) Browser.ShowPrintDialog(); else Browser.Print(); break;
            case "refresh": Browser.Refresh(); break;
            case "saveas": Browser.ShowSaveAsDialog(); break;
        }
    }

    internal void SelectText(HtmlElement element) { if (IsCurrent) Browser.SelectDocumentText(element); }

    public object? InvokeScript(string scriptName) => InvokeScript(scriptName, []);
    public object? InvokeScript(string scriptName, object?[]? args)
    {
        ArgumentException.ThrowIfNullOrEmpty(scriptName);
        // Only built-in window commands are available in the portable document viewer.
        switch (scriptName)
        {
            case "focus": Focus(); return null;
            case "scrollTo" when args is { Length: >= 2 }:
                Window.ScrollTo(Convert.ToInt32(args[0]), Convert.ToInt32(args[1]));
                return null;
            case "print": Browser.ShowPrintDialog(); return null;
            case "alert": Window.Alert(args?.FirstOrDefault()?.ToString() ?? string.Empty); return null;
            case "confirm": return Window.Confirm(args?.FirstOrDefault()?.ToString() ?? string.Empty);
            case "prompt": return Window.Prompt(args?.FirstOrDefault()?.ToString() ?? string.Empty, args?.ElementAtOrDefault(1)?.ToString() ?? string.Empty);
            default: return null;
        }
    }

    public static bool operator ==(HtmlDocument? left, HtmlDocument? right) => ReferenceEquals(left, right);
    public static bool operator !=(HtmlDocument? left, HtmlDocument? right) => !ReferenceEquals(left, right);
    public override bool Equals(object? obj) => ReferenceEquals(this, obj);
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}
