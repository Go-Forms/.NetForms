namespace System.Windows.Forms.Design.Behavior;

public delegate void BehaviorDragDropEventHandler(object? sender, BehaviorDragDropEventArgs e);

public class BehaviorDragDropEventArgs(ICollection dragComponents) : EventArgs
{
    public ICollection DragComponents { get; } = dragComponents;
}

/// <summary>Input policy for a glyph. A behavior on the stack may propagate to the next behavior.</summary>
public abstract class Behavior
{
    private readonly BehaviorService? _parent;
    protected Behavior() { }
    protected Behavior(bool callParentBehavior, BehaviorService? behaviorService)
    {
        if (callParentBehavior && behaviorService == null)
            throw new ArgumentException("Calling the parent requires a behavior service.", nameof(behaviorService));
        if (callParentBehavior) _parent = behaviorService;
    }

    private Behavior? Parent => _parent?.GetNextBehavior(this);
    public virtual Cursor Cursor => Parent?.Cursor ?? Cursors.Default;
    public virtual bool DisableAllCommands => Parent?.DisableAllCommands ?? false;
    public virtual MenuCommand? FindCommand(CommandID commandId) => Parent?.FindCommand(commandId);
    public virtual void OnLoseCapture(Glyph? g, EventArgs e) => Parent?.OnLoseCapture(g, e);
    public virtual bool OnMouseDoubleClick(Glyph? g, MouseButtons button, Point mouseLoc) => Parent?.OnMouseDoubleClick(g, button, mouseLoc) ?? false;
    public virtual bool OnMouseDown(Glyph? g, MouseButtons button, Point mouseLoc) => Parent?.OnMouseDown(g, button, mouseLoc) ?? false;
    public virtual bool OnMouseEnter(Glyph? g) => Parent?.OnMouseEnter(g) ?? false;
    public virtual bool OnMouseHover(Glyph? g, Point mouseLoc) => Parent?.OnMouseHover(g, mouseLoc) ?? false;
    public virtual bool OnMouseLeave(Glyph? g) => Parent?.OnMouseLeave(g) ?? false;
    public virtual bool OnMouseMove(Glyph? g, MouseButtons button, Point mouseLoc) => Parent?.OnMouseMove(g, button, mouseLoc) ?? false;
    public virtual bool OnMouseUp(Glyph? g, MouseButtons button) => Parent?.OnMouseUp(g, button) ?? false;
    public virtual void OnDragDrop(Glyph? g, DragEventArgs e) => Parent?.OnDragDrop(g, e);
    public virtual void OnDragEnter(Glyph? g, DragEventArgs e) => Parent?.OnDragEnter(g, e);
    public virtual void OnDragLeave(Glyph? g, EventArgs e) => Parent?.OnDragLeave(g, e);
    public virtual void OnDragOver(Glyph? g, DragEventArgs e) => Parent?.OnDragOver(g, e);
    public virtual void OnGiveFeedback(Glyph? g, GiveFeedbackEventArgs e) => Parent?.OnGiveFeedback(g, e);
    public virtual void OnQueryContinueDrag(Glyph? g, QueryContinueDragEventArgs e) => Parent?.OnQueryContinueDrag(g, e);
}
