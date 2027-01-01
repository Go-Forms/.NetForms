using System.Drawing;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

/// <summary>Paints the themed edit area, including a separately positioned text rectangle.</summary>
public static class TextBoxRenderer
{
    public static bool IsSupported => true;

    public static void DrawTextBox(Graphics g, Rectangle bounds, TextBoxState state) =>
        DrawTextBox(g, bounds, null, null, state);

    public static void DrawTextBox(Graphics g, Rectangle bounds, string? textBoxText, Font? font, TextBoxState state) =>
        DrawTextBox(g, bounds, textBoxText, font, TextFormatFlags.TextBoxControl, state);

    public static void DrawTextBox(Graphics g, Rectangle bounds, string? textBoxText, Font? font, Rectangle textBounds, TextBoxState state) =>
        DrawTextBox(g, bounds, textBoxText, font, textBounds, TextFormatFlags.TextBoxControl, state);

    public static void DrawTextBox(Graphics g, Rectangle bounds, string? textBoxText, Font? font, TextFormatFlags flags, TextBoxState state) =>
        DrawTextBox(g, bounds, textBoxText, font, Rectangle.Inflate(bounds, -3, -3), flags, state);

    public static void DrawTextBox(Graphics g, Rectangle bounds, string? textBoxText, Font? font, Rectangle textBounds,
        TextFormatFlags flags, TextBoxState state)
    {
        ArgumentNullException.ThrowIfNull(g);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        Color face = state is TextBoxState.Readonly or TextBoxState.Disabled ? SystemColors.Control : SystemColors.Window;
        Color border = state switch
        {
            TextBoxState.Disabled => Theme.ButtonBorderDisabled,
            TextBoxState.Hot or TextBoxState.Selected or (TextBoxState)5 => Theme.WindowBorderFocused,
            _ => Theme.WindowBorder,
        };
        using (var b = new SolidBrush(face)) g.FillRectangle(b, bounds);
        using (var p = new Pen(border)) g.DrawRectangle(p, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        if (!string.IsNullOrEmpty(textBoxText) && textBounds.Width > 0 && textBounds.Height > 0)
            TextRenderer.DrawText(g, textBoxText, font ?? Control.DefaultFont, textBounds,
                state == TextBoxState.Disabled ? Theme.DisabledText : SystemColors.WindowText, flags);
    }
}
