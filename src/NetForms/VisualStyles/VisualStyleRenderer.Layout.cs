using System.Drawing;

namespace System.Windows.Forms.VisualStyles;

public sealed partial class VisualStyleRenderer
{
    // Natural sizes are logical pixels. A fixed glyph keeps that size in a larger
    // rectangle, while the background of an edit or a push button stretches.
    private bool FixedSize => (_kind, Part) is ("BUTTON", 2 or 3) or ("TREEVIEW", 2 or 4)
        or ("HEADER", 4) or ("TRACKBAR", 4 or 5 or 7 or 8);

    private Size NaturalSize => (_kind, Part) switch
    {
        ("BUTTON", 2 or 3) => new(13, 13),
        ("BUTTON", 4) => new(5, 6),
        ("BUTTON", _) => new(13, 11),
        ("TREEVIEW", 2 or 4) => new(9, 9),
        ("COMBOBOX", 1) => new(7, 21),
        ("TAB", >= 9) => new(5, 4),
        ("TAB", _) => new(5, 19),
        ("TRACKBAR", 3 or 6) => new(6, 22),
        ("TRACKBAR", 4 or 5) => new(11, 19),
        ("TRACKBAR", 7 or 8) => new(19, 11),
        ("HEADER", 4) => new(13, 5),
        ("HEADER", _) => new(6, 24),
        ("PROGRESS", 1) => new(19, 14),
        ("PROGRESS", 2) => new(14, 19),
        ("PROGRESS", _) => new(12, 12),
        ("SCROLLBAR", 2) => new(20, 17),
        ("SCROLLBAR", 3) => new(17, 11),
        ("SCROLLBAR" or "SPIN" or "PAGE" or "STATUS", _) => new(17, 17),
        ("TRACKBAR" or "EDIT", _) => new(3, 3),
        ("TOOLBAR", _) => new(24, 24),
        _ => new(16, 16),
    };

    private Padding Insets => (_kind, Part) switch
    {
        ("BUTTON", 1 or 5) => new(3),
        ("BUTTON", 4) => new(2, 2, 2, 3),
        ("TAB", 9 or 10) => new(4),
        ("EDIT", 1) or ("PROGRESS", 1 or 2) or ("TRACKBAR", 1 or 2 or 9 or 10) => new(1),
        ("PROGRESS", 3) => new(0, 6, 0, 5),
        ("TRACKBAR", 3) => new(2, 9, 3, 9),
        ("TRACKBAR", 4) => new(4, 8, 5, 6),
        ("TRACKBAR", 6) => new(2, 5, 3, 5),
        ("SCROLLBAR", 2) => new(4, 1, 4, 1),
        ("SCROLLBAR", 3) => new(0, 4, 0, 4),
        ("TOOLTIP", _) => new(4, 2, 4, 2),
        _ => Padding.Empty,
    };

    private Size MinimumSize
    {
        get
        {
            var p = Insets;
            return new Size(Math.Max(1, p.Horizontal), Math.Max(1, p.Vertical));
        }
    }

    private Padding ContentMargins => (_kind, Part) switch
    {
        ("BUTTON", 1) or ("TAB", 9) or ("PROGRESS", 1 or 2) or ("SCROLLBAR", 2 or 3) or ("TOOLTIP", _) => Insets,
        _ => Padding.Empty,
    };

    private Padding SizingMargins => (_kind, Part) switch
    {
        ("BUTTON", 1) => new(6, 5, 6, 5),
        ("TAB", >= 1 and <= 8) => new(2, 13, 2, 4),
        ("PROGRESS", 1) => new(9, 7, 9, 6),
        ("SCROLLBAR", 3) => new(8, 5, 8, 5),
        ("HEADER", 4) => new(2, 9, 0, 14),
        ("TRACKBAR", 1 or 2 or 9 or 10) => Padding.Empty,
        _ => Insets,
    };

    public Padding GetMargins(IDeviceContext dc, MarginProperty prop)
    {
        _ = Context(dc);
        return Check(prop) switch
        {
            MarginProperty.ContentMargins => ContentMargins,
            MarginProperty.SizingMargins => SizingMargins,
            _ => Padding.Empty,
        };
    }

    public Size GetPartSize(IDeviceContext dc, ThemeSizeType type) => GetPartSize(dc, Rectangle.Empty, type);

    public Size GetPartSize(IDeviceContext dc, Rectangle bounds, ThemeSizeType type)
    {
        var g = Context(dc);
        Check(type, nameof(type));
        if (type == ThemeSizeType.Draw && !FixedSize)
            return _kind == "TRACKBAR" && Part is 9 or 10 ? Size.Empty : bounds.Size;
        Size size = type == ThemeSizeType.Minimum ? MinimumSize : NaturalSize;
        return Size.Round(new SizeF(size.Width * g.DpiX / 96f, size.Height * g.DpiY / 96f));
    }

    private static Rectangle Inset(Rectangle bounds, Padding p) =>
        new(bounds.X + p.Left, bounds.Y + p.Top, bounds.Width - p.Horizontal, bounds.Height - p.Vertical);

    public Rectangle GetBackgroundContentRectangle(IDeviceContext dc, Rectangle bounds)
    {
        _ = Context(dc);
        return Inset(bounds, Insets);
    }

    public Rectangle GetBackgroundExtent(IDeviceContext dc, Rectangle contentBounds)
    {
        _ = Context(dc);
        var p = Insets;
        return new Rectangle(contentBounds.X - p.Left, contentBounds.Y - p.Top,
            contentBounds.Width + p.Horizontal, contentBounds.Height + p.Vertical);
    }

    public Region GetBackgroundRegion(IDeviceContext dc, Rectangle bounds)
    {
        _ = Context(dc);
        return new Region(bounds);
    }

    public HitTestCode HitTestBackground(IDeviceContext dc, Rectangle backgroundRectangle, Point pt, HitTestOptions options) =>
        HitTestBackground(dc, backgroundRectangle, IntPtr.Zero, pt, options);

    public HitTestCode HitTestBackground(Graphics g, Rectangle backgroundRectangle, Region? region, Point pt, HitTestOptions options)
    {
        ArgumentNullException.ThrowIfNull(g);
        return region != null && !region.IsVisible(pt, g) ? HitTestCode.Nowhere : Hit(backgroundRectangle, pt, options);
    }

    public HitTestCode HitTestBackground(IDeviceContext dc, Rectangle backgroundRectangle, IntPtr hRgn, Point pt, HitTestOptions options)
    {
        _ = Context(dc);
        return hRgn != IntPtr.Zero && !Region.ContainsNativePoint(hRgn, pt) ? HitTestCode.Nowhere : Hit(backgroundRectangle, pt, options);
    }

    private HitTestCode Hit(Rectangle bounds, Point pt, HitTestOptions options)
    {
        if (!bounds.Contains(pt)) return HitTestCode.Nowhere;
        var margins = (options & HitTestOptions.SystemSizingMargins) != 0 ? new Padding(4) : SizingMargins;
        var area = Inset(bounds, margins);
        if (area.Contains(pt)) return HitTestCode.Client;
        bool left = pt.X < area.Left, right = pt.X >= area.Right, top = pt.Y < area.Top, bottom = pt.Y >= area.Bottom;
        if ((options & HitTestOptions.Caption) != 0 && top) return (HitTestCode)2; // HTCAPTION
        var resize = options & HitTestOptions.ResizingBorder;
        const HitTestCode border = (HitTestCode)18; // HTBORDER
        if (resize != 0)
        {
            left &= (resize & HitTestOptions.ResizingBorderLeft) != 0;
            right &= (resize & HitTestOptions.ResizingBorderRight) != 0;
            top &= (resize & HitTestOptions.ResizingBorderTop) != 0;
            bottom &= (resize & HitTestOptions.ResizingBorderBottom) != 0;
        }
        else if ((options & HitTestOptions.FixedBorder) != 0) return border;
        if (top) return left ? HitTestCode.TopLeft : right ? HitTestCode.TopRight : HitTestCode.Top;
        if (bottom) return left ? HitTestCode.BottomLeft : right ? HitTestCode.BottomRight : HitTestCode.Bottom;
        return left ? HitTestCode.Left : right ? HitTestCode.Right : border;
    }
}
