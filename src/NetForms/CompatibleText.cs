using System;
using System.Drawing;
using System.Drawing.Text;

namespace System.Windows.Forms;

/// <summary>GDI+ text for controls that opt into UseCompatibleTextRendering.</summary>
internal static class CompatibleText
{
    private static StringFormat Format(TextFormatFlags flags)
    {
        bool rtl = (flags & TextFormatFlags.RightToLeft) != 0;
        var format = new StringFormat
        {
            HotkeyPrefix = (flags & TextFormatFlags.NoPrefix) != 0 ? HotkeyPrefix.None :
                (flags & TextFormatFlags.HidePrefix) != 0 ? HotkeyPrefix.Hide : HotkeyPrefix.Show,
            Alignment = (flags & TextFormatFlags.HorizontalCenter) != 0 ? StringAlignment.Center :
                ((flags & TextFormatFlags.Right) != 0) ^ rtl ? StringAlignment.Far : StringAlignment.Near,
            LineAlignment = (flags & TextFormatFlags.VerticalCenter) != 0 ? StringAlignment.Center :
                (flags & TextFormatFlags.Bottom) != 0 ? StringAlignment.Far : StringAlignment.Near,
            Trimming = (flags & TextFormatFlags.EndEllipsis) != 0 ? StringTrimming.EllipsisCharacter : StringTrimming.Character
        };
        if ((flags & TextFormatFlags.WordBreak) == 0) format.FormatFlags |= StringFormatFlags.NoWrap;
        if (rtl) format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        return format;
    }

    internal static Size Measure(string? text, Font font, Size proposed, TextFormatFlags flags, bool trailing = false)
    {
        if (string.IsNullOrEmpty(text)) return Size.Empty;
        using var format = Format(flags);
        if (trailing) format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        // Use the same layout as Graphics.MeasureString without allocating a bitmap or a DC.
        var area = new RectangleF(0, 0,
            proposed.Width is > 0 and < int.MaxValue ? proposed.Width : 0,
            proposed.Height is > 0 and < int.MaxValue ? proposed.Height : 0);
        return Size.Ceiling(new StringLayout(text, font, area, format, 1f).Size);
    }

    internal static void Draw(Graphics g, string? text, Font font, Rectangle bounds, Color color,
        TextFormatFlags flags, bool compatible)
    {
        if (!compatible)
        {
            TextRenderer.DrawText(g, text, font, bounds, color, flags);
            return;
        }
        if (bounds.Width <= 0 || bounds.Height <= 0 || string.IsNullOrEmpty(text)) return;
        using var brush = new SolidBrush(color);
        using var format = Format(flags);
        g.DrawString(text, font, brush, bounds, format);
    }
}
