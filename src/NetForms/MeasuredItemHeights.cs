using System.Collections.Generic;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>Prefix sums for variable-height owner-drawn lists. Appending a row
/// measures only that row. Both hit testing and scrolling use the same offsets.</summary>
internal sealed class MeasuredItemHeights
{
    private readonly List<long> _offsets = new() { 0 };
    private bool _measuring;
    private int _version;

    public void Invalidate(int first = 0)
    {
        _version++;
        if (first < _offsets.Count - 1) _offsets.RemoveRange(first + 1, _offsets.Count - first - 1);
    }

    public void Measure(int count, int defaultHeight, Action<MeasureItemEventArgs> onMeasure)
    {
        if (_measuring || _offsets.Count > count) return;
        _measuring = true;
        try
        {
            using var bitmap = new Bitmap(1, 1);
            using var graphics = Graphics.FromImage(bitmap);
            int version = _version;
            while (_offsets.Count <= count)
            {
                var e = new MeasureItemEventArgs(graphics, _offsets.Count - 1, defaultHeight);
                onMeasure(e);
                // The callback may have replaced the data source or removed this item.
                if (version != _version) return;
                _offsets.Add(_offsets[^1] + Math.Max(1, e.ItemHeight));
            }
        }
        finally { _measuring = false; }
    }

    public bool Complete(int count) => _offsets.Count == count + 1;
    public long Top(int index) => _offsets[index];
    public int Height(int index) => (int)(_offsets[index + 1] - _offsets[index]);

    // The bottom edge of a row belongs to the next row.
    public int RowAt(long y)
    {
        int result = _offsets.BinarySearch(y);
        return result >= 0 ? result : ~result - 1;
    }

    // First row whose top is at or below the viewport's upper edge, with the
    // requested last row fully visible (or alone if it exceeds the viewport).
    public int FirstRowEndingAt(int last, int viewportHeight)
    {
        if (last < 0) return 0;
        int result = _offsets.BinarySearch(_offsets[last + 1] - viewportHeight);
        return Math.Min(last, result >= 0 ? result : ~result);
    }
}
