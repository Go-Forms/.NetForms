using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text;

namespace System.Windows.Forms;

public enum DataGridViewClipboardCopyMode
{
    Disable,
    EnableWithAutoHeaderText,
    EnableWithoutHeaderText,
    EnableAlwaysIncludeHeaderText
}

public partial class DataGridView
{
    private DataGridViewClipboardCopyMode _clipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithAutoHeaderText;

    [Category("Behavior")]
    [Description("Determines whether selected cells can be copied and which headers are included.")]
    [DefaultValue(DataGridViewClipboardCopyMode.EnableWithAutoHeaderText)]
    public DataGridViewClipboardCopyMode ClipboardCopyMode
    {
        get => _clipboardCopyMode;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewClipboardCopyMode));
            _clipboardCopyMode = value;
        }
    }

    public bool AreAllCellsSelected(bool includeInvisibleCells)
    {
        if (includeInvisibleCells) return SelectedCellCount == (long)ColumnCount * RowCount;
        for (int r = 0; r < RowCount; r++)
        {
            if (!_rows.IsVisible(r)) continue;
            foreach (var column in _columns)
                if (column.Visible && !IsCellSelected(column.Index, r)) return false;
        }
        return true;
    }

    public int GetCellCount(DataGridViewElementStates includeFilter)
    {
        DataGridViewBand.ValidateFilter(includeFilter);
        if (includeFilter == DataGridViewElementStates.Selected) return checked((int)SelectedCellCount);
        if (includeFilter == DataGridViewElementStates.None) return RowCount * ColumnCount;
        if (includeFilter is DataGridViewElementStates.Visible or DataGridViewElementStates.Displayed or DataGridViewElementStates.Frozen)
            return _columns.GetColumnCount(includeFilter) * _rows.GetRowCount(includeFilter);
        int count = 0;
        for (int r = 0; r < RowCount; r++)
            foreach (var cell in _rows.SharedRow(r).Cells)
                if ((cell.GetInheritedState(r) & includeFilter) == includeFilter) count++;
        return count;
    }

    protected void ClearSelection(int columnIndexException, int rowIndexException, bool selectExceptionElement)
    {
        if (columnIndexException < (RowSelectionEnabled ? -1 : 0) || columnIndexException >= ColumnCount)
            throw new ArgumentOutOfRangeException(nameof(columnIndexException));
        if (rowIndexException < (ColumnSelectionEnabled ? -1 : 0) || rowIndexException >= RowCount)
            throw new ArgumentOutOfRangeException(nameof(rowIndexException));
        using var update = new SelectionUpdate(this);
        bool keep = selectExceptionElement || IsCellSelected(columnIndexException, rowIndexException);
        ClearSelectionExcept(columnIndexException, rowIndexException);
        if (!keep) return;
        if (columnIndexException < 0) SetSelectedRowCore(rowIndexException, true);
        else if (rowIndexException < 0) SetSelectedColumnCore(columnIndexException, true);
        else SetCellSelected(columnIndexException, rowIndexException, true);
    }

    public virtual DataObject? GetClipboardContent()
    {
        if (ClipboardCopyMode == DataGridViewClipboardCopyMode.Disable)
            throw new NotSupportedException("Clipboard copying is disabled for this grid.");

        int first = ColumnCount, last = -1, top = RowCount, bottom = -1;
        foreach (var (column, row) in OrderedSelection())
        {
            if (!_columns[column].Visible || !_rows.IsVisible(row)) continue;
            int display = _columns[column].DisplayIndex;
            first = Math.Min(first, display);
            last = Math.Max(last, display);
            top = Math.Min(top, row);
            bottom = Math.Max(bottom, row);
        }
        if (last < 0) return null;

        bool always = ClipboardCopyMode == DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText;
        bool automatic = ClipboardCopyMode == DataGridViewClipboardCopyMode.EnableWithAutoHeaderText;
        bool all = automatic && (RowSelectionEnabled || ColumnSelectionEnabled) && AreAllCellsSelected(false);
        bool includeRowHeaders = RowHeadersVisible && (always || all || automatic && RowSelectionEnabled && _selectedRows.Count != 0);
        bool includeColumnHeaders = ColumnHeadersVisible && (always || all || automatic && ColumnSelectionEnabled && _selectedColumns.Count != 0);

        // A non-rectangular selection retains empty fields so pasted values keep their relative positions.
        var columns = new List<int>();
        if (includeRowHeaders) columns.Add(-1);
        for (int i = first; i <= last; i++)
        {
            var column = _columns.DisplayOrder[i];
            if (column.Visible) columns.Add(column.Index);
        }

        var html = new StringBuilder();
        var text = new StringBuilder();
        var csv = new StringBuilder();
        void AppendRow(int row)
        {
            for (int i = 0; i < columns.Count; i++)
            {
                int column = columns[i];
                DataGridViewCell cell = row < 0
                    ? column < 0 ? TopLeftHeaderCell : _columns[column].HeaderCell
                    : column < 0 ? _rows.SharedRow(row).HeaderCell : _rows.SharedRow(row).Cells[column];
                bool firstCell = i == 0, lastCell = i == columns.Count - 1;
                bool firstRow = row == (includeColumnHeaders ? -1 : top), lastRow = row == bottom;
                html.Append(cell.ClipboardValue(row, firstCell, lastCell, firstRow, lastRow, DataFormats.Html));
                text.Append(cell.ClipboardValue(row, firstCell, lastCell, firstRow, lastRow, DataFormats.UnicodeText));
                csv.Append(cell.ClipboardValue(row, firstCell, lastCell, firstRow, lastRow, DataFormats.CommaSeparatedValue));
            }
        }

        if (includeColumnHeaders) AppendRow(-1);
        for (int r = top; r <= bottom; r++) if (_rows.IsVisible(r)) AppendRow(r);
        var result = new DataObject();
        result.SetData(DataFormats.Html, false, HtmlClipboardStream(html.ToString()));
        result.SetData(DataFormats.Text, false, text.ToString());
        result.SetData(DataFormats.UnicodeText, false, text.ToString());
        result.SetData(DataFormats.CommaSeparatedValue, false, csv.ToString());
        return result;
    }

    private static MemoryStream HtmlClipboardStream(string fragment)
    {
        // CF_HTML uses byte offsets, including when a header or value contains non-ASCII text.
        const string prefix = "<HTML>\r\n<BODY>\r\n<!--StartFragment-->";
        const string suffix = "<!--EndFragment-->\r\n</BODY>\r\n</HTML>";
        static string Header(int start, int end, int fragmentStart, int fragmentEnd) =>
            FormattableString.Invariant($"Version:1.0\r\nStartHTML:{start:D10}\r\nEndHTML:{end:D10}\r\nStartFragment:{fragmentStart:D10}\r\nEndFragment:{fragmentEnd:D10}\r\n");
        int start = Header(0, 0, 0, 0).Length;
        int fragmentStart = start + prefix.Length;
        int fragmentEnd = fragmentStart + Encoding.UTF8.GetByteCount(fragment);
        string header = Header(start, fragmentEnd + suffix.Length, fragmentStart, fragmentEnd);
        return new MemoryStream(Encoding.UTF8.GetBytes(header + prefix + fragment + suffix), writable: false);
    }
}
