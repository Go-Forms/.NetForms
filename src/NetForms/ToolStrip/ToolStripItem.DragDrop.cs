using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public abstract partial class ToolStripItem : IDropTarget
{
    [Category("Drag Drop")]
    [Description("Allows the user to drop data on this item.")]
    [Browsable(false)]
    [DefaultValue(false)]
    public virtual bool AllowDrop { get; set; }

    [Category("Drag Drop")]
    [Description("Occurs when a drag enters the item.")]
    [Browsable(false)]
    public event DragEventHandler? DragEnter;

    [Category("Drag Drop")]
    [Description("Occurs when a drag moves over the item.")]
    [Browsable(false)]
    public event DragEventHandler? DragOver;

    [Category("Drag Drop")]
    [Description("Occurs when a drag leaves the item.")]
    [Browsable(false)]
    public event EventHandler? DragLeave;

    [Category("Drag Drop")]
    [Description("Occurs when the user drops data on the item.")]
    [Browsable(false)]
    public event DragEventHandler? DragDrop;

    [Category("Drag Drop")]
    [Description("Occurs when the drag source can update its feedback.")]
    [Browsable(false)]
    public event GiveFeedbackEventHandler? GiveFeedback;

    [Category("Drag Drop")]
    [Description("Allows the source to continue, cancel or complete a drag.")]
    [Browsable(false)]
    public event QueryContinueDragEventHandler? QueryContinueDrag;

    protected virtual void OnDragEnter(DragEventArgs dragEvent) => DragEnter?.Invoke(this, dragEvent);
    protected virtual void OnDragOver(DragEventArgs dragEvent) => DragOver?.Invoke(this, dragEvent);
    protected virtual void OnDragLeave(EventArgs e) => DragLeave?.Invoke(this, e);
    protected virtual void OnDragDrop(DragEventArgs dragEvent) => DragDrop?.Invoke(this, dragEvent);
    protected virtual void OnGiveFeedback(GiveFeedbackEventArgs giveFeedbackEvent) => GiveFeedback?.Invoke(this, giveFeedbackEvent);
    protected virtual void OnQueryContinueDrag(QueryContinueDragEventArgs queryContinueDragEvent)
        => QueryContinueDrag?.Invoke(this, queryContinueDragEvent);

    void IDropTarget.OnDragEnter(DragEventArgs drgEvent) => OnDragEnter(drgEvent);
    void IDropTarget.OnDragOver(DragEventArgs drgEvent) => OnDragOver(drgEvent);
    void IDropTarget.OnDragLeave(EventArgs e) => OnDragLeave(e);
    void IDropTarget.OnDragDrop(DragEventArgs drgEvent) => OnDragDrop(drgEvent);

    internal void RaiseGiveFeedback(GiveFeedbackEventArgs e) => OnGiveFeedback(e);
    internal void RaiseQueryContinueDrag(QueryContinueDragEventArgs e) => OnQueryContinueDrag(e);

    public DragDropEffects DoDragDrop(object data, DragDropEffects allowedEffects) => Parent == null
        ? DragDropEffects.None : DragDropManager.DoDragDrop(Parent, data, allowedEffects, this);

    public DragDropEffects DoDragDrop(object data, DragDropEffects allowedEffects, Bitmap? dragImage, Point cursorOffset,
        bool useDefaultDragImage) => DoDragDrop(data, allowedEffects);
}
