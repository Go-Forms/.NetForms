using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>A bound grid with the original WinForms table and column style model.</summary>
[DefaultEvent(nameof(Navigate))]
[DefaultProperty(nameof(DataSource))]
public partial class DataGrid : Control, ISupportInitialize, IDataGridEditingService
{
    private readonly HScrollBar _horizontal = new() { Visible = false, TabStop = false };
    private readonly VScrollBar _vertical = new() { Visible = false, TabStop = false };
    private readonly Stack<ParentRow> _parents = new();
    private readonly HashSet<int> _selected = new();
    private readonly HashSet<int> _expanded = new();
    private readonly List<PropertyDescriptor> _relations = new();
    private readonly List<DataGridColumnStyle> _columns = new();
    private readonly BindingContext _fallbackContext = new();
    private object? _source;
    private string _member = string.Empty;
    private CurrencyManager? _manager;
    private DataGridTableStyle? _style;
    private DataGridTableStyle? _generated;
    private bool _binding, _moving, _disposing, _initialized, _pendingBinding;
    private int _initializing;
    private DataGridCell _current = new(-1, -1);

    private sealed record ParentRow(object? Source, string Member, CurrencyManager Manager,
        DataGridCell Cell, string Label, Point Offset, int[] Expanded);

    public DataGrid()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = SystemColors.Window;
        ForeColor = SystemColors.WindowText;
        TableStyles = new GridTableStylesCollection(this);
        _horizontal.Scroll += (s, e) => GridHScrolled(s!, e);
        _vertical.Scroll += (s, e) => GridVScrolled(s!, e);
        Controls.AddRange(_horizontal, _vertical);
        _initialized = true;
        RefreshGridStyle();
    }

    protected override Size DefaultSize => new(130, 80);
    protected override ImeMode DefaultImeMode => ImeMode.Disable;
    protected ScrollBar HorizScrollBar => _horizontal;
    protected ScrollBar VertScrollBar => _vertical;

    [Localizable(true)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public GridTableStylesCollection TableStyles { get; }

    [DefaultValue(null)]
    public object? DataSource
    {
        get => _source;
        set => SetDataBinding(value, _member);
    }

    [DefaultValue(null)]
    public string? DataMember
    {
        get => _member.Length == 0 ? null : _member;
        set => SetDataBinding(_source, value);
    }

    protected internal CurrencyManager? ListManager
    {
        get => _manager;
        set
        {
            if (_manager == value) return;
            CancelEditing();
            if (_manager != null)
            {
                _manager.ListChanged -= ListChanged;
                _manager.PositionChanged -= PositionChanged;
                _manager.MetaDataChanged -= MetadataChanged;
            }
            _manager = value;
            if (value != null)
            {
                value.ListChanged += ListChanged;
                value.PositionChanged += PositionChanged;
                value.MetaDataChanged += MetadataChanged;
            }
            _selected.Clear();
            _expanded.Clear();
            _rowHeights.Clear();
            _offset = Point.Empty;
            StylesChanged();
        }
    }

    public void BeginInit() => _initializing++;
    public void EndInit()
    {
        if (_initializing > 0 && --_initializing > 0) return;
        if (_pendingBinding) Bind();
        else StylesChanged();
    }

    public void SetDataBinding(object? dataSource, string? dataMember)
    {
        dataMember ??= string.Empty;
        if (dataSource is DBNull) dataSource = null;
        if (dataSource != null && dataSource is not (IList or IListSource))
            throw new ArgumentException("The data source must implement IList or IListSource.", nameof(dataSource));
        if (ReferenceEquals(_source, dataSource) && _member == dataMember && _parents.Count == 0) return;
        var old = (_source, _member);
        _source = dataSource;
        _member = dataMember;
        try { Bind(); }
        catch
        {
            (_source, _member) = old;
            throw;
        }
    }

    protected override void OnBindingContextChanged(EventArgs e)
    {
        base.OnBindingContextChanged(e);
        if (_source != null && !_disposing) Bind();
    }

    private void Bind()
    {
        _pendingBinding = _initializing != 0;
        if (_pendingBinding) return;
        var manager = _source == null ? null : (BindingContext ?? _fallbackContext)[_source, _member] as CurrencyManager;
        _parents.Clear();
        ListManager = manager;
        OnDataSourceChanged(EventArgs.Empty);
    }

    protected virtual DataGridColumnStyle CreateGridColumn(PropertyDescriptor prop, bool isDefault) =>
        isDefault ? DataGridTableStyle.NewColumn(prop, true) : CreateGridColumn(prop);

    protected virtual DataGridColumnStyle CreateGridColumn(PropertyDescriptor prop) =>
        DataGridTableStyle.NewColumn(prop, false);

    internal void StylesChanged()
    {
        if (!_initialized || _initializing > 0 || _binding || _disposing) return;
        _binding = true;
        try
        {
            CancelEditing();
            _columns.Clear();
            _relations.Clear();
            _generated?.Dispose();
            _generated = null;
            _style = null;
            if (_manager != null)
            {
                string name = _manager.GetListName();
                _style = TableStyles[name] ?? TableStyles[_member];
                if (_style == null && _manager.Count > 0 && _manager.List[0] is { } first)
                    _style = TableStyles[first.GetType().Name];
                var properties = _manager.GetItemProperties();
                foreach (PropertyDescriptor property in properties)
                    if (DataGridTableStyle.IsRelation(property)) _relations.Add(property);

                var style = _style;
                if (style == null || style.GridColumnStyles.Count == 0)
                {
                    _generated = style = new DataGridTableStyle(true) { MappingName = name, DataGrid = this };
                    style.GenerateColumns(properties, CreateGridColumn);
                }
                foreach (DataGridColumnStyle column in style.GridColumnStyles)
                {
                    var key = column.MappingName;
                    if (key.Length > 0) column.PropertyDescriptor = properties.Find(key, true);
                    if (column.PropertyDescriptor != null || key.Length == 0)
                        _columns.Add(column);
                }
            }
        }
        finally { _binding = false; }
        SyncCurrent();
        RefreshGridStyle();
    }

    internal void RefreshGridStyle()
    {
        if (!_initialized || _initializing > 0 || _binding || _disposing) return;
        if (ReadOnly || _style?.ReadOnly == true || _editing?.ReadOnly == true) CancelEditing();
        LayoutGrid();
        Invalidate();
    }

    private int RowCount => _manager?.Count ?? 0;
    private int ColumnCount => _columns.Count;

    private void SyncCurrent()
    {
        var next = RowCount > 0 && ColumnCount > 0
            ? new DataGridCell(Math.Clamp(_manager!.Position, 0, RowCount - 1), Math.Clamp(_current.ColumnNumber, 0, ColumnCount - 1))
            : new DataGridCell(-1, -1);
        if (next.Equals(_current)) return;
        _current = next;
        OnCurrentCellChanged(EventArgs.Empty);
    }

    private void MetadataChanged(object? sender, EventArgs e) => StylesChanged();
    private void PositionChanged(object? sender, EventArgs e)
    {
        if (_moving || _binding) return;
        if (_editing != null && _editRow != _manager?.Position && !_committing) CancelEditing();
        SyncCurrent();
        EnsureVisible();
        Invalidate();
    }

    private void ListChanged(object? sender, ListChangedEventArgs e)
    {
        if (_binding || _disposing) return;
        switch (e.ListChangedType)
        {
            case ListChangedType.PropertyDescriptorAdded:
            case ListChangedType.PropertyDescriptorChanged:
            case ListChangedType.PropertyDescriptorDeleted:
                StylesChanged();
                return;
            case ListChangedType.ItemChanged:
                Invalidate();
                return;
            case ListChangedType.ItemAdded:
            case ListChangedType.ItemDeleted:
            case ListChangedType.ItemMoved:
                int Map(int index)
                {
                    int n = e.NewIndex, old = e.OldIndex;
                    if (e.ListChangedType == ListChangedType.ItemAdded) return index >= n ? index + 1 : index;
                    if (e.ListChangedType == ListChangedType.ItemDeleted) return index == n ? -1 : index > n ? index - 1 : index;
                    return index == old ? n : index < old && index >= n ? index + 1
                        : index > old && index <= n ? index - 1 : index;
                }
                void Remap(HashSet<int> rows)
                {
                    var copy = new List<int>(rows);
                    rows.Clear();
                    foreach (int row in copy)
                    {
                        int r = Map(row);
                        if (r >= 0) rows.Add(r);
                    }
                }
                Remap(_selected);
                Remap(_expanded);
                var heights = new List<KeyValuePair<int, int>>(_rowHeights);
                _rowHeights.Clear();
                foreach (var pair in heights)
                {
                    int index = Map(pair.Key);
                    if (index >= 0) _rowHeights[index] = pair.Value;
                }
                break;
            default:
                _selected.Clear();
                _expanded.Clear();
                _rowHeights.Clear();
                if (ColumnCount == 0) { StylesChanged(); return; }
                break;
        }
        if (!_committing) CancelEditing();
        SyncCurrent();
        RefreshGridStyle();
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DataGridCell CurrentCell
    {
        get => _current;
        set
        {
            CheckCell(value.RowNumber, value.ColumnNumber);
            MoveTo(value.RowNumber, value.ColumnNumber);
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CurrentRowIndex
    {
        get => _current.RowNumber;
        set => CurrentCell = new DataGridCell(value, Math.Max(0, _current.ColumnNumber));
    }

    private void CheckRow(int row)
    {
        if ((uint)row >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(row));
    }

    private void CheckCell(int row, int col)
    {
        CheckRow(row);
        if ((uint)col >= (uint)ColumnCount) throw new ArgumentOutOfRangeException(nameof(col));
    }

    private bool MoveTo(int row, int col)
    {
        if ((uint)row >= (uint)RowCount || (uint)col >= (uint)ColumnCount) return false;
        var next = new DataGridCell(row, col);
        if (!_current.Equals(next))
        {
            if (!FinishEdit()) return false;
            _moving = true;
            try
            {
                if (_manager!.Position != row) _manager.Position = row;
                next.RowNumber = _manager.Position;
                _current = next;
            }
            finally { _moving = false; }
            OnCurrentCellChanged(EventArgs.Empty);
        }
        EnsureVisible();
        Invalidate();
        return true;
    }

    public object? this[int rowIndex, int columnIndex]
    {
        get
        {
            CheckCell(rowIndex, columnIndex);
            return _columns[columnIndex].GetColumnValueAtRow(_manager!, rowIndex);
        }
        set
        {
            CheckCell(rowIndex, columnIndex);
            _columns[columnIndex].SetColumnValueAtRow(_manager!, rowIndex, value);
            Invalidate();
        }
    }

    public object? this[DataGridCell cell]
    {
        get => this[cell.RowNumber, cell.ColumnNumber];
        set => this[cell.RowNumber, cell.ColumnNumber] = value;
    }

    public void Select(int row) { CheckRow(row); if (_selected.Add(row)) Invalidate(); }
    public void UnSelect(int row) { CheckRow(row); if (_selected.Remove(row)) Invalidate(); }
    public bool IsSelected(int row) { CheckRow(row); return _selected.Contains(row); }
    protected void ResetSelection() { _selected.Clear(); Invalidate(); }

    public bool IsExpanded(int rowNumber) { CheckRow(rowNumber); return _expanded.Contains(rowNumber); }
    public void Expand(int row) => SetExpanded(row, true);
    public void Collapse(int row) => SetExpanded(row, false);

    private void SetExpanded(int row, bool expand)
    {
        if (row != -1) CheckRow(row);
        if (expand && (!AllowNavigation || _relations.Count == 0)) return;
        if (row == -1)
        {
            _expanded.Clear();
            if (expand) for (int i = 0; i < RowCount; i++) _expanded.Add(i);
        }
        else if (expand) _expanded.Add(row);
        else _expanded.Remove(row);
        RefreshGridStyle();
    }

    public void NavigateTo(int rowNumber, string relationName)
    {
        CheckRow(rowNumber);
        if (!AllowNavigation) return;
        var relation = _relations.Find(r => string.Equals(r.Name, relationName, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException("Unknown relation.", nameof(relationName));
        if (!MoveTo(rowNumber, Math.Max(0, _current.ColumnNumber)) || !FinishEdit()) return;
        var child = relation.GetValue(_manager!.List[rowNumber]);
        if (child == null || (BindingContext ?? _fallbackContext)[child] is not CurrencyManager next) return;
        string label = _manager.GetListName();
        _parents.Push(new(_source, _member, _manager, _current, label, _offset, [.. _expanded]));
        _member = _member.Length == 0 ? relation.Name : _member + "." + relation.Name;
        ListManager = next;
        OnNavigate(new NavigateEventArgs(true));
    }

    public void NavigateBack()
    {
        if (_parents.Count == 0 || !FinishEdit()) return;
        var parent = _parents.Pop();
        _source = parent.Source;
        _member = parent.Member;
        ListManager = parent.Manager;
        foreach (int row in parent.Expanded) if (row < RowCount) _expanded.Add(row);
        _offset = parent.Offset;
        LayoutGrid();
        if (RowCount > 0 && ColumnCount > 0)
            MoveTo(Math.Clamp(parent.Cell.RowNumber, 0, RowCount - 1), Math.Clamp(parent.Cell.ColumnNumber, 0, ColumnCount - 1));
        OnNavigate(new NavigateEventArgs(false));
    }

    internal void SortBy(DataGridColumnStyle column)
    {
        if (_manager == null || column.PropertyDescriptor is not { } property ||
            !AllowSorting || _style?.AllowSorting == false || !FinishEdit()) return;
        _manager.SetSort(property, Equals(property, _manager.GetSortProperty()) &&
            _manager.GetSortDirection() == ListSortDirection.Ascending
                ? ListSortDirection.Descending : ListSortDirection.Ascending);
        Invalidate();
    }

    public void SubObjectsSiteChange(bool site)
    {
        var container = Site?.Container;
        if (container == null) return;
        void SetSite(IComponent item)
        {
            if (site && item.Site == null) container.Add(item);
            else if (!site && item.Site?.Container == container) container.Remove(item);
        }

        foreach (DataGridTableStyle table in TableStyles)
        {
            SetSite(table);
            foreach (DataGridColumnStyle column in table.GridColumnStyles) SetSite(column);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposing)
        {
            _disposing = true;
            ListManager = null;
            _generated?.Dispose();
            _parents.Clear();
            while (TableStyles.Count > 0) TableStyles[TableStyles.Count - 1].Dispose();
        }
        base.Dispose(disposing);
    }
}
