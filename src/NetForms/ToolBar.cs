using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

[DefaultEvent(nameof(ButtonClick))]
[DefaultProperty(nameof(Buttons))]
public partial class ToolBar : Control
{
    private readonly ClassicBarTip _tip;
    private ToolBarButton? _hot, _pressed, _current;
    private bool _pressedArrow;
    private bool _arranging;
    private Size _buttonSize;
    private ImageList? _imageList;

    public ToolBar()
    {
        Buttons = new ToolBarButtonCollection(this);
        _tip = new ClassicBarTip(this);
        SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = false;
        Dock = DockStyle.Top;
        AutoSize = true;
    }

    protected override Size DefaultSize => new(100, 42);
    protected override ImeMode DefaultImeMode => ImeMode.Disable;

    [Localizable(true)]
    [Browsable(false)]
    [DefaultValue(ToolBarAppearance.Normal)]
    public ToolBarAppearance Appearance
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ToolBarAppearance));
            field = value;
            Invalidate();
        }
    }

    [DefaultValue(BorderStyle.None)]
    public BorderStyle BorderStyle
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(BorderStyle));
            field = value;
            ItemsChanged();
        }
    }

    [Localizable(true)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public ToolBarButtonCollection Buttons { get; }

    [Localizable(true)]
    public Size ButtonSize
    {
        get => _buttonSize.IsEmpty ? MeasureButtons() : _buttonSize;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value.Width, nameof(value));
            ArgumentOutOfRangeException.ThrowIfNegative(value.Height, nameof(value));
            if (value == _buttonSize) return;
            _buttonSize = value;
            ItemsChanged();
        }
    }

    internal bool ShouldSerializeButtonSize() => !_buttonSize.IsEmpty;
    internal void ResetButtonSize() => ButtonSize = Size.Empty;

    [DefaultValue(true)]
    public bool Divider { get; set { field = value; ItemsChanged(); } } = true;

    [Localizable(true)]
    [DefaultValue(false)]
    public bool DropDownArrows { get; set { field = value; ItemsChanged(); } }

    [DefaultValue(null)]
    [Description("The image list used by toolbar buttons.")]
    public ImageList? ImageList
    {
        get => _imageList;
        set
        {
            if (ReferenceEquals(value, _imageList)) return;
            if (_imageList != null)
            {
                _imageList.RecreateHandle -= OnImagesChanged;
                _imageList.Disposed -= OnImagesDisposed;
            }
            _imageList = value;
            if (value != null)
            {
                value.RecreateHandle += OnImagesChanged;
                value.Disposed += OnImagesDisposed;
            }
            ItemsChanged();
        }
    }

    private void OnImagesChanged(object? sender, EventArgs e) => ItemsChanged();
    private void OnImagesDisposed(object? sender, EventArgs e) => ImageList = null;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Size ImageSize => _imageList?.ImageSize ?? Size.Empty;

    [Localizable(true)]
    [DefaultValue(false)]
    public bool ShowToolTips
    {
        get;
        set { field = value; if (!value) _tip.Hide(); }
    }

    [Localizable(true)]
    [Browsable(false)]
    [DefaultValue(ToolBarTextAlign.Underneath)]
    public ToolBarTextAlign TextAlign
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ToolBarTextAlign));
            field = value;
            ItemsChanged();
        }
    }

    [Localizable(true)]
    [DefaultValue(true)]
    public bool Wrappable { get; set { field = value; ItemsChanged(); } } = true;

    public event ToolBarButtonClickEventHandler? ButtonClick;
    public event ToolBarButtonClickEventHandler? ButtonDropDown;

    protected virtual void OnButtonClick(ToolBarButtonClickEventArgs e) => ButtonClick?.Invoke(this, e);
    protected virtual void OnButtonDropDown(ToolBarButtonClickEventArgs e) => ButtonDropDown?.Invoke(this, e);

    private bool Vertical => Dock is DockStyle.Left or DockStyle.Right;
    private bool Mirrored => RightToLeft == RightToLeft.Yes;
    private int Edge => BorderStyle switch { BorderStyle.Fixed3D => 2, BorderStyle.FixedSingle => 1, _ => 0 };
    private const int ArrowWidth = 13;

    private Size MeasureButtons()
    {
        int textWidth = 0, textHeight = 0;
        if (Buttons != null)
        {
            foreach (ToolBarButton button in Buttons)
            {
                if (!button.Visible || button.Style == ToolBarButtonStyle.Separator || button.Text.Length == 0) continue;
                var text = TextRenderer.MeasureText(button.Text, Font, Size.Empty, TextFormatFlags.SingleLine);
                textWidth = Math.Max(textWidth, text.Width);
                textHeight = Math.Max(textHeight, text.Height);
            }
        }
        var image = ImageSize;
        if (TextAlign == ToolBarTextAlign.Right)
            return new Size(Math.Max(23, image.Width + textWidth + 8), Math.Max(22, Math.Max(image.Height, textHeight) + 6));
        return new Size(Math.Max(39, Math.Max(image.Width, textWidth) + 8), Math.Max(36, image.Height + textHeight + 8));
    }

    public override Size GetPreferredSize(Size proposedSize) => MeasureBar(proposedSize, arrange: false);

    private Size MeasureBar(Size available, bool arrange)
    {
        if (Buttons == null) return DefaultSize;
        bool vertical = Vertical;
        var size = ButtonSize;
        int pad = Edge + 2;
        int across = pad + (Divider ? 2 : 0);
        int limit = vertical ? available.Height : available.Width;
        if (!Wrappable || limit <= 0) limit = int.MaxValue;
        int main = pad, largest = pad;
        int thickness = Math.Max(1, vertical ? size.Width : size.Height);
        int line = thickness;
        foreach (ToolBarButton button in Buttons)
        {
            if (!button.Visible)
            {
                if (arrange) button.Rectangle = Rectangle.Empty;
                continue;
            }

            int arrow = DropDownArrows && button.Style == ToolBarButtonStyle.DropDownButton ? ArrowWidth : 0;
            int length = button.Style == ToolBarButtonStyle.Separator ? 8 :
                Math.Max(1, vertical ? size.Height : size.Width) + (vertical ? 0 : arrow);
            int cross = thickness + (vertical ? arrow : 0);
            if (main > pad && (long)main + length + pad > limit)
            {
                main = pad;
                across += line;
                line = thickness;
            }
            if (arrange)
            {
                var rect = vertical ? new Rectangle(across, main, cross, length) : new Rectangle(main, across, length, cross);
                if (Mirrored) rect.X = Width - rect.Right;
                button.Rectangle = rect;
            }
            line = Math.Max(line, cross);
            main += length;
            largest = Math.Max(largest, main);
        }
        int total = across + line + pad;
        return vertical ? new Size(total, largest + pad) : new Size(largest + pad, total);
    }

    internal void ItemsChanged()
    {
        if (_arranging || Buttons == null || Disposing || IsDisposed) return;
        _arranging = true;
        try
        {
            if (_hot?.Parent != this) _hot = null;
            if (_current?.Parent != this) _current = null;
            if (_pressed?.Parent != this) _pressed = null;
            _tip.Hide();
            AdjustSizeToPreferred();
            MeasureBar(ClientSize, arrange: true);
            Invalidate();
        }
        finally { _arranging = false; }
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); ItemsChanged(); }
    protected override void OnDockChanged(EventArgs e) { base.OnDockChanged(e); ItemsChanged(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); ItemsChanged(); }
    protected override void OnRightToLeftChanged(EventArgs e) { base.OnRightToLeftChanged(e); ItemsChanged(); }

    protected override void ScaleCore(float dx, float dy)
    {
        if (!_buttonSize.IsEmpty)
            _buttonSize = new Size((int)Math.Round(_buttonSize.Width * dx), (int)Math.Round(_buttonSize.Height * dy));
        base.ScaleCore(dx, dy);
        ItemsChanged();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _arranging = true;
            _tip.Dispose();
            ImageList = null;
            var buttons = new ToolBarButton[Buttons.Count];
            for (int i = 0; i < buttons.Length; i++) buttons[i] = Buttons[i];
            Buttons.Clear();
            foreach (var button in buttons) button.Dispose();
        }
        base.Dispose(disposing);
    }
}
