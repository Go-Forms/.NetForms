using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms.VisualStyles;
using AngleSharp.Html.Dom;

namespace System.Windows.Forms;

public partial class WebBrowser
{
    private readonly VScrollBar _vertical = new() { Visible = false, TabStop = false };
    private readonly HScrollBar _horizontal = new() { Visible = false, TabStop = false };
    private HtmlLayout? _layout;
    private Rectangle _viewport;
    private Point _scroll;
    private HtmlElement? _hover, _pressed, _selection;
    private bool _initialised, _arranging;

    private void InitializeView()
    {
        Controls.AddRange(_vertical, _horizontal);
        _vertical.Scroll += (_, e) => ScrollDocument(new Point(_scroll.X, e.NewValue));
        _horizontal.Scroll += (_, e) => ScrollDocument(new Point(e.NewValue, _scroll.Y));
        _initialised = true;
    }

    private void ResetView()
    {
        if (_restore != null) { Cursor = _restore; _restore = null; }
        _hover = _pressed = _selection = null;
        _scroll = Point.Empty;
        HideInput();
        InvalidateDocument();
    }

    private void DisposeView()
    {
        _layout?.Dispose();
        _layout = null;
        _context?.Dispose();
        _printing?.Dispose();
    }

    private void InvalidateDocument()
    {
        if (!_initialised || _disposing) return;
        _layout?.Dispose();
        _layout = null;
        Invalidate();
    }

    internal bool HasVisited(Uri? address) => address != null && _history.Any(visit => visit.Address == address);

    private HtmlLayout? EnsureLayout()
    {
        if (_layout != null || _arranging || !_initialised || _disposing || Document == null) return _layout;
        _arranging = true;
        try
        {
            _viewport = ClientRectangle;
            var layout = new HtmlLayout(Document, Font, _viewport.Width);
            const int bar = ScrollBarCore.Thickness;
            bool h = ScrollBarsEnabled && layout.Size.Width > _viewport.Width;
            bool v = ScrollBarsEnabled && layout.Size.Height > _viewport.Height - (h ? bar : 0);
            if (v)
            {
                _viewport.Width = Math.Max(0, _viewport.Width - bar);
                layout.Dispose();
                layout = new HtmlLayout(Document, Font, _viewport.Width);
                h = layout.Size.Width > _viewport.Width;
            }
            if (h) _viewport.Height = Math.Max(0, _viewport.Height - bar);
            _layout = layout;
            _vertical.Bounds = new Rectangle(_viewport.Width, 0, bar, _viewport.Height);
            _horizontal.Bounds = new Rectangle(0, _viewport.Height, _viewport.Width, bar);
            _vertical.Visible = v;
            _horizontal.Visible = h;
            _vertical.Maximum = Math.Max(0, layout.Size.Height - 1);
            _horizontal.Maximum = Math.Max(0, layout.Size.Width - 1);
            _vertical.LargeChange = Math.Max(1, _viewport.Height);
            _horizontal.LargeChange = Math.Max(1, _viewport.Width);
            _vertical.SmallChange = _horizontal.SmallChange = Font.Height;
            SetOffset(_scroll);
            return layout;
        }
        finally { _arranging = false; }
    }

    internal Size ContentSize => EnsureLayout()?.Size ?? Size.Empty;
    internal Point ScrollOffset => _scroll;
    internal Rectangle ElementBounds(HtmlElement element)
    {
        var bounds = EnsureLayout()?.Bounds(element) ?? Rectangle.Empty;
        if (!bounds.IsEmpty) bounds.Offset(-_scroll.X, -_scroll.Y);
        return bounds;
    }

    internal HtmlElement? ElementAt(Point point)
    {
        var layout = EnsureLayout();
        return _viewport.Contains(point) ? layout?.At(new Point(point.X + _scroll.X, point.Y + _scroll.Y)) : null;
    }

    private void SetOffset(Point point)
    {
        if (_layout == null) return;
        _scroll = new Point(Math.Clamp(point.X, 0, Math.Max(0, _layout.Size.Width - Math.Max(1, _viewport.Width))),
            Math.Clamp(point.Y, 0, Math.Max(0, _layout.Size.Height - Math.Max(1, _viewport.Height))));
        _vertical.Value = _scroll.Y;
        _horizontal.Value = _scroll.X;
        PositionInput();
    }

    internal void ScrollDocument(Point position)
    {
        EnsureLayout();
        var old = _scroll;
        SetOffset(position);
        if (_scroll == old) return;
        Invalidate();
        _window?.Fire(new("scroll", Document?.Body));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        InvalidateDocument();
        if (_input?.Visible == true) EnsureLayout();
        _window?.Fire(new("resize", Document?.Body));
    }

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); InvalidateDocument(); }
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _window?.Fire(new("focus", Document?.ActiveElement));
        Invalidate();
    }
    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _window?.Fire(new("blur", Document?.ActiveElement));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var layout = EnsureLayout();
        using var back = new SolidBrush(layout?.Background ?? SystemColors.Window);
        g.FillRectangle(back, ClientRectangle);
        if (layout != null)
        {
            DrawLayout(g, layout, _viewport, _scroll, true);
            if (ContainsFocus && Document?.ActiveElement is { } focus && focus != Document.Body && !HtmlLayout.IsEditor(focus))
            {
                var bounds = Rectangle.Intersect(_viewport, ElementBounds(focus));
                if (bounds.Width > 0 && bounds.Height > 0) ControlPaint.DrawFocusRectangle(g, bounds);
            }
        }
        else if (IsPreview || DesignMode)
        {
            ControlPaint.DrawBorder(g, ClientRectangle, SystemColors.ControlDark, ButtonBorderStyle.Solid);
            TextRenderer.DrawText(g, _url?.ToString() ?? nameof(WebBrowser), Font, Rectangle.Inflate(ClientRectangle, -8, -8),
                SystemColors.GrayText, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        base.OnPaint(e);
    }

    private void DrawLayout(Graphics g, HtmlLayout layout, Rectangle viewport, Point offset, bool interactive)
    {
        var saved = g.Save();
        g.IntersectClip(viewport);
        foreach (var run in layout.Visible(offset.Y, offset.Y + viewport.Height))
        {
            var r = run.Bounds;
            r.Offset(viewport.X - offset.X, viewport.Y - offset.Y);
            if (!r.IntersectsWith(viewport)) continue;
            bool selected = interactive && _selection != null &&
                (_selection == run.Element || _selection.Node.Contains(run.Element.Node));
            Color fore = selected ? SystemColors.HighlightText : run.Element.Enabled ? run.Color : SystemColors.GrayText;
            if (interactive && _pressed == run.Element && FindAnchor(run.Element) != null)
                fore = run.Element.Document.ActiveLinkColor;
            Color fill = selected ? SystemColors.Highlight : run.Background;
            if (!fill.IsEmpty)
            {
                using var brush = new SolidBrush(fill);
                g.FillRectangle(brush, r);
            }

            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            var glyph = new Point(r.X + 2, r.Y + (r.Height - 13) / 2);
            switch (run.Kind)
            {
                case "line":
                    g.DrawLine(SystemPens.ControlDark, r.Left, r.Top + 3, r.Right, r.Top + 3);
                    break;
                case "image" when run.Image != null:
                    g.DrawImage(run.Image, r);
                    break;
                case "checkbox" or "radio":
                    bool check = run.Element.Node is IHtmlInputElement { IsChecked: true };
                    bool enabled = run.Element.Enabled && Enabled;
                    if (run.Kind == "checkbox")
                        CheckBoxRenderer.DrawCheckBox(g, glyph, check
                            ? enabled ? CheckBoxState.CheckedNormal : CheckBoxState.CheckedDisabled
                            : enabled ? CheckBoxState.UncheckedNormal : CheckBoxState.UncheckedDisabled);
                    else
                        RadioButtonRenderer.DrawRadioButton(g, glyph, check
                            ? enabled ? RadioButtonState.CheckedNormal : RadioButtonState.CheckedDisabled
                            : enabled ? RadioButtonState.UncheckedNormal : RadioButtonState.UncheckedDisabled);
                    break;
                case "button":
                    ButtonRenderer.DrawButton(g, r, run.Text, run.Font, flags | TextFormatFlags.HorizontalCenter, false,
                        !run.Element.Enabled ? PushButtonState.Disabled :
                        interactive && _pressed == run.Element ? PushButtonState.Pressed :
                        interactive && _hover == run.Element ? PushButtonState.Hot : PushButtonState.Normal);
                    break;
                case "field" or "select":
                    g.FillRectangle(SystemBrushes.Window, r);
                    ControlPaint.DrawBorder(g, r, SystemColors.ControlDark, ButtonBorderStyle.Solid);
                    if (run.Kind == "select")
                    {
                        var arrow = new Rectangle(r.Right - 18, r.Top, 18, r.Height);
                        TextRenderer.DrawText(g, "▾", run.Font, arrow, fore, flags);
                        r.Width = Math.Max(0, r.Width - 18);
                    }
                    TextRenderer.DrawText(g, run.Text, run.Font, Rectangle.Inflate(r, -4, 0), fore, flags | TextFormatFlags.EndEllipsis);
                    break;
                default:
                    TextRenderer.DrawText(g, run.Text, run.Font, r, fore, flags);
                    break;
            }
        }
        g.Restore(saved);
    }
}
