using System.Drawing;

namespace System.Windows.Forms.VisualStyles;

public sealed partial class VisualStyleRenderer
{
    public void DrawText(IDeviceContext dc, Rectangle bounds, string? textToDraw) =>
        DrawText(dc, bounds, textToDraw, false);

    public void DrawText(IDeviceContext dc, Rectangle bounds, string? textToDraw, bool drawDisabled) =>
        DrawText(dc, bounds, textToDraw, drawDisabled, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine);

    public void DrawText(IDeviceContext dc, Rectangle bounds, string? textToDraw, bool drawDisabled, TextFormatFlags flags)
    {
        var g = Context(dc);
        if (string.IsNullOrEmpty(textToDraw) || bounds.Width <= 0 || bounds.Height <= 0) return;
        TextRenderer.DrawText(g, textToDraw, Control.DefaultFont, bounds, drawDisabled ? Theme.DisabledText : TextColor, flags);
    }

    public Rectangle GetTextExtent(IDeviceContext dc, string textToDraw, TextFormatFlags flags) =>
        GetTextExtent(dc, Rectangle.Empty, textToDraw, flags);

    public Rectangle GetTextExtent(IDeviceContext dc, Rectangle bounds, string textToDraw, TextFormatFlags flags)
    {
        var g = Context(dc);
        ArgumentNullException.ThrowIfNull(textToDraw);
        Size size = TextRenderer.MeasureText(g, textToDraw, Control.DefaultFont, bounds.Size, flags | TextFormatFlags.NoPadding);
        if ((flags & TextFormatFlags.SingleLine) != 0 && bounds.Height > size.Height)
        {
            if ((flags & TextFormatFlags.VerticalCenter) != 0) size.Height += (bounds.Height - size.Height) / 2;
            else if ((flags & TextFormatFlags.Bottom) != 0) size.Height = bounds.Height;
        }
        return new Rectangle(bounds.Location, size);
    }

    public TextMetrics GetTextMetrics(IDeviceContext dc)
    {
        var g = Context(dc);
        var font = Control.DefaultFont;
        var m = font.SKFont.Metrics;
        int ascent = (int)Math.Ceiling(-m.Ascent), descent = (int)Math.Ceiling(m.Descent);
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
        int average = (int)Math.Round(TextRenderer.MeasureText(g, letters, font, Size.Empty,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width / (double)letters.Length);
        return new TextMetrics
        {
            Ascent = ascent,
            Descent = descent,
            Height = ascent + descent,
            InternalLeading = Math.Max(0, ascent + descent - (int)Math.Round(font.SizeInPixels)),
            ExternalLeading = Math.Max(0, (int)Math.Round(m.Leading)),
            AverageCharWidth = average,
            MaxCharWidth = Math.Max(average, (int)Math.Ceiling(m.MaxCharacterWidth)),
            Weight = font.Bold ? 700 : 400,
            DigitizedAspectX = (int)Math.Round(g.DpiX),
            DigitizedAspectY = (int)Math.Round(g.DpiY),
            FirstChar = ' ',
            LastChar = char.MaxValue,
            DefaultChar = '?',
            BreakChar = ' ',
            Italic = font.Italic,
            Underlined = font.Underline,
            StruckOut = font.Strikeout,
            PitchAndFamily = TextMetricsPitchAndFamilyValues.TrueType | TextMetricsPitchAndFamilyValues.Vector,
            CharSet = (TextMetricsCharacterSet)font.GdiCharSet,
        };
    }
}
