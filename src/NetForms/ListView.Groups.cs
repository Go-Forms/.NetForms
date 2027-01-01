using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public enum ListViewGroupCollapsedState
{
    Default,
    Expanded,
    Collapsed
}

public class ListViewGroupEventArgs : EventArgs
{
    public ListViewGroupEventArgs(int groupIndex) => GroupIndex = groupIndex;
    public int GroupIndex { get; }
}

public partial class ListView
{
    private ImageList? _groupImages;
    private readonly List<(ListViewGroup? Group, int Start, int Count)> _sections = new();
    private readonly List<(ListViewGroup Group, Rectangle Bounds)> _groupFooters = new();

    [Category("Behavior")]
    [Description("The list of images used in group headers.")]
    [DefaultValue(null)]
    public ImageList? GroupImageList
    {
        get => _groupImages;
        set
        {
            if (_groupImages == value) return;
            if (_groupImages != null) _groupImages.Disposed -= GroupImagesDisposed;
            _groupImages = value;
            if (_groupImages != null) _groupImages.Disposed += GroupImagesDisposed;
            InvalidateLayout();
        }
    }

    private void GroupImagesDisposed(object? sender, EventArgs e) => GroupImageList = null;

    [Category("Behavior")]
    [Description("Occurs when a group is collapsed or expanded.")]
    public event EventHandler<ListViewGroupEventArgs>? GroupCollapsedStateChanged;
    protected virtual void OnGroupCollapsedStateChanged(ListViewGroupEventArgs e) => GroupCollapsedStateChanged?.Invoke(this, e);

    [Category("Action")]
    [Description("Occurs when a group task link is clicked.")]
    public event EventHandler<ListViewGroupEventArgs>? GroupTaskLinkClick;
    protected virtual void OnGroupTaskLinkClick(ListViewGroupEventArgs e) => GroupTaskLinkClick?.Invoke(this, e);

    internal void GroupCollapsed(ListViewGroup group)
    {
        InvalidateLayout();
        OnGroupCollapsedStateChanged(new ListViewGroupEventArgs(_groups.IndexOf(group)));
    }

    private void BuildDisplayOrder()
    {
        _sections.Clear();
        bool grouped = _showGroups && _groups.Count > 0 && _view != View.List;
        if (!grouped)
        {
            for (int i = 0; i < _items.Count; i++) _order.Add(i);
            _sections.Add((null, 0, _order.Count));
            return;
        }

        var groups = new Dictionary<ListViewGroup, List<int>>();
        var other = new List<int>();
        for (int i = 0; i < _items.Count; i++)
        {
            var group = _items[i].Group;
            if (group?.ListView != this) { other.Add(i); continue; }
            if (!groups.TryGetValue(group, out var items)) groups[group] = items = new List<int>();
            items.Add(i);
        }
        foreach (ListViewGroup group in _groups)
        {
            if (!groups.TryGetValue(group, out var items)) continue;
            int start = _order.Count;
            if (group.CollapsedState != ListViewGroupCollapsedState.Collapsed) _order.AddRange(items);
            _sections.Add((group, start, _order.Count - start));
        }
        if (other.Count > 0)
        {
            _sections.Add((null, _order.Count, other.Count));
            _order.AddRange(other);
        }
    }

    private int GroupImageIndex(ListViewGroup group) => group.TitleImageKey.Length > 0
        ? _groupImages?.Images.IndexOfKey(group.TitleImageKey) ?? -1 : group.TitleImageIndex;

    private int AddGroupHeader(ListViewGroup? group, int width, int y)
    {
        if (group == null) return y;
        int height = Font.Height + 6 + (group.Subtitle.Length == 0 ? 0 : Font.Height);
        if (_groupImages != null && (uint)GroupImageIndex(group) < (uint)_groupImages.Images.Count)
            height = Math.Max(height, _groupImages.ImageSize.Height + 4);
        _groupBands.Add((group, new Rectangle(0, y, width, height)));
        return y + height;
    }

    private int AddGroupFooter(ListViewGroup? group, int width, int y)
    {
        if (group == null || group.Footer.Length == 0 || group.CollapsedState == ListViewGroupCollapsedState.Collapsed) return y;
        int height = Font.Height + 4;
        _groupFooters.Add((group, new Rectangle(0, y, width, height)));
        return y + height;
    }

    private Rectangle TaskLinkBounds(ListViewGroup group, Rectangle bounds)
    {
        if (group.TaskLink.Length == 0) return Rectangle.Empty;
        int width = Math.Min(Math.Max(0, bounds.Width - 20), TextRenderer.MeasureText(group.TaskLink, Font).Width + 4);
        return new Rectangle(bounds.Right - width - 4, bounds.Top, width, bounds.Height);
    }

    private bool HandleGroupClick(Point point)
    {
        if (!ItemsRectangle.Contains(point)) return false;
        foreach (var (group, band) in _groupBands)
        {
            var bounds = ContentToClient(band);
            if (!bounds.Contains(point)) continue;
            if (TaskLinkBounds(group, bounds).Contains(point))
                OnGroupTaskLinkClick(new ListViewGroupEventArgs(_groups.IndexOf(group)));
            else if (point.X - bounds.Left < 18 && group.CollapsedState != ListViewGroupCollapsedState.Default)
                group.CollapsedState = group.CollapsedState == ListViewGroupCollapsedState.Collapsed
                    ? ListViewGroupCollapsedState.Expanded : ListViewGroupCollapsedState.Collapsed;
            return true;
        }
        return false;
    }

    private static TextFormatFlags GroupFlags(HorizontalAlignment alignment) => TextFormatFlags.VerticalCenter |
        TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | (alignment switch
        {
            HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
            HorizontalAlignment.Right => TextFormatFlags.Right,
            _ => TextFormatFlags.Left
        });

    private void PaintGroupBand(Graphics g, ListViewGroup group, Rectangle bounds)
    {
        int x = bounds.Left + 4;
        if (group.CollapsedState != ListViewGroupCollapsedState.Default)
        {
            int y = bounds.Top + bounds.Height / 2;
            using var brush = new SolidBrush(Theme.Accent);
            g.FillPolygon(brush, group.CollapsedState == ListViewGroupCollapsedState.Collapsed
                ? new[] { new Point(x, y - 4), new Point(x, y + 4), new Point(x + 5, y) }
                : new[] { new Point(x, y - 2), new Point(x + 8, y - 2), new Point(x + 4, y + 3) });
            x += 14;
        }

        int image = GroupImageIndex(group);
        if (_groupImages != null && (uint)image < (uint)_groupImages.Images.Count)
        {
            _groupImages.Draw(g, x, bounds.Y + (bounds.Height - _groupImages.ImageSize.Height) / 2, image);
            x += _groupImages.ImageSize.Width + 4;
        }

        var task = TaskLinkBounds(group, bounds);
        if (!task.IsEmpty) TextRenderer.DrawText(g, group.TaskLink, Font, task, Theme.Accent, GroupFlags(HorizontalAlignment.Right));
        var text = new Rectangle(x, bounds.Y, Math.Max(0, bounds.Right - x - task.Width - 6), bounds.Height);
        if (group.Subtitle.Length != 0)
        {
            text.Height -= Font.Height;
            var subtitle = new Rectangle(text.X, text.Bottom - 2, text.Width, Font.Height);
            TextRenderer.DrawText(g, group.Subtitle, Font, subtitle, ForeColor, GroupFlags(group.HeaderAlignment));
        }
        using var font = new Font(Font, FontStyle.Bold);
        TextRenderer.DrawText(g, group.Header, font, text, Theme.Accent, GroupFlags(group.HeaderAlignment));
        using var pen = new Pen(Theme.StripSeparator);
        g.DrawLine(pen, bounds.X + 2, bounds.Bottom - 2, bounds.Right - 2, bounds.Bottom - 2);
    }
}
