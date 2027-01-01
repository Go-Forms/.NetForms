using System;
using System.Collections.Generic;
using System.Globalization;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Line breaking, measuring and drawing of text with a <see cref="Font"/>. Shared by
/// <see cref="Graphics.DrawString(string, Font, Brush, RectangleF, StringFormat)"/> and
/// <c>TextRenderer</c>; the two differ only in the padding they add around the result.
/// </summary>
internal static class TextLayout
{
    internal readonly record struct Line(string Text, float Width, int Start = 0, float X = 0, float Y = 0);

    internal enum Overflow { None, Ellipsis }

    public static float LineHeight(Font font)
    {
        var m = font.SKFont.Metrics;
        return m.Descent - m.Ascent + m.Leading;
    }

    /// <summary>
    /// GDI's tmHeight: ascent + descent, without the external leading that <see cref="LineHeight"/>
    /// (and so <c>Font.Height</c>) includes. This is the line spacing DrawText/GetTextExtentPoint32
    /// use, and therefore what <c>TextRenderer.MeasureText</c> has to report.
    /// </summary>
    public static float CellHeight(Font font)
    {
        var m = font.SKFont.Metrics;
        return m.Descent - m.Ascent;
    }

    /// <summary>The extent GDI would report: the widest line, and one <see cref="CellHeight"/> per line.</summary>
    public static SizeF MeasureGdi(string text, Font font, float maxWidth, bool wordWrap)
    {
        var lines = Break(text, font, maxWidth, wordWrap);
        float width = 0;
        foreach (var line in lines) width = Math.Max(width, line.Width);
        return new SizeF(width, Math.Max(1, lines.Count) * CellHeight(font));
    }

    public static float MeasureWidth(Font font, string s) => s.Length == 0 ? 0 : font.SKFont.MeasureText(s);

    /// <summary>Break <paramref name="text"/> into lines. <paramref name="maxWidth"/> ≤ 0 means no wrapping.</summary>
    public static List<Line> Break(string text, Font font, float maxWidth, bool wordWrap)
    {
        var lines = new List<Line>();
        if (string.IsNullOrEmpty(text)) return lines;

        var skFont = font.SKFont;
        int offset = 0;
        while (offset <= text.Length)
        {
            int newline = text.IndexOf('\n', offset);
            int end = newline < 0 ? text.Length : newline;
            if (newline > offset && text[newline - 1] == '\r') end--;
            var paragraph = text.AsSpan(offset, end - offset);
            if (!wordWrap || maxWidth <= 0 || paragraph.Length == 0)
            {
                lines.Add(new Line(paragraph.ToString(), paragraph.IsEmpty ? 0 : skFont.MeasureText(paragraph), offset));
            }
            else
            {
                int pos = 0;
                while (pos < paragraph.Length)
                {
                    var rest = paragraph[pos..];
                    int count = FittingText(rest, skFont, maxWidth);
                    if (count == 0) count = StringInfo.GetNextTextElementLength(rest);
                    if (count < rest.Length)
                    {
                        int space = rest[..count].LastIndexOf(' ');
                        if (space >= 0) count = space + 1;
                    }
                    var line = rest[..count].TrimEnd(' ');
                    lines.Add(new Line(line.ToString(), line.IsEmpty ? 0 : skFont.MeasureText(line), offset + pos));
                    pos += count;
                    while (pos < paragraph.Length && paragraph[pos] == ' ') pos++;
                }
            }

            if (newline < 0) break;
            offset = newline + 1;
        }
        return lines;
    }

    // Skia measures in UTF-16 units. A visible text element, such as a letter with a combining
    // accent or a joined emoji, has to move as a unit at a line break and before an ellipsis.
    internal static int FittingText(ReadOnlySpan<char> text, SKFont font, float width)
    {
        if (width <= 0) return 0;
        int count = (int)font.BreakText(text, width);
        if (count >= text.Length) return text.Length;
        int pos = 0;
        while (pos < count)
        {
            int next = pos + StringInfo.GetNextTextElementLength(text[pos..]);
            if (next > count) break;
            pos = next;
        }
        return pos;
    }

    public static SizeF Measure(string text, Font font, float maxWidth, bool wordWrap)
    {
        if (string.IsNullOrEmpty(text)) return new SizeF(0, LineHeight(font));
        var lines = Break(text, font, maxWidth, wordWrap);
        float w = 0;
        foreach (var l in lines) w = Math.Max(w, l.Width);
        return new SizeF(w, lines.Count * LineHeight(font));
    }

    public static string Ellipsize(string line, Font font, float maxWidth)
    {
        const string ellipsis = "…";
        var skFont = font.SKFont;
        if (skFont.MeasureText(line) <= maxWidth) return line;
        int n = FittingText(line, skFont, maxWidth - skFont.MeasureText(ellipsis));
        return string.Concat(line.AsSpan(0, n), ellipsis);
    }

    /// <summary>Positions and source offsets shared by painting and hit testing.</summary>
    internal static List<Line> Position(string text, Font font, RectangleF bounds, StringAlignment horizontal,
        StringAlignment vertical, bool wordWrap, Overflow overflow)
    {
        var lines = Break(text, font, wordWrap ? bounds.Width : 0, wordWrap);
        float height = LineHeight(font);
        float y = vertical switch
        {
            StringAlignment.Center => bounds.Top + (bounds.Height - lines.Count * height) / 2f,
            StringAlignment.Far => bounds.Bottom - lines.Count * height,
            _ => bounds.Top,
        };
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (overflow == Overflow.Ellipsis && line.Width > bounds.Width && bounds.Width > 0)
            {
                string shortened = Ellipsize(line.Text, font, bounds.Width);
                line = new Line(shortened, MeasureWidth(font, shortened), line.Start);
            }
            float x = horizontal switch
            {
                StringAlignment.Center => bounds.Left + (bounds.Width - line.Width) / 2f,
                StringAlignment.Far => bounds.Right - line.Width,
                _ => bounds.Left,
            };
            lines[i] = line with { X = x, Y = y };
            y += height;
        }
        return lines;
    }

    /// <summary>Draw text inside <paramref name="bounds"/> with the given alignment.</summary>
    public static void Draw(SKCanvas canvas, string text, Font font, SKColor color, RectangleF bounds,
        StringAlignment horizontal, StringAlignment vertical, bool wordWrap, bool clip, Overflow overflow)
    {
        if (string.IsNullOrEmpty(text)) return;
        var lines = Position(text, font, bounds, horizontal, vertical, wordWrap, overflow);
        DrawLines(canvas, lines, font, color, bounds, clip);
    }

    internal static void DrawLines(SKCanvas canvas, List<Line> lines, Font font, SKColor color, RectangleF bounds, bool clip)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        int saved = clip ? canvas.Save() : -1;
        try
        {
            if (clip) canvas.ClipRect(SkiaConvert.ToSK(bounds));
            foreach (var line in lines) DrawLine(canvas, line, font, paint);
        }
        finally
        {
            if (saved >= 0) canvas.RestoreToCount(saved);
        }
    }

    internal static void DrawLine(SKCanvas canvas, Line line, Font font, SKPaint paint)
    {
        if (line.Text.Length == 0) return;
        var skFont = font.SKFont;
        var metrics = skFont.Metrics;
        float x = line.X;
        float baseline = line.Y - metrics.Ascent;
        if (HermeticRendering.OutlineText)
        {
            using var outline = skFont.GetTextPath(line.Text, new SKPoint(x, baseline));
            canvas.DrawPath(outline, paint);
        }
        else
        {
            canvas.DrawText(line.Text, x, baseline, SKTextAlign.Left, skFont, paint);
        }
        if (font.Underline)
        {
            float uy = baseline + (metrics.UnderlinePosition ?? 1f);
            float th = metrics.UnderlineThickness ?? 1f;
            canvas.DrawRect(x, uy, line.Width, Math.Max(1f, th), paint);
        }
        if (font.Strikeout)
        {
            float sy = baseline + (metrics.StrikeoutPosition ?? -metrics.XHeight / 2f);
            float th = metrics.StrikeoutThickness ?? 1f;
            canvas.DrawRect(x, sy, line.Width, Math.Max(1f, th), paint);
        }
    }
}
