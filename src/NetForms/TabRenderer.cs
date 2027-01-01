using System.Drawing;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

/// <summary>Paints individual tab headers and the page behind them with the same theme as TabControl.</summary>
public static class TabRenderer
{
    private const TextFormatFlags DefaultFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
        TextFormatFlags.SingleLine;

    public static bool IsSupported => true;

    public static void DrawTabItem(Graphics g, Rectangle bounds, TabItemState state) =>
        DrawTabItem(g, bounds, false, state);

    public static void DrawTabItem(Graphics g, Rectangle bounds, bool focused, TabItemState state) =>
        DrawTabItem(g, bounds, null, null, focused, state);

    public static void DrawTabItem(Graphics g, Rectangle bounds, string? tabItemText, Font? font, TabItemState state) =>
        DrawTabItem(g, bounds, tabItemText, font, false, state);

    public static void DrawTabItem(Graphics g, Rectangle bounds, string? tabItemText, Font? font, bool focused, TabItemState state) =>
        DrawTabItem(g, bounds, tabItemText, font, DefaultFlags, focused, state);

    public static void DrawTabItem(Graphics g, Rectangle bounds, string? tabItemText, Font? font, TextFormatFlags flags,
        bool focused, TabItemState state) =>
        DrawTabItem(g, bounds, tabItemText, font, flags, null, Rectangle.Empty, focused, state);

    public static void DrawTabItem(Graphics g, Rectangle bounds, Image? image, Rectangle imageRectangle, bool focused, TabItemState state) =>
        DrawTabItem(g, bounds, null, null, DefaultFlags, image, imageRectangle, focused, state);

    public static void DrawTabItem(Graphics g, Rectangle bounds, string? tabItemText, Font? font, Image? image,
        Rectangle imageRectangle, bool focused, TabItemState state) =>
        DrawTabItem(g, bounds, tabItemText, font, DefaultFlags, image, imageRectangle, focused, state);

    public static void DrawTabItem(Graphics g, Rectangle bounds, string? tabItemText, Font? font, TextFormatFlags flags,
        Image? image, Rectangle imageRectangle, bool focused, TabItemState state)
    {
        ArgumentNullException.ThrowIfNull(g);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        DrawHeader(g, bounds, state, SystemColors.Window, false);
        if (image != null) g.DrawImage(image, imageRectangle);
        var content = Rectangle.Inflate(bounds, -3, -3);
        if (content.Width <= 0 || content.Height <= 0) return;
        if (!string.IsNullOrEmpty(tabItemText))
            TextRenderer.DrawText(g, tabItemText, font ?? Control.DefaultFont, content,
                state == TabItemState.Disabled ? Theme.DisabledText : SystemColors.ControlText, flags);
        if (focused) ControlPaint.DrawFocusRectangle(g, content);
    }

    public static void DrawTabPage(Graphics g, Rectangle bounds) => DrawPage(g, bounds, SystemColors.Window);

    internal static void DrawPage(Graphics g, Rectangle bounds, Color face)
    {
        ArgumentNullException.ThrowIfNull(g);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        using var fill = new SolidBrush(face);
        using var pen = new Pen(Theme.ScrollThumb);
        g.FillRectangle(fill, bounds);
        g.DrawRectangle(pen, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
    }

    internal static void DrawHeader(Graphics g, Rectangle bounds, TabItemState state, Color page, bool bottom)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        Color face = state switch
        {
            TabItemState.Selected => page,
            TabItemState.Hot => Theme.ButtonFaceHot,
            TabItemState.Disabled => Theme.ButtonFaceDisabled,
            _ => Theme.ButtonFace,
        };
        Color border = state switch
        {
            TabItemState.Selected => Theme.ScrollThumb,
            TabItemState.Disabled => Theme.ButtonBorderDisabled,
            _ => Theme.ButtonBorder,
        };
        using var fill = new SolidBrush(face);
        using var pen = new Pen(border);
        g.FillRectangle(fill, bounds);
        if (state == TabItemState.Selected)
        {
            // The open edge connects the selected tab to its page.
            int y = bottom ? bounds.Bottom - 1 : bounds.Top;
            g.DrawLine(pen, bounds.Left, bounds.Top, bounds.Left, bounds.Bottom - 1);
            g.DrawLine(pen, bounds.Right - 1, bounds.Top, bounds.Right - 1, bounds.Bottom - 1);
            g.DrawLine(pen, bounds.Left, y, bounds.Right - 1, y);
        }
        else g.DrawRectangle(pen, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
    }
}
