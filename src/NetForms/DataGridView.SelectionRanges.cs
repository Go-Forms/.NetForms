using System;
using System.Collections.Generic;
using System.Linq;

namespace System.Windows.Forms;

public partial class DataGridView
{
    // Selection snapshots enumerate the latest additions first. Contiguous
    // ranges keep SelectAll compact without losing the order of earlier clicks.
    private sealed class SelectionRanges
    {
        private readonly record struct Run(long Start, long End, long Order);
        private List<Run> _runs = new();
        private long _order;
        internal long Count { get; private set; }

        // First interval with an exclusive end greater than index.
        private int Locate(long index)
        {
            int low = 0, high = _runs.Count;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (_runs[mid].End <= index) low = mid + 1;
                else high = mid;
            }
            return low;
        }

        internal bool Contains(long index)
        {
            int i = Locate(index);
            return i < _runs.Count && _runs[i].Start <= index;
        }

        internal bool Add(long index)
        {
            int i = Locate(index);
            if (i < _runs.Count && _runs[i].Start <= index) return false;
            if (i > 0 && _runs[i - 1].End == index && _runs[i - 1].Order == _order)
                _runs[i - 1] = _runs[i - 1] with { End = index + 1 };
            else _runs.Insert(i, new Run(index, index + 1, ++_order));
            Count++;
            return true;
        }

        internal bool Remove(long index)
        {
            int i = Locate(index);
            if (i == _runs.Count || _runs[i].Start > index) return false;
            var run = _runs[i];
            if (run.Start == index)
            {
                if (index + 1 == run.End) _runs.RemoveAt(i);
                else _runs[i] = run with { Start = index + 1 };
            }
            else
            {
                _runs[i] = run with { End = index };
                if (index + 1 < run.End) _runs.Insert(i + 1, run with { Start = index + 1 });
            }
            // The interval may have split. A subsequent re-selection belongs
            // ahead of both remaining pieces in the enumeration order.
            _order++;
            Count--;
            return true;
        }

        internal bool Fill(long length)
        {
            if (Count == length) return false;
            var result = new List<Run>(_runs.Count + 1);
            long start = 0;
            foreach (var run in _runs)
            {
                if (run.Start > start) result.Add(new Run(start, run.Start, ++_order));
                result.Add(run);
                start = run.End;
            }
            if (start < length) result.Add(new Run(start, length, ++_order));
            Count = length;
            _runs = result;
            return true;
        }

        internal void Clear()
        {
            _runs.Clear();
            _order = 0;
            Count = 0;
        }

        internal bool ClearExcept(long except)
        {
            bool keep = except >= 0 && Contains(except);
            if (Count == (keep ? 1 : 0)) return false;
            Clear();
            if (keep) Add(except);
            return true;
        }

        internal void Trim(long length)
        {
            while (_runs.Count > 0 && _runs[^1].End > length)
            {
                var last = _runs[^1];
                Count -= last.End - Math.Max(length, last.Start);
                if (last.Start < length) _runs[^1] = last with { End = length };
                else _runs.RemoveAt(_runs.Count - 1);
            }
        }

        // The sorted snapshot also allows handlers to alter selection mid-event.
        internal IEnumerable<long> NewestFirst()
        {
            foreach (var run in _runs.OrderByDescending(r => r.Order).ThenByDescending(r => r.Start))
                for (long i = run.End - 1; i >= run.Start; i--) yield return i;
        }

        private void Append(long start, long end, long order)
        {
            if (end <= start) return;
            if (_runs.Count > 0 && _runs[^1].End == start && _runs[^1].Order == order)
                _runs[^1] = _runs[^1] with { End = end };
            else _runs.Add(new Run(start, end, order));
            Count += end - start;
        }

        // Split a selected interval around inserted or deleted positions. A
        // change to a column shifts the cell indices independently in each row.
        internal void Shift(long index, long delta, int oldStride = 0)
        {
            if (Count == 0 || (oldStride == 0 && index >= _runs[^1].End)) return;
            _order++;
            var previous = _runs;
            _runs = new List<Run>(previous.Count);
            Count = 0;
            foreach (var run in previous)
            {
                long start = run.Start;
                do
                {
                    long row = oldStride > 0 ? start / oldStride : 0;
                    long end = oldStride > 0 ? Math.Min(run.End, (row + 1) * oldStride) : run.End;
                    long split = row * oldStride + index;
                    long offset = row * delta;
                    Append(start + offset, Math.Min(end, split) + offset, run.Order);
                    long tail = Math.Max(start, split - Math.Min(0, delta));
                    Append(tail + offset + delta, end + offset + delta, run.Order);
                    start = end;
                } while (start < run.End);
            }
        }
    }
}
