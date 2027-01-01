using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class ToolStrip
{
    private LayoutSettings? _layoutSettings;
    private ToolStripTextDirection _textDirection = ToolStripTextDirection.Horizontal;

    [Category("Behavior")]
    [Description("Allows a click on an inactive window to activate a tool strip item.")]
    [DefaultValue(false)]
    public bool AllowClickThrough { get; set; }

    [Browsable(false)]
    public virtual bool IsCurrentlyDragging => _gripGrab != null;

    [Browsable(false)]
    public bool IsDropDown => this is ToolStripDropDown;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [DefaultValue(null)]
    public LayoutSettings? LayoutSettings
    {
        get => _layoutSettings;
        set
        {
            if (ReferenceEquals(_layoutSettings, value)) return;
            _layoutSettings = value;
            ItemsChanged();
        }
    }

    protected virtual LayoutSettings? CreateLayoutSettings(ToolStripLayoutStyle layoutStyle) => layoutStyle switch
    {
        ToolStripLayoutStyle.Flow => new FlowLayoutSettings(this),
        ToolStripLayoutStyle.Table => new TableLayoutSettings(this),
        _ => null,
    };

    protected internal virtual Size MaxItemSize => DisplayRectangle.Size;

    private bool UsesStack => ResolvedLayoutStyle is ToolStripLayoutStyle.HorizontalStackWithOverflow
        or ToolStripLayoutStyle.VerticalStackWithOverflow;

    [Category("Appearance")]
    [Description("The direction in which text is drawn on the strip.")]
    [DefaultValue(ToolStripTextDirection.Horizontal)]
    public virtual ToolStripTextDirection TextDirection
    {
        get => _textDirection == ToolStripTextDirection.Inherit ? ToolStripTextDirection.Horizontal : _textDirection;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ToolStripTextDirection));
            if (_textDirection == value) return;
            _textDirection = value;
            ItemsChanged();
        }
    }

    [Category("Behavior")]
    [Description("Occurs when dragging the strip begins.")]
    public event EventHandler? BeginDrag;

    [Category("Behavior")]
    [Description("Occurs when dragging the strip ends.")]
    public event EventHandler? EndDrag;

    [Category("Appearance")]
    [Description("Occurs after the strip has laid out its items.")]
    public event EventHandler? LayoutCompleted;

    protected virtual void OnBeginDrag(EventArgs e) => BeginDrag?.Invoke(this, e);
    protected virtual void OnEndDrag(EventArgs e) => EndDrag?.Invoke(this, e);
    protected virtual void OnLayoutCompleted(EventArgs e) => LayoutCompleted?.Invoke(this, e);

    private void EndGripDrag()
    {
        if (!_gripGrab.HasValue) return;
        _gripGrab = null;
        OnEndDrag(EventArgs.Empty);
    }

    public void ResetMinimumSize() => MinimumSize = DefaultMinimumSize;

    protected internal void SetItemLocation(ToolStripItem item, Point location)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Owner != this) throw new NotSupportedException("The item is not owned by this strip.");
        item.SetBounds(new Rectangle(location, item.Bounds.Size));
    }

    protected static void SetItemParent(ToolStripItem item, ToolStrip? parent)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.Parent = parent;
    }

    protected virtual void RestoreFocus()
    {
        var control = FindForm()?.ActiveControl;
        if (control != null && !Contains(control) && control.CanFocus) control.Focus();
    }

    private Size FlowItems(Rectangle display, bool arrange)
    {
        var settings = LayoutSettings as FlowLayoutSettings;
        var direction = settings?.FlowDirection ?? FlowDirection.LeftToRight;
        bool vertical = direction is FlowDirection.TopDown or FlowDirection.BottomUp;
        bool reverse = direction is FlowDirection.RightToLeft or FlowDirection.BottomUp;
        int limit = vertical ? display.Height : display.Width;
        int along = 0, across = 0, rowHeight = 0, longest = 0;
        bool nextLine = false;
        foreach (ToolStripItem item in _items)
        {
            if (!item.Available)
            {
                if (arrange) item.Placement = ToolStripItemPlacement.None;
                continue;
            }

            var margin = item.Margin;
            var size = item.GetPreferredSize(Size.Empty);
            int length = vertical ? size.Height + margin.Vertical : size.Width + margin.Horizontal;
            int thickness = vertical ? size.Width + margin.Horizontal : size.Height + margin.Vertical;
            if (along != 0 && settings?.WrapContents != false && (nextLine || (limit > 0 && along + length > limit)))
            {
                across += rowHeight;
                along = rowHeight = 0;
            }

            if (arrange)
            {
                int offset = reverse ? limit - along - length : along;
                int x = display.X + margin.Left + (vertical ? across : offset);
                int y = display.Y + margin.Top + (vertical ? offset : across);
                if (RightToLeft == RightToLeft.Yes) x = display.Right - (x - display.Left) - size.Width;
                item.SetBounds(new Rectangle(x, y, size.Width, size.Height));
                item.Placement = ToolStripItemPlacement.Main;
                _displayed.Add(item);
            }
            along += length;
            longest = Math.Max(longest, along);
            rowHeight = Math.Max(rowHeight, thickness);
            nextLine = settings?.GetFlowBreak(item) == true;
        }

        return vertical ? new Size(across + rowHeight, longest) : new Size(longest, across + rowHeight);
    }
}
