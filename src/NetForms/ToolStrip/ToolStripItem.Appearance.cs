using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public abstract partial class ToolStripItem
{
    private RightToLeft _rightToLeft = RightToLeft.Inherit;
    private ToolStripTextDirection _textDirection = ToolStripTextDirection.Inherit;
    private Image? _backgroundImage;
    private ImageLayout _backgroundImageLayout = ImageLayout.Tile;
    private AnchorStyles _anchor = AnchorStyles.Top | AnchorStyles.Left;
    private DockStyle _dock;

    [Category("Appearance")]
    [Description("The direction of reading order and layout.")]
    [Localizable(true)]
    public virtual RightToLeft RightToLeft
    {
        get => _rightToLeft == RightToLeft.Inherit ? (_parent ?? _owner)?.RightToLeft ?? RightToLeft.Inherit : _rightToLeft;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(RightToLeft));
            var previous = RightToLeft;
            _rightToLeft = value;
            if (previous != RightToLeft) OnRightToLeftChanged(EventArgs.Empty);
        }
    }

    [Category("Property Changed")]
    [Description("Occurs when the reading order changes.")]
    public event EventHandler? RightToLeftChanged;

    [Category("Appearance")]
    [Description("The direction in which the item text is drawn.")]
    public virtual ToolStripTextDirection TextDirection
    {
        get => _textDirection == ToolStripTextDirection.Inherit
            ? (_parent ?? _owner)?.TextDirection ?? ToolStripTextDirection.Horizontal : _textDirection;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ToolStripTextDirection));
            if (_textDirection == value) return;
            _textDirection = value;
            InvalidateLayout();
        }
    }

    [Category("Appearance")]
    [Description("The background image displayed in the item.")]
    [DefaultValue(null)]
    [Localizable(true)]
    public virtual Image? BackgroundImage
    {
        get => _backgroundImage;
        set
        {
            if (ReferenceEquals(value, _backgroundImage)) return;
            _backgroundImage = value;
            Invalidate();
        }
    }

    [Category("Appearance")]
    [Description("The arrangement of the background image.")]
    [DefaultValue(ImageLayout.Tile)]
    [Localizable(true)]
    public virtual ImageLayout BackgroundImageLayout
    {
        get => _backgroundImageLayout;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ImageLayout));
            if (_backgroundImageLayout == value) return;
            _backgroundImageLayout = value;
            Invalidate();
        }
    }

    [Browsable(false)]
    [DefaultValue(AnchorStyles.Top | AnchorStyles.Left)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AnchorStyles Anchor
    {
        get => _anchor;
        set
        {
            _dock = DockStyle.None;
            _anchor = value;
            InvalidateLayout();
        }
    }

    [Browsable(false)]
    [DefaultValue(DockStyle.None)]
    public DockStyle Dock
    {
        get => _dock;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DockStyle));
            _dock = value;
            _anchor = AnchorStyles.Top | AnchorStyles.Left;
            InvalidateLayout();
        }
    }

    internal bool ShouldSerializeRightToLeft() => _rightToLeft != RightToLeft.Inherit;
    internal bool ShouldSerializeTextDirection() => _textDirection != ToolStripTextDirection.Inherit;

    public virtual void ResetRightToLeft() => RightToLeft = RightToLeft.Inherit;
    public virtual void ResetTextDirection() => TextDirection = ToolStripTextDirection.Inherit;
    public virtual void ResetForeColor() => ForeColor = Color.Empty;
    public virtual void ResetBackColor() => BackColor = Color.Empty;
    public virtual void ResetFont() => Font = null!;
    public virtual void ResetImage() => Image = null;

    public virtual void ResetDisplayStyle()
    {
        var old = DisplayStyle;
        _displayStyle = null;
        if (DisplayStyle == old) return;
        OnDisplayStyleChanged(EventArgs.Empty);
        InvalidateLayout();
    }

    protected virtual void OnRightToLeftChanged(EventArgs e)
    {
        RightToLeftChanged?.Invoke(this, e);
        InvalidateLayout();
    }

    protected virtual void OnFontChanged(EventArgs e) => InvalidateLayout();

    protected internal virtual void OnOwnerFontChanged(EventArgs e)
    {
        if (_font == null) OnFontChanged(e);
    }

    protected internal virtual void OnParentEnabledChanged(EventArgs e)
    {
        if (_enabled) OnEnabledChanged(e);
    }

    protected internal virtual void OnParentRightToLeftChanged(EventArgs e)
    {
        if (_rightToLeft == RightToLeft.Inherit) OnRightToLeftChanged(e);
    }

    protected virtual void OnParentBackColorChanged(EventArgs e)
    {
        if (_backColor.IsEmpty) OnBackColorChanged(e);
    }

    protected virtual void OnParentForeColorChanged(EventArgs e)
    {
        if (_foreColor.IsEmpty) OnForeColorChanged(e);
    }

    internal void ParentColorChanged(EventArgs e, bool background)
    {
        if (background) OnParentBackColorChanged(e);
        else OnParentForeColorChanged(e);
    }

    private Size MeasureText()
    {
        var size = TextRenderer.MeasureText(_text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine);
        return TextDirection is ToolStripTextDirection.Vertical90 or ToolStripTextDirection.Vertical270
            ? new Size(size.Height, size.Width) : size;
    }
}
