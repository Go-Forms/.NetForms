using System;
using System.Drawing;

namespace System.Windows.Forms;

public abstract partial class DataGridViewCell
{
    // BorderWidths stores left/top/right/bottom widths in X/Y/Width/Height.
    private Rectangle DataBorders() => DataGridView is { } grid ? BorderWidths(AdjustCellBorderStyle(
        grid.AdvancedCellBorderStyle, new(), false, false, false, false)) : Rectangle.Empty;

    private protected Rectangle InnerBounds(Rectangle cell, DataGridViewCellStyle style)
    {
        var b = DataBorders();
        var p = style.Padding;
        bool rtl = DataGridView?.RightToLeft == RightToLeft.Yes;
        return Rectangle.FromLTRB(cell.Left + b.X + (rtl ? p.Right : p.Left), cell.Top + b.Y + p.Top,
            cell.Right - b.Width - (rtl ? p.Left : p.Right), cell.Bottom - b.Height - p.Bottom);
    }

    private protected static Rectangle Place(Rectangle area, Size size, TextFormatFlags flags)
    {
        int x = (flags & TextFormatFlags.Right) != 0 ? area.Right - size.Width :
            (flags & TextFormatFlags.HorizontalCenter) != 0 ? area.Left + (area.Width - size.Width) / 2 : area.Left;
        int y = (flags & TextFormatFlags.Bottom) != 0 ? area.Bottom - size.Height :
            (flags & TextFormatFlags.VerticalCenter) != 0 ? area.Top + (area.Height - size.Height) / 2 : area.Top;
        return new Rectangle(new Point(x, y), size);
    }

    private Rectangle TextArea(Rectangle bounds, DataGridViewCellStyle style, TextFormatFlags flags)
    {
        var r = InnerBounds(bounds, style);
        switch (this)
        {
            case DataGridViewLinkCell:
                return Rectangle.FromLTRB(r.Left + 1, r.Top + 1, r.Right - 2,
                    r.Bottom - ((flags & TextFormatFlags.Bottom) != 0 ? 2 : 1));
            case DataGridViewComboBoxCell combo:
                bool rtl = DataGridView?.RightToLeft == RightToLeft.Yes;
                int edge = combo.FlatStyle is FlatStyle.Flat or FlatStyle.Popup ? 1 : 0;
                int arrow = SystemInformation.VerticalScrollBarWidth + 2;
                return Rectangle.FromLTRB(r.Left + (rtl ? arrow : edge), r.Top + 3,
                    r.Right - (rtl ? edge - 1 : arrow), r.Bottom - 2);
            default:
                return Rectangle.FromLTRB(r.Left, r.Top + 2, r.Right, r.Bottom - 1);
        }
    }

    private Size PreferredDataSize(Graphics graphics, DataGridViewCellStyle style, Size constraintSize, object? formatted)
    {
        var b = DataBorders();
        bool errors = DataGridView!.ShowCellErrors;
        int borderX = b.X + b.Width + style.Padding.Horizontal;
        int borderY = b.Y + b.Height + style.Padding.Vertical;
        Size Finish(int width, int height) => new(borderX + Math.Max(width, errors ? 20 : 0),
            borderY + Math.Max(height, errors ? 19 : 0));
        if (this is DataGridViewImageCell)
        {
            Size natural = formatted switch
            {
                Image image => image.Size,
                Icon icon => icon.Size,
                _ => Size.Empty
            };
            return Finish(natural.Width, natural.Height);
        }
        if (this is DataGridViewCheckBoxCell box)
        {
            int side = box.FlatStyle switch { FlatStyle.Flat => 14, FlatStyle.Popup => 15, _ => 17 };
            // The check glyph starts inside the leading edges. The minimum error-icon
            // area, on the other hand, is measured from the inner rectangle itself.
            return Finish(side + b.X, side + b.Y);
        }

        int extraWidth = 0, extraHeight = 3;
        switch (this)
        {
            case DataGridViewLinkCell:
                extraWidth = 3;
                extraHeight = 2;
                break;
            case DataGridViewButtonCell:
                extraWidth = 10;
                extraHeight = 8;
                break;
            case DataGridViewComboBoxCell combo:
                extraWidth = SystemInformation.VerticalScrollBarWidth + 7;
                extraHeight = combo.FlatStyle is FlatStyle.Flat or FlatStyle.Popup ? 6 : 8;
                break;
        }
        string? text = formatted?.ToString();
        bool wrap = style.WrapMode == DataGridViewTriState.True && constraintSize.Width > 0;
        var flags = TextFormatFlags.NoPrefix | (wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
        int width = wrap ? Math.Max(1, constraintSize.Width - extraWidth - borderX) : int.MaxValue;
        var measured = TextRenderer.MeasureText(graphics, string.IsNullOrEmpty(text) ? " " : text,
            style.Font ?? DataGridView.Font, new Size(width, int.MaxValue), flags);
        int result = measured.Width + extraWidth;
        if (errors && this is DataGridViewComboBoxCell)
            result = Math.Max(result, SystemInformation.VerticalScrollBarWidth + 21);
        return Finish(result, measured.Height + extraHeight);
    }
}

public partial class DataGridViewCheckBoxCell
{
    private Rectangle BoxBounds(Rectangle cellBounds, DataGridViewCellStyle style)
    {
        var bounds = InnerBounds(cellBounds, style);
        bounds.Inflate(-2, -2);
        int side = FlatStyle switch { FlatStyle.Flat => 9, FlatStyle.Popup => 11, _ => 13 };
        var flags = DataGridView?.TranslateAlignment(style) ?? (TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        var box = Place(bounds, new Size(side, side), flags);
        if (FlatStyle == FlatStyle.Popup) box.Offset(0, 1);
        return box;
    }

    protected override Rectangle GetContentBounds(Graphics graphics, DataGridViewCellStyle cellStyle, int rowIndex) =>
        DataGridView == null ? Rectangle.Empty : BoxBounds(new Rectangle(Point.Empty, GetSize(rowIndex)), cellStyle);
}

public partial class DataGridViewButtonCell
{
    private Rectangle ButtonBounds(Rectangle cellBounds, DataGridViewCellStyle style)
    {
        var face = InnerBounds(cellBounds, style);
        if (FlatStyle is FlatStyle.Popup or FlatStyle.Flat) face.Inflate(-1, -1);
        return face;
    }

    protected override Rectangle GetContentBounds(Graphics graphics, DataGridViewCellStyle cellStyle, int rowIndex) =>
        DataGridView == null ? Rectangle.Empty : ButtonBounds(new Rectangle(Point.Empty, GetSize(rowIndex)), cellStyle);
}
