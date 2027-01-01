using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public enum SearchDirectionHint
{
    Left = 37,
    Up = 38,
    Right = 39,
    Down = 40
}

public delegate void RetrieveVirtualItemEventHandler(object? sender, RetrieveVirtualItemEventArgs e);
public delegate void CacheVirtualItemsEventHandler(object? sender, CacheVirtualItemsEventArgs e);
public delegate void SearchForVirtualItemEventHandler(object? sender, SearchForVirtualItemEventArgs e);
public delegate void ListViewVirtualItemsSelectionRangeChangedEventHandler(object? sender, ListViewVirtualItemsSelectionRangeChangedEventArgs e);

public class RetrieveVirtualItemEventArgs : EventArgs
{
    public RetrieveVirtualItemEventArgs(int itemIndex) => ItemIndex = itemIndex;
    public int ItemIndex { get; }
    public ListViewItem? Item { get; set; }
}

public class CacheVirtualItemsEventArgs : EventArgs
{
    public CacheVirtualItemsEventArgs(int startIndex, int endIndex) => (StartIndex, EndIndex) = (startIndex, endIndex);
    public int StartIndex { get; }
    public int EndIndex { get; }
}

public class SearchForVirtualItemEventArgs : EventArgs
{
    public SearchForVirtualItemEventArgs(bool isTextSearch, bool isPrefixSearch, bool includeSubItemsInSearch,
        string? text, Point startingPoint, SearchDirectionHint direction, int startIndex)
    {
        IsTextSearch = isTextSearch;
        IsPrefixSearch = isPrefixSearch;
        IncludeSubItemsInSearch = includeSubItemsInSearch;
        Text = text ?? string.Empty;
        StartingPoint = startingPoint;
        Direction = direction;
        StartIndex = startIndex;
    }

    public bool IsTextSearch { get; }
    public bool IsPrefixSearch { get; }
    public bool IncludeSubItemsInSearch { get; }
    public string Text { get; }
    public Point StartingPoint { get; }
    public SearchDirectionHint Direction { get; }
    public int StartIndex { get; }
    public int Index { get; set; } = -1;
}

public class ListViewVirtualItemsSelectionRangeChangedEventArgs : EventArgs
{
    public ListViewVirtualItemsSelectionRangeChangedEventArgs(int startIndex, int endIndex, bool isSelected) =>
        (StartIndex, EndIndex, IsSelected) = (startIndex, endIndex, isSelected);
    public int StartIndex { get; }
    public int EndIndex { get; }
    public bool IsSelected { get; }
}

public partial class ListView
{
    private bool _virtualMode;
    private int _virtualListSize;
    private Size _virtualCell;
    private int _virtualStride;
    private readonly VirtualSelection _virtualSelection = new();

    [Category("Behavior")]
    [Description("Obtains items on demand through RetrieveVirtualItem.")]
    [DefaultValue(false)]
    public bool VirtualMode
    {
        get => _virtualMode;
        set
        {
            if (_virtualMode == value) return;
            if (value && _view == View.Tile) throw new NotSupportedException("Tile view does not support virtual mode.");
            if (value && _items.Count != 0) throw new InvalidOperationException("The Items collection must be empty before enabling virtual mode.");
            _virtualMode = value;
            _scroll = Point.Empty;
            _virtualSelection.Clear();
            _selection.Clear();
            _focused = _anchor = null;
            InvalidateLayout();
        }
    }

    [Category("Behavior")]
    [Description("The number of items supplied in virtual mode.")]
    [DefaultValue(0)]
    public int VirtualListSize
    {
        get => _virtualListSize;
        set
        {
            if (value < 0) throw new ArgumentException("The virtual list size cannot be negative.", nameof(value));
            if (value == _virtualListSize) return;
            _virtualListSize = value;
            if (!_virtualMode) return;
            if (_focused?.Index >= value) _focused = null;
            if (_anchor?.Index >= value) _anchor = null;
            bool selectionChanged = _virtualSelection.Trim(value);
            InvalidateLayout();
            if (selectionChanged) OnSelectedIndexChanged(EventArgs.Empty);
        }
    }

    [Category("Action")]
    [Description("Requests an item for a virtual index.")]
    public event RetrieveVirtualItemEventHandler? RetrieveVirtualItem;
    protected virtual void OnRetrieveVirtualItem(RetrieveVirtualItemEventArgs e) => RetrieveVirtualItem?.Invoke(this, e);

    [Category("Action")]
    [Description("Indicates which items are about to be drawn.")]
    public event CacheVirtualItemsEventHandler? CacheVirtualItems;
    protected virtual void OnCacheVirtualItems(CacheVirtualItemsEventArgs e) => CacheVirtualItems?.Invoke(this, e);

    [Category("Action")]
    [Description("Requests the index of a matching virtual item.")]
    public event SearchForVirtualItemEventHandler? SearchForVirtualItem;
    protected virtual void OnSearchForVirtualItem(SearchForVirtualItemEventArgs e) => SearchForVirtualItem?.Invoke(this, e);

    [Category("Behavior")]
    [Description("Occurs when the selection of a range of virtual items changes.")]
    public event ListViewVirtualItemsSelectionRangeChangedEventHandler? VirtualItemsSelectionRangeChanged;
    protected virtual void OnVirtualItemsSelectionRangeChanged(ListViewVirtualItemsSelectionRangeChangedEventArgs e) =>
        VirtualItemsSelectionRangeChanged?.Invoke(this, e);

    private ListViewItem RetrieveItem(int index)
    {
        if ((uint)index >= (uint)_virtualListSize) throw new ArgumentOutOfRangeException(nameof(index));
        var args = new RetrieveVirtualItemEventArgs(index);
        OnRetrieveVirtualItem(args);
        var item = args.Item ?? throw new InvalidOperationException("RetrieveVirtualItem must supply a ListViewItem.");
        item.ListView = this;
        item.VirtualIndex = index;
        return item;
    }

    private ListViewItem? SearchVirtual(SearchForVirtualItemEventArgs args)
    {
        OnSearchForVirtualItem(args);
        return (uint)args.Index < (uint)_virtualListSize ? RetrieveItem(args.Index) : null;
    }

    private static int PixelExtent(long pixels) => (int)Math.Min(int.MaxValue, pixels);

    private void LayoutVirtualItems()
    {
        // A virtual list has a uniform pitch. Store only its pitch and number of rows
        // or columns, never one rectangle or one ListViewItem per virtual index.
        var area = ItemsRectangle;
        if (_view == View.Details)
        {
            int width = 0;
            foreach (ColumnHeader column in _columns) width += column.Width;
            _virtualCell = new Size(Math.Max(1, width), RowHeight);
            _virtualStride = 1;
            _content = new Size(width, PixelExtent((long)RowHeight * _virtualListSize));
            return;
        }

        _virtualCell = _view == View.LargeIcon ? LargeCellSize() : SmallCellSize();
        bool vertical = _view == View.List;
        int available = vertical ? area.Height : area.Width;
        int pitch = vertical ? _virtualCell.Height : _virtualCell.Width;
        _virtualStride = Math.Max(1, available / Math.Max(1, pitch));
        int lines = _virtualListSize == 0 ? 0 : (_virtualListSize - 1) / _virtualStride + 1;
        int used = Math.Min(_virtualStride, _virtualListSize);
        _content = new Size(PixelExtent((long)(vertical ? lines : used) * _virtualCell.Width),
            PixelExtent((long)(vertical ? used : lines) * _virtualCell.Height));
    }

    private Rectangle ItemLayout(int index)
    {
        if (!_virtualMode) return _layout[index];
        int across = index % _virtualStride, line = index / _virtualStride;
        if (_view == View.List) (across, line) = (line, across);
        return new Rectangle(PixelExtent((long)across * _virtualCell.Width), PixelExtent((long)line * _virtualCell.Height),
            _virtualCell.Width, _virtualCell.Height);
    }

    private (int First, int Last) VirtualViewport()
    {
        var area = ItemsRectangle;
        bool vertical = _view == View.List;
        int start = vertical ? _scroll.X : _scroll.Y;
        int extent = vertical ? area.Width : area.Height;
        int pitch = Math.Max(1, vertical ? _virtualCell.Width : _virtualCell.Height);
        long first = (long)(start / pitch) * _virtualStride;
        long end = ((long)start + extent + pitch - 1) / pitch * _virtualStride;
        return ((int)Math.Min(first, _virtualListSize), (int)Math.Min(end, _virtualListSize) - 1);
    }

    private int VirtualIndexAt(Point point)
    {
        if (!ItemsRectangle.Contains(point)) return -1;
        var local = ClientToContent(point);
        if (_view == View.Details && MirroredColumns) local.X = ItemsRectangle.Right - 1 - point.X + _scroll.X;
        if (local.X < 0 || local.Y < 0 || local.X >= _content.Width || local.Y >= _content.Height) return -1;
        int column = local.X / _virtualCell.Width, row = local.Y / _virtualCell.Height;
        long index = _view == View.List ? (long)column * _virtualStride + row : (long)row * _virtualStride + column;
        return index >= _virtualListSize ? -1 : (int)index;
    }

    private void PaintVirtualItems(Graphics graphics, Rectangle clip)
    {
        var (first, last) = VirtualViewport();
        if (first > last) return;
        OnCacheVirtualItems(new CacheVirtualItemsEventArgs(first, last));
        for (int i = first; _virtualMode && i <= last && i < _virtualListSize; i++)
        {
            var bounds = ContentToClient(ItemLayout(i));
            if (bounds.IntersectsWith(clip)) PaintItem(graphics, RetrieveItem(i), i, bounds);
        }
    }

    private int SelectionCount => _virtualMode ? _virtualSelection.Count : _selection.Count;
    private bool IsItemFocused(ListViewItem item) => _virtualMode ? _focused?.Index == item.Index : ReferenceEquals(_focused, item);

    private void ClearItemSelection()
    {
        if (SelectionCount == 0) return;
        if (_virtualMode)
        {
            _virtualSelection.Clear();
            OnVirtualItemsSelectionRangeChanged(new ListViewVirtualItemsSelectionRangeChangedEventArgs(0, _virtualListSize - 1, false));
        }
        else
        {
            var previous = _selection.ToArray();
            _selection.Clear();
            foreach (var old in previous) OnItemSelectionChanged(new ListViewItemSelectionChangedEventArgs(old, old.Index, false));
        }
        OnSelectedIndexChanged(EventArgs.Empty);
        Invalidate();
    }

    private void SelectVirtualItem(ListViewItem item, bool selected, bool exclusive)
    {
        int index = item.Index;
        if (!Created || (uint)index >= (uint)_virtualListSize) return;
        bool wasSelected = _virtualSelection.Contains(index);
        if (selected == wasSelected && (!exclusive || _virtualSelection.Count == 1)) return;
        if (exclusive && _virtualSelection.Count > 0)
        {
            _virtualSelection.Clear();
            OnVirtualItemsSelectionRangeChanged(new ListViewVirtualItemsSelectionRangeChangedEventArgs(0, _virtualListSize - 1, false));
        }
        _virtualSelection.Set(index, selected);
        OnItemSelectionChanged(new ListViewItemSelectionChangedEventArgs(item, index, selected));
        OnSelectedIndexChanged(EventArgs.Empty);
        Invalidate();
    }

    private void SelectVirtualRange(int from, int to)
    {
        if (from > to) (from, to) = (to, from);
        if (from < 0 || to >= _virtualListSize) return;
        _virtualSelection.Replace(from, to);
        OnVirtualItemsSelectionRangeChanged(new ListViewVirtualItemsSelectionRangeChangedEventArgs(from, to, true));
        OnSelectedIndexChanged(EventArgs.Empty);
        Invalidate();
    }

    // Keep contiguous selections as intervals. Ctrl+A and Shift+End stay constant in the
    // number of virtual rows, even when the application supplies a million records.
    private sealed class VirtualSelection
    {
        private readonly List<(int First, int Last)> _ranges = new();
        internal int Count { get; private set; }

        internal int At(int position)
        {
            if ((uint)position >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(position));
            foreach (var (first, last) in _ranges)
            {
                if (position <= last - first) return first + position;
                position -= last - first + 1;
            }
            throw new ArgumentOutOfRangeException(nameof(position));
        }

        internal int IndexOf(int index)
        {
            int before = 0;
            foreach (var (first, last) in _ranges)
            {
                if (index < first) return -1;
                if (index <= last) return before + index - first;
                before += last - first + 1;
            }
            return -1;
        }

        internal bool Contains(int index) => IndexOf(index) >= 0;

        internal void Replace(int first, int last)
        {
            _ranges.Clear();
            _ranges.Add((first, last));
            Count = last - first + 1;
        }

        internal void Clear()
        {
            _ranges.Clear();
            Count = 0;
        }

        internal void Set(int index, bool selected)
        {
            int i = 0;
            while (i < _ranges.Count && _ranges[i].Last < index) i++;
            if (i < _ranges.Count && _ranges[i].First <= index)
            {
                if (selected) return;
                var (first, last) = _ranges[i];
                _ranges.RemoveAt(i);
                if (last > index) _ranges.Insert(i, (index + 1, last));
                if (first < index) _ranges.Insert(i, (first, index - 1));
                Count--;
            }
            else if (selected)
            {
                int first = index, last = index;
                if (i < _ranges.Count && _ranges[i].First == index + 1)
                {
                    last = _ranges[i].Last;
                    _ranges.RemoveAt(i);
                }
                if (i > 0 && _ranges[i - 1].Last == index - 1)
                {
                    first = _ranges[--i].First;
                    _ranges.RemoveAt(i);
                }
                _ranges.Insert(i, (first, last));
                Count++;
            }
        }

        internal bool Trim(int size)
        {
            int oldCount = Count;
            for (int i = _ranges.Count - 1; i >= 0 && _ranges[i].Last >= size; i--)
            {
                var (first, last) = _ranges[i];
                Count -= last - Math.Max(first, size) + 1;
                if (first >= size) _ranges.RemoveAt(i);
                else _ranges[i] = (first, size - 1);
            }
            return Count != oldCount;
        }
    }
}
