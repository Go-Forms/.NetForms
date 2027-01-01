using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class DataGridView
{
    // A shared cell has RowIndex == -1 and can represent millions of distinct targets.
    // Keep coordinates across callbacks, since a callback can unshare the row.
    private Point? _hoverAddress;
    private bool _hotLink;
    private string? _hoverTip;
    private bool _hoverError;
    private DataGridViewCell? _pressedCell;
    private DataGridViewBand? _resizingBand;
    private int _resizeOrigin;
    private int _resizeExtent;
    private bool _editOnClick;
    private bool _pressedContent;
    private Cursor? _mouseCursor;
    private Timer? _tipTimer;

    internal void UpdateCellTip(DataGridViewCell cell, DataGridViewCellMouseEventArgs e)
    {
        if (!ShowCellToolTips || !IsHandleCreated || MouseButtons != MouseButtons.None ||
            _hoverAddress != new Point(e.ColumnIndex, e.RowIndex)) return;
        bool error = ShowCellErrors && e.ColumnIndex >= 0 && e.RowIndex >= 0 &&
            cell.ErrorBoundsAt(e.RowIndex).Contains(e.Location);
        if (_hoverTip != null && _hoverError == error) return;
        _tipTimer?.Stop();
        _cellToolTip?.Hide(this);
        _hoverError = error;
        var tip = error ? cell.GetErrorText(e.RowIndex) : cell.ToolTipAt(e.RowIndex);
        if (!error && string.IsNullOrEmpty(tip) && e.RowIndex >= 0 && e.ColumnIndex >= 0 &&
            cell is not (DataGridViewCheckBoxCell or DataGridViewImageCell))
        {
            var bounds = GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false);
            // The preferred width and height are measured with opposite constraints.
            var width = cell.MeasurePreferredSize(MeasurementGraphics, new Size(0, bounds.Height), e.RowIndex).Width;
            var height = cell.MeasurePreferredSize(MeasurementGraphics, new Size(bounds.Width, 0), e.RowIndex).Height;
            if (width > bounds.Width || height > bounds.Height)
                tip = cell.GetEditedFormattedValue(e.RowIndex, DataGridViewDataErrorContexts.Formatting)?.ToString();
        }
        _hoverTip = tip ?? string.Empty;
        if (_hoverTip.Length == 0) return;
        if (_tipTimer == null)
        {
            _tipTimer = new Timer { Interval = 500 };
            _tipTimer.Tick += (_, _) =>
            {
                _tipTimer.Stop();
                if (_hoverAddress is { } address && CellAt(address.X, address.Y) is { } current)
                    ShowCellTip(current, address.Y, _hoverTip);
            };
        }
        _tipTimer.Start();
    }

    [Browsable(false)]
    public Cursor UserSetCursor => Cursor;

    internal override Cursor EffectiveCursor => _mouseCursor ?? UserSetCursor;

    private void UseMouseCursor(Cursor? cursor)
    {
        if (_mouseCursor == cursor) return;
        _mouseCursor = cursor;
        TopLevelForm?.UpdateCursor();
    }

    private DataGridViewCell? CellAt(HitTestInfo hit) => hit.Type switch
    {
        DataGridViewHitTestType.Cell => _rows[hit.RowIndex].Cells[hit.ColumnIndex],
        DataGridViewHitTestType.ColumnHeader => _columns[hit.ColumnIndex].HeaderCell,
        DataGridViewHitTestType.RowHeader => _rows[hit.RowIndex].HeaderCell,
        DataGridViewHitTestType.TopLeftHeader => TopLeftHeaderCell,
        _ => null,
    };

    private DataGridViewCell? CellAt(int columnIndex, int rowIndex)
    {
        if (columnIndex < -1 || columnIndex >= ColumnCount || rowIndex < -1 || rowIndex >= RowCount) return null;
        if (rowIndex == -1) return columnIndex == -1 ? TopLeftHeaderCell : _columns[columnIndex].HeaderCell;
        var row = _rows.SharedRow(rowIndex);
        return columnIndex == -1 ? row.HeaderCell : row.Cells[columnIndex];
    }

    private DataGridViewCellMouseEventArgs MouseArgs(DataGridViewCell cell, MouseEventArgs e) =>
        MouseArgs(cell.ColumnIndex, cell.RowIndex, e);

    private DataGridViewCellMouseEventArgs MouseArgs(int column, int row, MouseEventArgs e)
    {
        var bounds = GetCellDisplayRectangle(column, row, false);
        return new DataGridViewCellMouseEventArgs(column, row, e.X - bounds.X, e.Y - bounds.Y, e);
    }

    private static DataGridViewCellEventArgs CellArgs(DataGridViewCell cell) => new(cell.ColumnIndex, cell.RowIndex);

    internal void RaiseCellClick(DataGridViewCellEventArgs e)
    {
        CellAt(e.ColumnIndex, e.RowIndex)?.DispatchClick(e);
        OnCellClick(e);
    }

    internal void RaiseCellContentClick(DataGridViewCellEventArgs e)
    {
        CellAt(e.ColumnIndex, e.RowIndex)?.DispatchContentClick(e);
        OnCellContentClick(e);
    }

    internal void RaiseCellContentDoubleClick(DataGridViewCellEventArgs e)
    {
        CellAt(e.ColumnIndex, e.RowIndex)?.DispatchContentDoubleClick(e);
        OnCellContentDoubleClick(e);
    }

    internal void RaiseCellValueChanged(DataGridViewCellEventArgs e) => OnCellValueChanged(e);

    internal override ContextMenuStrip? ContextMenuStripAt(Point clientPoint)
    {
        var cell = CellAt(HitTest(clientPoint.X, clientPoint.Y));
        return cell?.GetInheritedContextMenuStrip(cell.RowIndex);
    }

    private DataGridViewCell? UpdateHoverCell(HitTestInfo? hit)
    {
        Point? address = hit?.Type is DataGridViewHitTestType.Cell or DataGridViewHitTestType.RowHeader
            or DataGridViewHitTestType.ColumnHeader or DataGridViewHitTestType.TopLeftHeader
            ? new Point(hit.ColumnIndex, hit.RowIndex) : null;
        if (_hoverAddress != address)
        {
            _tipTimer?.Stop();
            _cellToolTip?.Hide(this);
            _hoverTip = null;
            _hotLink = false;
            var old = _hoverAddress;
            _hoverAddress = address;
            if (old is { } from && CellAt(from.X, from.Y) is { } previous)
            {
                if (Interactive(previous)) Invalidate();
                previous.DispatchMouseLeave(from.Y);
                OnCellMouseLeave(new DataGridViewCellEventArgs(from.X, from.Y));
            }
            if (_hoverAddress == address && address is { } to && CellAt(to.X, to.Y) is { } current)
            {
                if (Interactive(current)) Invalidate();
                current.DispatchMouseEnter(to.Y);
                OnCellMouseEnter(new DataGridViewCellEventArgs(to.X, to.Y));
            }
        }
        return _hoverAddress == address && address is { } p ? CellAt(p.X, p.Y) : null;

        static bool Interactive(DataGridViewCell cell) =>
            cell is DataGridViewButtonCell or DataGridViewLinkCell or DataGridViewCheckBoxCell or DataGridViewComboBoxCell;
    }

    // Test both sides of a divider, using display coordinates even after a reorder or scroll.
    private DataGridViewBand? DividerAt(HitTestInfo hit, Point point, bool beginResize = false)
    {
        if (hit.Type is DataGridViewHitTestType.ColumnHeader or DataGridViewHitTestType.None &&
            ColumnHeadersVisible && point.Y >= ViewportRectangle.Top && point.Y < CellsRectangle.Top)
        {
            var left = HitTest(point.X - 3, point.Y);
            if (left.Type == DataGridViewHitTestType.ColumnHeader &&
                Math.Abs(GetColumnDisplayRectangle(left.ColumnIndex, false).Right - point.X) <= 3)
            {
                var column = _columns[left.ColumnIndex];
                if (column.Resizable == DataGridViewTriState.True &&
                    column.InheritedAutoSizeMode is DataGridViewAutoSizeColumnMode.None or DataGridViewAutoSizeColumnMode.Fill)
                    return column;
            }
        }
        if (hit.Type is DataGridViewHitTestType.RowHeader or DataGridViewHitTestType.None &&
            RowHeadersVisible && point.X >= ViewportRectangle.Left && point.X < CellsRectangle.Left &&
            AutoSizeRowsMode == DataGridViewAutoSizeRowsMode.None)
        {
            var upper = HitTest(point.X, point.Y - 3);
            if (upper.Type == DataGridViewHitTestType.RowHeader &&
                Math.Abs(GetRowDisplayRectangle(upper.RowIndex, false).Bottom - point.Y) <= 3)
            {
                var row = _rows.SharedRow(upper.RowIndex);
                if (row.ResizableCore == DataGridViewTriState.True) return beginResize ? _rows[upper.RowIndex] : row;
            }
        }
        return null;
    }

    private void StartResize(DataGridViewBand band, MouseEventArgs e)
    {
        _resizingBand = band;
        _resizeOrigin = band is DataGridViewColumn ? e.X : e.Y;
        _resizeExtent = band is DataGridViewColumn column ? column.Width : ((DataGridViewRow)band).Height;
        if (e.Clicks < 2) return;

        var mouse = new HandledMouseEventArgs(e.Button, e.Clicks, e.X, e.Y, e.Delta);
        if (band is DataGridViewColumn)
        {
            var args = new DataGridViewColumnDividerDoubleClickEventArgs(band.Index, mouse);
            OnColumnDividerDoubleClick(args);
            if (!args.Handled && band.DataGridView == this) AutoResizeColumn(band.Index);
        }
        else
        {
            var args = new DataGridViewRowDividerDoubleClickEventArgs(band.Index, mouse);
            OnRowDividerDoubleClick(args);
            if (!args.Handled && band.DataGridView == this) AutoResizeRow(band.Index);
        }
        _resizingBand = null;
    }

    private void ResizeTo(Point point)
    {
        if (_resizingBand?.DataGridView != this) return;
        if (_resizingBand is DataGridViewColumn column)
            column.Width = Math.Clamp(_resizeExtent + point.X - _resizeOrigin, column.MinimumWidth, 65536);
        else if (_resizingBand is DataGridViewRow row)
        {
            int height = Math.Clamp(_resizeExtent + point.Y - _resizeOrigin, row.MinimumHeight, 65536);
            if (height != row.Height && !PushRowHeight(row, height)) row.Height = height;
        }
    }

    private void ClickCell(MouseEventArgs e, bool twice)
    {
        var cell = _pressedCell;
        if (cell?.DataGridView != this || !ReferenceEquals(cell, CellAt(HitTest(e.X, e.Y)))) return;
        var args = CellArgs(cell);
        var mouse = MouseArgs(cell, e);
        if (e.Button == MouseButtons.Left)
        {
            if (twice)
            {
                cell.DispatchDoubleClick(args);
                OnCellDoubleClick(args);
            }
            else RaiseCellClick(args);
        }
        if (cell.DataGridView != this) return;
        if (twice)
        {
            cell.DispatchMouseDoubleClick(mouse);
            OnCellMouseDoubleClick(mouse);
            if (args.ColumnIndex < 0 && args.RowIndex >= 0) OnRowHeaderMouseDoubleClick(mouse);
            if (args.RowIndex < 0 && args.ColumnIndex >= 0) OnColumnHeaderMouseDoubleClick(mouse);
        }
        else
        {
            cell.DispatchMouseClick(mouse);
            OnCellMouseClick(mouse);
            if (args.ColumnIndex < 0 && args.RowIndex >= 0) OnRowHeaderMouseClick(mouse);
            if (args.RowIndex < 0 && args.ColumnIndex >= 0) OnColumnHeaderMouseClick(mouse);
        }
        if (cell.DataGridView != this || e.Button != MouseButtons.Left || args.ColumnIndex < 0 || args.RowIndex < 0) return;
        if (_pressedContent && IsContentClick(cell, e.Location))
        {
            if (twice) RaiseCellContentDoubleClick(args);
            else RaiseCellContentClick(args);
        }
        else if ((_editOnClick || twice) && _currentCell == cell && !IsCurrentCellInEditMode &&
                 EditMode != DataGridViewEditMode.EditProgrammatically && cell.EditType != null)
            BeginEditInternal(selectAll: true);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        ClickCell(e, false);
        base.OnMouseClick(e);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        ClickCell(e, true);
        base.OnMouseDoubleClick(e);
    }
}
