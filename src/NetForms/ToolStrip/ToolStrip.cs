using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms.Layout;

namespace System.Windows.Forms;

/// <summary>
/// A strip of items: tool bar, menu bar, status bar and the body of a drop-down all derive from it.
/// Items are components, not controls - the strip lays them out, paints them through its
/// <see cref="Renderer"/> and routes mouse and keyboard input to them, exactly as WinForms does.
/// The only real child controls a strip has are the ones hosted by <see cref="ToolStripControlHost"/>.
/// </summary>
[DefaultProperty(nameof(Items))]
[DefaultEvent(nameof(ItemClicked))]
public partial class ToolStrip : ScrollableControl
{
    // Members WinForms hides from the designer on this control (Browsable(false)); checked against the real
    // WinForms by AttributeDiffTests.

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? CausesValidationChanged
    {
        add => base.CausesValidationChanged += value;
        remove => base.CausesValidationChanged -= value;
    }

    /// <summary>
    /// Thickness of the move grip: dotnet/winforms' ToolStripGrip is 3 without visual styles and 5 with
    /// them - and an application enables them (ApplicationConfiguration). Checked against WinForms, decision 110.
    /// </summary>
    internal const int GripThickness = 5;

    internal const int OverflowButtonWidth = 16;

    private readonly ToolStripItemCollection _items;
    private readonly ToolStripItemCollection _displayed;
    private ToolStripGrip? _grip;
    private ToolStripRenderer? _renderer;
    private ToolStripRenderMode _renderMode = ToolStripRenderMode.ManagerRenderMode;
    private ToolStripLayoutStyle _layoutStyle = ToolStripLayoutStyle.StackWithOverflow;
    private ToolStripGripStyle _gripStyle = ToolStripGripStyle.Visible;
    private Padding _gripMargin = new Padding(2);
    private ToolStripDropDownDirection _defaultDirection = ToolStripDropDownDirection.Default;
    private Size _imageScalingSize = new Size(16, 16);
    private ToolStripItem? _selectedItem;
    private ToolStripItem? _pressedItem;
    private ToolStripOverflowButton? _overflowButton;
    private bool _canOverflow = true;
    private bool _layingOutItems;
    private bool _itemLayoutPending;
    private ToolTip? _itemToolTip;
    private ToolStripItem? _toolTipItem;

    public ToolStrip()
    {
        SetStyle(ControlStyles.ContainerControl | ControlStyles.AllPaintingInWmPaint | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        CausesValidation = false;
        _items = new ToolStripItemCollection(this);
        _displayed = new ToolStripItemCollection(this, null);
        _itemLayoutPending = true;
        ShowItemToolTips = DefaultShowItemToolTips;
        Dock = DefaultDock;
        _gripMargin = DefaultGripMargin;
        // As in WinForms: the strip sizes itself to its items - docked, only across the dock.
        AutoSize = true;
        ToolStripManager.Register(this);
    }

    public ToolStrip(params ToolStripItem[] items) : this()
    {
        _items.AddRange(items);
    }

    protected override Size DefaultSize => new Size(100, 25);

    protected override Padding DefaultPadding => new Padding(0, 0, 1, 0);

    protected override Padding DefaultMargin => Padding.Empty;

    protected virtual Padding DefaultGripMargin => new Padding(2);

    protected virtual DockStyle DefaultDock => DockStyle.Top;

    protected virtual bool DefaultShowItemToolTips => true;

    // --- items -------------------------------------------------------------------------

    [Category("Data")]
    [Description("Collection of items to display on the ToolStrip.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public virtual ToolStripItemCollection Items => _items;

    /// <summary>Items in display order, including the grip and overflow button when present.</summary>
    protected internal virtual ToolStripItemCollection DisplayedItems
    {
        get
        {
            EnsureItemLayout();
            return _displayed;
        }
    }

    protected internal virtual ToolStripItem CreateDefaultItem(string? text, Image? image, EventHandler? onClick)
    {
        if (text == "-") return new ToolStripSeparator();
        return new ToolStripButton(text, image, onClick);
    }

    protected internal virtual void OnItemAdded(ToolStripItemEventArgs e)
    {
        if (e.Item != null) Renderer.InitializeItem(e.Item);
        ItemAdded?.Invoke(this, e);
    }

    protected internal virtual void OnItemRemoved(ToolStripItemEventArgs e)
    {
        if (_selectedItem == e.Item) _selectedItem = null;
        if (_pressedItem == e.Item) _pressedItem = null;
        if (e.Item is ToolStripControlHost host) host.Detach();
        ItemRemoved?.Invoke(this, e);
    }

    protected virtual void OnItemClicked(ToolStripItemClickedEventArgs e) => ItemClicked?.Invoke(this, e);

    internal virtual void HandleItemClick(ToolStripItem item)
    {
        OnItemClicked(new ToolStripItemClickedEventArgs(item));
    }

    /// <summary>An item changed in a way that affects the layout: re-run it before the next paint.</summary>
    internal void ItemsChanged()
    {
        if (_layingOutItems) return;
        _itemLayoutPending = true;
        PerformLayout(this, nameof(Items));
        Invalidate();
    }

    /// <summary>Flush a deferred item layout before anything reads item bounds (hit-test, DisplayedItems).</summary>
    internal void EnsureItemLayout()
    {
        if (_itemLayoutPending) PerformItemLayout();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        EnsureItemLayout();
    }

    // --- appearance --------------------------------------------------------------------

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ToolStripRenderer Renderer
    {
        get
        {
            if (_renderMode == ToolStripRenderMode.ManagerRenderMode) return ToolStripManager.Renderer;
            return _renderer ??= CreateRenderer(_renderMode);
        }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(_renderer, value) && _renderMode == ToolStripRenderMode.Custom) return;
            _renderMode = ToolStripRenderMode.Custom;
            _renderer = value;
            OnRendererChanged(EventArgs.Empty);
        }
    }

    [Category("Appearance")]
    [Description("The painting styles applied to the control.")]
    public ToolStripRenderMode RenderMode
    {
        get => _renderMode;
        set
        {
            if (value == ToolStripRenderMode.Custom && _renderer == null)
                throw new NotSupportedException("Set the Renderer property to use ToolStripRenderMode.Custom.");
            if (_renderMode == value) return;
            _renderMode = value;
            if (value != ToolStripRenderMode.Custom) _renderer = null;
            OnRendererChanged(EventArgs.Empty);
        }
    }

    private static ToolStripRenderer CreateRenderer(ToolStripRenderMode mode) => mode switch
    {
        ToolStripRenderMode.System => new ToolStripSystemRenderer(),
        _ => new ToolStripProfessionalRenderer(),
    };

    internal void OnManagerRendererChanged()
    {
        if (_renderMode == ToolStripRenderMode.ManagerRenderMode) OnRendererChanged(EventArgs.Empty);
    }

    protected virtual void OnRendererChanged(EventArgs e)
    {
        Renderer.Initialize(this);
        foreach (var item in _items.ToArray()) Renderer.InitializeItem(item);
        RendererChanged?.Invoke(this, e);
        ItemsChanged();
    }

    /// <summary>Mnemonic underlines are always shown; WinForms hides them until Alt is pressed (docs/PLAN.md).</summary>
    internal bool ShowKeyboardCuesInternal => true;

    [Category("Appearance")]
    [Description("Specifies the background color of the ToolStrip.")]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override Color BackColor
    {
        get => IsBackColorSet ? base.BackColor : Theme.StripBackground;
        set => base.BackColor = value;
    }

    [Category("Appearance")]
    [Description("Specifies the size of images on items.  To control the scaling of items, use the 'ToolStripItem.ImageScaling' property.")]
    [DefaultValue(typeof(Size), "16, 16")]
    public Size ImageScalingSize
    {
        get => _imageScalingSize;
        set
        {
            if (_imageScalingSize == value) return;
            _imageScalingSize = value;
            ItemsChanged();
        }
    }

    [Category("Appearance")]
    [Description("Specifies the ImageList on the ToolStrip.")]
    [DefaultValue(null)]
    [Browsable(false)]
    public ImageList? ImageList
    {
        get => _imageList;
        set
        {
            if (ReferenceEquals(value, _imageList)) return;
            _imageList = value;
            ItemsChanged();
        }
    }

    private ImageList? _imageList;

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        foreach (var item in _items.ToArray()) item.OnOwnerFontChanged(e);
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        foreach (var item in _items.ToArray()) item.OnParentRightToLeftChanged(e);
        ItemsChanged();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        foreach (var item in _items.ToArray()) item.OnParentEnabledChanged(e);
    }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        foreach (var item in _items.ToArray()) item.ParentColorChanged(e, background: true);
    }

    protected override void OnForeColorChanged(EventArgs e)
    {
        base.OnForeColorChanged(e);
        foreach (var item in _items.ToArray()) item.ParentColorChanged(e, background: false);
    }

    [Category("Behavior")]
    [Description("Specifies whether to display ToolTips on items.")]
    [DefaultValue(true)]
    public bool ShowItemToolTips { get; set; }

    [Category("Behavior")]
    [Description("Allow the items to be merged.")]
    [DefaultValue(true)]
    public bool AllowMerge { get; set; } = true;

    [Category("Behavior")]
    [Description("Allows the items to be reordered when the ALT key is pressed.")]
    [DefaultValue(false)]
    public bool AllowItemReorder { get; set; }

    [Category("Behavior")]
    [Description("Indicates whether the control can accept data that the user drags onto it.")]
    [DefaultValue(false)]
    public override bool AllowDrop { get => base.AllowDrop; set => base.AllowDrop = value; }

    [Category("Appearance")]
    [Description("Specifies visibility of the grip on the ToolStrip.")]
    [DefaultValue(ToolStripGripStyle.Visible)]
    public ToolStripGripStyle GripStyle
    {
        get => _gripStyle;
        set
        {
            if (_gripStyle == value) return;
            _gripStyle = value;
            ItemsChanged();
        }
    }

    [Category("Layout")]
    [Description("Specifies the orientation of the grip on the ToolStrip.")]
    public Padding GripMargin
    {
        get => _gripMargin;
        set
        {
            if (_gripMargin == value) return;
            _gripMargin = value;
            ItemsChanged();
        }
    }

    [Browsable(false)]
    public Rectangle GripRectangle
    {
        get
        {
            if (_gripStyle != ToolStripGripStyle.Visible) return Rectangle.Empty;
            var area = base.DisplayRectangle;
            if (Orientation == Orientation.Vertical)
                return new Rectangle(area.Left, area.Top + GripMargin.Top, area.Width, GripThickness);
            int x = RightToLeft == RightToLeft.Yes
                ? ClientSize.Width - GripMargin.Right - GripThickness : area.Left + GripMargin.Left;
            return new Rectangle(x, area.Top, GripThickness, area.Height);
        }
    }

    public override Rectangle DisplayRectangle
    {
        get
        {
            var area = base.DisplayRectangle;
            if (!UsesStack || _gripStyle != ToolStripGripStyle.Visible) return area;
            if (Orientation == Orientation.Vertical)
            {
                int consumed = GripMargin.Vertical + GripThickness;
                return new Rectangle(area.Left, area.Top + consumed, area.Width, Math.Max(0, area.Height - consumed));
            }
            int width = GripMargin.Horizontal + GripThickness;
            return new Rectangle(area.Left + (RightToLeft == RightToLeft.Yes ? 0 : width),
                area.Top, Math.Max(0, area.Width - width), area.Height);
        }
    }

    [Browsable(false)]
    public ToolStripGripDisplayStyle GripDisplayStyle =>
        ResolvedLayoutStyle == ToolStripLayoutStyle.HorizontalStackWithOverflow ? ToolStripGripDisplayStyle.Vertical : ToolStripGripDisplayStyle.Horizontal;

    /// <summary>Reading this gives the resolved style: StackWithOverflow reports which way it stacked.</summary>
    [Category("Layout")]
    [Description("Specifies the layout orientation of the ToolStrip.")]
    public virtual ToolStripLayoutStyle LayoutStyle
    {
        get => ResolvedLayoutStyle;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ToolStripLayoutStyle));
            if (_layoutStyle == value) return;
            _layoutStyle = value;
            _layoutSettings = CreateLayoutSettings(value);
            OnLayoutStyleChanged(EventArgs.Empty);
            ItemsChanged();
        }
    }

    /// <summary>The style as set, before StackWithOverflow is resolved against the dock edge.</summary>
    internal ToolStripLayoutStyle LayoutStyleSetting => _layoutStyle;

    protected virtual void OnLayoutStyleChanged(EventArgs e) => LayoutStyleChanged?.Invoke(this, e);

    /// <summary>Horizontal unless the strip is docked to a side (or told to stack vertically).</summary>
    [Browsable(false)]
    public Orientation Orientation => ResolvedLayoutStyle == ToolStripLayoutStyle.VerticalStackWithOverflow ? Orientation.Vertical : Orientation.Horizontal;

    /// <summary>In a ToolStripPanel the strip follows the panel (a side one stands it up); elsewhere its dock decides.</summary>
    internal ToolStripLayoutStyle ResolvedLayoutStyle => _layoutStyle != ToolStripLayoutStyle.StackWithOverflow
        ? _layoutStyle
        : Parent is ToolStripPanel panel
            ? panel.Orientation == Orientation.Vertical ? ToolStripLayoutStyle.VerticalStackWithOverflow : ToolStripLayoutStyle.HorizontalStackWithOverflow
            : Dock is DockStyle.Left or DockStyle.Right ? ToolStripLayoutStyle.VerticalStackWithOverflow : ToolStripLayoutStyle.HorizontalStackWithOverflow;

    private bool _stretch;

    internal override bool SizedByParentLayout => Parent is ToolStripPanel;

    /// <summary>In a ToolStripPanel, the strip takes the rest of its row (a MenuStrip does by default).</summary>
    [DefaultValue(false)]
    [Category("Layout")]
    [Description("Specifies whether the ToolStrip stretches from end to end in the rafting container.")]
    public bool Stretch
    {
        get => _stretch;
        set
        {
            if (_stretch == value) return;
            _stretch = value;
            Parent?.PerformLayout(this, nameof(Stretch));
        }
    }

    [Category("Behavior")]
    [Description("Specifies the default direction for DropDowns to open.")]
    [Browsable(false)]
    public virtual ToolStripDropDownDirection DefaultDropDownDirection
    {
        get
        {
            if (_defaultDirection != ToolStripDropDownDirection.Default) return _defaultDirection;
            bool rtl = RightToLeft == RightToLeft.Yes;
            if (this is ToolStripDropDown) return rtl ? ToolStripDropDownDirection.Left : ToolStripDropDownDirection.Right;
            if (Orientation == Orientation.Vertical || Dock is DockStyle.Left or DockStyle.Right)
                return Dock == DockStyle.Right && !rtl ? ToolStripDropDownDirection.Left : ToolStripDropDownDirection.Right;
            if (Dock == DockStyle.Bottom) return rtl ? ToolStripDropDownDirection.AboveLeft : ToolStripDropDownDirection.AboveRight;
            return rtl ? ToolStripDropDownDirection.BelowLeft : ToolStripDropDownDirection.BelowRight;
        }
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ToolStripDropDownDirection));
            _defaultDirection = value;
        }
    }

    internal bool ShouldSerializeDefaultDropDownDirection() => _defaultDirection != ToolStripDropDownDirection.Default;

    internal bool ShouldSerializeGripMargin() => GripMargin != DefaultGripMargin;

    internal bool ShouldSerializeLayoutStyle() => _layoutStyle != ToolStripLayoutStyle.StackWithOverflow;

    /// <summary>ManagerRenderMode is the default; Custom is implied by setting Renderer, which is written instead.</summary>
    internal bool ShouldSerializeRenderMode() => _renderMode != ToolStripRenderMode.ManagerRenderMode && _renderMode != ToolStripRenderMode.Custom;

    public void ResetRenderMode() => RenderMode = ToolStripRenderMode.ManagerRenderMode;

    // --- overflow -----------------------------------------------------------------------

    [Category("Layout")]
    [Description("Indicates whether items can be sent to an overflow menu.")]
    [DefaultValue(true)]
    public bool CanOverflow
    {
        get => _canOverflow;
        set
        {
            if (_canOverflow == value) return;
            _canOverflow = value;
            ItemsChanged();
        }
    }

    [Browsable(false)]
    public ToolStripOverflowButton OverflowButton
    {
        get
        {
            if (_overflowButton != null) return _overflowButton;
            _overflowButton = new ToolStripOverflowButton(this);
            // Creating the overflow affordance triggers the first layout
            // even when a drop-down has no ordinary items yet.
            if (!_layingOutItems) PerformLayout(this, nameof(OverflowButton));
            return _overflowButton;
        }
    }

    internal bool OverflowButtonVisible { get; private set; }

    // --- events ---------------------------------------------------------------------------

    [Category("Action")]
    [Description("Occurs when the item is clicked.")]
    public event ToolStripItemClickedEventHandler? ItemClicked;

    [Category("Appearance")]
    [Description("Occurs when a ToolStripItem has been added to the ToolStrip's item collection.")]
    public event ToolStripItemEventHandler? ItemAdded;

    [Category("Appearance")]
    [Description("Occurs when a ToolStripItem has been removed from the ToolStrip's item collection.")]
    public event ToolStripItemEventHandler? ItemRemoved;
    public event EventHandler? RendererChanged;

    [Category("Appearance")]
    [Description("Occurs when the layout style of the ToolStrip has changed.")]
    public event EventHandler? LayoutStyleChanged;

    [Category("Appearance")]
    [Description("Occurs when the move handle needs repainting.")]
    public event PaintEventHandler? PaintGrip;

    protected virtual void OnPaintGrip(PaintEventArgs e) => PaintGrip?.Invoke(this, e);

    // --- layout ---------------------------------------------------------------------------

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override LayoutEngine LayoutEngine => ToolStripLayout.Instance;

    /// <summary>Runs the item layout; the LayoutEngine hook keeps Control's Layout event firing as usual.</summary>
    private sealed class ToolStripLayout : LayoutEngine
    {
        public static readonly ToolStripLayout Instance = new();

        public override bool Layout(object container, LayoutEventArgs layoutEventArgs)
        {
            var strip = (ToolStrip)container;
            strip.PerformItemLayout();
            strip.AdjustSizeToPreferred();
            return false;
        }
    }

    internal void PerformItemLayout()
    {
        if (_layingOutItems) return;
        _layingOutItems = true;
        _itemLayoutPending = false;
        try
        {
            _displayed.Clear();
            var args = new LayoutEventArgs(this, nameof(Items));
            foreach (var item in _items.ToArray()) item.OnLayout(args);
            SetDisplayedItems();
        }
        finally
        {
            _layingOutItems = false;
        }
        OnLayoutCompleted(EventArgs.Empty);
    }

    /// <summary>Places every available item; drop-downs and the overflow replace this with their own rules.</summary>
    protected virtual void SetDisplayedItems()
    {
        var display = DisplayRectangle;
        if (!UsesStack && OverflowButtonVisible) _overflowButton?.SetOverflowItems(Array.Empty<ToolStripItem>());
        switch (ResolvedLayoutStyle)
        {
            case ToolStripLayoutStyle.VerticalStackWithOverflow:
                LayoutStack(display, vertical: true);
                break;
            case ToolStripLayoutStyle.Flow:
                OverflowButtonVisible = false;
                FlowItems(display, arrange: true);
                break;
            case ToolStripLayoutStyle.Table:
                LayoutTable(display);
                break;
            default:
                LayoutStack(display, vertical: false);
                break;
        }
    }

    /// <summary>The size an item wants along the flow; across it, items stretch to the strip.</summary>
    private Size MeasureItem(ToolStripItem item, Rectangle display, bool vertical)
    {
        int across = vertical ? Math.Max(0, display.Width - item.Margin.Horizontal) : Math.Max(0, display.Height - item.Margin.Vertical);
        var pref = item.GetPreferredSize(vertical ? new Size(across, 0) : new Size(0, across));
        return vertical ? new Size(across, pref.Height) : new Size(pref.Width, across);
    }

    private void LayoutStack(Rectangle display, bool vertical)
    {
        var main = new List<ToolStripItem>();
        var overflow = new List<ToolStripItem>();
        foreach (ToolStripItem item in _items)
        {
            if (!item.Available)
            {
                item.Placement = ToolStripItemPlacement.None;
                continue;
            }
            if (_canOverflow && item.Overflow == ToolStripItemOverflow.Always) overflow.Add(item);
            else main.Add(item);
        }

        if (_gripStyle == ToolStripGripStyle.Visible)
        {
            _grip ??= new ToolStripGrip(this);
            _grip.SetBounds(GripRectangle);
            _displayed.Add(_grip);
        }

        int available = vertical ? display.Height : display.Width;
        int required = 0;
        var sizes = new Dictionary<ToolStripItem, Size>();
        foreach (var item in main)
        {
            var size = MeasureItem(item, display, vertical);
            sizes[item] = size;
            required += (vertical ? size.Height + item.Margin.Vertical : size.Width + item.Margin.Horizontal);
        }

        if (_canOverflow && (overflow.Count != 0 || required > available))
        {
            int room = available - OverflowButtonWidth;
            // Keep the source order even when forced and optional overflow are mixed.
            for (int i = main.Count - 1; i >= 0 && required > room; i--)
            {
                var item = main[i];
                if (item.Overflow == ToolStripItemOverflow.Never) continue;
                required -= vertical ? sizes[item].Height + item.Margin.Vertical : sizes[item].Width + item.Margin.Horizontal;
                main.RemoveAt(i);
                overflow.Add(item);
            }
            if (overflow.Count > 1)
            {
                var outside = new HashSet<ToolStripItem>(overflow);
                overflow.Clear();
                foreach (ToolStripItem item in _items) if (outside.Contains(item)) overflow.Add(item);
            }
        }
        OverflowButtonVisible = overflow.Count != 0;
        bool mirror = !vertical && RightToLeft == RightToLeft.Yes;
        if (OverflowButtonVisible)
        {
            // The overflow button is flush with the edge, including the end padding.
            int span = vertical ? ClientSize.Height - display.Top : mirror ? display.Right : ClientSize.Width - display.Left;
            available = span - OverflowButtonWidth;
        }
        int start = vertical ? display.Top : display.Left + (mirror && OverflowButtonVisible ? OverflowButtonWidth : 0);
        int end = start + available;

        foreach (var item in main)
        {
            var size = sizes[item];
            var margin = item.Margin;
            if ((item.Alignment == ToolStripItemAlignment.Right) != mirror)
            {
                if (vertical)
                {
                    end -= size.Height + margin.Bottom;
                    item.SetBounds(new Rectangle(display.Left + margin.Left, end, size.Width, size.Height));
                    end -= margin.Top;
                }
                else
                {
                    end -= size.Width + margin.Right;
                    item.SetBounds(new Rectangle(end, display.Top + margin.Top, size.Width, size.Height));
                    end -= margin.Left;
                }
            }
            else
            {
                if (vertical)
                {
                    start += margin.Top;
                    item.SetBounds(new Rectangle(display.Left + margin.Left, start, size.Width, size.Height));
                    start += size.Height + margin.Bottom;
                }
                else
                {
                    start += margin.Left;
                    item.SetBounds(new Rectangle(start, display.Top + margin.Top, size.Width, size.Height));
                    start += size.Width + margin.Right;
                }
            }
            item.Placement = ToolStripItemPlacement.Main;
            if (item.Alignment == ToolStripItemAlignment.Left) _displayed.Add(item);
        }
        for (int i = main.Count - 1; i >= 0; i--)
            if (main[i].Alignment == ToolStripItemAlignment.Right) _displayed.Add(main[i]);

        foreach (var item in overflow)
        {
            item.Placement = ToolStripItemPlacement.Overflow;
        }
        if (_overflowButton != null || OverflowButtonVisible)
        {
            var button = OverflowButton;
            button.SetOverflowItems(overflow);
            button.Available = OverflowButtonVisible;
            button.Placement = OverflowButtonVisible ? ToolStripItemPlacement.Main : ToolStripItemPlacement.None;
            if (OverflowButtonVisible)
            {
                button.SetBounds(vertical
                    ? new Rectangle(0, ClientSize.Height - OverflowButtonWidth, ClientSize.Width, OverflowButtonWidth)
                    : new Rectangle(mirror ? 0 : ClientSize.Width - OverflowButtonWidth, 0, OverflowButtonWidth, ClientSize.Height));
                _displayed.Add(button);
            }
        }
    }

    /// <summary>
    /// The row layout StatusStrip uses: every item keeps its preferred width except Spring labels,
    /// which share what is left over equally.
    /// </summary>
    private void LayoutTable(Rectangle display)
    {
        OverflowButtonVisible = false;
        var items = new List<ToolStripItem>();
        foreach (ToolStripItem item in _items)
        {
            if (item.Available) items.Add(item);
            else item.Placement = ToolStripItemPlacement.None;
        }

        int fixedWidth = 0, springs = 0;
        var sizes = new Dictionary<ToolStripItem, Size>();
        foreach (ToolStripItem item in items)
        {
            var size = MeasureItem(item, display, vertical: false);
            sizes[item] = size;
            if (item is ToolStripStatusLabel { Spring: true }) springs++;
            else fixedWidth += size.Width + item.Margin.Horizontal;
        }

        int remaining = Math.Max(0, display.Width - fixedWidth);
        foreach (ToolStripItem item in items)
        {
            if (item is ToolStripStatusLabel { Spring: true }) remaining -= item.Margin.Horizontal;
        }
        int springWidth = springs > 0 ? Math.Max(0, remaining / springs) : 0;
        int extra = springs > 0 ? Math.Max(0, remaining - springWidth * springs) : 0;

        bool mirror = RightToLeft == RightToLeft.Yes;
        int x = mirror ? display.Right : display.Left;
        foreach (ToolStripItem item in items)
        {
            var size = sizes[item];
            var margin = item.Margin;
            int width = size.Width;
            if (item is ToolStripStatusLabel { Spring: true })
            {
                width = springWidth + extra;
                extra = 0;
            }
            x += mirror ? -margin.Right - width : margin.Left;
            item.SetBounds(new Rectangle(x, display.Top + margin.Top, width, size.Height));
            item.Placement = ToolStripItemPlacement.Main;
            _displayed.Add(item);
            x += mirror ? -margin.Left : width + margin.Right;
        }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        EnsureItemLayout();
        if (ResolvedLayoutStyle == ToolStripLayoutStyle.Flow)
        {
            var content = new Size(Math.Max(0, proposedSize.Width - Padding.Horizontal), Math.Max(0, proposedSize.Height - Padding.Vertical));
            return FlowItems(new Rectangle(Point.Empty, content), arrange: false) + Padding.Size;
        }
        bool vertical = Orientation == Orientation.Vertical;
        int along = 0, across = 0;
        foreach (ToolStripItem item in _items)
        {
            if (!item.Available) continue;
            var size = item.GetPreferredSize(Size.Empty);
            if (vertical)
            {
                along += size.Height + item.Margin.Vertical;
                across = Math.Max(across, size.Width + item.Margin.Horizontal);
            }
            else
            {
                along += size.Width + item.Margin.Horizontal;
                across = Math.Max(across, size.Height + item.Margin.Vertical);
            }
        }
        var padding = Padding;
        // No items: WinForms takes the default size (less padding) and adds its 2 pixels after the items, so a
        // new ToolStrip comes out 111 x 25 (a vertical one turned).
        if (_items.Count == 0)
        {
            var empty = vertical ? DefaultSize : DefaultSize - padding.Size;
            along = empty.Width;
            across = empty.Height;
        }
        along += 2;
        if (_gripStyle == ToolStripGripStyle.Visible)
        {
            along += GripThickness + (vertical ? _gripMargin.Vertical : _gripMargin.Horizontal);
        }
        // WinForms' GetPreferredSizeHorizontal: the default size (less padding) is the minimum
        // across the strip, so a strip of short items keeps its 25px (a StatusStrip its 22px).
        // GetPreferredSizeVertical has no such minimum: a strip standing up is as wide as its widest item.
        var minimum = DefaultSize - padding.Size;
        if (!vertical) across = Math.Max(across, minimum.Height);
        Size preferred = vertical ? new Size(across, along) : new Size(along, across);
        // A dimension of one is the dock layout's unconstrained sentinel.
        int width = proposedSize.Width, height = proposedSize.Height;
        if (width > 1) preferred.Width = Math.Min(preferred.Width, Math.Max(0, width - (UsesStack ? padding.Horizontal : 0)));
        if (height > 1) preferred.Height = Math.Min(preferred.Height, Math.Max(0, height - (UsesStack ? padding.Vertical : 0)));
        return ConstrainPreferredSize(preferred + padding.Size);
    }

    // --- painting ---------------------------------------------------------------------------

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Renderer.DrawToolStripBackground(new ToolStripRenderEventArgs(e.Graphics, this, ClientRectangle, BackColor));
        if (UsesStack && _gripStyle == ToolStripGripStyle.Visible)
        {
            Renderer.DrawGrip(new ToolStripGripRenderEventArgs(e.Graphics, this));
            OnPaintGrip(e);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // No layout here: it can attach a hosted control, and mutating the tree while painting
        // is exactly what a retained-mode backend forbids. Pending layout is flushed by
        // PerformLayout before the frame; painting one stale frame is harmless.
        foreach (ToolStripItem item in _displayed)
        {
            if (item != _grip) PaintItem(e, item);
        }
        Renderer.DrawToolStripBorder(new ToolStripRenderEventArgs(e.Graphics, this, ClientRectangle, BackColor));
        base.OnPaint(e);
    }

    /// <summary>Paints one item with the Graphics translated to its origin, as WinForms does.</summary>
    private protected void PaintItem(PaintEventArgs e, ToolStripItem item)
    {
        var bounds = item.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0 || !bounds.IntersectsWith(e.ClipRectangle)) return;

        var canvas = e.Graphics.Canvas;
        int saved = canvas.Save();
        canvas.ClipRect(new SkiaSharp.SKRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom), SkiaSharp.SKClipOperation.Intersect, false);
        canvas.Translate(bounds.X, bounds.Y);
        using (var g = Graphics.FromCanvas(canvas))
        using (var args = new PaintEventArgs(g, new Rectangle(Point.Empty, bounds.Size)))
        {
            item.PaintItem(args);
        }
        canvas.RestoreToCount(saved);
    }

    // --- input ---------------------------------------------------------------------------------

    /// <summary>The item under a point in client coordinates, or null.</summary>
    public ToolStripItem? GetItemAt(Point point)
    {
        EnsureItemLayout();
        foreach (ToolStripItem item in _displayed)
        {
            if (item.Bounds.Contains(point)) return item;
        }
        return null;
    }

    public ToolStripItem? GetItemAt(int x, int y) => GetItemAt(new Point(x, y));

    /// <summary>The next selectable item in the given direction, wrapping at the ends (WinForms' GetNextItem).</summary>
    public virtual ToolStripItem? GetNextItem(ToolStripItem? start, ArrowDirection direction)
    {
        if (!Enum.IsDefined(direction))
            throw new InvalidEnumArgumentException(nameof(direction), (int)direction, typeof(ArrowDirection));

        var items = DisplayedItems;
        if (items.Count == 0) return null;
        bool forward = direction is ArrowDirection.Right or ArrowDirection.Down;
        int step = forward ? 1 : -1;
        int index = start == null ? -1 : items.IndexOf(start);
        if (direction is ArrowDirection.Down or ArrowDirection.Up)
        {
            // In a multi-row strip, move to the nearest button in the next row.
            if (start != null)
            {
                var origin = start.Bounds;
                ToolStripItem? best = null;
                long nearest = long.MaxValue;
                foreach (ToolStripItem item in items)
                {
                    if (item == start || !CanNavigate(item)) continue;
                    var bounds = item.Bounds;
                    if (forward ? bounds.Top < origin.Bottom : bounds.Bottom > origin.Top) continue;
                    long dx = bounds.Left + bounds.Width / 2L - origin.Left - origin.Width / 2L;
                    long dy = bounds.Top + bounds.Height / 2L - origin.Top - origin.Height / 2L;
                    long distance = dx * dx + dy * dy;
                    if (distance < nearest)
                    {
                        nearest = distance;
                        best = item;
                    }
                }
                if (best != null) return best;
            }
            index = -1;
        }
        else if (start != null && index < 0) return null;

        if (index < 0) index = forward ? -1 : 0;
        for (int i = 0; i < items.Count; i++)
        {
            index = (index + step + items.Count) % items.Count;
            if (CanNavigate(items[index])) return items[index];
        }
        return null;

        static bool CanNavigate(ToolStripItem item) => item.CanSelect && item.Available && item.Enabled;
    }

    internal ToolStripItem? SelectedItemInternal => _selectedItem;

    /// <summary>Used by the layouts derived strips write themselves (drop-downs, overflow).</summary>
    private protected void AddDisplayedItem(ToolStripItem item) => _displayed.Add(item);

    internal virtual void SelectItem(ToolStripItem? item)
    {
        if (_selectedItem == item) return;
        _selectedItem?.SetSelected(false);
        _selectedItem = item;
        item?.SetSelected(true);
        UpdateItemToolTip(item);
    }

    /// <summary>Where the grip was taken, while the strip is dragged about its ToolStripPanel; null otherwise.</summary>
    private Point? _gripGrab;

    protected override void OnMouseDown(MouseEventArgs mea)
    {
        if (mea.Button == MouseButtons.Left && Parent is ToolStripPanel { Locked: false } && !IsAncestorSiteInDesignMode
            && UsesStack && _gripStyle == ToolStripGripStyle.Visible && GripRectangle.Contains(mea.Location))
        {
            _gripGrab = mea.Location;
            OnBeginDrag(EventArgs.Empty);
            base.OnMouseDown(mea);
            return;
        }
        var item = GetItemAt(mea.Location);
        if (item != null && item.Enabled && item.CanSelect)
        {
            _pressedItem = item;
            SelectItem(item);
            item.HandleMouseDown(Translate(mea, item));
        }
        base.OnMouseDown(mea);
    }

    protected override void OnMouseUp(MouseEventArgs mea)
    {
        EndGripDrag();
        var pressed = _pressedItem;
        _pressedItem = null;
        if (pressed != null)
        {
            pressed.HandleMouseUp(Translate(mea, pressed));
        }
        base.OnMouseUp(mea);
    }

    protected override void OnMouseMove(MouseEventArgs mea)
    {
        if (_gripGrab is { } grab)
        {
            if ((mea.Button & MouseButtons.Left) == 0 || Parent is not ToolStripPanel)
            {
                EndGripDrag();
            }
            else
            {
                ToolStripPanel.Drag(this, PointToForm(mea.Location), grab);
                // Into another panel the strip lost the mouse with its old parent: it keeps it for the rest of the drag.
                if (_gripGrab != null && !Capture) Capture = true;
                base.OnMouseMove(mea);
                return;
            }
        }
        var item = GetItemAt(mea.Location);
        if (item != null && !item.CanSelect) item = null;
        if (item != null || ClearsSelectionOffItems) SelectItem(item);
        if (item != null) item.HandleMouseMove(Translate(mea, item));
        base.OnMouseMove(mea);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_pressedItem == null && ClearsSelectionOffItems) SelectItem(null);
        base.OnMouseLeave(e);
    }

    /// <summary>Whether the mouse moving off every item (onto padding, a separator, or out of the strip) drops the selection.</summary>
    private protected virtual bool ClearsSelectionOffItems => true;

    private static MouseEventArgs Translate(MouseEventArgs e, ToolStripItem item) =>
        new MouseEventArgs(e.Button, e.Clicks, e.X - item.Bounds.X, e.Y - item.Bounds.Y, e.Delta);

    // --- item tool tips --------------------------------------------------------------------------

    private void UpdateItemToolTip(ToolStripItem? item)
    {
        if (!ShowItemToolTips)
        {
            _toolTipItem = null;
            return;
        }
        if (ReferenceEquals(_toolTipItem, item)) return;
        _toolTipItem = item;
        _itemToolTip ??= new ToolTip();
        var text = item?.ToolTipText;
        if (string.IsNullOrEmpty(text) && item is { AutoToolTip: true }) text = item.Text;
        if (string.IsNullOrEmpty(text)) _itemToolTip.SetToolTip(this, null);
        else _itemToolTip.SetToolTip(this, text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ToolStripManager.Unregister(this);
            ToolStripManager.ClearMergeHistory(this);
            _itemToolTip?.Dispose();
            SuspendLayout();
            foreach (var item in _items.ToArray()) item.Dispose();
            _overflowButton?.Dispose();
            _grip?.Dispose();
            _displayed.Clear();
            ResumeLayout(false);
        }
        base.Dispose(disposing);
    }

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Layout")]
    [DefaultValue(false)]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override bool AutoScroll { get => base.AutoScroll; set => base.AutoScroll = value; }

    [Category("Layout")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Size AutoScrollMargin { get => base.AutoScrollMargin; set => base.AutoScrollMargin = value; }

    [Category("Layout")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Size AutoScrollMinSize { get => base.AutoScrollMinSize; set => base.AutoScrollMinSize = value; }

    [Category("Layout")]
    [DefaultValue(true)]
    [Localizable(true)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool AutoSize { get => base.AutoSize; set => base.AutoSize = value; }

    [Category("Focus")]
    [DefaultValue(false)]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new bool CausesValidation { get => base.CausesValidation; set => base.CausesValidation = value; }

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new ControlCollection Controls => base.Controls;

    [Category("Appearance")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Cursor Cursor { get => base.Cursor; set => base.Cursor = value; }

    [Category("Layout")]
    [DefaultValue(DockStyle.Top)]
    [Localizable(true)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override DockStyle Dock { get => base.Dock; set => base.Dock = value; }

    [Category("Appearance")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override Color ForeColor { get => base.ForeColor; set => base.ForeColor = value; }

    [Category("Behavior")]
    [DefaultValue(false)]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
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

    [Category("Behavior")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event ControlEventHandler? ControlAdded
    {
        add => base.ControlAdded += value;
        remove => base.ControlAdded -= value;
    }

    [Category("Behavior")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event ControlEventHandler? ControlRemoved
    {
        add => base.ControlRemoved += value;
        remove => base.ControlRemoved -= value;
    }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? CursorChanged
    {
        add => base.CursorChanged += value;
        remove => base.CursorChanged -= value;
    }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? ForeColorChanged
    {
        add => base.ForeColorChanged += value;
        remove => base.ForeColorChanged -= value;
    }

    // Preserve the parameter names exposed to callers of this WinForms type.
    protected override bool ProcessCmdKey(ref Message m, Keys keyData) => base.ProcessCmdKey(ref m, keyData);
    protected override void OnLayout(LayoutEventArgs e) => base.OnLayout(e);
    public new Control? GetChildAtPoint(Point point) => base.GetChildAtPoint(point);
    public new Control? GetChildAtPoint(Point pt, GetChildAtPointSkip skipValue) => base.GetChildAtPoint(pt, skipValue);
    protected override void SetVisibleCore(bool visible) => base.SetVisibleCore(visible);
}

internal sealed class ToolStripGrip : ToolStripItem
{
    internal ToolStripGrip(ToolStrip parent) => Parent = parent;
    public override bool CanSelect => false;
}

/// <summary>The chevron at the end of a full strip; its drop-down holds the items that did not fit.</summary>
[Design.ToolStripItemDesignerAvailability(Design.ToolStripItemDesignerAvailability.None)]
public class ToolStripOverflowButton : ToolStripDropDownButton
{
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new bool RightToLeftAutoMirrorImage { get => base.RightToLeftAutoMirrorImage; set => base.RightToLeftAutoMirrorImage = value; }

    private readonly ToolStrip _parentStrip;

    internal ToolStripOverflowButton(ToolStrip parentToolStrip)
    {
        _parentStrip = parentToolStrip;
        Parent = parentToolStrip;
        Available = false;
        SetBounds(new Rectangle(0, 0, ToolStrip.OverflowButtonWidth, parentToolStrip.Height));
        Alignment = ToolStripItemAlignment.Right;
    }

    protected override bool DefaultAutoToolTip => true;

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool HasDropDownItems => DropDown is ToolStripOverflow { HasItems: true };

    protected override ToolStripDropDown CreateDefaultDropDown() => new ToolStripOverflow(this);

    internal void SetOverflowItems(IReadOnlyList<ToolStripItem> items)
    {
        var dropDown = DropDown;
        // The items stay owned by the strip; the overflow only borrows them for display.
        ((ToolStripOverflow)dropDown).SetItems(items);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var renderer = _parentStrip.Renderer;
        renderer.DrawOverflowButtonBackground(new ToolStripItemRenderEventArgs(e.Graphics, this));
        var bounds = new Rectangle(Point.Empty, Size);
        renderer.DrawArrow(new ToolStripArrowRenderEventArgs(e.Graphics, this, bounds, Enabled ? ForeColor : Theme.DisabledText,
            _parentStrip.Orientation == Orientation.Horizontal ? ArrowDirection.Down : ArrowDirection.Right));
    }

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Behavior")]
    [DefaultValue(true)]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new bool AutoToolTip { get => base.AutoToolTip; set => base.AutoToolTip = value; }
}
