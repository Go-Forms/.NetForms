using System;
using System.ComponentModel;
using System.Drawing;
using NetForms.Platform;

namespace System.Windows.Forms;

public enum FormCornerPreference
{
    Default,
    DoNotRound,
    Round,
    RoundSmall
}

public enum ScreenCaptureMode
{
    Allow,
    HideContent,
    HideWindow
}

public partial class Form
{
    private WindowFrameAppearance _frame;
    private ScreenCaptureMode _captureMode;

    [Browsable(false)]
    public bool IsRestrictedWindow => false;

    [Category("Window Style")]
    [Description("Controls how the platform presents this window during screen capture.")]
    public ScreenCaptureMode FormScreenCaptureMode
    {
        get => _captureMode;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ScreenCaptureMode));
            if (_captureMode == value) return;
            if ((IsEmbedded && value != ScreenCaptureMode.Allow) ||
                (_window != null && !_window.TrySetCaptureMode((WindowCaptureMode)value)))
                throw CaptureModeNotSupported();
            _captureMode = value;
        }
    }

    internal bool ShouldSerializeFormScreenCaptureMode() => _captureMode != ScreenCaptureMode.Allow;

    private static PlatformNotSupportedException CaptureModeNotSupported() =>
        new("The requested capture mode is unavailable for this window on the current platform.");

    [Category("Window Style")]
    [Description("The preferred style for the corners of the window.")]
    [DefaultValue(FormCornerPreference.Default)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public FormCornerPreference FormCornerPreference
    {
        get => (FormCornerPreference)_frame.CornerPreference;
        set
        {
            if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (FormCornerPreference == value) return;
            _frame = _frame with { CornerPreference = (int)value };
            ApplyWindowAppearance();
            OnFormCornerPreferenceChanged(EventArgs.Empty);
        }
    }

    [Category("Appearance")]
    [Description("Occurs when the preferred window corner style changes.")]
    public event EventHandler? FormCornerPreferenceChanged;

    protected virtual void OnFormCornerPreferenceChanged(EventArgs e) => FormCornerPreferenceChanged?.Invoke(this, e);

    [Category("Window Style")]
    [Description("The color of the window border.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FormBorderColor
    {
        get => _frame.Border;
        set
        {
            if (_frame.Border == value) return;
            _frame = _frame with { Border = value };
            ApplyWindowAppearance();
            OnFormBorderColorChanged(EventArgs.Empty);
        }
    }

    [Category("Appearance")]
    [Description("Occurs when the window border color changes.")]
    public event EventHandler? FormBorderColorChanged;

    protected virtual void OnFormBorderColorChanged(EventArgs e) => FormBorderColorChanged?.Invoke(this, e);

    [Category("Window Style")]
    [Description("The color of the caption background.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FormCaptionBackColor
    {
        get => _frame.Caption;
        set
        {
            if (_frame.Caption == value) return;
            _frame = _frame with { Caption = value };
            ApplyWindowAppearance();
            OnFormCaptionBackColorChanged(EventArgs.Empty);
        }
    }

    [Category("Appearance")]
    [Description("Occurs when the caption background color changes.")]
    public event EventHandler? FormCaptionBackColorChanged;

    protected virtual void OnFormCaptionBackColorChanged(EventArgs e) => FormCaptionBackColorChanged?.Invoke(this, e);

    [Category("Window Style")]
    [Description("The color of the caption text.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FormCaptionTextColor
    {
        get => _frame.CaptionText;
        set
        {
            if (_frame.CaptionText == value) return;
            _frame = _frame with { CaptionText = value };
            ApplyWindowAppearance();
            OnFormCaptionTextColorChanged(EventArgs.Empty);
        }
    }

    [Category("Appearance")]
    [Description("Occurs when the caption text color changes.")]
    public event EventHandler? FormCaptionTextColorChanged;

    protected virtual void OnFormCaptionTextColorChanged(EventArgs e) => FormCaptionTextColorChanged?.Invoke(this, e);

    internal void RefreshColors()
    {
        ApplyWindowAppearance();
        OnSystemColorsChanged(EventArgs.Empty);
    }

    private bool _contextHelp;
    private MouseButtons _helpPress;

    private bool HasCaptionHelp => HelpButton && ControlBox && !MinimizeBox && !MaximizeBox &&
        FormBorderStyle != FormBorderStyle.None;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0112 && (m.WParam & 0xFFF0) == 0xF180 && HasCaptionHelp) // WM_SYSCOMMAND, SC_CONTEXTHELP
        {
            var e = new CancelEventArgs();
            OnHelpButtonClicked(e);
            if (!e.Cancel && !IsDisposed && HasCaptionHelp)
            {
                _contextHelp = true;
                UpdateCursor();
            }
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }

    private void LeaveContextHelp()
    {
        if (!_contextHelp) return;
        _contextHelp = false;
        UpdateCursor();
    }

    private void ApplyWindowIcon()
    {
        if (_window == null) return;
        if (_icon == null || !ShowIcon)
        {
            _window.SetIcon(null);
            return;
        }
        using var image = _icon.ToBitmap();
        using var stream = new System.IO.MemoryStream();
        image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        _window.SetIcon(stream.ToArray());
    }

    private void ApplyWindowAppearance()
    {
        if (!HasCaptionHelp) LeaveContextHelp();
        _window?.SetFrameAppearance(_frame with
        {
            Dark = Application.IsDarkModeEnabled,
            HideControlBox = !ControlBox,
            HideIcon = !ShowIcon,
            HelpButton = HasCaptionHelp,
            TransparencyKey = AllowTransparency && !IsMdiContainer ? TransparencyKey : Color.Empty
        });
        if (IsMdiChild) MdiParent?.MdiClientArea?.Invalidate();
        Invalidate();
    }
}
