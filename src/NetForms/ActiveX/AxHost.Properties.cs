using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public abstract partial class AxHost
{
    [Browsable(false)]
    public override Color BackColor { get => base.BackColor; set => base.BackColor = value; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Image? BackgroundImage { get => base.BackgroundImage; set => base.BackgroundImage = value; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override ImageLayout BackgroundImageLayout { get => base.BackgroundImageLayout; set => base.BackgroundImageLayout = value; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new ImeMode ImeMode { get => base.ImeMode; set => base.ImeMode = value; }

    [Browsable(false)]
    public override Cursor Cursor { get => base.Cursor; set => base.Cursor = value; }

    [Browsable(false)]
    public new virtual bool Enabled { get => base.Enabled; set => base.Enabled = value; }

    [Browsable(false)]
    public override Font Font { get => base.Font; set => base.Font = value; }

    [Browsable(false)]
    public override Color ForeColor { get => base.ForeColor; set => base.ForeColor = value; }

    [Browsable(false)]
    [Localizable(true)]
    public new virtual bool RightToLeft
    {
        get => base.RightToLeft == Forms.RightToLeft.Yes;
        set => base.RightToLeft = value ? Forms.RightToLeft.Yes : Forms.RightToLeft.No;
    }

    [Browsable(false)]
    public override string Text { get => base.Text; set => base.Text = value; }

    // The ActiveX wrapper declares its own events. The original Control events are
    // still available through a Control reference for forwarding from a COM sink.
    private static NotSupportedException UnsupportedEvent(string name) =>
        new($"The '{name}' event is not supported by this ActiveX control.");

    [Browsable(false)]
    public new event EventHandler? MouseClick { add => throw UnsupportedEvent(nameof(MouseClick)); remove { } }

    [Browsable(false)]
    public new event EventHandler? MouseDoubleClick { add => throw UnsupportedEvent(nameof(MouseDoubleClick)); remove { } }

    [Browsable(false)]
    public new event EventHandler? BackColorChanged { add => throw UnsupportedEvent(nameof(BackColorChanged)); remove { } }

    [Browsable(false)]
    public new event EventHandler? BackgroundImageChanged { add => throw UnsupportedEvent(nameof(BackgroundImageChanged)); remove { } }

    [Browsable(false)]
    public new event EventHandler? BackgroundImageLayoutChanged { add => throw UnsupportedEvent(nameof(BackgroundImageLayoutChanged)); remove { } }

    [Browsable(false)]
    public new event EventHandler? BindingContextChanged { add => throw UnsupportedEvent(nameof(BindingContextChanged)); remove { } }

    [Browsable(false)]
    public new event EventHandler? CursorChanged { add => throw UnsupportedEvent(nameof(CursorChanged)); remove { } }

    [Browsable(false)]
    public new event EventHandler? EnabledChanged { add => throw UnsupportedEvent(nameof(EnabledChanged)); remove { } }

    [Browsable(false)]
    public new event EventHandler? FontChanged { add => throw UnsupportedEvent(nameof(FontChanged)); remove { } }

    [Browsable(false)]
    public new event EventHandler? ForeColorChanged { add => throw UnsupportedEvent(nameof(ForeColorChanged)); remove { } }

    [Browsable(false)]
    public new event EventHandler? RightToLeftChanged { add => throw UnsupportedEvent(nameof(RightToLeftChanged)); remove { } }

    [Browsable(false)]
    public new event EventHandler? TextChanged { add => throw UnsupportedEvent(nameof(TextChanged)); remove { } }

    [Browsable(false)]
    public new event EventHandler? Click { add => throw UnsupportedEvent(nameof(Click)); remove { } }

    [Browsable(false)]
    public new event DragEventHandler? DragDrop { add => throw UnsupportedEvent(nameof(DragDrop)); remove { } }

    [Browsable(false)]
    public new event DragEventHandler? DragEnter { add => throw UnsupportedEvent(nameof(DragEnter)); remove { } }

    [Browsable(false)]
    public new event DragEventHandler? DragOver { add => throw UnsupportedEvent(nameof(DragOver)); remove { } }

    [Browsable(false)]
    public new event EventHandler? DragLeave { add => throw UnsupportedEvent(nameof(DragLeave)); remove { } }

    [Browsable(false)]
    public new event GiveFeedbackEventHandler? GiveFeedback { add => throw UnsupportedEvent(nameof(GiveFeedback)); remove { } }

    [Browsable(false)]
    public new event HelpEventHandler? HelpRequested { add => throw UnsupportedEvent(nameof(HelpRequested)); remove { } }

    [Browsable(false)]
    public new event PaintEventHandler? Paint { add => throw UnsupportedEvent(nameof(Paint)); remove { } }

    [Browsable(false)]
    public new event QueryContinueDragEventHandler? QueryContinueDrag { add => throw UnsupportedEvent(nameof(QueryContinueDrag)); remove { } }

    [Browsable(false)]
    public new event QueryAccessibilityHelpEventHandler? QueryAccessibilityHelp { add => throw UnsupportedEvent(nameof(QueryAccessibilityHelp)); remove { } }

    [Browsable(false)]
    public new event EventHandler? DoubleClick { add => throw UnsupportedEvent(nameof(DoubleClick)); remove { } }

    [Browsable(false)]
    public new event EventHandler? ImeModeChanged { add => throw UnsupportedEvent(nameof(ImeModeChanged)); remove { } }

    [Browsable(false)]
    public new event KeyEventHandler? KeyDown { add => throw UnsupportedEvent(nameof(KeyDown)); remove { } }

    [Browsable(false)]
    public new event KeyPressEventHandler? KeyPress { add => throw UnsupportedEvent(nameof(KeyPress)); remove { } }

    [Browsable(false)]
    public new event KeyEventHandler? KeyUp { add => throw UnsupportedEvent(nameof(KeyUp)); remove { } }

    [Browsable(false)]
    public new event LayoutEventHandler? Layout { add => throw UnsupportedEvent(nameof(Layout)); remove { } }

    [Browsable(false)]
    public new event MouseEventHandler? MouseDown { add => throw UnsupportedEvent(nameof(MouseDown)); remove { } }

    [Browsable(false)]
    public new event EventHandler? MouseEnter { add => throw UnsupportedEvent(nameof(MouseEnter)); remove { } }

    [Browsable(false)]
    public new event EventHandler? MouseLeave { add => throw UnsupportedEvent(nameof(MouseLeave)); remove { } }

    [Browsable(false)]
    public new event EventHandler? MouseHover { add => throw UnsupportedEvent(nameof(MouseHover)); remove { } }

    [Browsable(false)]
    public new event MouseEventHandler? MouseMove { add => throw UnsupportedEvent(nameof(MouseMove)); remove { } }

    [Browsable(false)]
    public new event MouseEventHandler? MouseUp { add => throw UnsupportedEvent(nameof(MouseUp)); remove { } }

    [Browsable(false)]
    public new event MouseEventHandler? MouseWheel { add => throw UnsupportedEvent(nameof(MouseWheel)); remove { } }

    [Browsable(false)]
    public new event UICuesEventHandler? ChangeUICues { add => throw UnsupportedEvent(nameof(ChangeUICues)); remove { } }

    [Browsable(false)]
    public new event EventHandler? StyleChanged { add => throw UnsupportedEvent(nameof(StyleChanged)); remove { } }

    private MouseEventArgs Twips(short button, float x, float y) =>
        Pixels(button, (int)(x * DeviceDpi / 1440f), (int)(y * DeviceDpi / 1440f));

    private static MouseEventArgs Pixels(short button, int x, int y) =>
        new((MouseButtons)((button & 31) << 20), 1, x, y, 0);

    protected void RaiseOnMouseDown(object o1, object o2, object o3, object o4) =>
        RaiseOnMouseDown(((short[])o1)[0], ((short[])o2)[0], ((float[])o3)[0], ((float[])o4)[0]);

    protected void RaiseOnMouseDown(short button, short shift, float x, float y) => OnMouseDown(Twips(button, x, y));
    protected void RaiseOnMouseDown(short button, short shift, int x, int y) => OnMouseDown(Pixels(button, x, y));

    protected void RaiseOnMouseMove(object o1, object o2, object o3, object o4) =>
        RaiseOnMouseMove(((short[])o1)[0], ((short[])o2)[0], ((float[])o3)[0], ((float[])o4)[0]);

    protected void RaiseOnMouseMove(short button, short shift, float x, float y) => OnMouseMove(Twips(button, x, y));
    protected void RaiseOnMouseMove(short button, short shift, int x, int y) => OnMouseMove(Pixels(button, x, y));

    protected void RaiseOnMouseUp(object o1, object o2, object o3, object o4) =>
        RaiseOnMouseUp(((short[])o1)[0], ((short[])o2)[0], ((float[])o3)[0], ((float[])o4)[0]);

    protected void RaiseOnMouseUp(short button, short shift, float x, float y) => OnMouseUp(Twips(button, x, y));
    protected void RaiseOnMouseUp(short button, short shift, int x, int y) => OnMouseUp(Pixels(button, x, y));
}
