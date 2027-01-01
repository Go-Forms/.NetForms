using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public interface IDropTarget
{
    void OnDragEnter(DragEventArgs e);
    void OnDragOver(DragEventArgs e);
    void OnDragLeave(EventArgs e);
    void OnDragDrop(DragEventArgs e);
}

public interface IWindowTarget
{
    void OnHandleChange(IntPtr newHandle);
    void OnMessage(ref Message m);
}

public partial class Control
{
    private object? _dataContext;
    private IWindowTarget? _windowTarget;

    [Category("Data")]
    [Browsable(false)]
    [Bindable(true)]
    public virtual object? DataContext
    {
        get => _dataContext ?? _parent?.DataContext;
        set
        {
            if (ReferenceEquals(value, DataContext)) return;
            _dataContext = value;
            OnDataContextChanged(EventArgs.Empty);
        }
    }

    internal bool ShouldSerializeDataContext() => _dataContext != null;

    [Category("Data")]
    [Description("Occurs when the data context changes.")]
    public event EventHandler? DataContextChanged;

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnDataContextChanged(EventArgs e)
    {
        DataContextChanged?.Invoke(this, e);
        if (_controls == null) return;
        foreach (var child in _controls.ToArray())
            if (child._parent == this) child.OnParentDataContextChanged(e);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentDataContextChanged(EventArgs e) => OnDataContextChanged(e);

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DefaultValue(typeof(Point), "0, 0")]
    public virtual Point AutoScrollOffset { get; set; }

    private static Padding NonNegative(Padding value) =>
        (value.Left | value.Top | value.Right | value.Bottom) >= 0 ? value :
        new Padding(Math.Max(0, value.Left), Math.Max(0, value.Top), Math.Max(0, value.Right), Math.Max(0, value.Bottom));

    // Managed forwarding is also used by Windows message-only handles and the form's native window.
    [Category("Behavior")]
    [Description("The target for window messages directed to this control.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IWindowTarget WindowTarget
    {
        get => _windowTarget ??= new ControlWindowTarget(this);
        set => _windowTarget = value;
    }

    private sealed class ControlWindowTarget(Control owner) : IWindowTarget
    {
        public void OnHandleChange(IntPtr newHandle) { }
        public void OnMessage(ref Message m) => owner.WndProc(ref m);
    }
}
