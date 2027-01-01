namespace System.Windows.Forms.Design.Behavior;

public sealed class BehaviorService : IDisposable
{
    private readonly List<Behavior> _stack = new();
    private readonly Control _view;
    private readonly Control _root;
    private Behavior? _capture;
    private Glyph? _over;
    private Glyph? _pressed;
    private Bitmap? _layer;
    private bool _disposed;
    internal Point Origin { get; set; }
    internal Adorner Bodies { get; } = new();
    internal Adorner Selection { get; } = new();

    internal BehaviorService(Control view, Control root)
    {
        _view = view;
        _root = root;
        Adorners = new(this);
        Adorners.Add(Bodies);
        Adorners.Add(Selection);
        view.MouseDown += MouseDown;
        view.MouseMove += MouseMove;
        view.MouseUp += MouseUp;
        view.MouseDoubleClick += MouseDoubleClick;
        view.MouseCaptureChanged += CaptureChanged;
        view.MouseLeave += MouseLeave;
        view.MouseHover += MouseHover;
        view.DragEnter += DragEnter;
        view.DragOver += DragOver;
        view.DragLeave += DragLeave;
        view.DragDrop += DragDrop;
        view.GiveFeedback += Feedback;
        view.QueryContinueDrag += QueryDrag;
    }

    public event BehaviorDragDropEventHandler? BeginDrag;
    public event BehaviorDragDropEventHandler? EndDrag;
    public event EventHandler? Synchronize;
    public BehaviorServiceAdornerCollection Adorners { get; }
    public Behavior? CurrentBehavior => _stack.Count == 0 ? null : _stack[^1];

    // The host is painted from a backing bitmap. Keep drawing performed by extensions between invalidations.
    public Graphics AdornerWindowGraphics
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var size = new Size(Math.Max(1, _view.ClientSize.Width), Math.Max(1, _view.ClientSize.Height));
            if (_layer?.Size != size)
            {
                _layer?.Dispose();
                _layer = new Bitmap(size.Width, size.Height);
            }
            _view.Invalidate();
            return Graphics.FromImage(_layer);
        }
    }

    public Point AdornerWindowPointToScreen(Point p) => _view.PointToScreen(p);
    public Point AdornerWindowToScreen() => AdornerWindowPointToScreen(Point.Empty);
    public Point ScreenToAdornerWindow(Point p) => _view.PointToClient(p);
    public Point ControlToAdornerWindow(Control c)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c != _root && !_root.Contains(c)) return ScreenToAdornerWindow(c.PointToScreen(Point.Empty));
        var point = _root.PointToClient(c.PointToScreen(Point.Empty));
        return Point.Add(point, (Size)Origin);
    }
    public Point MapAdornerWindowPoint(IntPtr handle, Point pt) =>
        Control.FromHandle(handle) is Control control ? Point.Add(ControlToAdornerWindow(control), (Size)pt) : ScreenToAdornerWindow(pt);

    public Rectangle ControlRectInAdornerWindow(Control c) => new(ControlToAdornerWindow(c), c.Size);

    public void Invalidate() => _view.Invalidate();
    public void Invalidate(Rectangle rect) => _view.Invalidate(rect);
    public void Invalidate(Region r) => _view.Invalidate(r);

    public void SyncSelection()
    {
        Synchronize?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    public Behavior? GetNextBehavior(Behavior behavior)
    {
        int i = _stack.LastIndexOf(behavior);
        return i > 0 ? _stack[i - 1] : null;
    }

    public void PushBehavior(Behavior behavior)
    {
        ArgumentNullException.ThrowIfNull(behavior);
        ObjectDisposedException.ThrowIf(_disposed, this);
        ReleaseCapture();
        _stack.Add(behavior);
    }

    public void PushCaptureBehavior(Behavior behavior)
    {
        PushBehavior(behavior);
        _capture = behavior;
        _view.Capture = true;
    }

    public Behavior? PopBehavior(Behavior behavior)
    {
        ArgumentNullException.ThrowIfNull(behavior);
        if (_stack.Count == 0) throw new InvalidOperationException("The behavior stack is empty.");
        int index = _stack.LastIndexOf(behavior);
        if (index < 0) return null;
        _stack.RemoveAt(index);
        if (_capture == behavior) ReleaseCapture();
        return behavior;
    }

    internal void CancelInput()
    {
        if (_capture != null) ReleaseCapture();
        else if (_pressed != null) Active(_pressed)?.OnLoseCapture(_pressed, EventArgs.Empty);
        _pressed = null;
    }

    private void CaptureChanged(object? sender, EventArgs e)
    {
        if (!_view.Capture) ReleaseCapture();
    }

    private void ReleaseCapture()
    {
        if (_capture is not { } captured) return;
        _capture = null;
        _view.Capture = false;
        captured.OnLoseCapture(_pressed, EventArgs.Empty);
    }

    internal void Paint(PaintEventArgs e)
    {
        if (_layer != null) e.Graphics.DrawImageUnscaled(_layer, Point.Empty);
        foreach (Adorner adorner in Adorners)
        {
            if (!adorner.Enabled) continue;
            for (int i = adorner.Glyphs.Count - 1; i >= 0; i--)
            {
                var glyph = adorner.Glyphs[i];
                if (!glyph.Bounds.IsEmpty && !glyph.Bounds.IntersectsWith(e.ClipRectangle)) continue;
                var state = e.Graphics.Save();
                try { glyph.Paint(e); }
                finally { e.Graphics.Restore(state); }
            }
        }
    }

    private Glyph? Hit(Point point)
    {
        for (int i = Adorners.Count - 1; i >= 0; i--)
        {
            var adorner = Adorners[i];
            if (!adorner.Enabled) continue;
            foreach (Glyph glyph in adorner.Glyphs)
                if (glyph.GetHitTest(point) != null) return glyph;
        }
        return null;
    }

    private Behavior? Active(Glyph? glyph) => CurrentBehavior ?? glyph?.Behavior;

    private void MouseDown(object? sender, MouseEventArgs e)
    {
        _pressed = Hit(e.Location);
        Active(_pressed)?.OnMouseDown(_pressed, e.Button, e.Location);
    }

    private void MouseUp(object? sender, MouseEventArgs e)
    {
        var glyph = _pressed ?? Hit(e.Location);
        _pressed = null;
        Active(glyph)?.OnMouseUp(glyph, e.Button);
    }

    private void MouseDoubleClick(object? sender, MouseEventArgs e)
    {
        var glyph = Hit(e.Location);
        Active(glyph)?.OnMouseDoubleClick(glyph, e.Button, e.Location);
    }

    private void MouseMove(object? sender, MouseEventArgs e)
    {
        Glyph? glyph = _pressed ?? Hit(e.Location);
        if (_over != glyph)
        {
            if (_over != null) Active(_over)?.OnMouseLeave(_over);
            _over = glyph;
            if (glyph != null) Active(glyph)?.OnMouseEnter(glyph);
        }
        _view.Cursor = CurrentBehavior?.Cursor ?? glyph?.GetHitTest(e.Location) ?? Cursors.Default;
        Active(glyph)?.OnMouseMove(glyph, e.Button, e.Location);
    }

    private void MouseHover(object? sender, EventArgs e) => Active(_over)?.OnMouseHover(_over, ScreenToAdornerWindow(Control.MousePosition));
    private void MouseLeave(object? sender, EventArgs e)
    {
        Active(_over)?.OnMouseLeave(_over);
        _over = null;
    }

    private Glyph? DragTarget(DragEventArgs e)
    {
        var point = ScreenToAdornerWindow(new Point(e.X, e.Y));
        var hit = Hit(point);
        if (hit is ComponentGlyph { RelatedComponent: Control c } && c.Site?.GetService(typeof(IDesignerHost)) is IDesignerHost host)
        {
            while (c.Parent is { } parent && host.GetDesigner(c) is not ParentControlDesigner) c = parent;
            return Bodies.Glyphs.OfType<ComponentGlyph>().FirstOrDefault(g => g.RelatedComponent == c) ?? hit;
        }
        return hit;
    }

    private void DragEnter(object? sender, DragEventArgs e)
    {
        _over = DragTarget(e);
        Active(_over)?.OnDragEnter(_over, e);
    }

    private void DragOver(object? sender, DragEventArgs e)
    {
        var target = DragTarget(e);
        if (_over != target)
        {
            DragLeave(sender, EventArgs.Empty);
            DragEnter(sender, e);
        }
        Active(_over)?.OnDragOver(_over, e);
    }

    private void DragLeave(object? sender, EventArgs e)
    {
        Active(_over)?.OnDragLeave(_over, e);
        _over = null;
    }
    private void DragDrop(object? sender, DragEventArgs e)
    {
        var target = DragTarget(e);
        Active(target)?.OnDragDrop(target, e);
        _over = null;
    }

    private void Feedback(object? sender, GiveFeedbackEventArgs e) => Active(_over)?.OnGiveFeedback(_over, e);
    private void QueryDrag(object? sender, QueryContinueDragEventArgs e) => Active(_over)?.OnQueryContinueDrag(_over, e);
    internal void NotifyDrag(ICollection components, bool begin) =>
        (begin ? BeginDrag : EndDrag)?.Invoke(this, new BehaviorDragDropEventArgs(components));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseCapture();
        _view.MouseDown -= MouseDown;
        _view.MouseMove -= MouseMove;
        _view.MouseUp -= MouseUp;
        _view.MouseDoubleClick -= MouseDoubleClick;
        _view.MouseCaptureChanged -= CaptureChanged;
        _view.MouseLeave -= MouseLeave;
        _view.MouseHover -= MouseHover;
        _view.DragEnter -= DragEnter;
        _view.DragOver -= DragOver;
        _view.DragLeave -= DragLeave;
        _view.DragDrop -= DragDrop;
        _view.GiveFeedback -= Feedback;
        _view.QueryContinueDrag -= QueryDrag;
        _layer?.Dispose();
        _layer = null;
        _stack.Clear();
        foreach (Adorner adorner in Adorners) adorner.BehaviorService = null;
        Adorners.Clear();
        _pressed = _over = null;
    }
}
