namespace System.Windows.Forms.Design;

public partial class ControlDesigner
{
    private Point _dragPoint = InvalidPoint;
    private Rectangle _initialBounds;
    private SelectionRules _edges;
    internal bool IsSizing => _edges != SelectionRules.None;
    private DesignerTransaction? _drag;
    private MemberDescriptor? _member;

    protected virtual ControlBodyGlyph GetControlGlyph(GlyphSelectionType selectionType)
    {
        var rect = BehaviorService?.ControlRectInAdornerWindow(Control) ?? Control.Bounds;
        return new ControlBodyGlyph(rect, SelectionRules.HasFlag(SelectionRules.Moveable) ? Cursors.SizeAll : Cursors.Default, Control, this);
    }

    internal ControlBodyGlyph BodyGlyph(GlyphSelectionType selection) => GetControlGlyph(selection);

    public virtual GlyphCollection GetGlyphs(GlyphSelectionType selectionType)
    {
        var result = new GlyphCollection();
        var rules = SelectionRules;
        if (selectionType == GlyphSelectionType.NotSelected || !rules.HasFlag(SelectionRules.Visible)) return result;
        var bounds = BehaviorService?.ControlRectInAdornerWindow(Control) ?? Control.Bounds;
        bool primary = selectionType == GlyphSelectionType.SelectedPrimary;
        int size = AutoResizeHandles ? Math.Max(5, 7 * Control.DeviceDpi / 96) : 7;
        int half = size / 2;
        var edge = Rectangle.Inflate(bounds, half + 1, half + 1);
        for (int ix = -1; ix <= 1; ix++)
        {
            for (int iy = -1; iy <= 1; iy++)
            {
                var resize = (ix < 0 ? SelectionRules.LeftSizeable : ix > 0 ? SelectionRules.RightSizeable : 0) |
                    (iy < 0 ? SelectionRules.TopSizeable : iy > 0 ? SelectionRules.BottomSizeable : 0);
                if (resize == 0 || (rules & resize) != resize) continue;
                int x = ix < 0 ? edge.Left : ix > 0 ? edge.Right : edge.Left + edge.Width / 2;
                int y = iy < 0 ? edge.Top : iy > 0 ? edge.Bottom : edge.Top + edge.Height / 2;
                var cursor = ix == 0 ? Cursors.SizeNS : iy == 0 ? Cursors.SizeWE : ix == iy ? Cursors.SizeNWSE : Cursors.SizeNESW;
                result.Add(new SelectionGlyph(this, new Rectangle(x - half, y - half, size, size), cursor, resize, primary, true));
            }
        }
        var move = rules.HasFlag(SelectionRules.Moveable) ? Cursors.SizeAll : Cursors.Default;
        foreach (var line in new[] {
            new Rectangle(edge.Left, edge.Top, edge.Width, 2), new Rectangle(edge.Left, edge.Bottom - 1, edge.Width, 2),
            new Rectangle(edge.Left, edge.Top, 2, edge.Height), new Rectangle(edge.Right - 1, edge.Top, 2, edge.Height) })
            result.Add(new SelectionGlyph(this, line, move, SelectionRules.None, primary, false));
        return result;
    }

    private sealed class SelectionGlyph(ControlDesigner owner, Rectangle bounds, Cursor cursor, SelectionRules edges, bool primary, bool handle)
        : ComponentGlyph(owner.Control, new DesignerInput(owner, edges))
    {
        public override Rectangle Bounds => bounds;
        public override Cursor? GetHitTest(Point p) => bounds.Contains(p) ? cursor : null;
        public override void Paint(PaintEventArgs pe)
        {
            if (handle) ControlPaint.DrawGrabHandle(pe.Graphics, bounds, primary, true);
            else pe.Graphics.FillRectangle(primary ? SystemBrushes.Highlight : SystemBrushes.ControlDarkDark, bounds);
        }
    }

    protected virtual void OnMouseDragBegin(int x, int y)
    {
        if (_edges == SelectionRules.None && !SelectionRules.HasFlag(SelectionRules.Moveable)) return;
        _dragPoint = new Point(x, y);
        _initialBounds = Control.Bounds;
    }

    protected virtual void OnMouseDragMove(int x, int y)
    {
        if (_dragPoint == InvalidPoint) return;
        int dx = x - _dragPoint.X;
        int dy = y - _dragPoint.Y;
        var r = _initialBounds;
        if (_edges == SelectionRules.None) r.Offset(dx, dy);
        else
        {
            if (_edges.HasFlag(SelectionRules.LeftSizeable)) { int d = Math.Min(r.Width - 1, dx); r.X += d; r.Width -= d; }
            if (_edges.HasFlag(SelectionRules.TopSizeable)) { int d = Math.Min(r.Height - 1, dy); r.Y += d; r.Height -= d; }
            if (_edges.HasFlag(SelectionRules.RightSizeable)) r.Width = Math.Max(1, r.Width + dx);
            if (_edges.HasFlag(SelectionRules.BottomSizeable)) r.Height = Math.Max(1, r.Height + dy);
        }
        if (Control.Parent is { } parent && Host?.GetDesigner(parent) is ParentControlDesigner designer && !Control.ModifierKeys.HasFlag(Keys.Alt))
            r = designer.Snap(this, r, _edges);
        if (r == Control.Bounds) return;
        if (_member == null)
        {
            _member = TypeDescriptor.GetProperties(Control)[_edges == 0 ? "Location" : "Bounds"];
            _drag = Host?.CreateTransaction(_edges == 0 ? "Move control" : "Resize control");
            RaiseComponentChanging(_member);
            BehaviorService?.NotifyDrag(new[] { Control }, true);
        }
        Control.Bounds = r;
    }

    protected virtual void OnMouseDragEnd(bool cancel)
    {
        if (_dragPoint == InvalidPoint) return;
        _dragPoint = InvalidPoint;
        if (_member == null) return;
        try
        {
            if (cancel)
            {
                Control.Bounds = _initialBounds;
                _drag?.Cancel();
            }
            else
            {
                if (_edges == 0) RaiseComponentChanged(_member, _initialBounds.Location, Control.Location);
                else RaiseComponentChanged(_member, _initialBounds, Control.Bounds);
                _drag?.Commit();
            }
        }
        finally
        {
            (_drag as IDisposable)?.Dispose();
            _drag = null;
            _member = null;
            BehaviorService?.NotifyDrag(new[] { Control }, false);
        }
    }

    private sealed class DesignerInput(ControlDesigner owner, SelectionRules edges) : Behavior.Behavior
    {
        public override bool OnMouseDown(Glyph? g, MouseButtons button, Point mouseLoc)
        {
            var selection = owner.Selection;
            if (selection != null)
            {
                var kind = Control.ModifierKeys.HasFlag(Keys.Control) ? SelectionTypes.Toggle :
                    Control.ModifierKeys.HasFlag(Keys.Shift) ? SelectionTypes.Add :
                    selection.GetComponentSelected(owner.Control) ? SelectionTypes.Primary : SelectionTypes.Replace;
                selection.SetSelectedComponents(new[] { owner.Control }, kind);
            }
            if (button == MouseButtons.Right)
            {
                var p = owner.BehaviorService?.AdornerWindowPointToScreen(mouseLoc) ?? mouseLoc;
                owner.OnContextMenu(p.X, p.Y);
            }
            else if (button == MouseButtons.Left)
            {
                owner._edges = edges;
                owner.OnMouseDragBegin(mouseLoc.X, mouseLoc.Y);
            }
            return true;
        }

        public override bool OnMouseMove(Glyph? g, MouseButtons button, Point mouseLoc)
        {
            if ((button & MouseButtons.Left) == 0) return false;
            owner.OnMouseDragMove(mouseLoc.X, mouseLoc.Y);
            return true;
        }

        public override bool OnMouseUp(Glyph? g, MouseButtons button)
        {
            if (button == MouseButtons.Left) owner.OnMouseDragEnd(false);
            return true;
        }
        public override void OnLoseCapture(Glyph? g, EventArgs e) => owner.OnMouseDragEnd(true);
        public override bool OnMouseDoubleClick(Glyph? g, MouseButtons button, Point mouseLoc)
        {
            if (button != MouseButtons.Left) return false;
            owner.DoDefaultAction();
            return true;
        }

        public override bool OnMouseEnter(Glyph? g) { owner.OnMouseEnter(); return true; }
        public override bool OnMouseLeave(Glyph? g) { owner.OnMouseLeave(); return true; }
        public override bool OnMouseHover(Glyph? g, Point mouseLoc) { owner.OnMouseHover(); return true; }
        public override void OnDragDrop(Glyph? g, DragEventArgs e) { owner.OnDragDrop(e); owner.OnDragComplete(e); }
        public override void OnDragEnter(Glyph? g, DragEventArgs e) => owner.OnDragEnter(e);
        public override void OnDragLeave(Glyph? g, EventArgs e) => owner.OnDragLeave(e);
        public override void OnDragOver(Glyph? g, DragEventArgs e) => owner.OnDragOver(e);
        public override void OnGiveFeedback(Glyph? g, GiveFeedbackEventArgs e) => owner.OnGiveFeedback(e);
    }

    public class ControlDesignerAccessibleObject(ControlDesigner designer, Control control) : AccessibleObject
    {
        private ISelectionService? Selection => designer.Selection;
        private AccessibleObject? For(Control? c) =>
            c != null && designer.Host?.GetDesigner(c) is ControlDesigner cd ? cd.AccessibilityObject : c?.AccessibilityObject;
        public override Rectangle Bounds
        {
            get
            {
                if (designer.BehaviorService is not { } service) return control.RectangleToScreen(control.ClientRectangle);
                var rect = service.ControlRectInAdornerWindow(control);
                return new Rectangle(service.AdornerWindowPointToScreen(rect.Location), rect.Size);
            }
        }
        public override string? Name => control.Site?.Name ?? control.Name;
        public override string? Description => control.AccessibleDescription;
        public override string? Value => string.Empty;
        public override string? DefaultAction => control.AccessibleDefaultActionDescription;
        public override AccessibleRole Role => AccessibleRole.Client;
        public override AccessibleStates State => AccessibleStates.Focusable |
            (Selection?.GetComponentSelected(control) == true ? AccessibleStates.Selected : 0) |
            (Selection?.PrimarySelection == control ? AccessibleStates.Focused : 0);
        public override AccessibleObject? Parent => For(control.Parent);
        public override int GetChildCount() => control.Controls.Count;
        public override AccessibleObject? GetChild(int index) => (uint)index < (uint)GetChildCount() ? For(control.Controls[index]) : null;
        public override AccessibleObject? GetFocused() => GetSelected();
        public override AccessibleObject? GetSelected() =>
            Selection?.PrimarySelection is Control selected && (selected == control || control.Contains(selected)) ? For(selected) : null;
        public override AccessibleObject? HitTest(int x, int y)
        {
            if (!Bounds.Contains(x, y)) return null;
            for (int i = 0; i < GetChildCount(); i++)
                if (GetChild(i)?.HitTest(x, y) is { } found) return found;
            return this;
        }
    }
}
