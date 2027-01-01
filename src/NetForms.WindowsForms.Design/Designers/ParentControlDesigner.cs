namespace System.Windows.Forms.Design;

public partial class ParentControlDesigner : ControlDesigner
{
    private DesignerOptions _options = new() { ShowGrid = false, SnapToGrid = false, UseSnapLines = true };
    private Point _start = InvalidPoint;
    private Rectangle _drag;
    private ToolboxItem? _tool;

    protected virtual bool AllowControlLasso => true;
    protected virtual bool AllowGenericDragBox => true;
    protected internal virtual bool AllowSetChildIndexOnDrop => true;
    protected virtual Point DefaultControlLocation => Control.DisplayRectangle.Location;
    protected override bool EnableDragRect => true;
    protected ToolboxItem? MouseDragTool => _tool;
    protected virtual bool DrawGrid
    {
        get => _options.ShowGrid && !_options.UseSnapLines;
        set { _options.ShowGrid = value; BehaviorService?.Invalidate(); }
    }
    protected Size GridSize
    {
        get => _options.GridSize;
        set { _options.GridSize = value; BehaviorService?.Invalidate(); }
    }

    public override IList SnapLines
    {
        get
        {
            var lines = this is DocumentDesigner ? new ArrayList() : new ArrayList(base.SnapLines);
            AddPaddingSnapLines(ref lines);
            return lines;
        }
    }

    protected void AddPaddingSnapLines(ref ArrayList snapLines)
    {
        var p = Control.Padding;
        int inset = this is DocumentDesigner && p == Padding.Empty ? 9 : 0;
        var rect = Control.ClientRectangle;
        snapLines.Add(new SnapLine(SnapLineType.Vertical, rect.Left + p.Left + inset, "Padding.Left", SnapLinePriority.Always));
        snapLines.Add(new SnapLine(SnapLineType.Vertical, rect.Right - p.Right - inset, "Padding.Right", SnapLinePriority.Always));
        snapLines.Add(new SnapLine(SnapLineType.Horizontal, rect.Top + p.Top + inset, "Padding.Top", SnapLinePriority.Always));
        snapLines.Add(new SnapLine(SnapLineType.Horizontal, rect.Bottom - p.Bottom - inset, "Padding.Bottom", SnapLinePriority.Always));
    }

    public override void Initialize(IComponent component)
    {
        base.Initialize(component);
        if (GetService(typeof(IDesignerOptionService)) is WindowsFormsDesignerOptionService options)
            _options = options.CompatibilityOptions;
        EnableDragDrop(true);
    }

    public override void InitializeNewComponent(IDictionary? defaultValues)
    {
        base.InitializeNewComponent(defaultValues);
        if (defaultValues?["Controls"] is not ICollection children) return;
        foreach (var item in children)
            if (item is Control child && CanParent(child)) Control.Controls.Add(child);
    }

    protected internal virtual bool CanAddComponent(IComponent component) =>
        component is not Control control || (CanParent(control) && !ReferenceEquals(Control, control));

    protected virtual Control GetParentForComponent(IComponent component) => Control;
    protected Control? GetControl(object? component) => component as Control;
    public virtual bool CanParent(ControlDesigner controlDesigner) => CanParent(controlDesigner.Control);
    public virtual bool CanParent(Control control) =>
        control != null && control is not Form { TopLevel: true } && !control.Contains(Control) &&
        (control is not TabPage || Control is TabControl) && (Control is not TabControl || control is TabPage);

    protected static void InvokeCreateTool(ParentControlDesigner toInvoke, ToolboxItem tool)
    {
        ArgumentNullException.ThrowIfNull(toInvoke);
        toInvoke.CreateTool(tool);
    }

    protected void CreateTool(ToolboxItem tool) => CreateToolCore(tool, 0, 0, 0, 0, false, false);
    protected void CreateTool(ToolboxItem tool, Point location) => CreateToolCore(tool, location.X, location.Y, 0, 0, true, false);
    protected void CreateTool(ToolboxItem tool, Rectangle bounds) =>
        CreateToolCore(tool, bounds.X, bounds.Y, bounds.Width, bounds.Height, true, true);

    protected virtual IComponent[] CreateToolCore(ToolboxItem tool, int x, int y, int width, int height, bool hasLocation, bool hasSize)
    {
        ArgumentNullException.ThrowIfNull(tool);
        var host = GetService(typeof(IDesignerHost)) as IDesignerHost;
        using var transaction = host?.CreateTransaction("Add " + tool.DisplayName);
        var defaults = new Hashtable { ["Parent"] = Control };
        if (hasLocation) defaults["Location"] = new Point(x, y);
        if (hasSize) defaults["Size"] = new Size(width, height);
        var created = tool.CreateComponents(host, defaults);
        try
        {
            foreach (var component in created)
            {
                if (!CanAddComponent(component)) throw new InvalidOperationException("The selected container cannot host this component.");
                if (component is not Control child) continue;
                var parent = GetParentForComponent(component);
                if (child.Parent != parent) parent.Controls.Add(child);
                if (hasSize && width > 0 && height > 0) child.Size = new Size(width, height);
                Point position = hasLocation ? new Point(x, y) : DefaultControlLocation;
                if (!hasLocation)
                {
                    int remaining = parent.Controls.Count;
                    while (remaining-- > 0 && parent.Controls.Cast<Control>().Any(c => c != child && c.Location == position))
                        position.Offset(GridSize.Width, GridSize.Height);
                }
                child.Location = position;
                if (AllowSetChildIndexOnDrop) child.BringToFront();
            }
            if (created.Length != 0)
                (GetService(typeof(ISelectionService)) as ISelectionService)?.SetSelectedComponents(created);
            transaction?.Commit();
            BehaviorService?.SyncSelection();
            return created;
        }
        catch
        {
            foreach (var item in created.AsEnumerable().Reverse())
                if (host != null) host.DestroyComponent(item); else item.Dispose();
            throw;
        }
    }

    protected Rectangle GetUpdatedRect(Rectangle originalRect, Rectangle dragRect, bool updateSize)
    {
        if (!_options.SnapToGrid || _options.UseSnapLines) return dragRect;
        int x = Round(dragRect.X, GridSize.Width), y = Round(dragRect.Y, GridSize.Height);
        int width = dragRect.Width, height = dragRect.Height;
        if (updateSize)
        {
            width = Math.Max(GridSize.Width, Round(dragRect.Right, GridSize.Width) - x);
            height = Math.Max(GridSize.Height, Round(dragRect.Bottom, GridSize.Height) - y);
            if (dragRect.Left == originalRect.Left) x = originalRect.Left;
            if (dragRect.Top == originalRect.Top) y = originalRect.Top;
        }
        return new Rectangle(x, y, width, height);

        static int Round(int value, int step) => (int)Math.Round((double)value / step) * step;
    }

    internal Rectangle Snap(ControlDesigner moving, Rectangle rect, SelectionRules edges)
    {
        if (!_options.UseSnapLines) return GetUpdatedRect(moving.Control.Bounds, rect, edges != 0);
        if (!moving.ParticipatesWithSnapLines || GetService(typeof(IDesignerHost)) is not IDesignerHost host) return rect;
        var own = moving.SnapLines.Cast<SnapLine>().ToArray();
        int? dx = null, dy = null;
        int weightX = 0, weightY = 0;
        Compare(SnapLines, Point.Empty);
        foreach (Control sibling in Control.Controls)
            if (sibling != moving.Control && host.GetDesigner(sibling) is ControlDesigner { ParticipatesWithSnapLines: true } other)
                Compare(other.SnapLines, sibling.Location);
        if (edges == 0) rect.Offset(dx ?? 0, dy ?? 0);
        else
        {
            if (edges.HasFlag(SelectionRules.LeftSizeable)) { rect.X += dx ?? 0; rect.Width -= dx ?? 0; }
            if (edges.HasFlag(SelectionRules.RightSizeable)) rect.Width += dx ?? 0;
            if (edges.HasFlag(SelectionRules.TopSizeable)) { rect.Y += dy ?? 0; rect.Height -= dy ?? 0; }
            if (edges.HasFlag(SelectionRules.BottomSizeable)) rect.Height += dy ?? 0;
            rect.Size = new Size(Math.Max(1, rect.Width), Math.Max(1, rect.Height));
        }
        return rect;

        void Compare(IList candidates, Point offset)
        {
            foreach (SnapLine target in candidates)
            foreach (var line in own)
            {
                if (!SnapLine.ShouldSnap(line, target)) continue;
                bool horizontal = line.IsHorizontal;
                int from = (horizontal ? rect.Top : rect.Left) + line.Offset;
                if (edges != 0)
                {
                    bool end = line.SnapLineType is SnapLineType.Bottom or SnapLineType.Right ||
                        line.Filter is "Margin.Bottom" or "Margin.Right";
                    var required = horizontal ? (end ? SelectionRules.BottomSizeable : SelectionRules.TopSizeable)
                        : (end ? SelectionRules.RightSizeable : SelectionRules.LeftSizeable);
                    if (!edges.HasFlag(required)) continue;
                    if (end) from += horizontal ? rect.Height - moving.Control.Height : rect.Width - moving.Control.Width;
                }
                int delta = (horizontal ? offset.Y : offset.X) + target.Offset - from;
                if (delta is < -4 or > 4) continue;
                int weight = 100 - 8 * Math.Abs(delta) + (int)target.Priority;
                if (horizontal && weight > weightY) { weightY = weight; dy = delta; }
                if (!horizontal && weight > weightX) { weightX = weight; dx = delta; }
            }
        }
    }

    protected override ControlBodyGlyph GetControlGlyph(GlyphSelectionType selectionType) => base.GetControlGlyph(selectionType);
    public override GlyphCollection GetGlyphs(GlyphSelectionType selectionType)
    {
        var result = base.GetGlyphs(selectionType);
        if (selectionType != GlyphSelectionType.NotSelected && SelectionRules.HasFlag(SelectionRules.Moveable))
        {
            var bounds = BehaviorService?.ControlRectInAdornerWindow(Control) ?? Control.Bounds;
            result.Insert(0, new MoveGlyph(this, new Rectangle(bounds.Left + 2, bounds.Top + 2, 11, 11)));
        }
        return result;
    }

    private sealed class MoveGlyph(ParentControlDesigner designer, Rectangle bounds) : ComponentGlyph(designer.Control, designer.InputBehavior)
    {
        public override Rectangle Bounds => bounds;
        public override Cursor? GetHitTest(Point p) => bounds.Contains(p) ? Cursors.SizeAll : null;
        public override void Paint(PaintEventArgs pe)
        {
            ControlPaint.DrawGrabHandle(pe.Graphics, bounds, true, true);
            pe.Graphics.DrawLine(SystemPens.ControlText, bounds.X + 2, bounds.Y + 5, bounds.Right - 3, bounds.Y + 5);
            pe.Graphics.DrawLine(SystemPens.ControlText, bounds.X + 5, bounds.Y + 2, bounds.X + 5, bounds.Bottom - 3);
        }
    }

    protected override void PreFilterProperties(IDictionary properties) => base.PreFilterProperties(properties);
    protected override void OnSetCursor()
    {
        if ((GetService(typeof(IToolboxService)) as IToolboxService)?.SetCursor() != true) base.OnSetCursor();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _tool = null;
        base.Dispose(disposing);
    }
}
