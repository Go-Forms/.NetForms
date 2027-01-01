using System;
using System.Drawing.Text;

namespace System.Drawing;

public sealed partial class Graphics
{
    // --- text ----------------------------------------------------------------------

    public void DrawString(string? s, Font font, Brush brush, float x, float y) => DrawString(s, font, brush, new RectangleF(x, y, 0, 0), null);

    public void DrawString(string? s, Font font, Brush brush, PointF point) => DrawString(s, font, brush, new RectangleF(point.X, point.Y, 0, 0), null);

    public void DrawString(string? s, Font font, Brush brush, float x, float y, StringFormat? format) => DrawString(s, font, brush, new RectangleF(x, y, 0, 0), format);

    public void DrawString(string? s, Font font, Brush brush, PointF point, StringFormat? format) => DrawString(s, font, brush, new RectangleF(point.X, point.Y, 0, 0), format);

    public void DrawString(string? s, Font font, Brush brush, RectangleF layoutRectangle) => DrawString(s, font, brush, layoutRectangle, null);

    public void DrawString(string? s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat? format)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(brush);
        if (string.IsNullOrEmpty(s)) return;
        var layout = new StringLayout(s, font, layoutRectangle, format, ScaleForFont(font));
        PrepareBrush(brush);
        _paint.IsAntialias = TextRenderingHint is not (TextRenderingHint.SingleBitPerPixel or TextRenderingHint.SingleBitPerPixelGridFit);
        layout.Draw(Canvas, _paint);
    }

    internal float ScaleForFont(Font font)
    {
        if (font.Unit is GraphicsUnit.Pixel or GraphicsUnit.World) return 1f;
        if (TextScale != 1 && PageUnit == GraphicsUnit.Display) return TextScale;
        return DpiX / (96f * PageFactor(DpiX));
    }

    public SizeF MeasureString(string? text, Font font) => MeasureString(text, font, new SizeF(0, 0), null);

    public SizeF MeasureString(string? text, Font font, int width) => MeasureString(text, font, new SizeF(width, 0), null);

    public SizeF MeasureString(string? text, Font font, SizeF layoutArea) => MeasureString(text, font, layoutArea, null);

    public SizeF MeasureString(string? text, Font font, int width, StringFormat? format) => MeasureString(text, font, new SizeF(width, 0), format);

    public SizeF MeasureString(string? text, Font font, PointF origin, StringFormat? stringFormat) => MeasureString(text, font, new SizeF(0, 0), stringFormat);

    public SizeF MeasureString(string? text, Font font, SizeF layoutArea, StringFormat? stringFormat) =>
        MeasureString(text, font, layoutArea, stringFormat, out _, out _);

    public SizeF MeasureString(string? text, Font font, SizeF layoutArea, StringFormat? stringFormat, out int charactersFitted, out int linesFilled) =>
        MeasureCore(text, font, new RectangleF(PointF.Empty, layoutArea), stringFormat, out charactersFitted, out linesFilled);

    public SizeF MeasureStringInternal(ReadOnlySpan<char> text, Font font, RectangleF layoutArea, StringFormat? stringFormat, out int charactersFitted, out int linesFilled) =>
        MeasureCore(text.ToString(), font, layoutArea, stringFormat, out charactersFitted, out linesFilled);

    private SizeF MeasureCore(string? text, Font font, RectangleF layoutArea, StringFormat? format, out int charactersFitted, out int linesFilled)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (string.IsNullOrEmpty(text))
        {
            charactersFitted = linesFilled = 0;
            return SizeF.Empty;
        }
        var layout = new StringLayout(text, font, layoutArea, format, ScaleForFont(font));
        charactersFitted = layout.Fitted;
        linesFilled = layout.Lines;
        return layout.Size;
    }

    public Region[] MeasureCharacterRanges(string? text, Font font, RectangleF layoutRect, StringFormat? stringFormat)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (string.IsNullOrEmpty(text)) return [];
        if (stringFormat == null) throw new ArgumentException("A string format with character ranges is required.");
        var ranges = stringFormat.Ranges;
        if (ranges.IsEmpty) return [];
        foreach (var range in ranges)
            if ((uint)range.First > text.Length || (ulong)((long)range.First + range.Length) > (ulong)text.Length)
                throw new ArgumentException("A character range extends outside the input text.");
        var layout = new StringLayout(text, font, layoutRect, stringFormat, ScaleForFont(font));
        var result = new Region[ranges.Length];
        for (int i = 0; i < result.Length; i++)
        {
            var range = ranges[i];
            int a = range.First, b = a + range.Length;
            result[i] = layout.Range(Math.Min(a, b), Math.Max(a, b));
        }
        return result;
    }

    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, float x, float y) =>
        DrawString(s.ToString(), font, brush, x, y);

    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, PointF point) =>
        DrawString(s.ToString(), font, brush, point);

    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, float x, float y, StringFormat? format) =>
        DrawString(s.ToString(), font, brush, x, y, format);

    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, PointF point, StringFormat? format) =>
        DrawString(s.ToString(), font, brush, point, format);

    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, RectangleF layoutRectangle) =>
        DrawString(s.ToString(), font, brush, layoutRectangle);

    public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat? format) =>
        DrawString(s.ToString(), font, brush, layoutRectangle, format);

    public SizeF MeasureString(ReadOnlySpan<char> text, Font font) =>
        MeasureString(text.ToString(), font);

    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, int width) =>
        MeasureString(text.ToString(), font, width);

    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea) =>
        MeasureString(text.ToString(), font, layoutArea);

    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, int width, StringFormat? format) =>
        MeasureString(text.ToString(), font, width, format);

    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, PointF origin, StringFormat? stringFormat) =>
        MeasureString(text.ToString(), font, origin, stringFormat);

    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea, StringFormat? stringFormat) =>
        MeasureString(text.ToString(), font, layoutArea, stringFormat);

    public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea, StringFormat? stringFormat, out int charactersFitted, out int linesFilled) =>
        MeasureString(text.ToString(), font, layoutArea, stringFormat, out charactersFitted, out linesFilled);

    public Region[] MeasureCharacterRanges(ReadOnlySpan<char> text, Font font, RectangleF layoutRect, StringFormat? stringFormat) =>
        MeasureCharacterRanges(text.ToString(), font, layoutRect, stringFormat);
}
