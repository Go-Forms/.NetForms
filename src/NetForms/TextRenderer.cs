using System;
using System.Collections.Generic;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// The GDI-style text API every control uses to measure and draw its text. This is the
/// metric reference of NetForms (see docs/PLAN.md §7): the default flags add GDI's glyph
/// overhang padding on the left and right, <see cref="TextFormatFlags.NoPadding"/> removes it.
/// </summary>
public static partial class TextRenderer
{
    public static Size MeasureText(ReadOnlySpan<char> text, Font? font) =>
        MeasureText(text.ToString(), font);

    public static Size MeasureText(ReadOnlySpan<char> text, Font? font, Size proposedSize) =>
        MeasureText(text.ToString(), font, proposedSize);

    public static Size MeasureText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font) =>
        MeasureText(dc, text.ToString(), font);

    public static Size MeasureText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Size proposedSize) =>
        MeasureText(dc, text.ToString(), font, proposedSize);

    public static Size MeasureText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Size proposedSize, TextFormatFlags flags) =>
        MeasureText(dc, text.ToString(), font, proposedSize, flags);

    public static Size MeasureText(ReadOnlySpan<char> text, Font? font, Size proposedSize, TextFormatFlags flags) =>
        MeasureText(text.ToString(), font, proposedSize, flags);

    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Point pt, Color foreColor) =>
        DrawText(dc, text.ToString(), font, pt, foreColor);

    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Point pt, Color foreColor, TextFormatFlags flags) =>
        DrawText(dc, text.ToString(), font, pt, foreColor, flags);

    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Point pt, Color foreColor, Color backColor) =>
        DrawText(dc, text.ToString(), font, pt, foreColor, backColor);

    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Point pt, Color foreColor, Color backColor, TextFormatFlags flags) =>
        DrawText(dc, text.ToString(), font, pt, foreColor, backColor, flags);

    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor) =>
        DrawText(dc, text.ToString(), font, bounds, foreColor);

    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor, Color backColor) =>
        DrawText(dc, text.ToString(), font, bounds, foreColor, backColor);

    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor, Color backColor, TextFormatFlags flags) =>
        DrawText(dc, text.ToString(), font, bounds, foreColor, backColor, flags);

    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor, TextFormatFlags flags) =>
        DrawText(dc, text.ToString(), font, bounds, foreColor, flags);

    // A native combo uses its assigned (rounded) HFONT for live items.
    // TextRenderer measures the preferred size with a ceiling instead.
    internal static int ComboCellHeight(Font font, bool live)
    {
#if !NETFORMS_EXTERNAL_HOST
        if (WindowsMetrics.For(font, roundToNearest: live) is { } metrics) return metrics.Height;
#endif
        return Math.Max(1, font.Height - 1);
    }

    internal static int CellHeight(Font font)
    {
#if !NETFORMS_EXTERNAL_HOST
        if (WindowsMetrics.For(font) is { } metrics) return metrics.Height;
#endif
        return Math.Max(1, (int)Math.Ceiling(TextLayout.CellHeight(font)));
    }

    public static Size MeasureText(string? text, Font? font) => MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.Default);

    public static Size MeasureText(string? text, Font? font, Size proposedSize) => MeasureText(text, font, proposedSize, TextFormatFlags.Default);

    public static Size MeasureText(IDeviceContext dc, string? text, Font? font) =>
        MeasureText(dc, text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.Default);

    public static Size MeasureText(IDeviceContext dc, string? text, Font? font, Size proposedSize) =>
        MeasureText(dc, text, font, proposedSize, TextFormatFlags.Default);

    public static Size MeasureText(IDeviceContext dc, string? text, Font? font, Size proposedSize, TextFormatFlags flags)
    {
        ArgumentNullException.ThrowIfNull(dc);
        return MeasureText(text, font, proposedSize, flags);
    }

    public static Size MeasureText(string? text, Font? font, Size proposedSize, TextFormatFlags flags)
    {
        if (string.IsNullOrEmpty(text)) return Size.Empty;
#if !NETFORMS_EXTERNAL_HOST
        if (WindowsMetrics.For(font) is { } metrics) return metrics.Measure(text, proposedSize, flags);
#endif
        font ??= Control.DefaultFont;

        return MeasureDisplay(PrepareText(text, flags), font, proposedSize, flags);
    }

    public static void DrawText(IDeviceContext dc, string? text, Font? font, Point pt, Color foreColor) =>
        DrawText(dc, text, font, pt, foreColor, TextFormatFlags.Default);

    public static void DrawText(IDeviceContext dc, string? text, Font? font, Point pt, Color foreColor, TextFormatFlags flags)
    {
        ArgumentNullException.ThrowIfNull(dc);
        if (string.IsNullOrEmpty(text)) return;
        font ??= Control.DefaultFont;
        var size = MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), flags | TextFormatFlags.NoClipping);
        DrawText(dc, text, font, new Rectangle(pt, size), foreColor, flags | TextFormatFlags.NoClipping);
    }

    public static void DrawText(IDeviceContext dc, string? text, Font? font, Point pt, Color foreColor, Color backColor) =>
        DrawText(dc, text, font, pt, foreColor, backColor, TextFormatFlags.Default);

    public static void DrawText(IDeviceContext dc, string? text, Font? font, Point pt, Color foreColor, Color backColor, TextFormatFlags flags)
    {
        FillBack(dc, new Rectangle(pt, MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), flags)), backColor);
        DrawText(dc, text, font, pt, foreColor, flags);
    }

    public static void DrawText(IDeviceContext dc, string? text, Font? font, Rectangle bounds, Color foreColor) =>
        DrawText(dc, text, font, bounds, foreColor, TextFormatFlags.Default);

    public static void DrawText(IDeviceContext dc, string? text, Font? font, Rectangle bounds, Color foreColor, Color backColor) =>
        DrawText(dc, text, font, bounds, foreColor, backColor, TextFormatFlags.Default);

    public static void DrawText(IDeviceContext dc, string? text, Font? font, Rectangle bounds, Color foreColor, Color backColor, TextFormatFlags flags)
    {
        FillBack(dc, bounds, backColor);
        DrawText(dc, text, font, bounds, foreColor, flags);
    }

    public static void DrawText(IDeviceContext dc, string? text, Font? font, Rectangle bounds, Color foreColor, TextFormatFlags flags)
    {
        ArgumentNullException.ThrowIfNull(dc);
        if (string.IsNullOrEmpty(text)) return;
        if (dc is DrawItemEventArgs item) dc = item.Graphics;
        if (dc is PaintEventArgs paint) dc = paint.Graphics;
        if (dc is not Graphics g) throw new ArgumentException("Only Graphics device contexts are supported.", nameof(dc));
        font ??= Control.DefaultFont;

        bool showPrefix = (flags & (TextFormatFlags.NoPrefix | TextFormatFlags.HidePrefix)) == 0;
        List<int>? markers = showPrefix && text.Contains('&') ? new() : null;
        text = PrepareText(text, flags, markers: markers);
        var lines = LayoutLines(text, font, bounds, flags, out var inner);
        bool clip = (flags & TextFormatFlags.NoClipping) == 0;
        if (!showPrefix || (flags & TextFormatFlags.PrefixOnly) == 0)
            TextLayout.DrawLines(g.Canvas, lines, font, SkiaConvert.ToSK(foreColor), inner, clip);
        if (markers is { Count: > 0 })
            DrawMnemonics(g.Canvas, lines, font, foreColor, inner, clip, markers);
    }

    private static void FillBack(IDeviceContext dc, Rectangle bounds, Color backColor)
    {
        if (dc is DrawItemEventArgs item) dc = item.Graphics;
        if (dc is PaintEventArgs paint) dc = paint.Graphics;
        if (backColor.A == 0 || dc is not Graphics g) return;
        using var b = new SolidBrush(backColor);
        g.FillRectangle(b, bounds);
    }

    /// <summary>Strip mnemonic prefixes ("&amp;File" → "File", "&amp;&amp;" → "&amp;") unless NoPrefix asks to keep them.</summary>
    internal static string PrepareText(string text, TextFormatFlags flags, int[]? offsets = null, List<int>? markers = null)
    {
        bool prefixes = (flags & TextFormatFlags.NoPrefix) == 0;
        bool singleLine = (flags & TextFormatFlags.SingleLine) != 0;
        if ((!prefixes || !text.Contains('&')) && (!singleLine || text.AsSpan().IndexOfAny('\r', '\n') < 0))
            return text;

        var sb = new System.Text.StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (offsets != null) offsets[i] = sb.Length;
            if (singleLine && text[i] is '\r' or '\n') continue;
            if (prefixes && text[i] == '&')
            {
                if (i + 1 < text.Length && text[i + 1] == '&')
                {
                    sb.Append('&');
                    i++;
                    if (offsets != null) offsets[i] = sb.Length;
                }
                else if (i + 1 < text.Length) markers?.Add(sb.Length);
                continue;
            }
            sb.Append(text[i]);
        }
        if (offsets != null) offsets[text.Length] = sb.Length;
        return sb.ToString();
    }

    private static (int left, int right) Padding(Font font, TextFormatFlags flags)
    {
#if !NETFORMS_EXTERNAL_HOST
        if (WindowsMetrics.For(font) is { } metrics) return TextPadding(metrics.Height, flags);
#endif
        return TextPadding(font.SizeInPixels, flags);
    }

    private static (int left, int right) TextPadding(float height, TextFormatFlags flags)
    {
        if ((flags & TextFormatFlags.NoPadding) != 0) return (0, 0);
        float overhang = height / 6f;
        return (flags & TextFormatFlags.LeftAndRightPadding) == 0
            ? ((int)Math.Ceiling(overhang), (int)Math.Ceiling(overhang * 1.5f))
            : ((int)Math.Ceiling(overhang * 2f), (int)Math.Ceiling(overhang * 2.5f));
    }
}
