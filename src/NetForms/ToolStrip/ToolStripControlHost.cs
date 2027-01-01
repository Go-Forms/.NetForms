using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class ToolStripControlHost
{
    private bool _updatingBounds;
    private bool _updatingVisibility;
    private bool _disposingHost;
    private ContentAlignment _controlAlign = ContentAlignment.MiddleCenter;

    // WinForms reserves the Control overload on ToolStripTextBox and ToolStripComboBox.
    // Reject it before subscribing to any events on the caller's control.
    internal static Control RejectHostedControl(Control c) =>
        throw new NotSupportedException("Use ToolStripControlHost to host an existing control.");

    public void Focus() => Control.Focus();
    public override void ResetBackColor() => Control.ResetBackColor();
    public override void ResetForeColor() => Control.ResetForeColor();

    protected internal override bool ProcessCmdKey(ref Message m, Keys keyData) =>
        Control.PreProcessMessage(ref m) || base.ProcessCmdKey(ref m, keyData);

    protected internal override bool ProcessDialogKey(Keys keyData) => Control.ProcessDialogKeyInternal(keyData);

    protected internal override bool ProcessMnemonic(char charCode) => Control.ProcessMnemonic(charCode);

    protected override void OnParentChanged(ToolStrip? oldParent, ToolStrip? newParent)
    {
        if (newParent == null) Detach();
        else if (Control.Parent != newParent) newParent.Controls.Add(Control);
        base.OnParentChanged(oldParent, newParent);
    }

    protected internal override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!AutoSize) PositionControl();
    }

    protected internal override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        if (Parent != null) SetHostedVisibility(Available);
    }

    protected override void OnBoundsChanged()
    {
        base.OnBoundsChanged();
        PositionControl();
    }

    private void PositionControl()
    {
        if (_updatingBounds || Control.IsDisposed) return;
        _updatingBounds = true;
        try
        {
            var area = ContentRectangle;
            area.Offset(Bounds.Location);
            var proposed = area.Size;
            if (Control is TextBoxBase { AutoSize: true }) proposed.Height = Control.Height;
            Control.SetBoundsFromLayout(Align(area, proposed, ControlAlign));
            // A child can constrain its own dimensions, e.g. a single-line combo box.
            if (Control.Size != proposed)
                Control.SetBoundsFromLayout(Align(area, Control.Size, ControlAlign));
        }
        finally { _updatingBounds = false; }
    }

    protected virtual void OnHostedControlResize(EventArgs e)
    {
        if (_updatingBounds) return;
        Size = Control.Size;
    }

    protected override void SetVisibleCore(bool visible)
    {
        SetHostedVisibility(visible && (!IsOnOverflow || Parent is ToolStripDropDown));
        base.SetVisibleCore(visible);
    }

    internal void SetHostedVisibility(bool visible)
    {
        if (_updatingVisibility || Control.VisibleOwn == visible) return;
        _updatingVisibility = true;
        try { Control.Visible = visible; }
        finally { _updatingVisibility = false; }
    }

    private void HandleVisibleChanged(object? sender, EventArgs e)
    {
        if (!_updatingVisibility && (!IsOnOverflow || Parent is ToolStripDropDown))
            Available = Control.VisibleOwn;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            if (_disposingHost) return;
            _disposingHost = true;
            OnUnsubscribeControlEvents(Control);
            Detach();
            Control.Dispose();
        }
        base.Dispose(disposing);
    }

    [Browsable(false)]
    public virtual bool Focused => Control.Focused;

    [DefaultValue(ContentAlignment.MiddleCenter)]
    [Browsable(false)]
    public ContentAlignment ControlAlign
    {
        get => _controlAlign;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ContentAlignment));
            if (_controlAlign == value) return;
            _controlAlign = value;
            PositionControl();
        }
    }

    [Category("Focus")]
    [Description("Determines whether moving focus to this control triggers validation.")]
    [DefaultValue(true)]
    public bool CausesValidation { get => Control.CausesValidation; set => Control.CausesValidation = value; }

    [Category("Focus")]
    [Description("Occurs when focus enters the control.")]
    public event EventHandler? Enter;

    [Category("Focus")]
    [Description("Occurs when the control receives focus.")]
    [Browsable(false)]
    public event EventHandler? GotFocus;

    [Category("Focus")]
    [Description("Occurs when focus leaves the control.")]
    public event EventHandler? Leave;

    [Category("Focus")]
    [Description("Occurs when the control loses focus.")]
    [Browsable(false)]
    public event EventHandler? LostFocus;

    [Category("Key")]
    [Description("Occurs when a key is pressed while the control has focus.")]
    public event KeyEventHandler? KeyDown;

    [Category("Key")]
    [Description("Occurs when the control receives a character.")]
    public event KeyPressEventHandler? KeyPress;

    [Category("Key")]
    [Description("Occurs when a key is released while the control has focus.")]
    public event KeyEventHandler? KeyUp;

    [Category("Focus")]
    [Description("Occurs before the control is validated.")]
    public event CancelEventHandler? Validating;

    [Category("Focus")]
    [Description("Occurs after the control is validated.")]
    public event EventHandler? Validated;

    protected virtual void OnEnter(EventArgs e) => Enter?.Invoke(this, e);
    protected virtual void OnGotFocus(EventArgs e) => GotFocus?.Invoke(this, e);
    protected virtual void OnLeave(EventArgs e) => Leave?.Invoke(this, e);
    protected virtual void OnLostFocus(EventArgs e) => LostFocus?.Invoke(this, e);
    protected virtual void OnKeyDown(KeyEventArgs e) => KeyDown?.Invoke(this, e);
    protected virtual void OnKeyPress(KeyPressEventArgs e) => KeyPress?.Invoke(this, e);
    protected virtual void OnKeyUp(KeyEventArgs e) => KeyUp?.Invoke(this, e);
    protected virtual void OnValidating(CancelEventArgs e) => Validating?.Invoke(this, e);
    protected virtual void OnValidated(EventArgs e) => Validated?.Invoke(this, e);

    protected virtual void OnSubscribeControlEvents(Control control)
    {
        control.Enter += HandleEnter;
        control.GotFocus += HandleGotFocus;
        control.Leave += HandleLeave;
        control.LostFocus += HandleLostFocus;
        control.KeyDown += HandleKeyDown;
        control.KeyPress += HandleKeyPress;
        control.KeyUp += HandleKeyUp;
        control.Validating += HandleValidating;
        control.Validated += HandleValidated;
        control.TextChanged += HandleTextChanged;
        control.EnabledChanged += HandleEnabledChanged;
        control.BackColorChanged += HandleBackColorChanged;
        control.ForeColorChanged += HandleForeColorChanged;
        control.FontChanged += HandleFontChanged;
        control.RightToLeftChanged += HandleRightToLeftChanged;
        control.Resize += HandleResize;
        control.Click += HandleClick;
        control.DoubleClick += HandleDoubleClick;
        control.MouseEnter += HandleMouseEnter;
        control.MouseLeave += HandleMouseLeave;
        control.MouseHover += HandleMouseHover;
        control.MouseMove += HandleMouseMove;
        control.MouseDown += HandleMouseDown;
        control.MouseUp += HandleMouseUp;
        control.VisibleChanged += HandleVisibleChanged;
    }

    protected virtual void OnUnsubscribeControlEvents(Control control)
    {
        control.Enter -= HandleEnter;
        control.GotFocus -= HandleGotFocus;
        control.Leave -= HandleLeave;
        control.LostFocus -= HandleLostFocus;
        control.KeyDown -= HandleKeyDown;
        control.KeyPress -= HandleKeyPress;
        control.KeyUp -= HandleKeyUp;
        control.Validating -= HandleValidating;
        control.Validated -= HandleValidated;
        control.TextChanged -= HandleTextChanged;
        control.EnabledChanged -= HandleEnabledChanged;
        control.BackColorChanged -= HandleBackColorChanged;
        control.ForeColorChanged -= HandleForeColorChanged;
        control.FontChanged -= HandleFontChanged;
        control.RightToLeftChanged -= HandleRightToLeftChanged;
        control.Resize -= HandleResize;
        control.Click -= HandleClick;
        control.DoubleClick -= HandleDoubleClick;
        control.MouseEnter -= HandleMouseEnter;
        control.MouseLeave -= HandleMouseLeave;
        control.MouseHover -= HandleMouseHover;
        control.MouseMove -= HandleMouseMove;
        control.MouseDown -= HandleMouseDown;
        control.MouseUp -= HandleMouseUp;
        control.VisibleChanged -= HandleVisibleChanged;
    }

    private void HandleEnter(object? sender, EventArgs e) => OnEnter(e);
    private void HandleGotFocus(object? sender, EventArgs e) => OnGotFocus(e);
    private void HandleLeave(object? sender, EventArgs e) => OnLeave(e);
    private void HandleLostFocus(object? sender, EventArgs e) => OnLostFocus(e);
    private void HandleKeyDown(object? sender, KeyEventArgs e) => OnKeyDown(e);
    private void HandleKeyPress(object? sender, KeyPressEventArgs e) => OnKeyPress(e);
    private void HandleKeyUp(object? sender, KeyEventArgs e) => OnKeyUp(e);
    private void HandleValidating(object? sender, CancelEventArgs e) => OnValidating(e);
    private void HandleValidated(object? sender, EventArgs e) => OnValidated(e);
    private void HandleTextChanged(object? sender, EventArgs e) => OnTextChanged(e);
    private void HandleEnabledChanged(object? sender, EventArgs e) => OnEnabledChanged(e);
    private void HandleBackColorChanged(object? sender, EventArgs e) => OnBackColorChanged(e);
    private void HandleForeColorChanged(object? sender, EventArgs e) => OnForeColorChanged(e);
    private void HandleFontChanged(object? sender, EventArgs e) => OnFontChanged(e);
    private void HandleRightToLeftChanged(object? sender, EventArgs e) => OnRightToLeftChanged(e);
    private void HandleResize(object? sender, EventArgs e) => OnHostedControlResize(e);
    private void HandleClick(object? sender, EventArgs e) => HandleClick(e);
    private void HandleDoubleClick(object? sender, EventArgs e) => OnDoubleClick(e);
    private void HandleMouseEnter(object? sender, EventArgs e) => OnMouseEnter(e);
    private void HandleMouseLeave(object? sender, EventArgs e) => OnMouseLeave(e);
    private void HandleMouseHover(object? sender, EventArgs e) => OnMouseHover(e);
    private void HandleMouseMove(object? sender, MouseEventArgs e) => OnMouseMove(e);
    private void HandleMouseDown(object? sender, MouseEventArgs e) => OnMouseDown(e);
    private void HandleMouseUp(object? sender, MouseEventArgs e) => OnMouseUp(e);
}
