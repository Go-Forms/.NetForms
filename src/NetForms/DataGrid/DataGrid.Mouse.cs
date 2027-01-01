using System;
using System.Drawing;

namespace System.Windows.Forms;

public partial class DataGrid
{
    private HitTestInfo? _drag;
    private int _origin, _originalExtent, _selectionStart = -1;
    private int _linkRow = -1, _linkIndex = -1;
    private Cursor? _restoreCursor;

    private (int row, int index) LinkAt(Point point)
    {
        if (!AllowNavigation || _expanded.Count == 0 || !_cells.Contains(point)) return (-1, -1);
        int row = RowAt(point.Y - _cells.Top + _offset.Y);
        if (row < 0 || !_expanded.Contains(row)) return (-1, -1);
        int y = point.Y - RowY(row) - RowHeight(row);
        return y >= 0 && y / LinkHeight < _relations.Count ? (row, y / LinkHeight) : (-1, -1);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !FinishEdit()) return;
        Focus();
        var hit = HitTest(e.Location);
        var (row, link) = LinkAt(e.Location);
        if (row >= 0)
        {
            NavigateTo(row, _relations[link].Name);
            return;
        }

        switch (hit.Type)
        {
            case HitTestType.Caption:
                if (BackButton.Contains(e.Location))
                {
                    OnBackButtonClicked(this, EventArgs.Empty);
                    NavigateBack();
                }
                else if (DetailsButton.Contains(e.Location))
                {
                    ParentRowsVisible = !ParentRowsVisible;
                    OnShowParentDetailsButtonClicked(this, EventArgs.Empty);
                }
                break;
            case HitTestType.ColumnHeader:
                SortBy(_columns[hit.Column]);
                break;
            case HitTestType.ColumnResize:
                if (e.Clicks > 1) { _columns[hit.Column].Width = MeasureColumn(hit.Column); break; }
                _drag = hit;
                _origin = e.X;
                _originalExtent = CellWidth(hit.Column);
                Capture = true;
                break;
            case HitTestType.RowResize:
                if (e.Clicks > 1) { _rowHeights.Remove(hit.Row); RefreshGridStyle(); break; }
                _drag = hit;
                _origin = e.Y;
                _originalExtent = RowHeight(hit.Row);
                Capture = true;
                break;
            case HitTestType.RowHeader:
                if (AllowNavigation && _relations.Count > 0 &&
                    (Mirrored ? _headers.Right - e.X : e.X - _headers.Left) < 16)
                {
                    SetExpanded(hit.Row, !_expanded.Contains(hit.Row));
                    break;
                }
                if (!MoveTo(hit.Row, Math.Max(0, _current.ColumnNumber))) break;
                if ((ModifierKeys & Keys.Control) == 0) _selected.Clear();
                if ((ModifierKeys & Keys.Shift) != 0 && (uint)_selectionStart < (uint)RowCount)
                {
                    for (int i = Math.Min(hit.Row, _selectionStart); i <= Math.Max(hit.Row, _selectionStart); i++)
                        _selected.Add(i);
                }
                else
                {
                    _selectionStart = hit.Row;
                    if (!_selected.Add(hit.Row)) _selected.Remove(hit.Row);
                }
                OnRowHeaderClick(EventArgs.Empty);
                Invalidate();
                break;
            case HitTestType.Cell:
                _selected.Clear();
                _selectionStart = hit.Row;
                if (!MoveTo(hit.Row, hit.Column)) break;
                if (_columns[hit.Column] is DataGridBoolColumn check) Toggle(check, hit.Row);
                else BeginEdit(_columns[hit.Column], hit.Row);
                break;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag?.Type == HitTestType.ColumnResize && _drag.Column < ColumnCount)
        {
            _columns[_drag.Column].Width = Math.Max(3, _originalExtent + (Mirrored ? _origin - e.X : e.X - _origin));
            return;
        }
        if (_drag?.Type == HitTestType.RowResize && _drag.Row < RowCount)
        {
            _rowHeights[_drag.Row] = Math.Max(_minimumHeight, _originalExtent + e.Y - _origin);
            RefreshGridStyle();
            return;
        }
        var link = LinkAt(e.Location);
        if (link != (_linkRow, _linkIndex))
        {
            (_linkRow, _linkIndex) = link;
            Invalidate();
        }

        Cursor? pointer = link.row >= 0 ? Cursors.Hand : HitTest(e.Location).Type switch
        {
            HitTestType.ColumnResize => Cursors.SizeWE,
            HitTestType.RowResize => Cursors.SizeNS,
            _ => null
        };
        if (pointer != null)
        {
            _restoreCursor ??= Cursor;
            Cursor = pointer;
        }
        else RestorePointer();
    }

    private void RestorePointer()
    {
        if (_restoreCursor == null) return;
        Cursor = _restoreCursor;
        _restoreCursor = null;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_drag != null) { _drag = null; Capture = false; }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) _drag = null;
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_drag == null) RestorePointer();
        if (_linkRow >= 0) { _linkRow = _linkIndex = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int steps = e.Delta / 120;
        if (steps == 0) steps = Math.Sign(e.Delta);
        ScrollTo(_offset.X, _offset.Y - steps * _baseHeight * 3);
        base.OnMouseWheel(e);
    }
}
