using System.ComponentModel;
using System;
using System.Drawing;
using System.Windows.Input;

namespace System.Windows.Forms;

/// <summary>Shared behaviour of Button/CheckBox/RadioButton: press tracking, hover state, keyboard activation.</summary>
public abstract partial class ButtonBase : Control
{
    protected override ImeMode DefaultImeMode => ImeMode.Disable;

    // Members WinForms hides from the designer on this control (Browsable(false)); checked against the real
    // WinForms by AttributeDiffTests.

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? ImeModeChanged
    {
        add => base.ImeModeChanged += value;
        remove => base.ImeModeChanged -= value;
    }

    private FlatStyle _flatStyle = FlatStyle.Standard;
    private ContentAlignment _textAlign = ContentAlignment.MiddleCenter;
    private bool _useVisualStyleBackColor = true;
    private bool _mouseIsDown;
    private bool _mouseIsPressed;
    private bool _mouseIsOver;
    private bool _keyPressed;
    private bool _isDefault;

    protected ButtonBase()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.Opaque | ControlStyles.ResizeRedraw |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.CacheText | ControlStyles.UserPaint, true);
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
    }

    protected override Size DefaultSize => new Size(75, 23);

    // In particular, GrowOnly must not grow to fit a temporary default font
    // before the button inherits the actual font of its parent.
    internal override bool SizedByParentLayout => true;

    private CommandBinding? _commandBinding;
    private CommandBinding Binding => _commandBinding ??= new(value => Enabled = value, OnCommandChanged,
        OnCommandParameterChanged, OnCommandCanExecuteChanged);

    [Category("Data")]
    [Description("The command executed when the button is clicked.")]
    [Browsable(false)]
    [Bindable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ICommand? Command
    {
        get => _commandBinding?.Command;
        set => Binding.SetCommand(value, EnabledOwn);
    }

    [Category("Data")]
    [Description("The parameter passed to the command.")]
    [Bindable(true)]
    [TypeConverter(typeof(StringConverter))]
    public object? CommandParameter
    {
        get => _commandBinding?.Parameter;
        set => Binding.Parameter = value;
    }

    internal bool ShouldSerializeCommandParameter() => CommandParameter != null;

    [Category("Data")]
    [Description("Occurs when the command changes.")]
    public event EventHandler? CommandChanged;

    [Category("Data")]
    [Description("Occurs when the command parameter changes.")]
    public event EventHandler? CommandParameterChanged;

    [Category("Data")]
    [Description("Occurs when the command reports a change in its availability.")]
    public event EventHandler? CommandCanExecuteChanged;

    protected virtual void OnCommandChanged(EventArgs e) => CommandChanged?.Invoke(this, e);

    protected virtual void OnCommandParameterChanged(EventArgs e) => CommandParameterChanged?.Invoke(this, e);

    protected virtual void OnCommandCanExecuteChanged(EventArgs e) => CommandCanExecuteChanged?.Invoke(this, e);

    protected virtual void OnRequestCommandExecute(EventArgs e) => _commandBinding?.Execute();

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (Command != null) OnRequestCommandExecute(e);
    }

    protected void ResetFlagsandPaint()
    {
        _mouseIsDown = _mouseIsPressed = _keyPressed = false;
        Invalidate();
        Update();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _commandBinding?.Dispose();
            SetImageList(null);
        }
        base.Dispose(disposing);
    }

    [Category("Appearance")]
    [Description("Determines the appearance of the control when a user moves the mouse over the control and clicks.")]
    [DefaultValue(FlatStyle.Standard)]
    [Localizable(true)]
    public FlatStyle FlatStyle
    {
        get => _flatStyle;
        set
        {
            if (_flatStyle == value) return;
            _flatStyle = value;
            AdjustSizeToPreferred();
            Invalidate();
        }
    }

    [Category("Appearance")]
    [Description("The alignment of the text that will be displayed on the control.")]
    [DefaultValue(typeof(ContentAlignment), "MiddleCenter")]
    [Localizable(true)]
    public virtual ContentAlignment TextAlign
    {
        get => _textAlign;
        set
        {
            if (_textAlign == value) return;
            _textAlign = value;
            Invalidate();
        }
    }

    [Category("Appearance")]
    [Description("Determines whether the background is drawn using visual styles, if visual styles are supported.")]
    public bool UseVisualStyleBackColor
    {
        get => _useVisualStyleBackColor;
        set
        {
            _useVisualStyleBackColor = value;
            _useVisualStyleBackColorSet = true;
            Invalidate();
        }
    }

    private bool _useVisualStyleBackColorSet;

    /// <summary>A color of its own means no visual-style background: UseVisualStyleBackColor goes off (WinForms; while designed, through the property, so it is written).</summary>
    public override Color BackColor
    {
        get => base.BackColor;
        set
        {
            if (DesignMode)
            {
                if (value != Color.Empty) TypeDescriptor.GetProperties(this)["UseVisualStyleBackColor"]?.SetValue(this, false);
            }
            else
            {
                UseVisualStyleBackColor = false;
            }
            base.BackColor = value;
        }
    }

    /// <summary>Written once set explicitly - the designer does that for every new button.</summary>
    internal bool ShouldSerializeUseVisualStyleBackColor() => _useVisualStyleBackColorSet;

    public void ResetUseVisualStyleBackColor()
    {
        _useVisualStyleBackColorSet = false;
        _useVisualStyleBackColor = true;
        Invalidate();
    }

    [Category("Appearance")]
    [Description("If true, the first character preceded by an ampersand (&&) will be used as the button's mnemonic key.")]
    [DefaultValue(true)]
    public bool UseMnemonic
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (AutoSize) Parent?.PerformLayout(this, nameof(UseMnemonic));
            Invalidate();
        }
    } = true;

    [Category("Behavior")]
    [Description("Specifies whether text rendering should be compatible with previous releases of Windows Forms.")]
    [DefaultValue(false)]
    public bool UseCompatibleTextRendering
    {
        get => CompatibleRendering;
        set => CompatibleRendering = value;
    }

    [Category("Behavior")]
    [Description("Enables the automatic handling of text that extends beyond the width of the button.")]
    [DefaultValue(false)]
    public bool AutoEllipsis { get; set; }

    [Category("Appearance")]
    [Description("The image that will be displayed on the control.")]
    [Localizable(true)]
    public Image? Image
    {
        get
        {
            if (_image != null || _imageList == null) return _image;
            // No image of its own: the one ImageIndex or ImageKey names in the ImageList.
            if (ImageIndex >= 0) return _imageList.Images[ImageIndex];
            if (!string.IsNullOrEmpty(_imageKey)) return _imageList.Images[_imageKey];
            return null;
        }
        set
        {
            if (_image == value) return;
            _image = value;
            if (value != null)
            {
                _imageIndex = -1;
                _imageKey = string.Empty;
                SetImageList(null);
            }
            if (AutoSize) Parent?.PerformLayout(this, nameof(Image));
            Invalidate();
        }
    }

    private Image? _image;
    private ImageList? _imageList;
    private int _imageIndex = -1;
    private string _imageKey = string.Empty;
    private TextImageRelation _textImageRelation = TextImageRelation.Overlay;
    private FlatButtonAppearance? _flatAppearance;

    [DefaultValue(null)]
    [Description("The ImageList to get the image to display on the control.")]
    [RefreshProperties(RefreshProperties.Repaint)]
    [Category("Appearance")]
    public ImageList? ImageList
    {
        get => _imageList;
        set
        {
            if (_imageList == value) return;
            SetImageList(value);
            if (value != null) _image = null;
            ImagesChanged(this, EventArgs.Empty);
        }
    }

    private void SetImageList(ImageList? value)
    {
        if (_imageList != null)
        {
            _imageList.Disposed -= ImageListDisposed;
            _imageList.RecreateHandle -= ImagesChanged;
        }
        _imageList = value;
        if (value != null)
        {
            value.Disposed += ImageListDisposed;
            value.RecreateHandle += ImagesChanged;
        }
    }

    private void ImageListDisposed(object? sender, EventArgs e) => ImageList = null;

    private void ImagesChanged(object? sender, EventArgs e)
    {
        if (AutoSize) Parent?.PerformLayout(this, nameof(Image));
        Invalidate();
    }

    [Localizable(true)]
    [DefaultValue(-1)]
    [RefreshProperties(RefreshProperties.Repaint)]
    [Description("The index of the image in the ImageList to display on the control.")]
    [Category("Appearance")]
    [TypeConverter(typeof(ImageIndexConverter))]
    public int ImageIndex
    {
        get => _imageIndex != -1 && _imageList != null && _imageIndex >= _imageList.Images.Count ? _imageList.Images.Count - 1 : _imageIndex;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
            if (_imageIndex == value && value != -1) return;
            _imageIndex = value;
            _imageKey = string.Empty;
            if (value != -1) _image = null;
            Invalidate();
        }
    }

    [Localizable(true)]
    [DefaultValue("")]
    [RefreshProperties(RefreshProperties.Repaint)]
    [Description("The key of the image in the ImageList to display on the control.")]
    [Category("Appearance")]
    [TypeConverter(typeof(ImageKeyConverter))]
    public string ImageKey
    {
        get => _imageKey;
        set
        {
            if (_imageKey == value && !string.Equals(value, string.Empty)) return;
            _imageKey = value ?? string.Empty;
            _imageIndex = -1;
            if (_imageKey.Length > 0) _image = null;
            Invalidate();
        }
    }

    [DefaultValue(TextImageRelation.Overlay)]
    [Localizable(true)]
    [Description("Specifies the relative location of the image to the text on the button.")]
    [Category("Appearance")]
    public TextImageRelation TextImageRelation
    {
        get => _textImageRelation;
        set
        {
            if (_textImageRelation == value) return;
            _textImageRelation = value;
            if (AutoSize) Parent?.PerformLayout(this, nameof(TextImageRelation));
            Invalidate();
        }
    }

    [Browsable(true)]
    [Category("Appearance")]
    [Description("For buttons whose FlatStyle is FlatStyle.Flat, determines the appearance of the border and the colors used to indicate check state and mouse state.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public FlatButtonAppearance FlatAppearance => _flatAppearance ??= new FlatButtonAppearance(this);

    /// <summary>
    /// Lays out the image and the text in <paramref name="content"/> (the button's padded client area) by
    /// <see cref="TextImageRelation"/>: Overlay aligns each on its own; the others give the image its
    /// width (height) on the side it goes, and the text the rest.
    /// </summary>
    internal (Rectangle Image, Rectangle Text) LayoutImageAndText(Rectangle content, Size imageSize)
    {
        if (imageSize.IsEmpty) return (Rectangle.Empty, content);
        const int gap = 2;
        Rectangle imageArea = content, textArea = content;
        var relation = _textImageRelation;
        if (RightToLeft == RightToLeft.Yes)
            relation = relation switch
            {
                TextImageRelation.ImageBeforeText => TextImageRelation.TextBeforeImage,
                TextImageRelation.TextBeforeImage => TextImageRelation.ImageBeforeText,
                _ => relation
            };
        switch (relation)
        {
            case TextImageRelation.ImageBeforeText:
                imageArea.Width = imageSize.Width;
                textArea = Rectangle.FromLTRB(content.Left + imageSize.Width + gap, content.Top, content.Right, content.Bottom);
                break;
            case TextImageRelation.TextBeforeImage:
                imageArea = Rectangle.FromLTRB(content.Right - imageSize.Width, content.Top, content.Right, content.Bottom);
                textArea = Rectangle.FromLTRB(content.Left, content.Top, content.Right - imageSize.Width - gap, content.Bottom);
                break;
            case TextImageRelation.ImageAboveText:
                imageArea.Height = imageSize.Height;
                textArea = Rectangle.FromLTRB(content.Left, content.Top + imageSize.Height + gap, content.Right, content.Bottom);
                break;
            case TextImageRelation.TextAboveImage:
                imageArea = Rectangle.FromLTRB(content.Left, content.Bottom - imageSize.Height, content.Right, content.Bottom);
                textArea = Rectangle.FromLTRB(content.Left, content.Top, content.Right, content.Bottom - imageSize.Height - gap);
                break;
        }
        return (Align(imageArea, imageSize, RtlTranslateContent(ImageAlign)), textArea);
    }

    internal static Rectangle Align(Rectangle area, Size size, ContentAlignment alignment)
    {
        int x = alignment switch
        {
            ContentAlignment.TopLeft or ContentAlignment.MiddleLeft or ContentAlignment.BottomLeft => area.Left,
            ContentAlignment.TopRight or ContentAlignment.MiddleRight or ContentAlignment.BottomRight => area.Right - size.Width,
            _ => area.Left + (area.Width - size.Width) / 2,
        };
        int y = alignment switch
        {
            ContentAlignment.TopLeft or ContentAlignment.TopCenter or ContentAlignment.TopRight => area.Top,
            ContentAlignment.BottomLeft or ContentAlignment.BottomCenter or ContentAlignment.BottomRight => area.Bottom - size.Height,
            _ => area.Top + (area.Height - size.Height) / 2,
        };
        return new Rectangle(x, y, size.Width, size.Height);
    }

    [Category("Appearance")]
    [Description("The alignment of the image that will be displayed on the control.")]
    [DefaultValue(typeof(ContentAlignment), "MiddleCenter")]
    [Localizable(true)]
    public ContentAlignment ImageAlign { get; set; } = ContentAlignment.MiddleCenter;

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    protected internal bool IsDefault
    {
        get => _isDefault;
        set
        {
            if (_isDefault == value) return;
            _isDefault = value;
            Invalidate();
        }
    }

    internal bool ShouldSerializeImage() => _image != null;

    /// <summary>Left button held down over the control.</summary>
    internal bool MouseIsDown => _mouseIsDown;

    internal bool MouseIsPressed => _mouseIsPressed || _keyPressed;

    internal bool MouseIsOver => _mouseIsOver;

    /// <summary>The control looks pressed: the pointer is down and inside, or Space is held.</summary>
    internal bool IsPressedVisual => (_mouseIsDown && _mouseIsOver) || _keyPressed;

    protected override void OnMouseEnter(EventArgs eventargs)
    {
        _mouseIsOver = true;
        Invalidate();
        base.OnMouseEnter(eventargs);
    }

    protected override void OnMouseLeave(EventArgs eventargs)
    {
        _mouseIsOver = false;
        Invalidate();
        base.OnMouseLeave(eventargs);
    }

    protected override void OnMouseMove(MouseEventArgs mevent)
    {
        if (mevent.Button != MouseButtons.None && _mouseIsPressed)
        {
            bool inside = ClientRectangle.Contains(mevent.Location);
            if (inside != _mouseIsDown)
            {
                _mouseIsDown = inside;
                Invalidate();
            }
        }
        base.OnMouseMove(mevent);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            _mouseIsDown = true;
            _mouseIsPressed = true;
            if (CanFocus) Focus();
            Invalidate();
        }
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left && _mouseIsPressed)
        {
            bool wasDown = _mouseIsDown;
            _mouseIsDown = false;
            _mouseIsPressed = false;
            Invalidate();
            if (wasDown && ClientRectangle.Contains(mevent.Location))
            {
                OnClick(mevent);
                OnMouseClick(mevent);
            }
        }
        base.OnMouseUp(mevent);
    }

    protected override void OnKeyDown(KeyEventArgs kevent)
    {
        if (kevent.KeyData == Keys.Space && !_keyPressed)
        {
            _keyPressed = true;
            Invalidate();
            kevent.Handled = true;
        }
        base.OnKeyDown(kevent);
    }

    protected override void OnKeyUp(KeyEventArgs kevent)
    {
        if (_keyPressed && kevent.KeyCode == Keys.Space)
        {
            _keyPressed = false;
            Invalidate();
            OnClick(EventArgs.Empty);
            kevent.Handled = true;
        }
        base.OnKeyUp(kevent);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _keyPressed = false;
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (!Enabled)
        {
            _mouseIsDown = false;
            _mouseIsPressed = false;
            _mouseIsOver = false;
            _keyPressed = false;
        }
        base.OnEnabledChanged(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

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
        switch (RtlTranslateContent(_textAlign))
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
        if (RightToLeft == RightToLeft.Yes) flags |= TextFormatFlags.RightToLeft;
        if (!UseMnemonic) flags |= TextFormatFlags.NoPrefix;
        else if (!ShowKeyboardCues) flags |= TextFormatFlags.HidePrefix;
        if (AutoEllipsis) flags |= TextFormatFlags.EndEllipsis;
        return flags;
    }

    private Size MeasureCaption(Size proposedSize, int reserved)
    {
        var flags = CreateTextFormatFlags() & ~(TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        if (!UseCompatibleTextRendering || FlatStyle == FlatStyle.System)
            return TextRenderer.MeasureText(Text, Font, proposedSize, flags);
        if (proposedSize.Width is > 0 and < int.MaxValue)
            proposedSize.Width = Math.Max(1, proposedSize.Width - Padding.Horizontal - reserved);
        return CompatibleText.Measure(Text, Font, proposedSize, flags);
    }

    private protected Size MeasureFocusText(Size constraint)
    {
        var flags = CreateTextFormatFlags() | TextFormatFlags.NoPadding;
        return UseCompatibleTextRendering
            ? CompatibleText.Measure(Text, Font, constraint, flags)
            : TextRenderer.MeasureText(Text, Font, constraint, flags);
    }

    private Size MeasureContents(Size text)
    {
        var image = Image?.Size ?? Size.Empty;
        if (!text.IsEmpty) text += new Size(4, 4);
        return TextImageRelation switch
        {
            TextImageRelation.ImageAboveText or TextImageRelation.TextAboveImage =>
                new Size(Math.Max(image.Width, text.Width), image.Height + text.Height),
            TextImageRelation.ImageBeforeText or TextImageRelation.TextBeforeImage =>
                new Size(image.Width + text.Width, Math.Max(image.Height, text.Height)),
            _ => new Size(Math.Max(image.Width, text.Width), Math.Max(image.Height, text.Height))
        };
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = MeasureCaption(proposedSize, 10);
        int frame = 6 + (FlatStyle == FlatStyle.Flat ? 2 * FlatAppearance.BorderSize : 0);
        Size size = FlatStyle == FlatStyle.System
            ? text + new Size(14, 9)
            : MeasureContents(text) + new Size(frame, frame);
        size += Padding.Size;
        return AutoSizeModeCore == AutoSizeMode.GrowOnly
            ? new Size(Math.Max(size.Width, Width), Math.Max(size.Height, Height)) : size;
    }

    internal Size MeasureCheck(Size proposedSize, ContentAlignment align, bool radio)
    {
        var text = MeasureCaption(proposedSize, radio ? 18 : 19);
        if (FlatStyle == FlatStyle.System)
            return radio ? text + new Size(24, 5)
                         : new Size(text.Width + 25, Math.Max(13, text.Height + 5)) + Padding.Size;

        // Both normal and flat styles reserve one extra pixel horizontally.
        // Top/BottomCenter stacks the check and the content. MiddleCenter overlays them.
        int height = FlatStyle switch
        {
            FlatStyle.Flat => radio ? 12 : 11,
            FlatStyle.Popup => 12,
            _ => radio ? 13 : 14
        };
        var content = MeasureContents(text);
        int width = height + 1;
        var size = align switch
        {
            ContentAlignment.TopCenter or ContentAlignment.BottomCenter =>
                new Size(Math.Max(width, content.Width), height + content.Height),
            ContentAlignment.MiddleCenter =>
                new Size(Math.Max(width, content.Width), Math.Max(height, content.Height)),
            _ => new Size(width + content.Width, Math.Max(height, content.Height))
        };
        return size + Padding.Size;
    }

    internal static Rectangle CheckContentRectangle(Rectangle client, Rectangle glyph, ContentAlignment align)
    {
        const int gap = 3;
        return align switch
        {
            ContentAlignment.TopCenter =>
                new Rectangle(client.X, glyph.Bottom + 1, client.Width, Math.Max(0, client.Bottom - glyph.Bottom - 1)),
            ContentAlignment.BottomCenter =>
                new Rectangle(client.X, client.Y, client.Width, Math.Max(0, glyph.Top - client.Top - 1)),
            ContentAlignment.MiddleCenter => client,
            ContentAlignment.TopRight or ContentAlignment.MiddleRight or ContentAlignment.BottomRight =>
                new Rectangle(client.X, client.Y, Math.Max(0, glyph.Left - gap - client.Left), client.Height),
            _ => new Rectangle(glyph.Right + gap, client.Y, Math.Max(0, client.Right - glyph.Right - gap), client.Height)
        };
    }

    internal Rectangle DrawButtonImage(Graphics g, Rectangle content, Color background)
    {
        if (Image is not { } image) return content;
        var (imageRect, rest) = LayoutImageAndText(content, image.Size);
        if (Enabled) g.DrawImage(image, imageRect);
        else ControlPaint.DrawImageDisabled(g, image, imageRect.X, imageRect.Y, background);
        return rest;
    }

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Layout")]
    [DefaultValue(false)]
    [Localizable(true)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool AutoSize { get => base.AutoSize; set => base.AutoSize = value; }

    [Category("Behavior")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new ImeMode ImeMode { get => base.ImeMode; set => base.ImeMode = value; }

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

    // Preserve the parameter names exposed to callers of this WinForms type.
    protected override void OnPaint(PaintEventArgs pevent) => base.OnPaint(pevent);
}
