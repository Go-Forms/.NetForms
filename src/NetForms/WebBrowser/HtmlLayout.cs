using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace System.Windows.Forms;

/// <summary>Flow layout shared by the browser's painting, hit testing, DOM bounds and printing.</summary>
internal sealed partial class HtmlLayout : IDisposable
{
    internal sealed record Run(HtmlElement Element, Rectangle Bounds, Font Font, Color Color, Color Background,
        string Text, string Kind, Image? Image = null);

    private readonly record struct Style(Font Font, Color Color, Color Background, bool Pre, bool Rtl);
    private readonly HtmlDocument _document;
    private readonly Dictionary<HtmlElement, Rectangle> _bounds = new();
    private readonly Dictionary<(float, FontStyle), Font> _fonts = new();
    private readonly Dictionary<string, Image> _images = new(StringComparer.Ordinal);
    private readonly List<Run> _line = new();
    private readonly List<Run> _runs = new();
    private readonly List<(int Bottom, int Start)> _lines = new();
    private readonly Dictionary<IElement, int> _ordinals = new();
    private readonly Font _defaultFont;
    private readonly int _width;
    private int _x, _y = 8, _left = 8, _lineHeight;
    private bool _space;
    private int _maxX;
    private const int RightMargin = 8;

    internal Size Size { get; private set; }
    internal Color Background { get; private set; }
    internal readonly List<HtmlElement> TabOrder = new();

    internal HtmlLayout(HtmlDocument document, Font font, int width)
    {
        _defaultFont = font;
        _document = document;
        _width = Math.Max(1, width);
        Background = document.BackColor;
        var style = new Style(font, document.ForeColor, Color.Empty, false, document.RightToLeft);
        if (document.Body is { } body)
        {
            ReadStyleSheets();
            Visit(body.Node, style, 0);
            Flush(style.Rtl);
            Size = new Size(Math.Max(width, _maxX + RightMargin), _y + 8);
            _bounds[body] = new(Point.Empty, Size);
            if (body.Parent is { } html) _bounds[html] = _bounds[body];
        }
    }

    private Font ResolveFont(float points, FontStyle style)
    {
        points = Math.Clamp(points, 4, 192);
        var key = (points, style);
        if (!_fonts.TryGetValue(key, out var font))
            _fonts[key] = font = new Font(_defaultFont.Name, points, style);
        return font;
    }

    private int Available => Math.Max(1, _width - _left - RightMargin);

    private void Flush(bool rtl, int emptyHeight = 0)
    {
        if (_line.Count == 0) { _y += emptyHeight; _space = false; return; }
        _lines.Add((_y + _lineHeight, _runs.Count));
        foreach (var run in _line)
        {
            var r = run.Bounds;
            r.X = rtl ? _width - _left - r.Right : _left + r.X;
            r.Y = _y + (_lineHeight - r.Height) / 2;
            _maxX = Math.Max(_maxX, r.Right);
            var element = run.Element;
            for (int depth = 0; element != null && depth < 192; depth++, element = element.Parent)
                _bounds[element] = _bounds.TryGetValue(element, out var box) ? Rectangle.Union(box, r) : r;
            _runs.Add(run with { Bounds = r });
        }
        _y += _lineHeight;
        _line.Clear();
        _x = _lineHeight = 0;
        _space = false;
    }

    private void Add(HtmlElement element, Style style, string text, string kind, int width, int height, Image? image = null)
    {
        int gap = _space && _x > 0 ? Math.Max(1, Measure(style.Font, " ")) : 0;
        if (_x > 0 && _x + gap + width > Available && !style.Pre)
        {
            Flush(style.Rtl);
            gap = 0;
        }
        _x += gap;
        _line.Add(new(element, new Rectangle(_x, 0, width, height), style.Font, style.Color, style.Background, text, kind, image));
        _x += width;
        _lineHeight = Math.Max(_lineHeight, height);
        _space = false;
    }

    private static int Measure(Font font, string text) => (int)Math.Ceiling(TextLayout.MeasureWidth(font, text));

    private void AddText(HtmlElement element, Style style, string text)
    {
        var font = style.Font;
        if (style.Pre)
        {
            foreach (var line in TextLayout.Break(text.Replace("\t", "    "), font, int.MaxValue, false))
            {
                if (line.Start != 0) Flush(style.Rtl, font.Height + 2);
                if (line.Text.Length != 0)
                    Add(element, style, line.Text, "text", (int)Math.Ceiling(line.Width), font.Height + 2);
            }
            return;
        }

        static bool Space(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';
        for (int i = 0; i < text.Length;)
        {
            if (Space(text[i])) { _space = true; i++; continue; }
            int start = i;
            while (i < text.Length && !Space(text[i])) i++;
            string word = text[start..i];
            int width = Measure(font, word);
            if (width <= Available) Add(element, style, word, "text", width, font.Height + 2);
            else
                foreach (var line in TextLayout.Break(word, font, Available, true))
                    Add(element, style, line.Text, "text", (int)Math.Ceiling(line.Width), font.Height + 2);
        }
    }

    private void Visit(IElement node, Style inherited, int depth)
    {
        if (depth > 192 || node.HasAttribute("hidden")) return;
        string tag = node.LocalName;
        if (tag is "head" or "meta" or "base" or "link" or "script" or "style" or "template" or "title") return;
        var element = _document.Wrap(node)!;
        var css = Declarations(node);
        string? display = css?.GetValueOrDefault("display");
        if (display == "none" || css?.GetValueOrDefault("visibility") == "hidden") return;
        if (tag == "input" && InputType(node) == "hidden") return;
        bool block = display == "block" || display != "inline" && tag is
            "div" or "p" or "section" or "main" or "nav" or "aside" or "article" or "header" or "footer"
            or "ol" or "ul" or "li" or "pre" or "blockquote" or "form" or "fieldset" or "address"
            or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "hr" or "table" or "tr" or "figure" or "figcaption";
        var style = Styled(node, inherited, css);
        if (tag == "body" && !style.Background.IsEmpty) Background = style.Background;
        if (tag == "br") { Flush(style.Rtl, style.Font.Height + 2); return; }
        int margin = tag is "p" or "blockquote" or "pre" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" ? 7 : 0;
        if (block) { Flush(inherited.Rtl); _y += margin; }
        int oldLeft = _left;
        if (tag is "ol" or "ul" or "blockquote") _left += 18;

        if (element.Enabled && element.TabIndex >= 0 && (tag is "input" or "button" or "select" or "textarea"
            || tag == "a" && node.HasAttribute("href") || node.HasAttribute("tabindex"))) TabOrder.Add(element);

        if (tag == "li")
        {
            string marker = "•";
            if (node.ParentElement is { LocalName: "ol" } list)
            {
                int number = _ordinals[list] = _ordinals.GetValueOrDefault(list) + 1;
                marker = number.ToString(CultureInfo.InvariantCulture) + ".";
            }
            AddText(element, style, marker + " ");
        }
        switch (tag)
        {
            case "hr": Add(element, style, "", "line", Available, 7); break;
            case "input" or "button" or "textarea" or "select":
                AddField(element, style, css);
                break;
            case "img": AddImage(element, style, css); break;
            case "iframe" or "frame":
                AddText(element, style, node.GetAttribute("title") ?? node.GetAttribute("name") ?? "");
                break;
            default:
                foreach (var child in node.ChildNodes)
                {
                    if (child is IText text) AddText(element, style, text.Data);
                    else if (child is IElement nested) Visit(nested, style, depth + 1);
                }
                if (tag is "td" or "th") _space = true;
                break;
        }
        if (block) { Flush(style.Rtl); _y += margin; }
        _left = oldLeft;
    }

    private void AddImage(HtmlElement element, Style style, Dictionary<string, string>? css)
    {
        string source = element.GetAttribute("src");
        Image? image = null;
        int prefix = source.IndexOf(',');
        if (source.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) &&
            prefix > 0 && source.AsSpan(0, prefix).EndsWith(";base64", StringComparison.OrdinalIgnoreCase)
            && !_images.TryGetValue(source, out image))
        {
            try
            {
                using var buffer = new MemoryStream(Convert.FromBase64String(source[(prefix + 1)..]));
                _images[source] = image = Image.FromStream(buffer);
            }
            catch (Exception ex) when (!ex.IsCriticalException()) { }
        }
        string alt = element.GetAttribute("alt");
        int w = Dimension(element.Node, css, "width", image?.Width ?? Math.Max(16, Measure(style.Font, alt)));
        int h = Dimension(element.Node, css, "height", image == null ? style.Font.Height : (int)(w * (double)image.Height / image.Width));
        Add(element, style, alt, "image", w, h, image);
    }

    internal static string InputType(IElement node) => node.GetAttribute("type")?.ToLowerInvariant() ?? "text";

    internal static bool IsEditor(HtmlElement node) => node.TagName == "TEXTAREA" ||
        node.TagName == "INPUT" && InputType(node.Node) is not
            ("checkbox" or "radio" or "button" or "submit" or "reset" or "hidden" or "file" or "image");

    private void AddField(HtmlElement element, Style style, Dictionary<string, string>? css)
    {
        var node = element.Node;
        string type = node.LocalName == "input" ? InputType(node) : node.LocalName;
        int height = style.Font.Height + 9;
        if (type is "radio" or "checkbox")
        {
            Add(element, style, "", type, 17, Math.Max(17, style.Font.Height + 2));
            return;
        }
        string label = node.LocalName == "button" ? node.TextContent : HtmlDocument.FieldValue(node);
        if (node is IHtmlSelectElement select) label = select.Options.FirstOrDefault(o => o.IsSelected)?.Text ?? "";
        bool button = type is "button" or "submit" or "reset";
        if (type == "password") label = new string('•', label.Length);
        if (label.Length == 0) label = node.GetAttribute("placeholder") ?? (type is "submit" or "reset" ? type : "");
        int defaultWidth = button ? Measure(style.Font, label) + 22 : 158;
        if (!button && int.TryParse(node.GetAttribute("size"), out int size)) defaultWidth = Math.Clamp(size, 1, 200) * 8 + 8;
        if (type == "textarea") height = style.Font.Height * (int.TryParse(node.GetAttribute("rows"), out int n) ? Math.Clamp(n, 1, 200) : 2) + 9;
        Add(element, style, label, button ? "button" : type == "select" ? "select" : "field",
            Dimension(node, css, "width", defaultWidth), Dimension(node, css, "height", height));
    }

    internal Rectangle Bounds(HtmlElement node) => _bounds.GetValueOrDefault(node);

    internal HtmlElement? At(Point p)
    {
        foreach (var run in Visible(p.Y, p.Y + 1))
            if (run.Bounds.Contains(p)) return run.Element;
        return _document.Body;
    }

    internal IEnumerable<Run> Visible(int top, int bottom)
    {
        int lo = 0, hi = _lines.Count;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_lines[mid].Bottom <= top) lo = mid + 1;
            else hi = mid;
        }
        for (int line = lo; line < _lines.Count; line++)
        {
            if (line > 0 && _lines[line - 1].Bottom >= bottom) yield break;
            int end = line + 1 < _lines.Count ? _lines[line + 1].Start : _runs.Count;
            for (int i = _lines[line].Start; i < end; i++)
                if (_runs[i].Bounds.Bottom > top && _runs[i].Bounds.Top < bottom) yield return _runs[i];
        }
    }

    public void Dispose()
    {
        foreach (var font in _fonts.Values) font.Dispose();
        foreach (var image in _images.Values) image.Dispose();
    }
}
