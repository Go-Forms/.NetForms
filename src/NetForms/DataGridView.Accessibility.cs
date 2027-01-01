using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using static System.Windows.Forms.SystemStrings;

namespace System.Windows.Forms;

public partial class DataGridView
{
    private DataGridViewTopRowAccessibleObject? _accessibleColumnHeaders;

    internal AccessibleObject AccessibleColumnHeaders =>
        _accessibleColumnHeaders ??= new DataGridViewTopRowAccessibleObject(this);

    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewAccessibleObject(this);

    protected class DataGridViewAccessibleObject : ControlAccessibleObject
    {
        private readonly DataGridView _owner;

        public DataGridViewAccessibleObject(DataGridView owner) : base(owner) => _owner = owner;

        public override int GetChildCount()
        {
            _owner.EnsureLayout();
            return (_owner.ColumnHeadersVisible ? 1 : 0) + _owner._visibleRows.Count
                + (_owner._hVisible ? 1 : 0) + (_owner._vVisible ? 1 : 0);
        }

        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0) return null;
            _owner.EnsureLayout();
            if (_owner.ColumnHeadersVisible && index-- == 0) return _owner.AccessibleColumnHeaders;
            if (index < _owner._visibleRows.Count) return _owner._rows[_owner._visibleRows[index]].AccessibilityObject;
            index -= _owner._visibleRows.Count;
            if (_owner._hVisible && index-- == 0) return _owner._hscroll.AccessibilityObject;
            if (_owner._vVisible && index == 0) return _owner._vscroll.AccessibilityObject;
            return null;
        }

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => base.Navigate(navigationDirection);
        public override AccessibleObject? GetFocused() => _owner.CurrentCell?.AccessibilityObject ?? base.GetFocused();

        public override AccessibleObject? GetSelected()
        {
            if (_owner.CurrentCell is { Selected: true } current) return current.AccessibilityObject;
            foreach (var (column, row) in _owner.OrderedSelection())
                if (_owner.CellAt(column, row) is { } cell) return cell.AccessibilityObject;
            return null;
        }

        public override AccessibleObject? HitTest(int x, int y)
        {
            if (!Bounds.Contains(x, y)) return null;
            var point = _owner.PointToClient(new Point(x, y));
            var hit = _owner.HitTest(point.X, point.Y);
            return hit.Type switch
            {
                DataGridViewHitTestType.HorizontalScrollBar => _owner._hscroll.AccessibilityObject,
                DataGridViewHitTestType.VerticalScrollBar => _owner._vscroll.AccessibilityObject,
                _ => _owner.CellAt(hit)?.AccessibilityObject ?? this,
            };
        }
    }

    protected class DataGridViewTopRowAccessibleObject : AccessibleObject
    {
        public DataGridViewTopRowAccessibleObject() { }
        public DataGridViewTopRowAccessibleObject(DataGridView owner) => Owner = owner;

        public DataGridView? Owner
        {
            get;
            set
            {
                if (field != null) throw new InvalidOperationException("The grid has already been assigned.");
                field = value;
            }
        }

        public override AccessibleRole Role => AccessibleRole.Row;
        public override AccessibleObject? Parent => Owner?.AccessibilityObject;
        public override string Name => Get("Top Row");
        public override string Value => Name;
        public override Rectangle Bounds
        {
            get
            {
                if (Owner is not { ColumnHeadersVisible: true } grid) return Rectangle.Empty;
                grid.EnsureLayout();
                var bounds = grid.ViewportRectangle;
                bounds.Height = grid.HeaderHeight;
                return grid.RectangleToScreen(bounds);
            }
        }

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => base.Navigate(navigationDirection);
        public override int GetChildCount() => Owner?.AccessibleColumnCount ?? 0;
        public override AccessibleObject? GetChild(int index) => Owner?.AccessibleCellAt(null, index);
    }

    internal int AccessibleColumnCount
    {
        get { EnsureLayout(); return _visibleColumns.Count + (RowHeadersVisible ? 1 : 0); }
    }

    internal AccessibleObject? AccessibleCellAt(DataGridViewRow? row, int index)
    {
        EnsureLayout();
        if (RowHeadersVisible && index-- == 0)
            return row == null ? TopLeftHeaderCell.AccessibilityObject : row.HeaderCell.AccessibilityObject;
        if ((uint)index >= (uint)_visibleColumns.Count) return null;
        var column = _visibleColumns[index];
        return row == null ? column.HeaderCell.AccessibilityObject : row.Cells[column.Index].AccessibilityObject;
    }

    internal void InvokeAccessibleCell(DataGridViewCell cell)
    {
        if (!Enabled || !cell.Visible) return;
        if (cell is DataGridViewTopLeftHeaderCell) { if (MultiSelect) SelectAll(); return; }
        if (cell is DataGridViewColumnHeaderCell && cell.OwningColumn is { } column)
        {
            if (column.SortMode == DataGridViewColumnSortMode.Automatic) SortByColumn(column);
            else if (ColumnSelectionEnabled) SelectOnlyCell(column.Index, -1);
            return;
        }
        if (cell is DataGridViewRowHeaderCell)
        {
            if (RowSelectionEnabled) SelectOnlyCell(-1, cell.RowIndex);
            return;
        }

        CurrentCell = cell;
        if (!cell.Selected) SelectOnlyCell(cell.ColumnIndex, cell.RowIndex);
        if (!ProcessSpaceKey(Keys.Space) && !cell.ReadOnly && cell.EditType != null)
        {
            if (IsCurrentCellInEditMode) EndEdit();
            else BeginEdit(true);
        }
    }
}

public partial class DataGridViewRow
{
    [Browsable(false)]
    public AccessibleObject AccessibilityObject => field ??= CreateAccessibilityInstance();

    protected virtual AccessibleObject CreateAccessibilityInstance() => new DataGridViewRowAccessibleObject(this);

    protected class DataGridViewRowAccessibleObject : AccessibleObject
    {
        public DataGridViewRowAccessibleObject() { }
        public DataGridViewRowAccessibleObject(DataGridViewRow owner) => Owner = owner;

        public DataGridViewRow? Owner
        {
            get;
            set
            {
                if (field != null) throw new InvalidOperationException("The row has already been assigned.");
                field = value;
            }
        }

        public override AccessibleRole Role => AccessibleRole.Row;
        public override string Name => string.Format(CultureInfo.CurrentCulture, Get("Row {0}"),
            Owner is { Index: >= 0 } row ? row.Index + 1 : -1);
        public override AccessibleObject? Parent => Owner?.DataGridView?.AccessibilityObject;
        public override Rectangle Bounds => Owner is { DataGridView: { } grid, Index: >= 0 } row
            ? grid.RectangleToScreen(grid.GetRowDisplayRectangle(row.Index, true)) : Rectangle.Empty;
        public override AccessibleStates State => AccessibleStates.Selectable
            | (Owner?.Selected == true ? AccessibleStates.Selected : 0)
            | (Owner is { DataGridView.Created: true, Displayed: false } ? AccessibleStates.Offscreen : 0);

        public override string Value => Owner?.DataGridView is { } grid
            ? string.Join(CultureInfo.CurrentCulture.TextInfo.ListSeparator, grid.Columns.DisplayOrder
                .Where(c => c.Visible).Select(c => Owner.Cells[c.Index].AccessibilityObject.Value)) : string.Empty;

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => base.Navigate(navigationDirection);
        public override int GetChildCount() => Owner?.DataGridView?.AccessibleColumnCount ?? 0;
        public override AccessibleObject? GetChild(int index) => Owner?.DataGridView?.AccessibleCellAt(Owner, index);
        public override AccessibleObject? GetFocused() => Owner?.DataGridView?.CurrentCell is { } current
            && current.OwningRow == Owner ? current.AccessibilityObject : null;

        public override void Select(AccessibleSelection flags)
        {
            if (Owner?.DataGridView is not { } grid) return;
            if ((flags & AccessibleSelection.TakeFocus) != 0) grid.Focus();
            if ((flags & AccessibleSelection.TakeSelection) != 0) grid.ClearSelection();
            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0) Owner.Selected = true;
            if ((flags & AccessibleSelection.RemoveSelection) != 0) Owner.Selected = false;
        }
    }
}

public abstract partial class DataGridViewCell
{
    [Browsable(false)]
    public AccessibleObject AccessibilityObject => field ??= CreateAccessibilityInstance();

    protected virtual AccessibleObject CreateAccessibilityInstance() => new DataGridViewCellAccessibleObject(this);

    protected class DataGridViewCellAccessibleObject : AccessibleObject
    {
        public DataGridViewCellAccessibleObject() { }
        public DataGridViewCellAccessibleObject(DataGridViewCell owner) => Owner = owner;

        public DataGridViewCell? Owner
        {
            get;
            set
            {
                if (field != null) throw new InvalidOperationException("The cell has already been assigned.");
                field = value;
            }
        }

        public override AccessibleRole Role => AccessibleRole.Cell;
        public override AccessibleObject? Parent =>
            Owner?.OwningRow?.AccessibilityObject ?? Owner?.DataGridView?.AccessibleColumnHeaders;

        public override Rectangle Bounds
        {
            get
            {
                if (Owner?.DataGridView is not { } grid || !Owner.Visible) return Rectangle.Empty;
                var rect = grid.GetCellDisplayRectangle(Owner.ColumnIndex, Owner.RowIndex, true);
                return rect.IsEmpty ? Rectangle.Empty : grid.RectangleToScreen(rect);
            }
        }

        public override string Name
        {
            get
            {
                if (Owner?.OwningColumn is not { } column) return string.Empty;
                string result = $"{column.HeaderText} {Parent?.Name}".Trim();
                if (column.SortMode != DataGridViewColumnSortMode.Automatic) return result;
                return result + ", " + Get(column.HeaderCell.SortGlyphDirection switch
                {
                    SortOrder.Ascending => "Sorted ascending.",
                    SortOrder.Descending => "Sorted descending.",
                    _ => "Not sorted.",
                });
            }
        }

        public override string? Value
        {
            get => Owner?.Value == null ? "(null)" : Owner.FormattedValue?.ToString() ?? Owner.Value?.ToString();
            set
            {
                if (Owner is not { ReadOnly: false } cell) return;
                cell.Value = value == null ? null : cell.ParseFormattedValue(value, cell.InheritedStyle, null, null);
            }
        }

        public override AccessibleStates State
        {
            get
            {
                var state = AccessibleStates.Selectable;
                if (Owner is not { } cell) return state;
                if (cell is not DataGridViewHeaderCell)
                {
                    state |= AccessibleStates.Focusable;
                    if (cell.ReadOnly) state |= AccessibleStates.ReadOnly;
                    if (cell.DataGridView?.CurrentCell == cell) state |= AccessibleStates.Focused;
                }
                if (cell.Selected) state |= AccessibleStates.Selected;
                if (cell.DataGridView is { Created: true } && !cell.Displayed) state |= AccessibleStates.Offscreen;
                return state;
            }
        }

        public override int GetChildCount() =>
            Owner?.DataGridView is { EditingControl: not null } grid && grid.CurrentCell == Owner ? 1 : 0;
        public override AccessibleObject? GetChild(int index) =>
            index == 0 && GetChildCount() > 0 ? Owner?.DataGridView?.EditingControl?.AccessibilityObject : null;

        public override string DefaultAction => Owner is { ReadOnly: false, EditType: not null } ? Get("Edit") : string.Empty;
        public override void DoDefaultAction() => Owner?.DataGridView?.InvokeAccessibleCell(Owner);

        public override void Select(AccessibleSelection flags)
        {
            if (Owner?.DataGridView is not { } grid || !Owner.Visible) return;
            if ((flags & AccessibleSelection.TakeFocus) != 0) grid.Focus();
            if (Owner is DataGridViewHeaderCell)
            {
                if ((flags & AccessibleSelection.TakeSelection) != 0)
                {
                    grid.ClearSelection();
                    if (Owner.OwningRow != null) Owner.OwningRow.Selected = true;
                    else if (Owner.OwningColumn != null) Owner.OwningColumn.Selected = true;
                    else grid.SelectAll();
                }
                return;
            }
            if ((flags & AccessibleSelection.TakeSelection) != 0)
            {
                grid.CurrentCell = Owner;
                grid.ClearSelection();
                Owner.Selected = true;
            }
            if ((flags & (AccessibleSelection.AddSelection | AccessibleSelection.ExtendSelection)) != 0) Owner.Selected = true;
            if ((flags & AccessibleSelection.RemoveSelection) != 0) Owner.Selected = false;
        }

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection)
        {
            if (Owner?.DataGridView is not { } grid ||
                navigationDirection is not (AccessibleNavigation.Up or AccessibleNavigation.Down)) return base.Navigate(navigationDirection);
            bool next = navigationDirection == AccessibleNavigation.Down;
            int row = Owner.RowIndex;
            if (row == -1 && !next) return null;
            int target = row == -1 ? grid.Rows.GetFirstRow(DataGridViewElementStates.Visible)
                : next ? grid.Rows.GetNextRow(row, DataGridViewElementStates.Visible)
                : grid.Rows.GetPreviousRow(row, DataGridViewElementStates.Visible);
            if (target == -1 && (next || !grid.ColumnHeadersVisible)) return null;
            if (target == -1) return Owner.OwningColumn?.HeaderCell.AccessibilityObject ?? grid.TopLeftHeaderCell.AccessibilityObject;
            var targetRow = grid.Rows[target];
            return Owner.ColumnIndex == -1 ? targetRow.HeaderCell.AccessibilityObject : targetRow.Cells[Owner.ColumnIndex].AccessibilityObject;
        }
    }
}

public partial class DataGridViewTextBoxCell
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewTextBoxCellAccessibleObject(this);

    protected class DataGridViewTextBoxCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewTextBoxCellAccessibleObject(DataGridViewCell owner) : base(owner) { }
    }
}

public partial class DataGridViewComboBoxCell
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewComboBoxCellAccessibleObject(this);

    protected class DataGridViewComboBoxCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewComboBoxCellAccessibleObject(DataGridViewCell owner) : base(owner) { }
    }
}

public partial class DataGridViewButtonCell
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewButtonCellAccessibleObject(this);

    protected class DataGridViewButtonCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewButtonCellAccessibleObject(DataGridViewCell owner) : base(owner) { }
        public override string DefaultAction => Get("Press");
    }
}

public partial class DataGridViewLinkCell
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewLinkCellAccessibleObject(this);

    protected class DataGridViewLinkCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewLinkCellAccessibleObject(DataGridViewCell owner) : base(owner) { }
        public override string DefaultAction => Get("Click");
    }
}

public partial class DataGridViewCheckBoxCell
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewCheckBoxCellAccessibleObject(this);

    protected class DataGridViewCheckBoxCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewCheckBoxCellAccessibleObject(DataGridViewCell owner) : base(owner) { }
        public override string DefaultAction => Owner?.ReadOnly == true ? string.Empty
            : Get(Owner?.FormattedValue is true or CheckState.Checked ? "Press to uncheck" : "Press to check");
    }
}

public partial class DataGridViewImageCell
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewImageCellAccessibleObject(this);

    protected class DataGridViewImageCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewImageCellAccessibleObject(DataGridViewCell owner) : base(owner) { }
        public override string? Description => (Owner as DataGridViewImageCell)?.Description;
    }
}

public partial class DataGridViewColumnHeaderCell
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewColumnHeaderCellAccessibleObject(this);

    protected class DataGridViewColumnHeaderCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewColumnHeaderCellAccessibleObject(DataGridViewColumnHeaderCell owner) : base(owner) { }
        public override AccessibleRole Role => AccessibleRole.ColumnHeader;
        public override string Name => Owner?.Value?.ToString() ?? string.Empty;
        public override string Value => Owner?.Value?.ToString() ?? string.Empty;
        public override string DefaultAction => Owner?.OwningColumn?.SortMode == DataGridViewColumnSortMode.Automatic
            ? Get("Press to sort column") : string.Empty;
    }
}

public partial class DataGridViewTopLeftHeaderCell
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewTopLeftHeaderCellAccessibleObject(this);

    protected class DataGridViewTopLeftHeaderCellAccessibleObject : DataGridViewColumnHeaderCellAccessibleObject
    {
        public DataGridViewTopLeftHeaderCellAccessibleObject(DataGridViewTopLeftHeaderCell owner) : base(owner) { }
        public override string Name => Get("Top Left Header Cell");
        public override string DefaultAction => Get("Press to Select All");
    }
}

public partial class DataGridViewRowHeaderCell
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewRowHeaderCellAccessibleObject(this);

    protected class DataGridViewRowHeaderCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewRowHeaderCellAccessibleObject(DataGridViewRowHeaderCell owner) : base(owner) { }
        public override AccessibleRole Role => AccessibleRole.RowHeader;
        public override string Name => Parent?.Name ?? string.Empty;
        public override string Value => Owner?.Value?.ToString() ?? string.Empty;
        public override string DefaultAction => Get("Press to select row");
    }
}
