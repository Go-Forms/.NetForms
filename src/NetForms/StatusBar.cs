using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

[DefaultEvent(nameof(PanelClick))]
[DefaultProperty(nameof(Text))]
public partial class StatusBar : Control
{
    private readonly ClassicBarTip _tip;
    private StatusBarPanel? _pressed;
    private bool _inGrip;
    private Form? _resizing;
    private Point _resizeStart;
    private Size _originalSize;

    public StatusBar()
    {
        Panels = new StatusBarPanelCollection(this);
        _tip = new ClassicBarTip(this);
        SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Dock = DockStyle.Bottom;
    }

    protected override Size DefaultSize => new(100, 22);
    protected override ImeMode DefaultImeMode => ImeMode.Disable;

    [Browsable(false)]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public StatusBarPanelCollection Panels { get; }

    [DefaultValue(false)]
    public bool ShowPanels
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            ItemsChanged();
        }
    }

    [DefaultValue(true)]
    public bool SizingGrip
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            ItemsChanged();
        }
    } = true;

    public event StatusBarDrawItemEventHandler? DrawItem;
    public event StatusBarPanelClickEventHandler? PanelClick;
    protected virtual void OnPanelClick(StatusBarPanelClickEventArgs e) => PanelClick?.Invoke(this, e);
    protected virtual void OnDrawItem(StatusBarDrawItemEventArgs sbdievent) => DrawItem?.Invoke(this, sbdievent);

    private bool Mirrored => RightToLeft == RightToLeft.Yes;
    private int GripWidth => SizingGrip ? Math.Min(Math.Min(Width, Height), 16) : 0;
    private Rectangle Grip => new(Mirrored ? 0 : Width - GripWidth, Height - GripWidth, GripWidth, GripWidth);
    private int IconSize => Math.Clamp(Height - 4, 0, 16);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ItemsChanged();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        ItemsChanged();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        ItemsChanged();
    }

    internal void ItemsChanged()
    {
        if (Panels == null) return;
        _tip.Hide();
        if (_pressed?.Parent != this) _pressed = null;
        if (ShowPanels && Panels.Count != 0) ArrangePanels();
        Invalidate();
    }

    private const TextFormatFlags TextFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

    private void ArrangePanels()
    {
        int count = Panels.Count;
        var widths = new int[count];
        int free = Math.Max(0, Width - GripWidth);
        int springs = 0;
        for (int i = 0; i < count; i++)
        {
            var panel = Panels[i];
            if (panel.AutoSize == StatusBarPanelAutoSize.Spring)
            {
                widths[i] = -1;
                springs++;
                continue;
            }
            int width = panel.AutoSize == StatusBarPanelAutoSize.Contents
                ? TextRenderer.MeasureText(panel.Text, Font, Size.Empty, TextFlags & ~TextFormatFlags.EndEllipsis).Width + 8 +
                    (panel.Icon == null ? 0 : IconSize + 3)
                : panel.Width;
            widths[i] = Math.Max(panel.MinWidth, width);
            free = Math.Max(0, free - widths[i]);
        }

        // Lock springs whose minimum exceeds their equal share before splitting the remainder.
        while (springs > 0)
        {
            int before = springs;
            for (int i = 0; i < count && springs > 0; i++)
            {
                if (widths[i] >= 0 || Panels[i].MinWidth <= free / springs) continue;
                widths[i] = Panels[i].MinWidth;
                free = Math.Max(0, free - widths[i]);
                springs--;
            }
            if (before == springs) break;
        }

        int x = 0;
        for (int i = 0; i < count; i++)
        {
            int width = widths[i];
            if (width < 0)
            {
                width = free / springs--;
                free -= width;
            }
            Panels[i].Arrange(new Rectangle(Mirrored ? Width - x - width : x, 0, width, Height));
            x = (int)Math.Min(int.MaxValue, (long)x + width);
        }
    }

    private StatusBarPanel? PanelAt(Point point)
    {
        if (!ShowPanels || Grip.Contains(point)) return null;
        for (int i = 0; i < Panels.Count; i++)
            if (Panels[i].Bounds.Contains(point)) return Panels[i];
        return null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var strip = new Rectangle(Mirrored ? GripWidth : 0, 0, Width - GripWidth, Height);
        var state = g.Save();
        try
        {
            g.IntersectClip(strip);
            if (ShowPanels)
            {
                for (int i = 0; i < Panels.Count; i++)
                {
                    var panel = Panels[i];
                    var rect = panel.Bounds;
                    if (!rect.IntersectsWith(strip)) continue;
                    if (panel.BorderStyle != StatusBarPanelBorderStyle.None && rect.Width >= 3 && rect.Height >= 3)
                        ControlPaint.DrawBorder3D(g, rect, panel.BorderStyle == StatusBarPanelBorderStyle.Sunken
                            ? Border3DStyle.SunkenOuter : Border3DStyle.RaisedOuter);
                    rect.Inflate(-2, -2);
                    if (rect.Width <= 0 || rect.Height <= 0) continue;
                    if (panel.Style == StatusBarPanelStyle.OwnerDraw)
                    {
                        var clip = g.Save();
                        try
                        {
                            g.IntersectClip(rect);
                            OnDrawItem(new StatusBarDrawItemEventArgs(g, Font, rect, i,
                                Enabled ? DrawItemState.None : DrawItemState.Disabled, panel, ForeColor, BackColor));
                        }
                        finally { g.Restore(clip); }
                    }
                    else DrawText(g, rect, panel.Text, panel.Alignment, panel.Icon);
                }
            }
            else DrawText(g, strip, Text, HorizontalAlignment.Left, null);
        }
        finally { g.Restore(state); }
        if (GripWidth >= 12)
        {
            var grip = g.Save();
            try
            {
                if (Mirrored)
                {
                    g.TranslateTransform(GripWidth, 0);
                    g.ScaleTransform(-1, 1);
                }
                ControlPaint.DrawSizeGrip(g, BackColor, Grip);
            }
            finally { g.Restore(grip); }
        }
        base.OnPaint(e);
    }

    private void DrawText(Graphics g, Rectangle rect, string text, HorizontalAlignment align, Icon? icon)
    {
        if (icon != null && rect.Width > IconSize)
        {
            int x = Mirrored ? rect.Right - IconSize : rect.Left;
            g.DrawImage(icon.Bitmap, new Rectangle(x, rect.Y + (rect.Height - IconSize) / 2, IconSize, IconSize));
            rect.Width -= IconSize + 3;
            if (!Mirrored) rect.X += IconSize + 3;
        }
        if (rect.Width <= 0) return;
        var flags = align == HorizontalAlignment.Center ? TextFormatFlags.HorizontalCenter :
            (align == HorizontalAlignment.Right) != Mirrored ? TextFormatFlags.Right : TextFormatFlags.Left;
        TextRenderer.DrawText(g, text, Font, rect, Enabled ? ForeColor : SystemColors.GrayText, TextFlags | flags);
    }

    private Form? ResizeTarget => FindForm() is { WindowState: FormWindowState.Normal,
        FormBorderStyle: FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow } form ? form : null;

    internal override Cursor EffectiveCursor => _inGrip ? Mirrored ? Cursors.SizeNESW : Cursors.SizeNWSE : base.EffectiveCursor;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_resizing is { } form)
        {
            int dx = (MousePosition.X - _resizeStart.X) * (Mirrored ? -1 : 1);
            int dy = MousePosition.Y - _resizeStart.Y;
            int right = form.Right;
            form.Size = new Size(Math.Max(1, _originalSize.Width + dx), Math.Max(1, _originalSize.Height + dy));
            if (Mirrored) form.Left = right - form.Width;
        }
        else
        {
            bool grip = Grip.Contains(e.Location) && ResizeTarget != null;
            if (grip != _inGrip)
            {
                _inGrip = grip;
                TopLevelForm?.UpdateCursor();
            }
            if (PanelAt(e.Location) is { } panel) _tip.Hover(panel.ToolTipText, panel.Bounds);
            else _tip.Hide();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _tip.Hide();
        if (e.Button == MouseButtons.Left && Grip.Contains(e.Location) && ResizeTarget is { } form)
        {
            _resizing = form;
            _originalSize = form.Size;
            _resizeStart = MousePosition;
            Capture = true;
        }
        else _pressed = PanelAt(e.Location);
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var pressed = _pressed;
        _pressed = null;
        if (_resizing != null)
        {
            _resizing = null;
            Capture = false;
        }
        else if (pressed != null && PanelAt(e.Location) == pressed)
            OnPanelClick(new StatusBarPanelClickEventArgs(pressed, e.Button, e.Clicks, e.X, e.Y));
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) _resizing = null;
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _inGrip = false;
        _tip.Hide();
        base.OnMouseLeave(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            var panels = new StatusBarPanel[Panels.Count];
            for (int i = 0; i < panels.Length; i++) panels[i] = Panels[i];
            Panels.Clear();
            _tip.Dispose();
            foreach (var panel in panels) panel.Dispose();
        }
        base.Dispose(disposing);
    }
}
