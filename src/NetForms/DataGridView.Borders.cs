using System;
using System.ComponentModel;
using System.Drawing;
using Border = System.Windows.Forms.DataGridViewAdvancedCellBorderStyle;
using Borders = System.Windows.Forms.DataGridViewAdvancedBorderStyle;

namespace System.Windows.Forms;

public sealed class DataGridViewAdvancedBorderStyle : ICloneable
{
    private readonly Action? _changed;
    private readonly bool _cell;
    private Border _all, _left, _top, _right, _bottom;

    public DataGridViewAdvancedBorderStyle() : this(Border.None, null) { }

    internal DataGridViewAdvancedBorderStyle(Border all, Action? changed, bool cell = false)
    {
        _all = _left = _top = _right = _bottom = all;
        _changed = changed;
        _cell = cell;
    }

    private void Validate(Border value, bool all)
    {
        if (value is < Border.NotSet or > Border.OutsetPartial)
            throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(Border));
        if (value == Border.NotSet || all && _cell && value is Border.InsetDouble or Border.OutsetDouble or Border.OutsetPartial)
            throw new ArgumentException("This border style is not valid for the specified edges.");
    }

    public Border All
    {
        get => _all;
        set
        {
            Validate(value, true);
            Assign(value, value, value, value, value);
        }
    }

    public Border Left { get => _left; set => SetEdge(ref _left, value); }
    public Border Top { get => _top; set => SetEdge(ref _top, value); }
    public Border Right { get => _right; set => SetEdge(ref _right, value); }
    public Border Bottom { get => _bottom; set => SetEdge(ref _bottom, value); }

    private void SetEdge(ref Border edge, Border value)
    {
        Validate(value, false);
        if (edge == value) return;
        _all = Border.NotSet;
        edge = value;
        _changed?.Invoke();
    }

    internal Borders Assign(Border left, Border top, Border right, Border bottom, Border all = Border.NotSet)
    {
        if ((_left, _top, _right, _bottom, _all) == (left, top, right, bottom, all)) return this;
        (_left, _top, _right, _bottom, _all) = (left, top, right, bottom, all);
        _changed?.Invoke();
        return this;
    }

    public object Clone() => new Borders().Assign(Left, Top, Right, Bottom, All);

    public override bool Equals(object? other) => other is Borders b &&
        (Left, Top, Right, Bottom, All) == (b.Left, b.Top, b.Right, b.Bottom, b.All);
    public override int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom, All);
    public override string ToString() =>
        $"DataGridViewAdvancedBorderStyle {{ All={All}, Left={Left}, Right={Right}, Top={Top}, Bottom={Bottom} }}";

    internal DataGridViewHeaderBorderStyle HeaderStyle => All switch
    {
        Border.None => DataGridViewHeaderBorderStyle.None,
        Border.Single => DataGridViewHeaderBorderStyle.Single,
        Border.InsetDouble => DataGridViewHeaderBorderStyle.Sunken,
        Border.OutsetPartial => DataGridViewHeaderBorderStyle.Raised,
        _ => DataGridViewHeaderBorderStyle.Custom,
    };

    internal void SetHeader(DataGridViewHeaderBorderStyle value) => All = value switch
    {
        DataGridViewHeaderBorderStyle.None => Border.None,
        DataGridViewHeaderBorderStyle.Single => Border.Single,
        DataGridViewHeaderBorderStyle.Raised => Border.OutsetPartial,
        DataGridViewHeaderBorderStyle.Sunken => Border.InsetDouble,
        DataGridViewHeaderBorderStyle.Custom => throw new ArgumentException("Set individual edges to customize the border."),
        _ => throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewHeaderBorderStyle)),
    };

    internal DataGridViewCellBorderStyle CellStyle => (All, Left, Top, Right, Bottom) switch
    {
        (Border.None, _, _, _, _) => DataGridViewCellBorderStyle.None,
        (Border.Single, _, _, _, _) => DataGridViewCellBorderStyle.Single,
        (Border.Inset, _, _, _, _) => DataGridViewCellBorderStyle.Sunken,
        (Border.Outset, _, _, _, _) => DataGridViewCellBorderStyle.Raised,
        (_, Border.None, Border.None, Border.Single, Border.None) => DataGridViewCellBorderStyle.SingleVertical,
        (_, Border.None, Border.None, Border.None, Border.Single) => DataGridViewCellBorderStyle.SingleHorizontal,
        (_, Border.Inset, Border.None, Border.Inset, Border.None) => DataGridViewCellBorderStyle.SunkenVertical,
        (_, Border.None, Border.Inset, Border.None, Border.Inset) => DataGridViewCellBorderStyle.SunkenHorizontal,
        (_, Border.Outset, Border.None, Border.Outset, Border.None) => DataGridViewCellBorderStyle.RaisedVertical,
        (_, Border.None, Border.Outset, Border.None, Border.Outset) => DataGridViewCellBorderStyle.RaisedHorizontal,
        _ => DataGridViewCellBorderStyle.Custom,
    };

    internal void SetCell(DataGridViewCellBorderStyle value)
    {
        switch (value)
        {
            case DataGridViewCellBorderStyle.None: All = Border.None; break;
            case DataGridViewCellBorderStyle.Single: All = Border.Single; break;
            case DataGridViewCellBorderStyle.Raised: All = Border.Outset; break;
            case DataGridViewCellBorderStyle.Sunken: All = Border.Inset; break;
            case DataGridViewCellBorderStyle.SingleVertical: Assign(Border.None, Border.None, Border.Single, Border.None); break;
            case DataGridViewCellBorderStyle.SingleHorizontal: Assign(Border.None, Border.None, Border.None, Border.Single); break;
            case DataGridViewCellBorderStyle.SunkenVertical: Assign(Border.Inset, Border.None, Border.Inset, Border.None); break;
            case DataGridViewCellBorderStyle.SunkenHorizontal: Assign(Border.None, Border.Inset, Border.None, Border.Inset); break;
            case DataGridViewCellBorderStyle.RaisedVertical: Assign(Border.Outset, Border.None, Border.Outset, Border.None); break;
            case DataGridViewCellBorderStyle.RaisedHorizontal: Assign(Border.None, Border.Outset, Border.None, Border.Outset); break;
            case DataGridViewCellBorderStyle.Custom: throw new ArgumentException("Set individual edges to customize the border.");
            default: throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewCellBorderStyle));
        }
    }
}

public partial class DataGridView
{
    [Browsable(false)]
    public Borders AdvancedCellBorderStyle => field ??= new Borders(Border.Single, () =>
    {
        InvalidateGridLayout();
        OnCellBorderStyleChanged(EventArgs.Empty);
    }, cell: true);

    [Browsable(false)]
    public Borders AdvancedColumnHeadersBorderStyle => field ??= new Borders(Border.OutsetPartial, () =>
    {
        InvalidateGridLayout();
        OnColumnHeadersBorderStyleChanged(EventArgs.Empty);
    });

    [Browsable(false)]
    public Borders AdvancedRowHeadersBorderStyle => field ??= new Borders(Border.OutsetPartial, () =>
    {
        InvalidateGridLayout();
        OnRowHeadersBorderStyleChanged(EventArgs.Empty);
    });

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual Borders AdjustedTopLeftHeaderBorderStyle
    {
        get
        {
            var input = AdvancedColumnHeadersBorderStyle;
            return input.All switch
            {
                Border.OutsetPartial => new Borders().Assign(Border.OutsetDouble, Border.OutsetDouble, Border.Outset, Border.Outset),
                Border.InsetDouble => new Borders().Assign(Border.InsetDouble, Border.InsetDouble, Border.Inset, Border.Inset),
                _ => (Borders)input.Clone(),
            };
        }
    }

    public virtual Borders AdjustColumnHeaderBorderStyle(Borders dataGridViewAdvancedBorderStyleInput,
        Borders dataGridViewAdvancedBorderStylePlaceholder, bool isFirstDisplayedColumn, bool isLastVisibleColumn)
    {
        var input = dataGridViewAdvancedBorderStyleInput;
        var result = dataGridViewAdvancedBorderStylePlaceholder;
        bool themed = EnableHeadersVisualStyles;
        bool first = isFirstDisplayedColumn && !RowHeadersVisible;
        return input.All switch
        {
            Border.Single => result.Assign(first ? Border.Single : Border.None, Border.Single, themed ? Border.None : Border.Single, Border.Single),
            Border.OutsetPartial => result.Assign(themed ? Border.None : isFirstDisplayedColumn ? Border.Outset : Border.OutsetPartial,
                Border.OutsetDouble, themed ? Border.None : isLastVisibleColumn ? Border.Outset : Border.OutsetPartial, Border.Outset),
            Border.InsetDouble => result.Assign(themed ? Border.None : Border.Inset, Border.InsetDouble, themed ? Border.None : Border.Inset, Border.Inset),
            _ => input,
        };
    }
}

public partial class DataGridViewRow
{
    public virtual Borders AdjustRowHeaderBorderStyle(Borders dataGridViewAdvancedBorderStyleInput,
        Borders dataGridViewAdvancedBorderStylePlaceholder, bool singleVerticalBorderAdded, bool singleHorizontalBorderAdded,
        bool isFirstDisplayedRow, bool isLastVisibleRow)
    {
        var input = dataGridViewAdvancedBorderStyleInput;
        var result = dataGridViewAdvancedBorderStylePlaceholder;
        bool themed = DataGridView?.EnableHeadersVisualStyles == true;
        bool first = isFirstDisplayedRow && singleHorizontalBorderAdded;
        return input.All switch
        {
            Border.Single => result.Assign(Border.Single, first ? Border.Single : Border.None, Border.Single, themed ? Border.None : Border.Single),
            Border.OutsetPartial => result.Assign(Border.OutsetDouble,
                themed ? Border.None : isFirstDisplayedRow ? Border.Outset : Border.OutsetPartial,
                Border.Outset, themed ? Border.None : isLastVisibleRow ? Border.Outset : Border.OutsetPartial),
            Border.InsetDouble => result.Assign(Border.InsetDouble, themed ? Border.None : Border.Inset, Border.Inset, themed ? Border.None : Border.Inset),
            _ => input,
        };
    }
}

public abstract partial class DataGridViewCell
{
    public virtual Borders AdjustCellBorderStyle(Borders dataGridViewAdvancedBorderStyleInput,
        Borders dataGridViewAdvancedBorderStylePlaceholder, bool singleVerticalBorderAdded, bool singleHorizontalBorderAdded,
        bool isFirstDisplayedColumn, bool isFirstDisplayedRow)
    {
        var input = dataGridViewAdvancedBorderStyleInput;
        if (input.CellStyle is not (DataGridViewCellBorderStyle.Single or DataGridViewCellBorderStyle.SingleHorizontal
            or DataGridViewCellBorderStyle.SingleVertical)) return input;
        var left = singleVerticalBorderAdded && isFirstDisplayedColumn ? input.Right : Border.None;
        var top = singleHorizontalBorderAdded && isFirstDisplayedRow ? input.Bottom : Border.None;
        bool reverse = DataGridView?.RightToLeft == RightToLeft.Yes;
        return dataGridViewAdvancedBorderStylePlaceholder.Assign(reverse ? input.Right : left, top,
            reverse ? left : input.Right, input.Bottom);
    }

    private static int BorderWidth(Border border) => border switch
    {
        Border.None or Border.NotSet => 0,
        Border.InsetDouble or Border.OutsetDouble => 2,
        _ => 1,
    };

    protected virtual Rectangle BorderWidths(Borders advancedBorderStyle)
    {
        ArgumentNullException.ThrowIfNull(advancedBorderStyle);
        int divider = OwningColumn?.DividerWidth ?? 0;
        bool reverse = DataGridView?.RightToLeft == RightToLeft.Yes;
        return new Rectangle(BorderWidth(advancedBorderStyle.Left) + (reverse ? divider : 0),
            BorderWidth(advancedBorderStyle.Top), BorderWidth(advancedBorderStyle.Right) + (reverse ? 0 : divider),
            BorderWidth(advancedBorderStyle.Bottom) + (OwningRow?.DividerHeight ?? 0));
    }

    protected virtual void PaintBorder(Graphics graphics, Rectangle clipBounds, Rectangle bounds,
        DataGridViewCellStyle cellStyle, Borders advancedBorderStyle)
    {
        if (bounds.IsEmpty || !bounds.IntersectsWith(clipBounds)) return;
        var gridColor = DataGridView?.GridColor ?? SystemColors.WindowFrame;
        var back = cellStyle.BackColor.IsEmpty ? SystemColors.Control : cellStyle.BackColor;
        int dividerWidth = Math.Min(OwningColumn?.DividerWidth ?? 0, bounds.Width);
        int dividerHeight = Math.Min(OwningRow?.DividerHeight ?? 0, bounds.Height);
        bool rtl = DataGridView?.RightToLeft == RightToLeft.Yes;
        if (dividerWidth > 0 || dividerHeight > 0)
        {
            using var brush = new SolidBrush(gridColor);
            if (dividerWidth > 0)
                graphics.FillRectangle(brush, rtl ? bounds.Left : bounds.Right - dividerWidth, bounds.Y, dividerWidth, bounds.Height);
            if (dividerHeight > 0)
                graphics.FillRectangle(brush, bounds.X, bounds.Bottom - dividerHeight, bounds.Width, dividerHeight);
            bounds = new Rectangle(bounds.Left + (rtl ? dividerWidth : 0), bounds.Top,
                bounds.Width - dividerWidth, bounds.Height - dividerHeight);
        }
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        void Edge(Border border, bool vertical, bool leading)
        {
            if (border == Border.None) return;
            int width = BorderWidth(border);
            int start = vertical ? bounds.Top : bounds.Left;
            int end = (vertical ? bounds.Bottom : bounds.Right) - 1;
            if (border == Border.OutsetPartial) { start += 2; end -= 2; }
            if (end < start) return;
            int pos = vertical ? (leading ? bounds.Left : bounds.Right - 1) : (leading ? bounds.Top : bounds.Bottom - 1);
            for (int layer = 0; layer < width; layer++)
            {
                bool light = leading ^ (border is Border.Inset or Border.InsetDouble) ^ (layer == 1);
                var color = border == Border.Single ? gridColor : light ? ControlPaint.LightLight(back) : ControlPaint.Dark(back);
                using var pen = new Pen(color);
                if (vertical) graphics.DrawLine(pen, pos, start, pos, end);
                else graphics.DrawLine(pen, start, pos, end, pos);
                pos += leading ? 1 : -1;
            }
        }

        Edge(advancedBorderStyle.Left, true, true);
        Edge(advancedBorderStyle.Top, false, true);
        Edge(advancedBorderStyle.Right, true, false);
        Edge(advancedBorderStyle.Bottom, false, false);
    }
}
