using System.Drawing;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

public static class TrackBarRenderer
{
    public static bool IsSupported => true;

    public static void DrawHorizontalTrack(Graphics g, Rectangle bounds) => ProgressBarRenderer.DrawHorizontalBar(g, bounds);
    public static void DrawVerticalTrack(Graphics g, Rectangle bounds) => ProgressBarRenderer.DrawVerticalBar(g, bounds);

    public static void DrawHorizontalThumb(Graphics g, Rectangle bounds, TrackBarThumbState state) => Thumb(g, bounds, state, DockStyle.None);
    public static void DrawVerticalThumb(Graphics g, Rectangle bounds, TrackBarThumbState state) => Thumb(g, bounds, state, DockStyle.None);
    public static void DrawLeftPointingThumb(Graphics g, Rectangle bounds, TrackBarThumbState state) => Thumb(g, bounds, state, DockStyle.Left);
    public static void DrawRightPointingThumb(Graphics g, Rectangle bounds, TrackBarThumbState state) => Thumb(g, bounds, state, DockStyle.Right);
    public static void DrawTopPointingThumb(Graphics g, Rectangle bounds, TrackBarThumbState state) => Thumb(g, bounds, state, DockStyle.Top);
    public static void DrawBottomPointingThumb(Graphics g, Rectangle bounds, TrackBarThumbState state) => Thumb(g, bounds, state, DockStyle.Bottom);

    public static Size GetLeftPointingThumbSize(Graphics g, TrackBarThumbState state) => ThumbSize(g, true);
    public static Size GetRightPointingThumbSize(Graphics g, TrackBarThumbState state) => ThumbSize(g, true);
    public static Size GetTopPointingThumbSize(Graphics g, TrackBarThumbState state) => ThumbSize(g, false);
    public static Size GetBottomPointingThumbSize(Graphics g, TrackBarThumbState state) => ThumbSize(g, false);

    private static Size ThumbSize(Graphics dc, bool vertical)
    {
        ArgumentNullException.ThrowIfNull(dc);
        return new Size((int)Math.Round((vertical ? 19 : 11) * dc.DpiX / 96f),
            (int)Math.Round((vertical ? 11 : 19) * dc.DpiY / 96f));
    }

    internal static void Thumb(Graphics g, Rectangle bounds, TrackBarThumbState state, DockStyle direction)
    {
        ArgumentNullException.ThrowIfNull(g);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        Color face = state switch
        {
            TrackBarThumbState.Disabled => Theme.ButtonFaceDisabled,
            TrackBarThumbState.Pressed => Theme.ButtonBorderPressed,
            TrackBarThumbState.Hot => Theme.ButtonBorderHot,
            _ => Theme.Accent,
        };
        using var fill = new SolidBrush(face);
        if (direction == DockStyle.None)
        {
            g.FillRectangle(fill, bounds);
            return;
        }

        // Draw the same pentagon in each orientation. The point faces the ticks.
        int l = bounds.Left, r = bounds.Right, t = bounds.Top, b = bounds.Bottom;
        int n = Math.Min(bounds.Width, bounds.Height) / 2;
        float x = bounds.Left + bounds.Width / 2f, y = bounds.Top + bounds.Height / 2f;
        PointF[] outline = direction switch
        {
            DockStyle.Left => [new(l, y), new(l + n, t), new(r, t), new(r, b), new(l + n, b)],
            DockStyle.Right => [new(l, t), new(r - n, t), new(r, y), new(r - n, b), new(l, b)],
            DockStyle.Top => [new(l, t + n), new(x, t), new(r, t + n), new(r, b), new(l, b)],
            _ => [new(l, t), new(r, t), new(r, b - n), new(x, b), new(l, b - n)],
        };
        g.FillPolygon(fill, outline);
    }

    public static void DrawHorizontalTicks(Graphics g, Rectangle bounds, int numTicks, EdgeStyle edgeStyle) =>
        Ticks(g, bounds, numTicks, edgeStyle, false);

    public static void DrawVerticalTicks(Graphics g, Rectangle bounds, int numTicks, EdgeStyle edgeStyle) =>
        Ticks(g, bounds, numTicks, edgeStyle, true);

    private static void Ticks(Graphics g, Rectangle bounds, int count, EdgeStyle style, bool vertical)
    {
        ArgumentNullException.ThrowIfNull(g);
        if (bounds.Width <= 0 || bounds.Height <= 0 || count <= 0) return;
        int length = vertical ? bounds.Height : bounds.Width;
        // WinForms reserves two pixels per mark. Once every position has a mark,
        // further repeats would paint exactly the same columns.
        int span = Math.Max(0, length - 2);
        count = Math.Min(count, span + 1);
        bool raised = style is EdgeStyle.Raised or EdgeStyle.Bump;
        using var first = new SolidBrush(raised ? SystemColors.ControlLight : SystemColors.ControlDarkDark);
        using var second = new SolidBrush(raised ? SystemColors.ControlDarkDark : SystemColors.ControlLight);
        for (int i = 0; i < count; i++)
        {
            // Round the final coordinate. Half-way positions depend on the origin's parity.
            int position = (int)Math.Round((vertical ? bounds.Top : bounds.Left) + (double)i * span / Math.Max(1, count - 1));
            Rectangle tick = vertical ? new Rectangle(bounds.Left, position, bounds.Width, 1)
                : new Rectangle(position, bounds.Top, 1, bounds.Height);
            g.FillRectangle(first, tick);
            if (length == 1) continue;
            tick.Offset(vertical ? 0 : 1, vertical ? 1 : 0);
            g.FillRectangle(second, tick);
        }
    }
}
