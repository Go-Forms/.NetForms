using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using AngleSharp.Dom;

namespace System.Windows.Forms;

internal sealed partial class HtmlLayout
{
    private readonly Dictionary<IElement, Dictionary<string, string>> _rules = new();

    // A small CSS subset for document viewers: selectors are resolved by the HTML parser.
    // External stylesheets, scripts, embedded objects and CSS resource URLs aren't loaded.
    private void ReadStyleSheets()
    {
        foreach (var sheet in _document.Dom.GetElementsByTagName("style"))
        {
            foreach (var rule in sheet.TextContent.Split('}'))
            {
                int start = rule.IndexOf('{');
                if (start <= 0) continue;
                string selector = rule[..start].Trim();
                if (selector.Length == 0 || selector.StartsWith('@')) continue;
                try
                {
                    foreach (var node in _document.Dom.QuerySelectorAll(selector))
                    {
                        if (!_rules.TryGetValue(node, out var css)) _rules[node] = css = new(StringComparer.OrdinalIgnoreCase);
                        ParseDeclarations(rule[(start + 1)..], css);
                    }
                }
                catch (DomException) { }
            }
        }
    }

    private static void ParseDeclarations(string source, Dictionary<string, string> target)
    {
        foreach (string declaration in source.Split(';'))
        {
            int split = declaration.IndexOf(':');
            if (split <= 0) continue;
            string name = declaration[..split].Trim();
            string value = declaration[(split + 1)..].Trim().ToLowerInvariant();
            if (value.EndsWith("!important", StringComparison.Ordinal)) value = value[..^10].TrimEnd();
            if (name.Length > 0) target[name] = value;
        }
    }

    private Dictionary<string, string>? Declarations(IElement node)
    {
        _rules.TryGetValue(node, out var declarations);
        if (node.GetAttribute("style") is { Length: > 0 } inline)
        {
            declarations ??= new(StringComparer.OrdinalIgnoreCase);
            ParseDeclarations(inline, declarations);
        }
        return declarations;
    }

    private static float Number(string? source, float fallback, float percent)
    {
        if (string.IsNullOrEmpty(source)) return fallback;
        float scale = 1;
        if (source.EndsWith('%')) { source = source[..^1]; scale = percent / 100f; }
        else if (source.EndsWith("px", StringComparison.OrdinalIgnoreCase)) source = source[..^2];
        else if (source.EndsWith("pt", StringComparison.OrdinalIgnoreCase)) { source = source[..^2]; scale = 96f / 72; }
        else if (source.EndsWith("em", StringComparison.OrdinalIgnoreCase)) { source = source[..^2]; scale = percent; }
        return float.TryParse(source, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            && float.IsFinite(value * scale) ? value * scale : fallback;
    }

    private int Dimension(IElement node, Dictionary<string, string>? css, string key, int fallback) =>
        (int)Math.Clamp(Number(css?.GetValueOrDefault(key) ?? node.GetAttribute(key), fallback, Available), 1, 32768);

    private Style Styled(IElement node, Style basis, Dictionary<string, string>? css)
    {
        var font = basis.Font;
        var style = font.Style;
        var size = font.SizeInPoints;
        var color = basis.Color;
        var back = basis.Background;
        bool pre = basis.Pre;
        switch (node.LocalName)
        {
            case "b" or "strong" or "th": style |= FontStyle.Bold; break;
            case "i" or "em": style |= FontStyle.Italic; break;
            case "del" or "s" or "strike": style |= FontStyle.Strikeout; break;
            case "ins" or "u": style |= FontStyle.Underline; break;
            case "mark": back = Color.Yellow; break;
            case "small" or "sub" or "sup": size *= .83f; break;
            case "big": size *= 1.2f; break;
            case "pre": pre = true; break;
            case "a" when node.HasAttribute("href"):
                color = _document.Browser.HasVisited(_document.ResolveLink(node.GetAttribute("href")))
                    ? _document.VisitedLinkColor : _document.LinkColor;
                style |= FontStyle.Underline;
                break;
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                style |= FontStyle.Bold;
                size *= node.LocalName switch { "h1" => 2f, "h2" => 1.5f, "h3" => 1.2f, "h5" => .85f, "h6" => .7f, _ => 1f };
                break;
        }
        if (css != null)
        {
            if (css.TryGetValue("font-size", out var pixels))
                size = Number(pixels, size * 96f / 72, size * 96f / 72) * 72f / 96;
            if (css.TryGetValue("font-weight", out var weight))
                style = weight is "bold" or "bolder" or "600" or "700" or "800" or "900" ? style | FontStyle.Bold : style & ~FontStyle.Bold;
            if (css.TryGetValue("font-style", out var slant))
                style = slant is "italic" or "oblique" ? style | FontStyle.Italic : style & ~FontStyle.Italic;
            if (css.TryGetValue("text-decoration", out var decoration))
            {
                if (decoration.Contains("underline", StringComparison.Ordinal)) style |= FontStyle.Underline;
                if (decoration.Contains("line-through", StringComparison.Ordinal)) style |= FontStyle.Strikeout;
                if (decoration == "none") style &= ~(FontStyle.Underline | FontStyle.Strikeout);
            }
            if (css.TryGetValue("white-space", out var space)) pre = space is "pre" or "nowrap";
        }
        color = HtmlDocument.ParseColor(css?.GetValueOrDefault("color") ?? node.GetAttribute("color"), color);
        back = HtmlDocument.ParseColor(css?.GetValueOrDefault("background-color") ?? css?.GetValueOrDefault("background")
            ?? node.GetAttribute("bgcolor"), back);
        bool rtl = (css?.GetValueOrDefault("direction") ?? node.GetAttribute("dir"))?.ToLowerInvariant() switch
        {
            "rtl" => true, "ltr" => false, _ => basis.Rtl
        };
        if (font.SizeInPoints != size || font.Style != style) font = ResolveFont(size, style);
        return new Style(font, color, back, pre, rtl);
    }
}
