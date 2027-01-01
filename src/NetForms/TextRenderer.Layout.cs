using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using SkiaSharp;

namespace System.Windows.Forms;

public static partial class TextRenderer
{
    // DrawText treats a tab as a zero-advance break opportunity unless ExpandTabs
    // is set. Its default tab stop is eight average characters, not eight spaces.
    private static float TabWidth(string text, Font font, TextFormatFlags flags)
    {
        if ((flags & TextFormatFlags.ExpandTabs) == 0 || !text.Contains('\t')) return 0;
        const string alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        return 8 * Math.Max(1, MathF.Round(font.SKFont.MeasureText(alphabet) / alphabet.Length));
    }

    private static float AdvanceTab(float x, float tab) => tab > 0 ? (MathF.Floor(x / tab) + 1) * tab : x;

    private static float MeasureRun(ReadOnlySpan<char> text, SKFont font, float tab)
    {
        float width = 0;
        int split;
        while ((split = text.IndexOf('\t')) >= 0)
        {
            if (split != 0) width += font.MeasureText(text[..split]);
            width = AdvanceTab(width, tab);
            text = text[(split + 1)..];
        }
        return text.IsEmpty ? width : width + font.MeasureText(text);
    }

    private static int Fit(ReadOnlySpan<char> text, SKFont font, float width, float tab)
    {
        if (width <= 0) return 0;
        int start = 0;
        float x = 0;
        while (start < text.Length)
        {
            // Search only the fitting prefix so narrow wrapping remains linear.
            var rest = text[start..];
            int length = TextLayout.FittingText(rest, font, width - x);
            int split = rest[..Math.Min(rest.Length, length + 1)].IndexOf('\t');
            if (split < 0) return start + length;
            if (split != 0) x += font.MeasureText(rest[..split]);
            x = AdvanceTab(x, tab);
            if (x > width) return start + split;
            start += split + 1;
        }
        return start;
    }

    private static bool Separator(char c) => c is ' ' or '\t';

    // Full-width characters and pictographs can break between grapheme clusters.
    private static bool AllowBreak(char c) => c is >= '\u2e80' and <= '\u9fff'
        or >= '\uac00' and <= '\ud7af' or >= '\ud800' and <= '\udfff'
        or >= '\uf900' and <= '\ufaff' or >= '\uff01' and <= '\uff60';

    private static int BreakAt(ReadOnlySpan<char> text, SKFont font, float width, float tab, TextFormatFlags flags)
    {
        int fit = Fit(text, font, width, tab);
        if (fit == 0) fit = StringInfo.GetNextTextElementLength(text);
        if (fit == text.Length || Separator(text[fit])) return fit;

        bool fullWidth = (flags & TextFormatFlags.NoFullWidthCharacterBreak) == 0;
        int lastBreak = 0;
        for (int i = 0; i < fit;)
        {
            int length = StringInfo.GetNextTextElementLength(text[i..]);
            if (Separator(text[i]) || (fullWidth && (AllowBreak(text[i]) || AllowBreak(text[i + length]))))
                lastBreak = i + length;
            i += length;
        }
        if (lastBreak > 0) return lastBreak;
        if ((flags & TextFormatFlags.TextBoxControl) != 0) return fit;

        // An ordinary label may need more than the proposed width to fit one word.
        while (fit < text.Length && !Separator(text[fit]) && !(fullWidth && AllowBreak(text[fit])))
            fit += StringInfo.GetNextTextElementLength(text[fit..]);
        return fit;
    }

    private static List<TextLayout.Line> BreakLines(string text, Font font, float width, float tab,
        TextFormatFlags flags, bool measure)
    {
        var lines = new List<TextLayout.Line>();
        bool wrap = (flags & (TextFormatFlags.WordBreak | TextFormatFlags.SingleLine)) == TextFormatFlags.WordBreak;
        var skFont = font.SKFont;
        int start = 0;
        float widest = 0;
        while (start <= text.Length)
        {
            int newline = text.AsSpan(start).IndexOfAny('\r', '\n');
            int end = newline < 0 ? text.Length : start + newline;
            do
            {
                var rest = text.AsSpan(start, end - start);
                int count = wrap && !rest.IsEmpty && width < int.MaxValue
                    ? BreakAt(rest, skFont, width, tab, flags) : rest.Length;
                float advance = MeasureRun(rest[..count], skFont, tab);
                widest = Math.Max(widest, advance);
                lines.Add(new TextLayout.Line(text.Substring(start, count), advance, start));
                start += count;
                if (start < end && Separator(text[start])) start++;
            } while (start < end);

            if (newline < 0) break;
            start++;
            if (text[end] == '\r' && start < text.Length && text[start] == '\n') start++;
            if (start == text.Length && (flags & TextFormatFlags.TextBoxControl) != 0) break;
        }

        // DT_CALCRECT reflows the previous lines when an unbreakable word widens
        // the rectangle. Drawing into a fixed rectangle has no such second pass.
        if (measure && wrap && widest > width && lines.Count > 1 &&
            (flags & (TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis | TextFormatFlags.WordEllipsis)) == 0)
            return BreakLines(text, font, widest, tab, flags, measure: false);
        return lines;
    }

    private static TextLayout.Line TrimLine(TextLayout.Line line, SKFont font, float width, float tab,
        TextFormatFlags flags, bool last)
    {
        if (line.Width <= width || line.Text.Length == 0) return line;
        const string dots = "...";
        string text = line.Text;
        int split = (flags & TextFormatFlags.PathEllipsis) == 0 ? -1 : text.AsSpan().LastIndexOfAny('\\', '/');
        if (split > 0)
        {
            string suffix = dots + text[split..];
            int count = Fit(text.AsSpan(0, split), font, width - MeasureRun(suffix, font, tab), tab);
            text = text[..count] + suffix;
        }
        if (((flags & TextFormatFlags.WordEllipsis) != 0 || (last && (flags & TextFormatFlags.EndEllipsis) != 0))
            && MeasureRun(text, font, tab) > width)
        {
            int count = Fit(text, font, width - font.MeasureText(dots), tab);
            if (count == 0) count = StringInfo.GetNextTextElementLength(text);
            text = text[..count] + dots;
        }
        return text == line.Text ? line : new TextLayout.Line(text, MeasureRun(text, font, tab), line.Start);
    }

    private static Size MeasureDisplay(string text, Font font, Size proposed, TextFormatFlags flags)
    {
        var (left, right) = Padding(font, flags);
        float width = Math.Max(1, Math.Max(1, proposed.Width) - left - right);
        float tab = TabWidth(text, font, flags);
        var lines = BreakLines(text, font, width, tab, flags, measure: true);
        float result = 0;
        for (int i = 0; i < lines.Count; i++)
            result = Math.Max(result, TrimLine(lines[i], font.SKFont, width, tab, flags, i == lines.Count - 1).Width);
        float height = (flags & TextFormatFlags.ExternalLeading) == 0 ? TextLayout.CellHeight(font) : TextLayout.LineHeight(font);
        return new Size((int)Math.Ceiling(result) + left + right, (int)Math.Ceiling(height) * lines.Count);
    }

    internal static List<TextLayout.Line> LayoutLines(string text, Font font, Rectangle bounds, TextFormatFlags flags,
        out RectangleF inner)
    {
        var (left, right) = Padding(font, flags);
        inner = new RectangleF(bounds.X + left, bounds.Y, Math.Max(0, bounds.Width - left - right), bounds.Height);
        float tab = TabWidth(text, font, flags);
        var lines = BreakLines(text, font, Math.Max(1, inner.Width), tab, flags, measure: false);
        float height = (flags & TextFormatFlags.ExternalLeading) == 0 ? TextLayout.CellHeight(font) : TextLayout.LineHeight(font);
        float free = inner.Height - lines.Count * height;
        float y = inner.Top + ((flags & TextFormatFlags.VerticalCenter) != 0 ? free / 2 :
            (flags & TextFormatFlags.Bottom) != 0 ? free : 0);

        List<TextLayout.Line>? runs = text.Contains('\t') ? new() : null;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = TrimLine(lines[i], font.SKFont, inner.Width, tab, flags, i == lines.Count - 1 || y + 2 * height > inner.Bottom);
            float extra = inner.Width - line.Width;
            float x = inner.Left + ((flags & TextFormatFlags.HorizontalCenter) != 0 ? extra / 2 :
                (flags & TextFormatFlags.Right) != 0 ? extra : 0);
            if (runs == null)
            {
                lines[i] = line with { X = x, Y = y };
            }
            else
            {
                int start = 0;
                float advance = 0;
                foreach (var range in line.Text.AsSpan().Split('\t'))
                {
                    var part = line.Text[range];
                    float w = TextLayout.MeasureWidth(font, part);
                    runs.Add(new TextLayout.Line(part, w, line.Start + start, x + advance, y));
                    advance = AdvanceTab(advance + w, tab);
                    start += part.Length + 1;
                }
            }
            y += height;
        }
        return runs ?? lines;
    }

    private static void DrawMnemonics(SKCanvas canvas, List<TextLayout.Line> lines, Font font,
        Color color, RectangleF bounds, bool clip, List<int> markers)
    {
        using var paint = new SKPaint { Color = SkiaConvert.ToSK(color) };
        var metrics = font.SKFont.Metrics;
        int saved = clip ? canvas.Save() : -1;
        try
        {
            if (clip) canvas.ClipRect(SkiaConvert.ToSK(bounds));
            int next = 0;
            foreach (var line in lines)
            {
                int end = line.Start + line.Text.Length;
                // DrawText underlines the last marked character in this line.
                int marker = -1;
                while (next < markers.Count && markers[next] < end) marker = markers[next++];
                if (marker < line.Start) continue;
                int at = marker - line.Start;
                int length = StringInfo.GetNextTextElementLength(line.Text.AsSpan(at));
                float x = line.X + font.SKFont.MeasureText(line.Text.AsSpan(0, at));
                float y = line.Y - metrics.Ascent + (metrics.UnderlinePosition ?? 1);
                canvas.DrawRect(x, MathF.Floor(y), font.SKFont.MeasureText(line.Text.AsSpan(at, length)),
                    Math.Max(1, metrics.UnderlineThickness ?? 1), paint);
            }
        }
        finally
        {
            if (saved >= 0) canvas.RestoreToCount(saved);
        }
    }
}
