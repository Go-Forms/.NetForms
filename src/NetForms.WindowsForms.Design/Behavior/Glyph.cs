namespace System.Windows.Forms.Design.Behavior;

public enum GlyphSelectionType { NotSelected, Selected, SelectedPrimary }

public abstract class Glyph
{
    private Behavior? _behavior;
    protected Glyph(Behavior? behavior) => _behavior = behavior;
    public virtual Behavior? Behavior => _behavior;
    protected void SetBehavior(Behavior? behavior) => _behavior = behavior;
    public virtual Rectangle Bounds => Rectangle.Empty;
    public abstract Cursor? GetHitTest(Point p);
    public abstract void Paint(PaintEventArgs pe);
}

public class ComponentGlyph : Glyph
{
    public ComponentGlyph(IComponent relatedComponent) : this(relatedComponent, null) { }
    public ComponentGlyph(IComponent relatedComponent, Behavior? behavior) : base(behavior) => RelatedComponent = relatedComponent;
    public IComponent RelatedComponent { get; }
    public override Cursor? GetHitTest(Point p) => null;
    public override void Paint(PaintEventArgs pe) { }
}

public class ControlBodyGlyph : ComponentGlyph
{
    private readonly Cursor? _cursor;
    private readonly ControlDesigner? _designer;
    public ControlBodyGlyph(Rectangle bounds, Cursor? cursor, IComponent relatedComponent, ControlDesigner designer)
        : this(bounds, cursor, relatedComponent, designer.InputBehavior) => _designer = designer;
    public ControlBodyGlyph(Rectangle bounds, Cursor? cursor, IComponent relatedComponent, Behavior? behavior)
        : base(relatedComponent, behavior)
    {
        Bounds = bounds;
        _cursor = cursor;
    }

    public override Rectangle Bounds { get; }
    public override Cursor? GetHitTest(Point p) => Bounds.Contains(p) && _designer?.PassThrough(p) != true ? _cursor : null;
}

public sealed class Adorner
{
    private bool _enabled = true;
    public BehaviorService? BehaviorService { get; set; }
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            Invalidate();
        }
    }

    public GlyphCollection Glyphs { get; } = new();
    public void Invalidate() => BehaviorService?.Invalidate();
    public void Invalidate(Rectangle rectangle) => BehaviorService?.Invalidate(rectangle);
    public void Invalidate(Region region) => BehaviorService?.Invalidate(region);
}
