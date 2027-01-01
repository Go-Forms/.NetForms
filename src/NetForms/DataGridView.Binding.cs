using System;
using System.Collections;
using System.ComponentModel;

namespace System.Windows.Forms;

public partial class DataGridView
{
    // AddNew starts when the user enters the placeholder. The source already
    // has an item while the row still displays the star and has no DataBoundItem.
    // The first user edit moves the star to a fresh row. Only row validation
    // makes the provisional item permanent.
    private DataGridViewRow? _pendingNewRow;

    private bool WantsNewRow => _allowUserToAddRows && _columns.Count > 0 &&
        (_dataSource == null || _boundList is IBindingList { AllowNew: true, SupportsChangeNotification: true });

    private int BoundRowCount => _rows.Count - (_hasNewRow && _pendingNewRow?.IsNewRow != true ? 1 : 0);

    private bool CanRemoveBoundRows => _boundList is IBindingList { AllowRemove: true, SupportsChangeNotification: true };

    internal IList RemovableList => CanRemoveBoundRows ? _boundList! :
        throw new InvalidOperationException("The data source must support removal and change notifications.");

    internal bool HasBoundRecord(int index) => _boundList != null && (uint)index < (uint)_boundList.Count &&
        (index != NewRowIndex || _pendingNewRow != null);

    internal bool IsBoundColumn(int column) => IsBound && PropertyFor(column) != null;

    // The source is about to replace or remove the record. Writing the current
    // editor contents at this point could update a different record at its index.
    private void EndStaleCellEdit()
    {
        if (IsCurrentCellInEditMode)
        {
            CancelEditPrivate();
            EndEditCore(DataGridViewDataErrorContexts.InitialValueRestoration, ValidateCell.Never, keepFocus: false);
        }
        _currentRowDirty = false;
        _currentCellDirty = false;
    }

    private bool BeginBoundRow(DataGridViewRow row)
    {
        if (_currencyManager == null || _pendingNewRow == row) return true;
        try
        {
            _inBindingUpdate = true;
            if (row.Index >= _currencyManager.Count) _currencyManager.AddNew();
            else _currencyManager.Position = row.Index;
            _pendingNewRow = row;
            foreach (DataGridViewCell cell in row.Cells)
                if (IsBoundColumn(cell.ColumnIndex)) cell.ClearPlaceholderValue();
            return true;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            var args = new DataGridViewDataErrorEventArgs(ex, -1, row.Index, DataGridViewDataErrorContexts.InitialValueRestoration);
            OnDataError(args);
            if (args.ThrowException) throw;
            return false;
        }
        finally { _inBindingUpdate = false; }
    }

    private bool FinishBoundRow(DataGridViewRow? row, bool dirty)
    {
        if (_currencyManager == null || row == null || _syncingPosition || _currencyManager.Position != row.Index)
            return true;
        bool adding = _pendingNewRow == row;
        if (!adding && !dirty) return true;

        try
        {
            _inBindingUpdate = true;
            if (adding && row.IsNewRow && !dirty) _currencyManager.CancelCurrentEdit();
            else _currencyManager.EndCurrentEdit();
            _pendingNewRow = null;
            return true;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            var args = new DataGridViewDataErrorEventArgs(ex, _currentCell?.ColumnIndex ?? -1, row.Index,
                DataGridViewDataErrorContexts.Commit);
            OnDataError(args);
            if (args.ThrowException) throw;
            return false;
        }
        finally { _inBindingUpdate = false; }
    }

    private bool CancelBoundRow()
    {
        var row = _pendingNewRow!;
        if (_currencyManager == null || _currentCell == null || row.Index < 0) return true;
        if (IsCurrentCellInEditMode && !EndEditCore(DataGridViewDataErrorContexts.InitialValueRestoration,
            ValidateCell.Never, keepFocus: true)) return false;
        int index = row.Index;
        if (index == 0 && row.IsNewRow) return true;
        bool remove = !row.IsNewRow;
        _syncingPosition = true;
        try
        {
            // Moving CurrencyManager.Position here would commit the very item
            // that CancelCurrentEdit is supposed to discard.
            if (!SetCurrentCell(_currentCell.ColumnIndex, index - 1)) return false;
            _pendingNewRow = null;
            _currentRowDirty = false;
            if (_currentCell == null) ClearSelection();
            else SelectOnlyCell(_currentCell.ColumnIndex, _currentCell.RowIndex);
            if (remove) _rows.RemoveAtCore(index);
            _inBindingUpdate = true;
            _currencyManager.CancelCurrentEdit();
            if (_currencyManager.Count != BoundRowCount) RebuildBoundRows();
            return true;
        }
        finally
        {
            _inBindingUpdate = false;
            _syncingPosition = false;
        }
    }
}
