using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms.VisualStyles;

public sealed partial class VisualStyleRenderer
{
    public void DrawBackground(IDeviceContext dc, Rectangle bounds) => DrawBackground(dc, bounds, bounds);

    public void DrawBackground(IDeviceContext dc, Rectangle bounds, Rectangle clipRectangle)
    {
        Graphics g = Context(dc);
        var clip = Rectangle.Intersect(bounds, clipRectangle);
        if (clip.Width <= 0 || clip.Height <= 0) return;
        var saved = g.Save();
        try
        {
            g.IntersectClip(clip);
            PaintPart(g, bounds);
        }
        finally { g.Restore(saved); }
    }

    private void PaintPart(Graphics g, Rectangle r)
    {
        int state = State < 1 ? 1 : State;
        var button = InteractionState switch { 3 => ButtonState.Pushed, 4 => ButtonState.Inactive, _ => ButtonState.Normal };
        switch (_kind, Part)
        {
            case ("BUTTON", 2): RadioButtonRenderer.DrawRadioButton(g, Center(r, 13, 13), (RadioButtonState)state); break;
            case ("BUTTON", 3): CheckBoxRenderer.DrawCheckBox(g, Center(r, 13, 13), (CheckBoxState)state); break;
            case ("BUTTON", 4): GroupBoxRenderer.DrawGroupBox(g, r, (GroupBoxState)state); break;
            case ("BUTTON", _): ButtonRenderer.DrawButton(g, r, (PushButtonState)state); break;
            case ("EDIT", 2): g.FillRectangle(SystemBrushes.WindowText, r); break;
            case ("EDIT", _): TextBoxRenderer.DrawTextBox(g, r, (TextBoxState)state); break;
            case ("COMBOBOX", 1 or 6 or 7): ComboBoxRenderer.DrawDropDownButton(g, r, (ComboBoxState)state); break;
            case ("COMBOBOX", _): ComboBoxRenderer.DrawTextBox(g, r, (ComboBoxState)state); break;
            case ("TAB", >= 9): TabRenderer.DrawTabPage(g, r); break;
            case ("TAB", _): TabRenderer.DrawTabItem(g, r, (TabItemState)state); break;
            case ("PROGRESS", 1): ProgressBarRenderer.DrawHorizontalBar(g, r); break;
            case ("PROGRESS", 2): ProgressBarRenderer.DrawVerticalBar(g, r); break;
            case ("PROGRESS", 4 or 6): ProgressBarRenderer.DrawVerticalChunks(g, r); break;
            case ("PROGRESS", _): ProgressBarRenderer.DrawHorizontalChunks(g, r); break;
            case ("TRACKBAR", 1): TrackBarRenderer.DrawHorizontalTrack(g, r); break;
            case ("TRACKBAR", 2): TrackBarRenderer.DrawVerticalTrack(g, r); break;
            case ("TRACKBAR", 9): TrackBarRenderer.DrawHorizontalTicks(g, r, 1, EdgeStyle.Sunken); break;
            case ("TRACKBAR", 10): TrackBarRenderer.DrawVerticalTicks(g, r, 1, EdgeStyle.Sunken); break;
            case ("TRACKBAR", _):
                var direction = Part switch
                {
                    4 => DockStyle.Bottom, 5 => DockStyle.Top, 7 => DockStyle.Left, 8 => DockStyle.Right, _ => DockStyle.None,
                };
                TrackBarRenderer.Thumb(g, r, (TrackBarThumbState)state, direction);
                break;
            case ("SCROLLBAR", 1): ScrollBarRenderer.DrawArrowButton(g, r, (ScrollBarArrowButtonState)state); break;
            case ("SCROLLBAR", 2 or 8): ScrollBarRenderer.DrawHorizontalThumb(g, r, (ScrollBarState)state); break;
            case ("SCROLLBAR", 3 or 9): ScrollBarRenderer.DrawVerticalThumb(g, r, (ScrollBarState)state); break;
            case ("SCROLLBAR", 4 or 5): ScrollBarRenderer.DrawLeftHorizontalTrack(g, r, (ScrollBarState)state); break;
            case ("SCROLLBAR", 6 or 7): ScrollBarRenderer.DrawUpperVerticalTrack(g, r, (ScrollBarState)state); break;
            case ("SCROLLBAR", 10): ScrollBarRenderer.DrawSizeBox(g, r, (ScrollBarSizeBoxState)state); break;
            case ("SPIN" or "PAGE", _):
                ControlPaint.DrawScrollButton(g, r, Part switch
                {
                    2 => ScrollButton.Down, 3 => ScrollButton.Right, 4 => ScrollButton.Left, _ => ScrollButton.Up,
                }, button);
                break;
            case ("STATUS", 3): ControlPaint.DrawSizeGrip(g, Theme.StatusStripBackground, r); break;
            case ("WINDOW", >= 15 and <= 24):
                ControlPaint.DrawCaptionButton(g, r, Part switch
                {
                    15 or 16 => CaptionButton.Minimize,
                    17 => CaptionButton.Maximize,
                    21 or 22 => CaptionButton.Restore,
                    23 or 24 => CaptionButton.Help,
                    _ => CaptionButton.Close,
                }, button);
                break;
            case ("TREEVIEW", 2 or 4):
                DrawExpander(g, r, state == 2);
                break;
            case ("HEADER", 4):
                Arrow(g, r, state == 1);
                break;
            case ("EXPLORERBAR", 6 or 7 or 10 or 11):
                Arrow(g, r, Part is 6 or 10);
                break;
            case ("MENU", 5 or 16) or ("REBAR", 4 or 5):
                ControlPaint.DrawMenuGlyph(g, r, MenuGlyph.Arrow, TextColor, Color.Transparent);
                break;
            case ("TOOLBAR", 5 or 6) or ("MENU", 6 or 15) or ("MENUBAND", 2) or ("STARTPANEL", 5 or 7):
                using (var line = new Pen(Theme.StripSeparator))
                {
                    if (r.Height > r.Width) g.DrawLine(line, r.Left + r.Width / 2, r.Top, r.Left + r.Width / 2, r.Bottom - 1);
                    else g.DrawLine(line, r.Left, r.Top + r.Height / 2, r.Right - 1, r.Top + r.Height / 2);
                }
                break;
            case ("TOOLBAR", _):
                if (state is 1 or 4) break;
                Color face = state switch { 3 => Theme.StripItemPressed, 5 or 6 => Theme.StripItemChecked, _ => Theme.StripItemHot };
                DrawPanel(g, r, face, Theme.StripItemBorder);
                break;
            default:
                DrawPanel(g, r, SurfaceColor, _kind is "TREEVIEW" or "LISTVIEW" or "MENU" or "STATUS" ? Color.Empty : BorderColor);
                break;
        }
    }

    private static Point Center(Rectangle r, int width, int height) =>
        new(r.X + (r.Width - width) / 2, r.Y + (r.Height - height) / 2);

    private static void DrawPanel(Graphics g, Rectangle r, Color fill, Color border)
    {
        using (var face = new SolidBrush(fill)) g.FillRectangle(face, r);
        if (border.IsEmpty) return;
        using var edge = new Pen(border);
        g.DrawRectangle(edge, r.Left, r.Top, r.Width - 1, r.Height - 1);
    }

    private static void DrawExpander(Graphics g, Rectangle r, bool open)
    {
        var p = Center(r, 9, 9);
        DrawPanel(g, new Rectangle(p, new Size(9, 9)), SystemColors.Window, Theme.WindowBorder);
        using var line = new Pen(SystemColors.WindowText);
        g.DrawLine(line, p.X + 2, p.Y + 4, p.X + 6, p.Y + 4);
        if (!open) g.DrawLine(line, p.X + 4, p.Y + 2, p.X + 4, p.Y + 6);
    }

    private void Arrow(Graphics g, Rectangle r, bool up)
    {
        Point p = Center(r, 0, 0);
        int dy = up ? 2 : -2;
        using var fill = new SolidBrush(TextColor);
        g.FillPolygon(fill, new Point(p.X - 4, p.Y + dy), new Point(p.X + 4, p.Y + dy), new Point(p.X, p.Y - dy));
    }

    public Rectangle DrawEdge(IDeviceContext dc, Rectangle bounds, Edges edges, EdgeStyle style, EdgeEffects effects)
    {
        var g = Context(dc);
        if ((edges & ~(Edges.Left | Edges.Top | Edges.Right | Edges.Bottom | Edges.Diagonal)) != 0)
            throw new InvalidEnumArgumentException(nameof(edges), (int)edges, typeof(Edges));
        Check(style, nameof(style));
        if ((effects & ~(EdgeEffects.FillInterior | EdgeEffects.Mono | EdgeEffects.Flat | EdgeEffects.Soft)) != 0)
            throw new InvalidEnumArgumentException(nameof(effects), (int)effects, typeof(EdgeEffects));
        bool flat = (effects & (EdgeEffects.Flat | EdgeEffects.Mono)) != 0;
        var sides = (Border3DSide)((int)edges & 15);
        if ((effects & EdgeEffects.FillInterior) != 0) sides |= Border3DSide.Middle;
        ControlPaint.DrawBorder3D(g, bounds, flat ? Border3DStyle.Flat : (Border3DStyle)style, sides);
        if ((edges & Edges.Diagonal) != 0)
        {
            bool descending = (edges & (Edges.Top | Edges.Right)) is Edges.Top or Edges.Right;
            using var pen = new Pen((effects & EdgeEffects.Mono) != 0 ? SystemColors.ControlText : SystemColors.ControlDark);
            g.DrawLine(pen, bounds.Left, descending ? bounds.Top : bounds.Bottom - 1,
                bounds.Right - 1, descending ? bounds.Bottom - 1 : bounds.Top);
        }
        int Width(Edges side) => (edges & side) == 0 ? 0 : 2;
        return Inset(bounds, new Padding(Width(Edges.Left), Width(Edges.Top), Width(Edges.Right), Width(Edges.Bottom)));
    }

    public void DrawImage(Graphics g, Rectangle bounds, Image image)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(image);
        g.DrawImage(image, bounds);
    }

    public void DrawImage(Graphics g, Rectangle bounds, ImageList imageList, int imageIndex)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(imageList);
        if ((uint)imageIndex >= (uint)imageList.Images.Count) throw new ArgumentOutOfRangeException(nameof(imageIndex));
        imageList.Draw(g, bounds.X, bounds.Y, bounds.Width, bounds.Height, imageIndex);
    }

    public void DrawParentBackground(IDeviceContext dc, Rectangle bounds, Control childControl) =>
        GroupBoxRenderer.DrawParentBackground(Context(dc), bounds, childControl);
}
