using System.ComponentModel;
using System;
using System.Drawing;

namespace System.Windows.Forms;

[DefaultEvent("CheckedChanged")]
[DefaultProperty("Checked")]
public partial class RadioButton : ButtonBase
{
    private const int CircleSize = 13;

    private bool _checked;
    private bool _autoCheck = true;
    private ContentAlignment _checkAlign = ContentAlignment.MiddleLeft;
    private Appearance _appearance = Appearance.Normal;

    public RadioButton()
    {
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
        TextAlign = ContentAlignment.MiddleLeft;
        TabStop = false;
    }

    protected override Size DefaultSize => new Size(104, 24);

    [Description("Occurs whenever the 'checked' property changes value.")]
    public event EventHandler? CheckedChanged;

    [Category("Property Changed")]
    [Description("Event raised when the value of the Appearance property is changed on RadioButton.")]
    public event EventHandler? AppearanceChanged;

    [Category("Appearance")]
    [Description("Indicates whether the radio button is checked or not.")]
    [DefaultValue(false)]
    [Bindable(true)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            TabStop = value;
            Invalidate();
            if (value && _autoCheck) UncheckSiblings();
            OnCheckedChanged(EventArgs.Empty);
            AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        }
    }

    [Category("Behavior")]
    [Description("Causes the radio button to automatically change state when clicked.")]
    [DefaultValue(true)]
    public bool AutoCheck
    {
        get => _autoCheck;
        set => _autoCheck = value;
    }

    [Category("Appearance")]
    [Description("Determines the location of the check box inside the control.")]
    [DefaultValue(typeof(ContentAlignment), "MiddleLeft")]
    [Localizable(true)]
    public ContentAlignment CheckAlign
    {
        get => _checkAlign;
        set
        {
            if (_checkAlign == value) return;
            _checkAlign = value;
            AdjustSizeToPreferred();
            Invalidate();
        }
    }

    [Category("Appearance")]
    [Description("Controls whether the RadioButton appears as normal or as a Windows PushButton.")]
    [DefaultValue(Appearance.Normal)]
    [Localizable(true)]
    public Appearance Appearance
    {
        get => _appearance;
        set
        {
            if (_appearance == value) return;
            _appearance = value;
            AdjustSizeToPreferred();
            OnAppearanceChanged(EventArgs.Empty);
            Invalidate();
        }
    }

    protected virtual void OnCheckedChanged(EventArgs e) => CheckedChanged?.Invoke(this, e);
    protected virtual void OnAppearanceChanged(EventArgs e) => AppearanceChanged?.Invoke(this, e);

    /// <summary>Radio buttons in the same container form a group: checking one unchecks the others.</summary>
    private void UncheckSiblings()
    {
        var parent = Parent;
        if (parent == null) return;
        foreach (Control sibling in parent.Controls)
        {
            if (sibling != this && sibling is RadioButton rb && rb._autoCheck && rb._checked)
            {
                rb.Checked = false;
            }
        }
    }

    public void PerformClick()
    {
        if (CanSelect) OnClick(EventArgs.Empty);
    }

    protected override void OnClick(EventArgs e)
    {
        if (_autoCheck) Checked = true;
        base.OnClick(e);
    }

    protected override void OnEnter(EventArgs e)
    {
        // Keyboard navigation onto a radio button checks it, as in WinForms.
        if (_autoCheck && !_checked && FindForm()?.KeyboardFocusCuesShown == true) Checked = true;
        base.OnEnter(e);
    }

    public override Size GetPreferredSize(Size proposedSize) => _appearance == Appearance.Button
        ? base.GetPreferredSize(proposedSize)
        : MeasureCheck(proposedSize, _checkAlign, radio: true);

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        var pad = Padding;
        var client = new Rectangle(pad.Left, pad.Top, Math.Max(0, Width - pad.Horizontal), Math.Max(0, Height - pad.Vertical));
        bool enabled = Enabled;
        bool pressed = enabled && IsPressedVisual;
        bool hot = enabled && MouseIsOver;

        if (_appearance == Appearance.Button)
        {
            var rect = ClientRectangle;
            bool down = _checked || pressed;
            Color face = !enabled ? Theme.ButtonFaceDisabled : down ? Theme.ButtonFacePressed : hot ? Theme.ButtonFaceHot : Theme.ButtonFace;
            Color border = !enabled ? Theme.ButtonBorderDisabled : down || hot ? Theme.ButtonBorderHot : Theme.ButtonBorder;
            using (var b = new SolidBrush(face)) g.FillRectangle(b, rect);
            using (var p = new Pen(border)) g.DrawRectangle(p, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
            CompatibleText.Draw(g, Text, Font, DrawButtonImage(g, rect, face), enabled ? ForeColor : Theme.DisabledText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, UseCompatibleTextRendering);
            base.OnPaint(pevent);
            return;
        }

        var alignment = RtlTranslateContent(_checkAlign);
        var circle = Align(client, new Size(CircleSize, CircleSize), alignment);

        Color fill = !enabled ? Theme.ButtonFaceDisabled : pressed ? Theme.CheckFillPressed : hot ? Theme.ButtonFaceHot : Theme.CheckFill;
        Color borderColor = !enabled ? Theme.ButtonBorderDisabled : hot || pressed ? Theme.CheckBorderHot : FlatStyle == FlatStyle.Flat ? ForeColor : Theme.CheckBorder;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(fill)) g.FillEllipse(b, circle);
        using (var p = new Pen(borderColor)) g.DrawEllipse(p, circle.X, circle.Y, circle.Width - 1, circle.Height - 1);
        if (_checked)
        {
            using var dot = new SolidBrush(enabled ? Theme.CheckMark : Theme.DisabledText);
            g.FillEllipse(dot, circle.X + 4, circle.Y + 4, circle.Width - 8, circle.Height - 8);
        }
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;

        var textRect = DrawButtonImage(g, CheckContentRectangle(client, circle, alignment), BackColor);
        CompatibleText.Draw(g, Text, Font, textRect, enabled ? ForeColor : Theme.DisabledText, CreateTextFormatFlags() | TextFormatFlags.NoPadding, UseCompatibleTextRendering);

        if (Focused && ShowFocusCues && !string.IsNullOrEmpty(Text))
        {
            var textSize = MeasureFocusText(textRect.Size);
            var focus = new Rectangle(textRect.X - 1, textRect.Y + (textRect.Height - textSize.Height) / 2 - 1, Math.Min(textRect.Width, textSize.Width) + 2, textSize.Height + 2);
            ControlPaint.DrawFocusRectangle(g, focus, ForeColor, BackColor);
        }
        base.OnPaint(pevent);
    }

    public override string ToString() => base.ToString() + ", Checked: " + _checked;

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Behavior")]
    [DefaultValue(false)]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }

    [Category("Appearance")]
    [DefaultValue(typeof(ContentAlignment), "MiddleLeft")]
    [Localizable(true)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override ContentAlignment TextAlign { get => base.TextAlign; set => base.TextAlign = value; }

    [Category("Action")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? DoubleClick
    {
        add => base.DoubleClick += value;
        remove => base.DoubleClick -= value;
    }

    [Category("Action")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event MouseEventHandler? MouseDoubleClick
    {
        add => base.MouseDoubleClick += value;
        remove => base.MouseDoubleClick -= value;
    }
}
