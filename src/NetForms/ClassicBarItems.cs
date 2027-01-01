using System;
using System.Collections.Generic;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>Ownership and name lookup common to the classic status and tool bars.</summary>
internal sealed class ClassicBarItems<T>(Func<T, string> name, Func<T, bool> attached, Action<T, bool> attach, Action changed)
    where T : class
{
    internal List<T> Items { get; } = new();

    internal int IndexOfKey(string? key) => string.IsNullOrEmpty(key)
        ? -1 : Items.FindIndex(item => string.Equals(name(item), key, StringComparison.OrdinalIgnoreCase));

    internal T? ByKey(string? key)
    {
        int index = IndexOfKey(key);
        return index >= 0 ? Items[index] : null;
    }

    private void Check(T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (attached(item)) throw new ArgumentException("The item already belongs to a bar.", nameof(item));
    }

    internal void Insert(int index, T item)
    {
        Check(item);
        Items.Insert(index, item);
        attach(item, true);
        changed();
    }

    internal void Replace(int index, T item)
    {
        var old = Items[index];
        if (ReferenceEquals(old, item)) return;
        Check(item);
        attach(old, false);
        Items[index] = item;
        attach(item, true);
        changed();
    }

    internal void AddRange(T[] items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var seen = new HashSet<T>(ReferenceEqualityComparer.Instance);
        foreach (var item in items)
        {
            Check(item);
            if (!seen.Add(item)) throw new ArgumentException("An item may be added only once.", nameof(items));
        }
        foreach (var item in items) attach(item, true);
        Items.AddRange(items);
        changed();
    }

    internal void Clear()
    {
        foreach (var item in Items) attach(item, false);
        Items.Clear();
        changed();
    }

    internal void RemoveAt(int index)
    {
        var item = Items[index];
        Items.RemoveAt(index);
        attach(item, false);
        changed();
    }
}

/// <summary>One timer per hovered bar, reset when the pointer enters another item.</summary>
internal sealed class ClassicBarTip(Control owner) : IDisposable
{
    private Timer? _timer;
    private ToolTip? _tip;
    private string? _text;
    private Rectangle _bounds;

    internal void Hover(string? text, Rectangle bounds)
    {
        if (string.IsNullOrEmpty(text) || owner.Site?.DesignMode == true) { Hide(); return; }
        if (_text == text && _bounds == bounds) return;
        Hide();
        _text = text;
        _bounds = bounds;
        if (_timer == null)
        {
            _timer = new Timer { Interval = 500 };
            _timer.Tick += Show;
        }
        _timer.Start();
    }

    private void Show(object? sender, EventArgs e)
    {
        _timer?.Stop();
        if (_text == null || owner.IsDisposed || !owner.Visible || owner.FindForm()?.IsWindowCreated != true) return;
        (_tip ??= new ToolTip()).Show(_text, owner, new Point(_bounds.Left, _bounds.Bottom + 1), 5000);
    }

    internal void Hide()
    {
        _timer?.Stop();
        _tip?.Hide(owner);
        _text = null;
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
        _tip?.Dispose();
        _tip = null;
        _text = null;
    }
}
