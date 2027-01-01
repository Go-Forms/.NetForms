using System;
using System.ComponentModel;
using System.Drawing;
using System.Text;

namespace System.Windows.Forms;

public partial class DataGrid
{
    private Rectangle BackButton => _parents.Count == 0 ? Rectangle.Empty :
        new(Mirrored ? _caption.Left : _caption.Right - _caption.Height, _caption.Top, _caption.Height, _caption.Height);
    private Rectangle DetailsButton => _parents.Count == 0 ? Rectangle.Empty :
        new(BackButton.Left + (Mirrored ? _caption.Height : -_caption.Height), _caption.Top, _caption.Height, _caption.Height);
    private TextFormatFlags LabelFlags => TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
        (Mirrored ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left);

    private void PaintCaption(Graphics g)
    {
        if (_caption.Height > 0)
        {
            using var back = new SolidBrush(CaptionBackColor);
            g.FillRectangle(back, _caption);
            var text = _caption;
            if (_parents.Count > 0)
            {
                text.Width = Math.Max(0, text.Width - 2 * _caption.Height);
                if (Mirrored) text.X += 2 * _caption.Height;
                const TextFormatFlags middle = TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter;
                TextRenderer.DrawText(g, Mirrored ? "→" : "←", CaptionFont, BackButton, CaptionForeColor, middle);
                TextRenderer.DrawText(g, ParentRowsVisible ? "▲" : "▼", CaptionFont, DetailsButton, CaptionForeColor, middle);
            }
            TextRenderer.DrawText(g, CaptionText, CaptionFont, text, CaptionForeColor, LabelFlags);
        }
        if (_parentArea.Height <= 0) return;
        using var fill = new SolidBrush(ParentRowsBackColor);
        g.FillRectangle(fill, _parentArea);
        int y = _parentArea.Bottom;
        foreach (var parent in _parents)
        {
            y -= LinkHeight;
            var text = new StringBuilder();
            if (ParentRowsLabelStyle is DataGridParentRowsLabelStyle.Both or DataGridParentRowsLabelStyle.TableName)
                text.Append(parent.Label).Append("  ");
            if ((uint)parent.Cell.RowNumber < (uint)parent.Manager.Count)
            {
                var item = parent.Manager.List[parent.Cell.RowNumber];
                foreach (PropertyDescriptor property in parent.Manager.GetItemProperties())
                {
                    if (DataGridTableStyle.IsRelation(property) || !property.IsBrowsable) continue;
                    if (ParentRowsLabelStyle is DataGridParentRowsLabelStyle.Both or DataGridParentRowsLabelStyle.ColumnName)
                        text.Append(property.DisplayName).Append(": ");
                    text.Append(property.GetValue(item)).Append("   ");
                }
            }
            var line = new Rectangle(_parentArea.X, y, _parentArea.Width, LinkHeight);
            TextRenderer.DrawText(g, text.ToString(), Font, Rectangle.Intersect(line, _parentArea), ParentRowsForeColor, LabelFlags);
            if (y <= _parentArea.Top) break;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using var background = new SolidBrush(BackgroundColor);
        g.FillRectangle(background, ClientRectangle);
        PaintCaption(g);
        var headFore = _style?.HeaderForeColor ?? HeaderForeColor;
        using var headBack = new SolidBrush(_style?.HeaderBackColor ?? HeaderBackColor);
        using var border = new Pen(_style?.GridLineColor ?? GridLineColor);
        if (_headers.Height > 0)
        {
            g.FillRectangle(headBack, _headers);
            var state = g.Save();
            g.IntersectClip(new Rectangle(_cells.X, _headers.Y, _cells.Width, _headers.Height));
            for (int c = _firstColumn; c <= _lastColumn; c++)
            {
                var bounds = HeaderRect(c);
                if (bounds.Width < 2) continue;
                if (!FlatMode) ControlPaint.DrawBorder3D(g, bounds, Border3DStyle.RaisedInner);
                string title = _columns[c].HeaderText;
                if (_columns[c].PropertyDescriptor is { } p && Equals(p, _manager?.GetSortProperty()))
                    title += _manager!.GetSortDirection() == ListSortDirection.Ascending ? " ▲" : " ▼";
                TextRenderer.DrawText(g, title, _style?.HeaderFont ?? HeaderFont, Rectangle.Inflate(bounds, -2, 0), headFore, LabelFlags);
            }
            g.Restore(state);
        }
        if (_manager != null && _cells.Height > 0)
        {
            using var normal = new SolidBrush(_style?.BackColor ?? BackColor);
            using var alternate = new SolidBrush(_style?.AlternatingBackColor ?? AlternatingBackColor);
            using var text = new SolidBrush(Enabled ? _style?.ForeColor ?? ForeColor : SystemColors.GrayText);
            using var selected = new SolidBrush(_style?.SelectionBackColor ?? SelectionBackColor);
            using var selectedText = new SolidBrush(_style?.SelectionForeColor ?? SelectionForeColor);
            var state = g.Save();
            g.IntersectClip(new Rectangle(_headers.Left, _cells.Top, _headers.Width, _cells.Height));
            for (int row = _firstRow; row <= _lastRow; row++)
            {
                var header = RowHeader(row);
                bool highlight = _selected.Contains(row);
                if (header.Width > 0)
                {
                    g.FillRectangle(headBack, header);
                    if (!FlatMode) ControlPaint.DrawBorder3D(g, header, Border3DStyle.RaisedInner);
                    if (row == CurrentRowIndex)
                        TextRenderer.DrawText(g, Mirrored ? "◀" : "▶", Font, header, headFore,
                            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | (Mirrored ? TextFormatFlags.Left : TextFormatFlags.Right));
                    if (AllowNavigation && _relations.Count > 0)
                        TextRenderer.DrawText(g, _expanded.Contains(row) ? "−" : "+", Font, header, headFore, LabelFlags);
                }
                var back = highlight ? selected : row % 2 == 0 ? normal : alternate;
                var fore = highlight ? selectedText : text;
                for (int col = _firstColumn; col <= _lastColumn; col++)
                {
                    var cell = CellRect(row, col);
                    if (cell.Width <= 0 || !cell.IntersectsWith(e.ClipRectangle)) continue;
                    var clip = Rectangle.Intersect(cell, _cells);
                    if (clip.Width <= 0 || clip.Height <= 0) continue;
                    var save = g.Save();
                    g.IntersectClip(clip);
                    _columns[col].Paint(g, cell, _manager, row, back, fore, Mirrored);
                    if (LineWidth > 0)
                    {
                        int x = Mirrored ? cell.Left : cell.Right - 1;
                        g.DrawLine(border, x, cell.Y, x, cell.Bottom - 1);
                        g.DrawLine(border, cell.X, cell.Bottom - 1, cell.Right - 1, cell.Bottom - 1);
                    }
                    if (row == CurrentRowIndex && col == _current.ColumnNumber && ContainsFocus && _editing == null)
                        ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(cell, -2, -2), fore.Color, back.Color);
                    g.Restore(save);
                }
                if (!AllowNavigation || !_expanded.Contains(row)) continue;
                for (int link = 0; link < _relations.Count; link++)
                {
                    var bounds = new Rectangle(_cells.X, header.Bottom + link * LinkHeight, _cells.Width, LinkHeight);
                    g.FillRectangle(normal, bounds);
                    var color = (_linkRow, _linkIndex) == (row, link) ? _style?.LinkHoverColor ?? LinkHoverColor
                        : _style?.LinkColor ?? LinkColor;
                    TextRenderer.DrawText(g, _relations[link].DisplayName, Font, bounds, color, LabelFlags);
                }
            }
            g.Restore(state);
        }
        if (BorderStyle == BorderStyle.Fixed3D) ControlPaint.DrawBorder3D(g, ClientRectangle, Border3DStyle.Sunken);
        else if (BorderStyle == BorderStyle.FixedSingle)
            ControlPaint.DrawBorder(g, ClientRectangle, SystemColors.WindowFrame, ButtonBorderStyle.Solid);
        base.OnPaint(e);
    }
}
