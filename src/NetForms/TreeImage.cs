using System;

namespace System.Windows.Forms;

/// <summary>One image slot, set by either key or raw index. Changing the list
/// can change the visible index without losing the index assigned by the user.</summary>
internal struct TreeImage(int index)
{
    private int _index = index;
    private string? _key;

    public readonly string Key => _key ?? string.Empty;

    public readonly int Index(ImageList? images)
    {
        if (images == null || _index < 0) return _index;
        return Math.Min(_index, images.Images.Count - 1);
    }

    public readonly int DefaultIndex(ImageList? images) =>
        images == null || Key.Length != 0 ? -1 : Math.Max(0, Index(images));

    public void SetIndex(int value, bool tree = false, bool state = false)
    {
        if (tree || state) ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
        else ArgumentOutOfRangeException.ThrowIfLessThan(value, -2);
        // The native state-image mask has four bits, with 0 reserved for no image.
        if (state) ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 14);
        _index = tree && value == -1 ? 0 : value;
        _key = null;
    }

    public void SetKey(string? value, bool tree = false)
    {
        if (tree && Key == value) return;
        _key = tree && value == "(none)" ? null : value;
        _index = tree && Key.Length == 0 ? 0 : -1;
    }
}
