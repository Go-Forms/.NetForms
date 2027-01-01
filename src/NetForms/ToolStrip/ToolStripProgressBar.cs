using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class ToolStripProgressBar
{
    [Category("Behavior")]
    [Description("The time in milliseconds between marquee updates.")]
    [DefaultValue(100)]
    public int MarqueeAnimationSpeed { get => ProgressBar.MarqueeAnimationSpeed; set => ProgressBar.MarqueeAnimationSpeed = value; }

    [Category("Appearance")]
    [Description("Mirrors the progress bar in a right-to-left layout.")]
    [DefaultValue(false)]
    [Localizable(true)]
    public virtual bool RightToLeftLayout { get => ProgressBar.RightToLeftLayout; set => ProgressBar.RightToLeftLayout = value; }

    [Category("Property Changed")]
    [Description("Occurs when the RightToLeftLayout property changes.")]
    public event EventHandler? RightToLeftLayoutChanged;

    [Category("Key")]
    [Description("Occurs when a key is pressed while the control has focus.")]
    [Browsable(false)]
    public new event KeyEventHandler? KeyDown
    {
        add => base.KeyDown += value;
        remove => base.KeyDown -= value;
    }

    [Category("Key")]
    [Description("Occurs when the control receives a character.")]
    [Browsable(false)]
    public new event KeyPressEventHandler? KeyPress
    {
        add => base.KeyPress += value;
        remove => base.KeyPress -= value;
    }

    [Category("Key")]
    [Description("Occurs when a key is released while the control has focus.")]
    [Browsable(false)]
    public new event KeyEventHandler? KeyUp
    {
        add => base.KeyUp += value;
        remove => base.KeyUp -= value;
    }

    [Category("Focus")]
    [Description("Occurs after the control is validated.")]
    [Browsable(false)]
    public new event EventHandler? Validated
    {
        add => base.Validated += value;
        remove => base.Validated -= value;
    }

    [Category("Focus")]
    [Description("Occurs before the control is validated.")]
    [Browsable(false)]
    public new event CancelEventHandler? Validating
    {
        add => base.Validating += value;
        remove => base.Validating -= value;
    }

    protected virtual void OnRightToLeftLayoutChanged(EventArgs e) => RightToLeftLayoutChanged?.Invoke(this, e);

    protected override void OnSubscribeControlEvents(Control control)
    {
        base.OnSubscribeControlEvents(control);
        var child = (ProgressBar)control;
        child.RightToLeftLayoutChanged += HandleRightToLeftLayoutChanged;
    }

    protected override void OnUnsubscribeControlEvents(Control control)
    {
        base.OnUnsubscribeControlEvents(control);
        var child = (ProgressBar)control;
        child.RightToLeftLayoutChanged -= HandleRightToLeftLayoutChanged;
    }

    private void HandleRightToLeftLayoutChanged(object? sender, EventArgs e) => OnRightToLeftLayoutChanged(e);
}
