using System;
using System.Drawing;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

public partial class ToolBar
{
    private Rectangle Arrow(ToolBarButton button)
    {
        if (!DropDownArrows || button.Style != ToolBarButtonStyle.DropDownButton) return Rectangle.Empty;
        var rect = button.Rectangle;
        return new Rectangle(Mirrored ? rect.X : rect.Right - ArrowWidth, rect.Y, ArrowWidth, rect.Height);
    }

    private ToolBarButton? ButtonAt(Point point)
    {
        foreach (ToolBarButton button in Buttons)
            if (button.Visible && button.Style != ToolBarButtonStyle.Separator && button.Rectangle.Contains(point))
                return button;
        return null;
    }

    private bool OnArrow(ToolBarButton button, Point point) =>
        button.Style == ToolBarButtonStyle.DropDownButton && (!DropDownArrows || Arrow(button).Contains(point));

    private void InvokeButton(ToolBarButton button, bool dropDown)
    {
        if (!Enabled || !button.Enabled || !button.Visible || button.Parent != this) return;
        _tip.Hide();
        if (button.Style == ToolBarButtonStyle.Separator) return;
        if (button.Style == ToolBarButtonStyle.DropDownButton && dropDown)
        {
            var args = new ToolBarButtonClickEventArgs(button);
            OnButtonDropDown(args);
            if (!IsDisposed && Visible && IsHandleCreated && args.Button is { DropDownMenu: ContextMenu menu } selected)
            {
                var rect = selected.Rectangle;
                menu.Show(this, new Point(Mirrored ? rect.Right : rect.Left, rect.Bottom),
                    Mirrored ? LeftRightAlignment.Left : LeftRightAlignment.Right);
            }
            return;
        }
        if (button.Style == ToolBarButtonStyle.ToggleButton)
        {
            button.PartialPush = false;
            button.Pushed = !button.Pushed;
        }
        OnButtonClick(new ToolBarButtonClickEventArgs(button));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _tip.Hide();
        if (e.Button == MouseButtons.Left && ButtonAt(e.Location) is { Enabled: true } button)
        {
            _current = _pressed = _hot = button;
            _pressedArrow = OnArrow(button, e.Location);
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hot = ButtonAt(e.Location);
        if (_hot != hot)
        {
            _hot = hot;
            Invalidate();
        }
        if (ShowToolTips && _pressed == null && hot != null) _tip.Hover(hot.ToolTipText, hot.Rectangle);
        else _tip.Hide();
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hot = null;
        _tip.Hide();
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            var pressed = _pressed;
            _pressed = null;
            Invalidate();
            if (pressed != null && ButtonAt(e.Location) == pressed && _pressedArrow == OnArrow(pressed, e.Location))
                InvokeButton(pressed, _pressedArrow);
        }
        base.OnMouseUp(e);
    }

    private void MoveCurrent(int step)
    {
        int start = _current == null ? step > 0 ? -1 : Buttons.Count : Buttons.IndexOf(_current);
        for (int i = 1; i <= Buttons.Count; i++)
        {
            var button = Buttons[(start + i * step + Buttons.Count) % Buttons.Count];
            if (!button.Enabled || !button.Visible || button.Style == ToolBarButtonStyle.Separator) continue;
            _current = button;
            Invalidate();
            return;
        }
        _current = null;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        if (_current is not { Enabled: true, Visible: true }) MoveCurrent(1);
        base.OnGotFocus(e);
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space or Keys.F4 || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        switch (e.KeyCode)
        {
            case Keys.F4:
            case Keys.Down when e.Alt:
                if (_current?.Style != ToolBarButtonStyle.DropDownButton) return;
                InvokeButton(_current, true);
                break;
            case Keys.Left: MoveCurrent(Mirrored ? 1 : -1); break;
            case Keys.Right: MoveCurrent(Mirrored ? -1 : 1); break;
            case Keys.Up: MoveCurrent(-1); break;
            case Keys.Down: MoveCurrent(1); break;
            case Keys.Enter or Keys.Space when _current != null: InvokeButton(_current, !DropDownArrows); break;
            default: return;
        }
        e.Handled = true;
    }

    protected internal override bool ProcessMnemonic(char charCode)
    {
        foreach (ToolBarButton button in Buttons)
        {
            if (!button.Enabled || !button.Visible || button.Style == ToolBarButtonStyle.Separator ||
                !IsMnemonic(charCode, button.Text)) continue;
            InvokeButton(button, true);
            return true;
        }
        return base.ProcessMnemonic(charCode);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (BorderStyle == BorderStyle.Fixed3D) ControlPaint.DrawBorder3D(g, ClientRectangle);
        if (BorderStyle == BorderStyle.FixedSingle)
            g.DrawRectangle(SystemPens.WindowFrame, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        if (Divider)
        {
            if (Vertical) g.DrawLine(SystemPens.ControlDark, Edge, Edge, Edge, Height - Edge);
            else g.DrawLine(SystemPens.ControlDark, Edge, Edge, Width - Edge, Edge);
        }
        foreach (ToolBarButton button in Buttons)
        {
            if (!button.Visible || !button.Rectangle.IntersectsWith(e.ClipRectangle)) continue;
            DrawButton(g, button);
        }
        base.OnPaint(e);
    }

    private void DrawButton(Graphics g, ToolBarButton button)
    {
        var rect = button.Rectangle;
        if (button.Style == ToolBarButtonStyle.Separator)
        {
            int x = rect.Left + rect.Width / 2, y = rect.Top + rect.Height / 2;
            if (Vertical) g.DrawLine(SystemPens.ControlDark, rect.Left + 3, y, rect.Right - 3, y);
            else g.DrawLine(SystemPens.ControlDark, x, rect.Top + 3, x, rect.Bottom - 3);
            return;
        }
        bool enabled = Enabled && button.Enabled;
        bool pressed = button.Pushed || (_pressed == button && _hot == button);
        bool hot = enabled && _hot == button;
        if (Appearance != ToolBarAppearance.Flat || pressed || hot || button.PartialPush)
            ButtonRenderer.DrawButton(g, rect, !enabled ? PushButtonState.Disabled :
                pressed ? PushButtonState.Pressed : hot || button.PartialPush ? PushButtonState.Hot : PushButtonState.Normal);
        Color color = enabled ? ForeColor : SystemColors.GrayText;
        var arrow = Arrow(button);
        if (!arrow.IsEmpty)
        {
            int x = arrow.X + ArrowWidth / 2, y = arrow.Y + arrow.Height / 2;
            g.DrawLine(SystemPens.ControlDark, Mirrored ? arrow.Right : arrow.Left, rect.Top + 4,
                Mirrored ? arrow.Right : arrow.Left, rect.Bottom - 5);
            using var brush = new SolidBrush(color);
            g.FillPolygon(brush, [new Point(x - 3, y - 1), new Point(x + 3, y - 1), new Point(x, y + 2)]);
            rect.Width -= ArrowWidth;
            if (Mirrored) rect.X += ArrowWidth;
        }
        if (rect.Width < 5 || rect.Height < 5) return;
        rect.Inflate(-2, -2);
        if (Focused && _current == button && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, rect);
        if (pressed) rect.Offset(1, 1);
        var clip = g.Save();
        try
        {
            g.IntersectClip(rect);
            var textFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if (button.Image is { } image)
            {
                var size = ImageSize;
                bool textBelow = TextAlign == ToolBarTextAlign.Underneath && button.Text.Length != 0;
                bool beside = TextAlign == ToolBarTextAlign.Right && button.Text.Length != 0;
                int x = beside ? (Mirrored ? rect.Right - size.Width : rect.X) : rect.X + (rect.Width - size.Width) / 2;
                int y = textBelow ? rect.Top + 1 : rect.Y + (rect.Height - size.Height) / 2;
                if (enabled) g.DrawImage(image, new Rectangle(new Point(x, y), size));
                else ControlPaint.DrawImageDisabled(g, image, x, y, BackColor);
                if (textBelow) rect = Rectangle.FromLTRB(rect.X, y + size.Height, rect.Right, rect.Bottom);
                if (beside)
                {
                    if (!Mirrored) rect.X += size.Width + 2;
                    rect.Width -= size.Width + 2;
                    if (Mirrored) textFlags |= TextFormatFlags.Right;
                }
                else textFlags |= TextFormatFlags.HorizontalCenter;
            }
            else textFlags |= TextFormatFlags.HorizontalCenter;
            if (rect.Width > 0 && rect.Height > 0)
                TextRenderer.DrawText(g, button.Text, Font, rect, color, textFlags);
        }
        finally { g.Restore(clip); }
    }
}
