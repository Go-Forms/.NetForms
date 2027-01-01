using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace System.Windows.Forms;

public partial class DataGridViewRow
{
    // One instance can occupy multiple positions. Index remains -1 until the
    // public indexer gives a particular position its own row and cells.
    internal int ShareCount { get; set; }
    internal bool IsShared => ShareCount > 0;
    internal bool VisibleCore => IsShared ? base.Visible : Visible;
    internal bool FrozenCore => IsShared ? base.Frozen : Frozen;
    internal bool ReadOnlyCore => IsShared ? base.ReadOnly : ReadOnly;
    internal DataGridViewTriState ResizableCore => base.Resizable != DataGridViewTriState.NotSet || DataGridView == null
        ? base.Resizable : DataGridView.AllowUserToResizeRows ? DataGridViewTriState.True : DataGridViewTriState.False;

    private void RequireIndividualRow()
    {
        if (IsShared) throw new InvalidOperationException("The operation requires an individual row. Use the Rows indexer.");
    }

    internal void ValidateRowIndex(int rowIndex)
    {
        if (DataGridView is not { } grid)
        {
            if (rowIndex != -1) throw new ArgumentException("The row is detached.", nameof(rowIndex));
            return;
        }
        if ((uint)rowIndex >= (uint)grid.RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        if (IsShared && !grid.Rows.SharedRow(rowIndex).IsShared)
            throw new ArgumentException("The row at this index is not shared.", nameof(rowIndex));
    }

    internal DataGridViewElementStates StateAt(int rowIndex, DataGridViewElementStates required)
    {
        var state = LocalState;
        if (DataGridView is not { } grid) return state;
        if ((required & DataGridViewElementStates.Selected) != 0 && grid.IsRowSelected(rowIndex))
            state |= DataGridViewElementStates.Selected;
        if ((required & DataGridViewElementStates.Displayed) != 0 && grid.Created && VisibleCore
            && !grid.GetRowDisplayRectangle(rowIndex, true).IsEmpty)
            state |= DataGridViewElementStates.Displayed;
        if ((required & DataGridViewElementStates.Resizable) != 0 && ResizableCore == DataGridViewTriState.True)
            state |= DataGridViewElementStates.Resizable;
        return state;
    }

    internal int HeightAt(int rowIndex)
    {
        int height = _height >= 0 ? _height : DataGridView?.RowTemplate?._height ?? -1;
        if (height < 0) height = DefaultHeight;
        return DataGridView?.GetRowHeight(rowIndex, height, _minimumHeight).Height ?? height;
    }

    internal DataGridViewCellStyle StyleAt(int rowIndex)
    {
        var style = new DataGridViewCellStyle();
        if (DataGridView is { } grid)
        {
            style.ApplyStyle(grid.DefaultCellStyle);
            style.ApplyStyle(grid.RowsDefaultCellStyle);
            if (rowIndex >= 0 && rowIndex % 2 == 1) style.ApplyStyle(grid.AlternatingRowsDefaultCellStyle);
        }
        if (HasDefaultCellStyle) style.ApplyStyle(DefaultCellStyle);
        return style;
    }
}

public partial class DataGridViewRowCollection
{
    private DataGridViewRow Unshare(int index)
    {
        var source = _rows[index];
        if (!source.IsShared) return source;
        var individual = source.ShareCount == 1 ? source : (DataGridViewRow)source.Clone();
        source.ShareCount--;
        ((DataGridViewBand)individual).Index = index;
        if (individual != source)
        {
            _rows[index] = individual;
            individual.SetDataGridView(_owner);
        }
        _owner.NotifyRowUnshared(individual);
        return individual;
    }

    // Structural column changes affect every distinct template exactly once.
    internal IEnumerable<DataGridViewRow> DistinctRows()
    {
        HashSet<DataGridViewRow>? seen = null;
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row.ShareCount <= 1 || (seen ??= new(ReferenceEqualityComparer.Instance)).Add(row))
                yield return row;
        }
    }

    private void InsertShared(int index, DataGridViewRow row, int count)
    {
        // List<T>.InsertRange can copy in one pass. Appending the common large
        // batch directly avoids another count-sized array of temporary references.
        if (index == _rows.Count)
        {
            _rows.EnsureCapacity(checked(_rows.Count + count));
            for (int i = 0; i < count; i++) _rows.Add(row);
        }
        else
        {
            var entries = new DataGridViewRow[count];
            Array.Fill(entries, row);
            _rows.InsertRange(index, entries);
            Reindex(index + count);
        }
        row.ShareCount += count;
        if (row.DataGridView == null) row.SetDataGridView(_owner);
        NotifyInsertion(index, count, null);
    }

    private void NotifyInsertion(int index, int count, DataGridViewRow? single)
    {
        _owner.ShiftSelection(index, count, columns: false);
        _owner.InvalidateGridLayout();
        OnCollectionChanged(single == null
            ? new CollectionChangeEventArgs(CollectionChangeAction.Refresh, null)
            : new CollectionChangeEventArgs(CollectionChangeAction.Add, single));
        _owner.RowsChanged(new DataGridViewRowsAddedEventArgs(index, count));
    }

    private bool Matches(int index, DataGridViewElementStates include, DataGridViewElementStates exclude = 0)
    {
        var state = _rows[index].StateAt(index, include | exclude);
        return (state & include) == include && (state & exclude) == 0;
    }
}
