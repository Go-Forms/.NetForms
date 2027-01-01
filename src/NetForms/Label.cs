using System.ComponentModel;
using System;
using System.Drawing;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

public class Label : Control, IAutomationLiveRegion
{
    protected override ImeMode DefaultImeMode => ImeMode.Disable;

    // Members WinForms hides from the designer on this control (Browsable(false)); checked against the real
    // WinForms by AttributeDiffTests.

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Image? BackgroundImage
    {
        get => base.BackgroundImage;
        set => base.BackgroundImage = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override ImageLayout BackgroundImageLayout
    {
        get => base.BackgroundImageLayout;
        set => base.BackgroundImageLayout = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageChanged
    {
        add => base.BackgroundImageChanged += value;
        remove => base.BackgroundImageChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageLayoutChanged
    {
        add => base.BackgroundImageLayoutChanged += value;
        remove => base.BackgroundImageLayoutChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? ImeModeChanged
    {
        add => base.ImeModeChanged += value;
        remove => base.ImeModeChanged -= value;
    }

    private ContentAlignment _textAlign = ContentAlignment.TopLeft;
    private BorderStyle _borderStyle = BorderStyle.None;
    private FlatStyle _flatStyle = FlatStyle.Standard;
    private bool _autoEllipsis;
    private bool _useMnemonic = true;
    private Image? _image;
    private ImageList? _imageList;
    private int _imageIndex = -1;
    private string _imageKey = string.Empty;
    private ContentAlignment _imageAlign = ContentAlignment.MiddleCenter;

    public Label()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer, true);
        SetStyle(ControlStyles.FixedHeight | ControlStyles.Selectable, false);
        SetStyle(ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    protected override Size DefaultSize => new Size(100, 23);

    internal override bool SizedByParentLayout => Parent == null;

    protected override Padding DefaultMargin => new Padding(3, 0, 3, 0);

    [Category("Layout")]
    [Description("Enables automatic resizing based on font size. Note that this is only valid for label controls that do not wrap text.")]
    [DefaultValue(false)]
    [Localizable(true)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool AutoSize
    {
        get => base.AutoSize;
        set => base.AutoSize = value;
    }

    [Category("Appearance")]
    [Description("Determines the position of the text within the label.")]
    [DefaultValue(typeof(ContentAlignment), "TopLeft")]
    [Localizable(true)]
    public virtual ContentAlignment TextAlign
    {
        get => _textAlign;
        set
        {
            if (_textAlign == value) return;
            _textAlign = value;
            OnTextAlignChanged(EventArgs.Empty);
            Invalidate();
        }
    }

    [Category("Appearance")]
    [Description("Determines if the label has a visible border.")]
    [DefaultValue(BorderStyle.None)]
    public virtual BorderStyle BorderStyle
    {
        get => _borderStyle;
        set
        {
            if (_borderStyle == value) return;
            _borderStyle = value;
            AdjustSizeToPreferred();
            Invalidate();
        }
    }

    [Category("Appearance")]
    [Description("Determines the appearance of the control when a user moves the mouse over the control and clicks.")]
    [DefaultValue(FlatStyle.Standard)]
    public FlatStyle FlatStyle
    {
        get => _flatStyle;
        set { _flatStyle = value; Invalidate(); }
    }

    [Category("Behavior")]
    [Description("Enables the automatic handling of text that extends beyond the width of the label control.")]
    [DefaultValue(false)]
    public bool AutoEllipsis
    {
        get => _autoEllipsis;
        set { _autoEllipsis = value; Invalidate(); }
    }

    [Category("Appearance")]
    [Description("If true, the first character preceded by an ampersand (&&) will be used as the label's mnemonic key.")]
    [DefaultValue(true)]
    public bool UseMnemonic
    {
        get => _useMnemonic;
        set
        {
            if (_useMnemonic == value) return;
            _useMnemonic = value;
            if (AutoSize && Parent != null) AdjustSizeToPreferred();
            Invalidate();
        }
    }

    [Category("Behavior")]
    [Description("Specifies whether text rendering should be compatible with previous releases of Windows Forms.")]
    [DefaultValue(false)]
    public bool UseCompatibleTextRendering
    {
        get => CompatibleRendering;
        set => CompatibleRendering = value;
    }

    [Category("Appearance")]
    [Description("The image that will be displayed on the control.")]
    [Localizable(true)]
    public Image? Image
    {
        get
        {
            if (_imageList == null || _image != null) return _image;
            return _imageKey.Length > 0 ? _imageList.Images[_imageKey] : _imageList.Images.GetImage(ImageIndex);
        }
        set
        {
            if (_image == value) return;
            if (value != null)
            {
                SetImageList(null);
                _imageIndex = -1;
                _imageKey = string.Empty;
            }
            _image = value;
            Invalidate();
        }
    }

    [Category("Appearance")]
    [Description("The list containing the image displayed on the label.")]
    [DefaultValue(null)]
    [RefreshProperties(RefreshProperties.Repaint)]
    public ImageList? ImageList
    {
        get => _imageList;
        set
        {
            if (_imageList == value) return;
            if (value != null) _image = null;
            SetImageList(value);
            Invalidate();
        }
    }

    private void SetImageList(ImageList? value)
    {
        if (_imageList != null)
        {
            _imageList.Disposed -= ImageListDisposed;
            _imageList.RecreateHandle -= ImageListChanged;
        }
        _imageList = value;
        if (value != null)
        {
            value.Disposed += ImageListDisposed;
            value.RecreateHandle += ImageListChanged;
        }
    }

    private void ImageListDisposed(object? sender, EventArgs e) => ImageList = null;
    private void ImageListChanged(object? sender, EventArgs e) => Invalidate();

    [Category("Appearance")]
    [Description("The index of the image in the image list.")]
    [Localizable(true)]
    [DefaultValue(-1)]
    [TypeConverter(typeof(ImageIndexConverter))]
    [RefreshProperties(RefreshProperties.Repaint)]
    public int ImageIndex
    {
        get => _imageList == null ? _imageIndex : Math.Min(_imageIndex, _imageList.Images.Count - 1);
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
            if (value >= 0) _image = null;
            _imageIndex = value;
            _imageKey = string.Empty;
            Invalidate();
        }
    }

    [Category("Appearance")]
    [Description("The key of the image in the image list.")]
    [Localizable(true)]
    [DefaultValue("")]
    [TypeConverter(typeof(ImageKeyConverter))]
    [RefreshProperties(RefreshProperties.Repaint)]
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public string ImageKey
    {
        get => _imageKey;
        set
        {
            _imageKey = value ?? string.Empty;
            if (_imageKey.Length != 0) _image = null;
            _imageIndex = -1;
            Invalidate();
        }
    }

    [Category("Appearance")]
    [Description("The alignment of the image within the label.")]
    [Localizable(true)]
    [DefaultValue(ContentAlignment.MiddleCenter)]
    public ContentAlignment ImageAlign
    {
        get => _imageAlign;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ContentAlignment));
            if (_imageAlign == value) return;
            _imageAlign = value;
            Invalidate();
        }
    }

    [Category("Accessibility")]
    [Description("How the label announces text changes to accessibility clients.")]
    [DefaultValue(AutomationLiveSetting.Off)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public AutomationLiveSetting LiveSetting { get; set; }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (LiveSetting != AutomationLiveSetting.Off && IsHandleCreated)
            AccessibilityObject.RaiseLiveRegionChanged();
    }

    [Category("Layout")]
    [Description("The height required to display the label text.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual int PreferredHeight => GetPreferredSize(Size.Empty).Height;

    [Category("Layout")]
    [Description("The width required to display the label text.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual int PreferredWidth => GetPreferredSize(Size.Empty).Width;

    [Obsolete("Use BackColor instead.")]
    protected virtual bool RenderTransparent
    {
        get => BackColor.A < 255;
        set => BackColor = value ? Color.Transparent : Color.Empty;
    }

    [Category("Property Changed")]
    [Description("Event raised when the value of the TextAlign property is changed on Label.")]
    public event EventHandler? TextAlignChanged;

    protected virtual void OnTextAlignChanged(EventArgs e) => TextAlignChanged?.Invoke(this, e);

    private int BorderSize => _borderStyle == BorderStyle.None ? 0 : 1;

    internal TextFormatFlags CreateTextFormatFlags()
    {
        var flags = TextFormatFlags.WordBreak;
        switch (RtlTranslateContent(_textAlign))
        {
            case ContentAlignment.TopCenter:
            case ContentAlignment.MiddleCenter:
            case ContentAlignment.BottomCenter:
                flags |= TextFormatFlags.HorizontalCenter;
                break;
            case ContentAlignment.TopRight:
            case ContentAlignment.MiddleRight:
            case ContentAlignment.BottomRight:
                flags |= TextFormatFlags.Right;
                break;
        }
        switch (_textAlign)
        {
            case ContentAlignment.MiddleLeft:
            case ContentAlignment.MiddleCenter:
            case ContentAlignment.MiddleRight:
                flags |= TextFormatFlags.VerticalCenter;
                break;
            case ContentAlignment.BottomLeft:
            case ContentAlignment.BottomCenter:
            case ContentAlignment.BottomRight:
                flags |= TextFormatFlags.Bottom;
                break;
        }
        if (!_useMnemonic) flags |= TextFormatFlags.NoPrefix;
        else if (!ShowKeyboardCues) flags |= TextFormatFlags.HidePrefix;
        if (_autoEllipsis) flags |= TextFormatFlags.EndEllipsis;
        return flags;
    }

    internal bool ShouldSerializeImage() => _image != null;

    protected Rectangle CalcImageRenderBounds(Image image, Rectangle r, ContentAlignment align)
    {
        ArgumentNullException.ThrowIfNull(image);
        // WinForms reserves two pixels on the leading edges and four on the trailing ones.
        var x = align switch
        {
            ContentAlignment.TopLeft or ContentAlignment.MiddleLeft or ContentAlignment.BottomLeft => r.Left + 2,
            ContentAlignment.TopRight or ContentAlignment.MiddleRight or ContentAlignment.BottomRight => r.Right - image.Width - 4,
            _ => r.Left + (r.Width - image.Width) / 2,
        };
        var y = align switch
        {
            ContentAlignment.TopLeft or ContentAlignment.TopCenter or ContentAlignment.TopRight => r.Top + 2,
            ContentAlignment.BottomLeft or ContentAlignment.BottomCenter or ContentAlignment.BottomRight => r.Bottom - image.Height - 4,
            _ => r.Top + (r.Height - image.Height) / 2,
        };
        return new Rectangle(x, y, image.Width, image.Height);
    }

    protected void DrawImage(Graphics g, Image image, Rectangle r, ContentAlignment align)
    {
        ArgumentNullException.ThrowIfNull(g);
        var bounds = CalcImageRenderBounds(image, r, align);
        if (Enabled) g.DrawImage(image, bounds);
        else ControlPaint.DrawImageDisabled(g, image, bounds.X, bounds.Y, BackColor);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) SetImageList(null);
        base.Dispose(disposing);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int border = 2 * BorderSize;
        var extra = new Size(Padding.Horizontal + border, Padding.Vertical + border);
        var flags = CreateTextFormatFlags() & ~TextFormatFlags.EndEllipsis;
        if (proposedSize.Width is <= 0 or int.MaxValue) flags &= ~TextFormatFlags.WordBreak;
        else proposedSize.Width = Math.Max(1, proposedSize.Width - extra.Width);
        if (proposedSize.Height is > 0 and < int.MaxValue)
            proposedSize.Height = Math.Max(1, proposedSize.Height - extra.Height);

        if (UseCompatibleTextRendering)
        {
            // GDI+ reserves additional space under the last baseline. For an empty
            // label WinForms takes the height of a single line without the buffer.
            int buffer = border == 0 ? 3 : 4;
            if (Text.Length == 0)
                return new Size(extra.Width, extra.Height + CompatibleText.Measure("0", Font, Size.Empty, flags).Height + buffer - 3);
            Size text = CompatibleText.Measure(Text, Font, proposedSize, flags, trailing: AutoSize);
            return new Size(text.Width + extra.Width, text.Height + extra.Height + buffer);
        }
        if (Text.Length == 0) return new Size(extra.Width, extra.Height + TextRenderer.CellHeight(Font));
        if ((flags & TextFormatFlags.WordBreak) != 0) flags |= TextFormatFlags.TextBoxControl;
        return TextRenderer.MeasureText(Text, Font, proposedSize, flags) + extra;
    }

    internal Rectangle LabelContentBounds
    {
        get
        {
            var pad = Padding;
            int border = BorderSize;
            return new Rectangle(border + pad.Left, border + pad.Top,
                Math.Max(0, ClientSize.Width - 2 * border - pad.Horizontal),
                Math.Max(0, ClientSize.Height - 2 * border - pad.Vertical));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var rect = ClientRectangle;

        if (_borderStyle != BorderStyle.None)
        {
            using var pen = new Pen(_borderStyle == BorderStyle.Fixed3D ? SystemColors.ControlDark : SystemColors.WindowFrame);
            g.DrawRectangle(pen, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
        }

        rect = LabelContentBounds;
        if (Image is { } image) DrawImage(g, image, rect, RtlTranslateContent(_imageAlign));
        DrawLabelText(g, rect);
        base.OnPaint(e);
    }

    internal virtual void DrawLabelText(Graphics g, Rectangle rect)
    {
        var color = Enabled ? ForeColor : Theme.DisabledText;
        CompatibleText.Draw(g, Text, Font, rect, color, CreateTextFormatFlags(), UseCompatibleTextRendering);
    }

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Behavior")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new ImeMode ImeMode { get => base.ImeMode; set => base.ImeMode = value; }

    [Category("Behavior")]
    [DefaultValue(false)]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? AutoSizeChanged
    {
        add => base.AutoSizeChanged += value;
        remove => base.AutoSizeChanged -= value;
    }

    [Category("Key")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event KeyEventHandler? KeyDown
    {
        add => base.KeyDown += value;
        remove => base.KeyDown -= value;
    }

    [Category("Key")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event KeyPressEventHandler? KeyPress
    {
        add => base.KeyPress += value;
        remove => base.KeyPress -= value;
    }

    [Category("Key")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event KeyEventHandler? KeyUp
    {
        add => base.KeyUp += value;
        remove => base.KeyUp -= value;
    }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? TabStopChanged
    {
        add => base.TabStopChanged += value;
        remove => base.TabStopChanged -= value;
    }
}
