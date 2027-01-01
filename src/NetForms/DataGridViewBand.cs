using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>A row or a column: the part of the grid model that carries size, state and a default style.</summary>
public class DataGridViewBand : DataGridViewElement, ICloneable, IDisposable
{
    private DataGridViewCellStyle? _defaultCellStyle;
    private bool _visible = true;
    private bool _readOnly;
    private bool _frozen;

    internal DataGridViewBand() { LocalState = DataGridViewElementStates.Visible; }

    protected bool IsRow => this is DataGridViewRow;

    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    private Type? _defaultHeaderCellType;

    internal bool ShouldSerializeDefaultHeaderCellType() => _defaultHeaderCellType != null;

    [Browsable(false)]
    [AllowNull]
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public Type DefaultHeaderCellType
    {
        get => _defaultHeaderCellType ?? (IsRow ? typeof(DataGridViewRowHeaderCell) : typeof(DataGridViewColumnHeaderCell));
        set
        {
            if (value != null && !typeof(DataGridViewHeaderCell).IsAssignableFrom(value))
                throw new ArgumentException("Expected a DataGridViewHeaderCell type.", nameof(value));
            _defaultHeaderCellType = value;
        }
    }

    [AllowNull]
    protected DataGridViewHeaderCell HeaderCellCore
    {
        get => this is DataGridViewRow row ? row.HeaderCell : ((DataGridViewColumn)this).HeaderCell;
        set
        {
            if (this is DataGridViewRow row && value is null or DataGridViewRowHeaderCell)
                row.HeaderCell = (DataGridViewRowHeaderCell?)value;
            else if (this is DataGridViewColumn column && value is null or DataGridViewColumnHeaderCell)
                column.HeaderCell = (DataGridViewColumnHeaderCell?)value;
            else
                throw new ArgumentException("The header type does not match the band.", nameof(value));
        }
    }

    public int Index { get; internal set; } = -1;
    internal int LayoutOffset { get; set; }

    public object? Tag { get; set; }

    [DefaultValue(null)]
    public virtual ContextMenuStrip? ContextMenuStrip
    {
        get => this is DataGridViewRow && DataGridView is { } grid
            ? grid.GetRowMenu(Index, _contextMenuStrip) : _contextMenuStrip;
        set
        {
            if (_contextMenuStrip == value) return;
            _contextMenuStrip = value;
            if (this is DataGridViewColumn column) DataGridView?.NotifyColumnContextMenuStripChanged(column);
            else if (this is DataGridViewRow row) DataGridView?.NotifyRowContextMenuStripChanged(row);
        }
    }

    private protected ContextMenuStrip? StoredMenu => _contextMenuStrip;
    private ContextMenuStrip? _contextMenuStrip;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual bool Displayed => Visible && DataGridView?.Created == true && (this is DataGridViewColumn
        ? !DataGridView.GetColumnDisplayRectangle(Index, true).IsEmpty
        : !DataGridView.GetRowDisplayRectangle(Index, true).IsEmpty);

    [Browsable(false)]
    public virtual DataGridViewCellStyle InheritedStyle
    {
        get
        {
            var style = new DataGridViewCellStyle();
            if (DataGridView != null) style.ApplyStyle(DataGridView.DefaultCellStyle);
            if (HasDefaultCellStyle) style.ApplyStyle(DefaultCellStyle);
            return style;
        }
    }

    private DataGridViewCellStyleScopes StyleScope => this is DataGridViewColumn
        ? DataGridViewCellStyleScopes.Column : DataGridViewCellStyleScopes.Row;

    internal void ChangeStyleOwner(DataGridView? previous, DataGridView? next)
    {
        _defaultCellStyle?.Detach(previous, StyleScope);
        _defaultCellStyle?.Attach(next, StyleScope);
    }

    public virtual DataGridViewCellStyle DefaultCellStyle
    {
        get
        {
            if (_defaultCellStyle == null)
            {
                _defaultCellStyle = new DataGridViewCellStyle();
                _defaultCellStyle.Attach(DataGridView, StyleScope);
            }
            return _defaultCellStyle;
        }
        set
        {
            if (ReferenceEquals(_defaultCellStyle, value)) return;
            _defaultCellStyle?.Detach(DataGridView, StyleScope);
            _defaultCellStyle = value;
            _defaultCellStyle?.Attach(DataGridView, StyleScope);
            DataGridView?.InvalidateGridLayout();
            if (this is DataGridViewColumn column) DataGridView?.NotifyColumnDefaultCellStyleChanged(column);
            else if (this is DataGridViewRow row) DataGridView?.NotifyRowDefaultCellStyleChanged(row);
        }
    }

    public bool HasDefaultCellStyle => _defaultCellStyle != null;

    /// <summary>As in WinForms: a style is written only once created and set to something.</summary>
    internal bool ShouldSerializeDefaultCellStyle() =>
        _defaultCellStyle != null && !_defaultCellStyle.IsEquivalentTo(this switch
        {
            DataGridViewCheckBoxColumn check => new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleCenter,
                NullValue = check.ThreeState ? CheckState.Indeterminate : false
            },
            DataGridViewImageColumn image => new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleCenter,
                NullValue = DataGridViewImageCell.DefaultImage(image.CellTemplate is DataGridViewImageCell { ValueIsIcon: true })
            },
            DataGridViewButtonColumn => new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter },
            _ => new DataGridViewCellStyle()
        });

    public virtual bool Visible
    {
        get => _visible;
        set
        {
            if (_visible == value) return;
            _visible = value;
            LocalState = value ? LocalState | DataGridViewElementStates.Visible : LocalState & ~DataGridViewElementStates.Visible;
            DataGridView?.InvalidateGridLayout();
            DataGridView?.NotifyStateChanged(this, DataGridViewElementStates.Visible);
        }
    }

    public virtual bool ReadOnly
    {
        get => _readOnly || DataGridView?.ReadOnly == true;
        set
        {
            if (_readOnly == value) return;
            _readOnly = value;
            LocalState = value ? LocalState | DataGridViewElementStates.ReadOnly : LocalState & ~DataGridViewElementStates.ReadOnly;
            DataGridView?.NotifyStateChanged(this, DataGridViewElementStates.ReadOnly);
        }
    }

    public virtual bool Frozen
    {
        get => _frozen;
        set
        {
            if (_frozen == value) return;
            if (DataGridView != null) DataGridView.FreezeBands(this, value);
            else SetFrozen(value);
        }
    }

    internal void SetFrozen(bool value)
    {
        if (_frozen == value) return;
        _frozen = value;
        LocalState = value ? LocalState | DataGridViewElementStates.Frozen : LocalState & ~DataGridViewElementStates.Frozen;
        DataGridView?.NotifyStateChanged(this, DataGridViewElementStates.Frozen);
    }

    public virtual DataGridViewTriState Resizable
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewTriState));
            if (field == value) return;
            field = value;
            LocalState &= ~(DataGridViewElementStates.Resizable | DataGridViewElementStates.ResizableSet);
            if (value != DataGridViewTriState.NotSet) LocalState |= DataGridViewElementStates.ResizableSet;
            if (value == DataGridViewTriState.True) LocalState |= DataGridViewElementStates.Resizable;
            DataGridView?.NotifyStateChanged(this, DataGridViewElementStates.Resizable);
        }
    }

    public virtual bool Selected
    {
        get => false;
        set { if (value) throw new InvalidOperationException("The band does not belong to a grid."); }
    }

    public override DataGridViewElementStates State => LocalState
        | (Selected ? DataGridViewElementStates.Selected : 0)
        | (Displayed ? DataGridViewElementStates.Displayed : 0);

    internal static void ValidateFilter(DataGridViewElementStates filter)
    {
        const DataGridViewElementStates valid = DataGridViewElementStates.Displayed | DataGridViewElementStates.Frozen |
            DataGridViewElementStates.ReadOnly | DataGridViewElementStates.Resizable | DataGridViewElementStates.Selected |
            DataGridViewElementStates.Visible;
        if ((filter & ~valid) != 0) throw new ArgumentException("Invalid element state filter.", nameof(filter));
    }

    internal bool Matches(DataGridViewElementStates include, DataGridViewElementStates exclude = DataGridViewElementStates.None)
    {
        var state = LocalState;
        var needed = include | exclude;
        if ((needed & DataGridViewElementStates.Displayed) != 0 && Displayed) state |= DataGridViewElementStates.Displayed;
        if ((needed & DataGridViewElementStates.Selected) != 0 && Selected) state |= DataGridViewElementStates.Selected;
        if ((needed & DataGridViewElementStates.Resizable) != 0 && Resizable == DataGridViewTriState.True) state |= DataGridViewElementStates.Resizable;
        return (state & include) == include && (state & exclude) == 0;
    }

    public virtual object Clone()
    {
        var copy = (DataGridViewBand)Activator.CreateInstance(GetType())!;
        copy.Visible = _visible;
        copy.ReadOnly = _readOnly;
        copy.SetFrozen(_frozen);
        copy._defaultHeaderCellType = _defaultHeaderCellType;
        copy.Tag = Tag;
        copy._contextMenuStrip = _contextMenuStrip;
        if ((LocalState & DataGridViewElementStates.ResizableSet) != 0)
            copy.Resizable = (LocalState & DataGridViewElementStates.Resizable) != 0 ? DataGridViewTriState.True : DataGridViewTriState.False;
        if (_defaultCellStyle != null) copy._defaultCellStyle = (DataGridViewCellStyle)_defaultCellStyle.Clone();
        return copy;
    }

    public void Dispose() => Dispose(true);

    protected virtual void Dispose(bool disposing) { }
}

/// <summary>One column: its header, its width policy and the cell template its rows are built from.</summary>
/// <remarks>A component, as in WinForms: the designer gives each column a field and a block of its own.</remarks>
[DesignTimeVisible(false)]
[ToolboxItem(false)]
public class DataGridViewColumn : DataGridViewBand, IComponent
{
    private ISite? _site;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ISite? Site
    {
        get => _site;
        set => _site = value;
    }

    [Browsable(false)]
    public event EventHandler? Disposed;

    protected override void Dispose(bool disposing)
    {
        try
        {
            if (disposing)
            {
                _site?.Container?.Remove(this);
                Disposed?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            base.Dispose(disposing);
        }
    }

    private DataGridViewColumnHeaderCell? _headerCell;
    private int _displayIndex = -1;
    private int _width = 100;
    private int _minimumWidth = 5;
    private float _fillWeight = 100f;
    private DataGridViewAutoSizeColumnMode _autoSizeMode = DataGridViewAutoSizeColumnMode.NotSet;
    private DataGridViewCell? _template;

    public DataGridViewColumn() : this(new DataGridViewTextBoxCell()) { }

    public DataGridViewColumn(DataGridViewCell? cellTemplate)
    {
        AssignTemplate(cellTemplate);
    }

    [Browsable(false)]
    public string Name
    {
        get => _name;
        set
        {
            value ??= string.Empty;
            if (_name == value) return;
            _name = value;
            DataGridView?.Invalidate();
            DataGridView?.NotifyColumnNameChanged(this);
        }
    }

    private string _name = string.Empty;

    [Category("Appearance")]
    [Description("The caption text on the column's header cell.")]
    [Localizable(true)]
    public string HeaderText
    {
        get => _headerCell?.HeaderText ?? string.Empty;
        set => HeaderCell.Value = value ?? string.Empty;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public DataGridViewColumnHeaderCell HeaderCell
    {
        get
        {
            if (_headerCell == null)
            {
                _headerCell = (DataGridViewColumnHeaderCell)Activator.CreateInstance(DefaultHeaderCellType)!;
                _headerCell.OwningColumn = this;
                _headerCell.SetDataGridView(DataGridView);
            }
            return _headerCell;
        }
        set
        {
            if (ReferenceEquals(value, _headerCell)) return;
            if (value?.OwningColumn is { } previous) previous.HeaderCell = null;
            if (_headerCell != null)
            {
                _headerCell.OwningColumn = null;
                _headerCell.SetDataGridView(null);
            }
            _headerCell = value;
            if (value != null)
            {
                value.OwningColumn = this;
                value.SetDataGridView(DataGridView);
            }
            DataGridView?.NotifyColumnHeaderCellChanged(this);
        }
    }

    protected override void OnDataGridViewChanged()
    {
        _headerCell?.SetDataGridView(DataGridView);
        base.OnDataGridViewChanged();
    }

    [Browsable(false)]
    public override DataGridViewCellStyle InheritedStyle => base.InheritedStyle;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual DataGridViewCell? CellTemplate
    {
        get => _template;
        set => AssignTemplate(value);
    }

    private void AssignTemplate(DataGridViewCell? value)
    {
        if (_template is DataGridViewComboBoxCell previous) previous.TemplateOwner = null;
        _template = value;
        if (value is DataGridViewComboBoxCell combo) combo.TemplateOwner = this as DataGridViewComboBoxColumn;
    }

    // Column settings affect existing cells and the template used for subsequent rows.
    private protected void ApplyToCells<T>(Action<T> update, bool includeTemplate = true) where T : DataGridViewCell
    {
        if (includeTemplate)
        {
            if (_template is not T template) throw new InvalidOperationException("The column has no matching cell template.");
            update(template);
        }
        if (DataGridView is not { } grid || Index < 0) return;
        foreach (var row in grid.Rows.DistinctRows())
        {
            var cells = row.Cells;
            if (Index < cells.Count && cells[Index] is T cell) update(cell);
        }
        grid.InvalidateGridLayout();
    }

    [Browsable(false)]
    public Type CellType => _template?.GetType() ?? typeof(DataGridViewTextBoxCell);

    [DefaultValue(null)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    /// <summary>Null until set, as in WinForms: the cells then use their own type (string, bool, Image...).</summary>
    public Type? ValueType { get; set; }

    /// <summary>Name of the bound object's property this column shows.</summary>
    [Category("Data")]
    [Description("The name of the data source property or database column to which the DataGridViewColumn is bound.")]
    [DefaultValue("")]
    public string DataPropertyName
    {
        get => _dataPropertyName;
        set
        {
            value ??= string.Empty;
            if (_dataPropertyName == value) return;
            _dataPropertyName = value;
            DataGridView?.Invalidate();
            DataGridView?.NotifyColumnDataPropertyNameChanged(this);
        }
    }

    private string _dataPropertyName = string.Empty;

    /// <summary>Made by the grid for a property of its data source (AutoGenerateColumns): it goes when the source changes.</summary>
    internal bool IsAutoGenerated { get; set; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsDataBound => DataGridView?.IsBoundColumn(Index) == true;

    [Category("Layout")]
    [Description("The current width of the column.")]
    [Localizable(true)]
    public int Width
    {
        get => _width;
        set
        {
            value = Math.Max(value, _minimumWidth);
            if (_width == value) return;
            if (value > 65536) throw new ArgumentOutOfRangeException(nameof(value));
            _width = value;
            DataGridView?.InvalidateGridLayout();
            DataGridView?.NotifyColumnWidthChanged(this);
        }
    }

    [Category("Layout")]
    [DefaultValue(0)]
    public int DividerWidth
    {
        get => _dividerWidth;
        set
        {
            if ((uint)value > 65536) throw new ArgumentOutOfRangeException(nameof(value));
            if (_dividerWidth == value) return;
            _dividerWidth = value;
            DataGridView?.Invalidate();
            DataGridView?.NotifyColumnDividerWidthChanged(this);
        }
    }

    private int _dividerWidth;

    [Category("Layout")]
    [Description("The minimum width of the column in pixels.")]
    [DefaultValue(5)]
    [Localizable(true)]
    public int MinimumWidth
    {
        get => _minimumWidth;
        set
        {
            if (value < 2 || value > 65536) throw new ArgumentOutOfRangeException(nameof(value));
            if (_minimumWidth == value) return;
            _minimumWidth = value;
            if (_width < value) Width = value;
            DataGridView?.InvalidateGridLayout();
            DataGridView?.NotifyColumnMinimumWidthChanged(this);
        }
    }

    [Category("Layout")]
    [Description("The weight that is used when sizing this column in the Fill auto size mode.")]
    [DefaultValue(100F)]
    public float FillWeight
    {
        get => _fillWeight;
        set
        {
            if (!float.IsFinite(value) || value <= 0 || value > 65535) throw new ArgumentOutOfRangeException(nameof(value));
            _fillWeight = value;
            DataGridView?.InvalidateGridLayout();
        }
    }

    [Category("Layout")]
    [Description("Determines the auto size mode for this column.")]
    [DefaultValue(DataGridViewAutoSizeColumnMode.NotSet)]
    public DataGridViewAutoSizeColumnMode AutoSizeMode
    {
        get => _autoSizeMode;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewAutoSizeColumnMode));
            if (_autoSizeMode == value) return;
            if (Visible && DataGridView?.ColumnHeadersVisible == false && value == DataGridViewAutoSizeColumnMode.ColumnHeader)
                throw new InvalidOperationException("The column headers must be visible to use this sizing mode.");
            var previous = InheritedAutoSizeMode;
            _autoSizeMode = value;
            DataGridView?.InvalidateGridLayout();
            DataGridView?.NotifyAutoSizeColumnModeChanged(this, previous);
        }
    }

    /// <summary>The mode actually in force: the column's own, or the grid's when the column says NotSet.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DataGridViewAutoSizeColumnMode InheritedAutoSizeMode =>
        _autoSizeMode != DataGridViewAutoSizeColumnMode.NotSet
            ? _autoSizeMode
            : (DataGridViewAutoSizeColumnMode)(DataGridView?.AutoSizeColumnsMode ?? DataGridViewAutoSizeColumnsMode.None);

    [Category("Behavior")]
    [Description("The sort mode for the column.")]
    [DefaultValue(DataGridViewColumnSortMode.NotSortable)]
    public DataGridViewColumnSortMode SortMode
    {
        get => _sortMode;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewColumnSortMode));
            if (_sortMode == value) return;
            _sortMode = value;
            DataGridView?.Invalidate();
            DataGridView?.NotifyColumnSortModeChanged(this);
        }
    }

    private DataGridViewColumnSortMode _sortMode = DataGridViewColumnSortMode.NotSortable;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int DisplayIndex
    {
        get => _displayIndex;
        set
        {
            if (DataGridView is { } grid)
            {
                if ((uint)value >= (uint)grid.Columns.Count) throw new ArgumentOutOfRangeException(nameof(value));
                if (value != _displayIndex) grid.Columns.MoveDisplayIndex(this, value);
            }
            else
            {
                if (value < -1 || value == int.MaxValue) throw new ArgumentOutOfRangeException(nameof(value));
                _displayIndex = value;
            }
        }
    }

    [Category("Appearance")]
    [Description("The text used for ToolTips.")]
    [DefaultValue("")]
    [Localizable(true)]
    public string ToolTipText
    {
        get => _toolTipText;
        set
        {
            value ??= string.Empty;
            if (_toolTipText == value) return;
            _toolTipText = value;
            DataGridView?.Invalidate();
            DataGridView?.NotifyColumnToolTipTextChanged(this);
        }
    }

    private string _toolTipText = string.Empty;

    [Category("Behavior")]
    [Description("Indicates whether the user can edit the column's cells.")]
    [DefaultValue(false)]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool ReadOnly
    {
        get => base.ReadOnly;
        set => base.ReadOnly = value;
    }

    [Category("Behavior")]
    [Description("Indicates whether the column is resizable.")]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    /// <summary>
    /// As in WinForms: what was set, else what the grid allows (AllowUserToResizeColumns), and outside a
    /// grid NotSet. Written only when set.
    /// </summary>
    public override DataGridViewTriState Resizable
    {
        get => base.Resizable != DataGridViewTriState.NotSet ? base.Resizable
            : DataGridView == null ? DataGridViewTriState.NotSet
            : DataGridView.AllowUserToResizeColumns ? DataGridViewTriState.True : DataGridViewTriState.False;
        set => base.Resizable = value;
    }

    internal bool ShouldSerializeResizable() => base.Resizable != DataGridViewTriState.NotSet;

    public virtual int GetPreferredWidth(DataGridViewAutoSizeColumnMode autoSizeColumnMode, bool fixedHeight) =>
        DataGridView?.MeasureColumn(this, autoSizeColumnMode, fixedHeight) ?? -1;

    internal void SetDisplayIndex(int value) => _displayIndex = value;

    internal bool ShouldSerializeHeaderText() => HeaderText.Length != 0;

    /// <summary>Makes the cell a row of this column starts life with.</summary>
    internal DataGridViewCell CreateCell()
    {
        var cell = (DataGridViewCell)(_template ?? new DataGridViewTextBoxCell()).Clone();
        cell.OwningColumn = this;
        return cell;
    }

    public override object Clone()
    {
        var copy = (DataGridViewColumn)base.Clone();
        if (_headerCell != null) copy.HeaderCell = (DataGridViewColumnHeaderCell)_headerCell.Clone();
        copy._width = _width;
        copy._dividerWidth = _dividerWidth;
        copy._minimumWidth = _minimumWidth;
        copy._fillWeight = _fillWeight;
        copy._autoSizeMode = _autoSizeMode;
        copy.CellTemplate = (DataGridViewCell?)_template?.Clone();
        copy.Name = Name;
        copy.ValueType = ValueType;
        copy.DataPropertyName = DataPropertyName;
        copy.SortMode = SortMode;
        return copy;
    }

    public override string ToString() => $"DataGridViewColumn {{ Name={Name}, Index={Index} }}";

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new DataGridView? DataGridView => base.DataGridView;

    [Category("Appearance")]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override DataGridViewCellStyle DefaultCellStyle { get => base.DefaultCellStyle; set => base.DefaultCellStyle = value; }

    [DefaultValue(null)]
    [Category("Behavior")]
    public override ContextMenuStrip? ContextMenuStrip { get => base.ContextMenuStrip; set => base.ContextMenuStrip = value; }

    [Category("Layout")]
    [DefaultValue(false)]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool Frozen { get => base.Frozen; set => base.Frozen = value; }

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new bool HasDefaultCellStyle => base.HasDefaultCellStyle;

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new int Index => base.Index;

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override bool Selected
    {
        get => DataGridView?.IsColumnSelected(Index) ?? base.Selected;
        set
        {
            if (DataGridView != null) DataGridView.SetColumnSelected(Index, value);
            else base.Selected = value;
        }
    }

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override DataGridViewElementStates State => base.State;

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new object? Tag { get => base.Tag; set => base.Tag = value; }

    [Category("Appearance")]
    [DefaultValue(true)]
    [Localizable(true)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool Visible { get => base.Visible; set => base.Visible = value; }
}

public class DataGridViewTextBoxColumn : DataGridViewColumn
{
    public DataGridViewTextBoxColumn() : base(new DataGridViewTextBoxCell())
    {
        // The one column type that sorts by itself (WinForms: DataGridViewColumnSortMode.Automatic).
        base.SortMode = DataGridViewColumnSortMode.Automatic;
    }

    [Category("Behavior")]
    [Description("Specifies the maximum number of characters that can be entered into the text box.")]
    [DefaultValue(32767)]
    public int MaxInputLength
    {
        get => (CellTemplate as DataGridViewTextBoxCell)?.MaxInputLength ?? 32767;
        set => ApplyToCells<DataGridViewTextBoxCell>(cell => cell.MaxInputLength = value);
    }

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Behavior")]
    [DefaultValue(DataGridViewColumnSortMode.Automatic)]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new DataGridViewColumnSortMode SortMode { get => base.SortMode; set => base.SortMode = value; }
}

public class DataGridViewCheckBoxColumn : DataGridViewColumn
{
    private DataGridViewCheckBoxCell Template => CellTemplate as DataGridViewCheckBoxCell
        ?? throw new InvalidOperationException("The column has no matching cell template.");

    public DataGridViewCheckBoxColumn() : this(false) { }

    public DataGridViewCheckBoxColumn(bool threeState) : base(new DataGridViewCheckBoxCell(threeState))
    {
        DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        DefaultCellStyle.NullValue = threeState ? CheckState.Indeterminate : false;
    }

    [Category("Behavior")]
    [Description("Indicates whether the hosted check box cells will allow three check states rather than two.")]
    [DefaultValue(false)]
    public bool ThreeState
    {
        get => (CellTemplate as DataGridViewCheckBoxCell)?.ThreeState ?? false;
        set
        {
            var previous = ThreeState;
            ApplyToCells<DataGridViewCheckBoxCell>(cell => cell.ThreeState = value);
            if (previous != value && Equals(DefaultCellStyle.NullValue, previous ? CheckState.Indeterminate : false))
                DefaultCellStyle.NullValue = value ? CheckState.Indeterminate : false;
        }
    }

    [Category("Data")]
    [Description("The underlying value corresponding to a cell value of true, which appears as a checked box.")]
    [DefaultValue(null)]
    public object? TrueValue
    {
        get => (CellTemplate as DataGridViewCheckBoxCell)?.TrueValue;
        set => ApplyToCells<DataGridViewCheckBoxCell>(cell => cell.TrueValue = value);
    }

    [Category("Data")]
    [Description("The underlying value corresponding to a cell value of false, which appears as an unchecked box.")]
    [DefaultValue(null)]
    public object? FalseValue
    {
        get => (CellTemplate as DataGridViewCheckBoxCell)?.FalseValue;
        set => ApplyToCells<DataGridViewCheckBoxCell>(cell => cell.FalseValue = value);
    }

    [Category("Appearance")]
    [Description("The visual style of each check box.")]
    [DefaultValue(FlatStyle.Standard)]
    public FlatStyle FlatStyle
    {
        get => Template.FlatStyle;
        set => ApplyToCells<DataGridViewCheckBoxCell>(cell => cell.FlatStyle = value);
    }

    [Category("Data")]
    [Description("The value represented by an indeterminate check box.")]
    [DefaultValue(null)]
    public object? IndeterminateValue
    {
        get => Template.IndeterminateValue;
        set => ApplyToCells<DataGridViewCheckBoxCell>(cell => cell.IndeterminateValue = value);
    }
}

public class DataGridViewButtonColumn : DataGridViewColumn
{
    private DataGridViewButtonCell Template => CellTemplate as DataGridViewButtonCell
        ?? throw new InvalidOperationException("The column has no matching cell template.");

    public DataGridViewButtonColumn() : base(new DataGridViewButtonCell()) =>
        DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

    [Category("Appearance")]
    [Description("The default text displayed on the button cell.")]
    [DefaultValue(null)]
    public string? Text { get; set { field = value; DataGridView?.Invalidate(); } }

    [Category("Appearance")]
    [Description("Indicates whether the DataGridViewButtonColumn.Text property value is displayed as the button text for cells in this column.")]
    [DefaultValue(false)]
    public bool UseColumnTextForButtonValue
    {
        get => (CellTemplate as DataGridViewButtonCell)?.UseColumnTextForButtonValue ?? false;
        set => ApplyToCells<DataGridViewButtonCell>(cell => cell.UseColumnTextForButtonValue = value);
    }

    [Category("Appearance")]
    [Description("The visual style of the buttons in the column.")]
    [DefaultValue(FlatStyle.Standard)]
    public FlatStyle FlatStyle
    {
        get => Template.FlatStyle;
        set => ApplyToCells<DataGridViewButtonCell>(cell => cell.FlatStyle = value);
    }

    public override object Clone()
    {
        var copy = (DataGridViewButtonColumn)base.Clone();
        copy.Text = Text;
        return copy;
    }
}

public class DataGridViewLinkColumn : DataGridViewColumn
{
    private DataGridViewLinkCell Template => CellTemplate as DataGridViewLinkCell
        ?? throw new InvalidOperationException("The column has no matching cell template.");

    public DataGridViewLinkColumn() : base(new DataGridViewLinkCell()) { }

    [Category("Appearance")]
    [Description("The link text displayed in all of the column's cells.")]
    [DefaultValue(null)]
    public string? Text { get; set { field = value; DataGridView?.Invalidate(); } }

    [Category("Appearance")]
    [Description("The color used to display an unselected link within cells in the column.")]
    public Color LinkColor
    {
        get => (CellTemplate as DataGridViewLinkCell)?.LinkColor ?? DataGridViewLinkCell.DefaultLinkColor;
        set => ApplyToCells<DataGridViewLinkCell>(cell => cell.LinkColor = value);
    }

    internal bool ShouldSerializeLinkColor() => LinkColor != DataGridViewLinkCell.DefaultLinkColor;

    [Category("Appearance")]
    [Description("Indicates whether the DataGridViewLinkColumn.Text property value is displayed as the link text.")]
    [DefaultValue(false)]
    public bool UseColumnTextForLinkValue
    {
        get => (CellTemplate as DataGridViewLinkCell)?.UseColumnTextForLinkValue ?? false;
        set => ApplyToCells<DataGridViewLinkCell>(cell => cell.UseColumnTextForLinkValue = value);
    }

    [Category("Appearance")]
    [Description("The text color while the link is pressed.")]
    public Color ActiveLinkColor
    {
        get => Template.ActiveLinkColor;
        set => ApplyToCells<DataGridViewLinkCell>(cell => cell.ActiveLinkColor = value);
    }

    [Category("Appearance")]
    [Description("The text color for visited links.")]
    public Color VisitedLinkColor
    {
        get => Template.VisitedLinkColor;
        set => ApplyToCells<DataGridViewLinkCell>(cell => cell.VisitedLinkColor = value);
    }

    [Category("Behavior")]
    [Description("Specifies when the link is underlined.")]
    [DefaultValue(LinkBehavior.SystemDefault)]
    public LinkBehavior LinkBehavior
    {
        get => Template.LinkBehavior;
        set => ApplyToCells<DataGridViewLinkCell>(cell => cell.LinkBehavior = value);
    }

    [Category("Behavior")]
    [Description("Tracks which links have been visited.")]
    [DefaultValue(true)]
    public bool TrackVisitedState
    {
        get => Template.TrackVisitedState;
        set => ApplyToCells<DataGridViewLinkCell>(cell => cell.TrackVisitedState = value);
    }

    internal bool ShouldSerializeActiveLinkColor() => ActiveLinkColor != Color.Red;
    internal bool ShouldSerializeVisitedLinkColor() => VisitedLinkColor != Theme.LinkVisited;

    public override object Clone()
    {
        var copy = (DataGridViewLinkColumn)base.Clone();
        copy.Text = Text;
        return copy;
    }
}

public class DataGridViewImageColumn : DataGridViewColumn
{
    private DataGridViewImageCell Template => CellTemplate as DataGridViewImageCell
        ?? throw new InvalidOperationException("The column has no matching cell template.");

    public DataGridViewImageColumn() : this(false) { }

    public DataGridViewImageColumn(bool valuesAreIcons) : base(new DataGridViewImageCell(valuesAreIcons))
    {
        DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        DefaultCellStyle.NullValue = DataGridViewImageCell.DefaultImage(valuesAreIcons);
    }

    [Category("Appearance")]
    [Description("The image displayed in the cells of this column when the cell's DataGridViewCell.Value property is not set and the cell's DataGridViewImageCell.ValueIsIcon property is set to false.")]
    [DefaultValue(null)]
    public Image? Image { get; set { field = value; DataGridView?.Invalidate(); } }

    [Category("Appearance")]
    [Description("User-defined text associated with the image.")]
    [DefaultValue("")]
    public string Description
    {
        get => (CellTemplate as DataGridViewImageCell)?.Description ?? string.Empty;
        set => ApplyToCells<DataGridViewImageCell>(cell => cell.Description = value);
    }

    [Category("Appearance")]
    [Description("Specifies how images are positioned and sized within cells.")]
    [DefaultValue(DataGridViewImageCellLayout.Normal)]
    public DataGridViewImageCellLayout ImageLayout
    {
        get => Template.ImageLayout == DataGridViewImageCellLayout.NotSet ? DataGridViewImageCellLayout.Normal : Template.ImageLayout;
        set => ApplyToCells<DataGridViewImageCell>(cell => cell.ImageLayout = value);
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Icon? Icon
    {
        get;
        set { field = value; DataGridView?.Invalidate(); }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ValuesAreIcons
    {
        get => Template.ValueIsIcon;
        set
        {
            var previous = ValuesAreIcons;
            ApplyToCells<DataGridViewImageCell>(cell => cell.ValueIsIcon = value);
            if (previous != value && ReferenceEquals(DefaultCellStyle.NullValue, DataGridViewImageCell.DefaultImage(previous)))
                DefaultCellStyle.NullValue = DataGridViewImageCell.DefaultImage(value);
        }
    }

    public override object Clone()
    {
        var copy = (DataGridViewImageColumn)base.Clone();
        copy.Image = Image;
        copy.Icon = Icon;
        return copy;
    }
}

public class DataGridViewComboBoxColumn : DataGridViewColumn
{
    public DataGridViewComboBoxColumn() : base(new DataGridViewComboBoxCell()) { }

    private DataGridViewComboBoxCell Template => CellTemplate as DataGridViewComboBoxCell
        ?? throw new InvalidOperationException("The column has no combo box cell template.");

    internal void ReplicateItems() =>
        ApplyToCells<DataGridViewComboBoxCell>(cell => cell.CopyItemsFrom(Template), includeTemplate: false);

    [Category("Data")]
    [Description("The collection of objects used as selections in the combo boxes.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public DataGridViewComboBoxCell.ObjectCollection Items => Template.Items;

    [Category("Data")]
    [Description("The data source that populates the selections for the combo boxes.")]
    [DefaultValue(null)]
    public object? DataSource
    {
        get => Template.DataSource;
        set => ApplyToCells<DataGridViewComboBoxCell>(cell => cell.DataSource = value);
    }

    [Category("Data")]
    [Description("A string that specifies the property or column from which to retrieve strings for display in the combo boxes.")]
    [DefaultValue("")]
    public string DisplayMember
    {
        get => Template.DisplayMember;
        set => ApplyToCells<DataGridViewComboBoxCell>(cell => cell.DisplayMember = value);
    }

    [Category("Data")]
    [Description("A string that specifies the property or column from which to get values that correspond to the selections in the drop-down list.")]
    [DefaultValue("")]
    public string ValueMember
    {
        get => Template.ValueMember;
        set => ApplyToCells<DataGridViewComboBoxCell>(cell => cell.ValueMember = value);
    }

    [Category("Behavior")]
    [Description("The maximum number of items in the drop-down list of the cells in the column.")]
    [DefaultValue(8)]
    public int MaxDropDownItems
    {
        get => Template.MaxDropDownItems;
        set => ApplyToCells<DataGridViewComboBoxCell>(cell => cell.MaxDropDownItems = value);
    }

    [Category("Behavior")]
    [Description("Selects list entries as the user types.")]
    [DefaultValue(true)]
    public bool AutoComplete
    {
        get => Template.AutoComplete;
        set => ApplyToCells<DataGridViewComboBoxCell>(cell => cell.AutoComplete = value);
    }

    [Category("Appearance")]
    [Description("Specifies how the drop-down button and border are displayed.")]
    [DefaultValue(DataGridViewComboBoxDisplayStyle.DropDownButton)]
    public DataGridViewComboBoxDisplayStyle DisplayStyle
    {
        get => Template.DisplayStyle;
        set => ApplyToCells<DataGridViewComboBoxCell>(cell => cell.DisplayStyle = value);
    }

    [Category("Appearance")]
    [Description("Shows the selected display style only for the current cell.")]
    [DefaultValue(false)]
    public bool DisplayStyleForCurrentCellOnly
    {
        get => Template.DisplayStyleForCurrentCellOnly;
        set => ApplyToCells<DataGridViewComboBoxCell>(cell => cell.DisplayStyleForCurrentCellOnly = value);
    }

    [Category("Behavior")]
    [Description("The width of the drop-down list, in pixels.")]
    [DefaultValue(1)]
    public int DropDownWidth
    {
        get => Template.DropDownWidth;
        set => ApplyToCells<DataGridViewComboBoxCell>(cell => cell.DropDownWidth = value);
    }

    [Category("Appearance")]
    [Description("The visual style of the combo box.")]
    [DefaultValue(FlatStyle.Standard)]
    public FlatStyle FlatStyle
    {
        get => Template.FlatStyle;
        set => ApplyToCells<DataGridViewComboBoxCell>(cell => cell.FlatStyle = value);
    }

    [Category("Behavior")]
    [Description("Sorts the drop-down items by display text.")]
    [DefaultValue(false)]
    public bool Sorted
    {
        get => Template.Sorted;
        set => ApplyToCells<DataGridViewComboBoxCell>(cell => cell.Sorted = value);
    }
}

/// <summary>One row: its cells, its height and its header.</summary>
public partial class DataGridViewRow : DataGridViewBand
{
    private readonly DataGridViewCellCollection _cells;
    private int _height = -1;
    private DataGridViewRowHeaderCell? _headerCell;

    public DataGridViewRow()
    {
        _cells = CreateCellsInstance();
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public DataGridViewCellCollection Cells => _cells;

    protected virtual DataGridViewCellCollection CreateCellsInstance() => new(this);

    private string _errorText = string.Empty;

    /// <summary>The row's error message (WinForms shows it as an icon in the row header; a CellValidating handler sets it).</summary>
    [DefaultValue("")]
    [NotifyParentProperty(true)]
    [Category("Appearance")]
    [Description("The error message text for row-level errors.")]
    [AllowNull]
    public string ErrorText
    {
        get { RequireIndividualRow(); return GetErrorText(Index); }
        set
        {
            RequireIndividualRow();
            value ??= string.Empty;
            if (_errorText == value) return;
            _errorText = value;
            DataGridView?.NotifyRowErrorChanged(this);
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public DataGridViewRowHeaderCell HeaderCell
    {
        get
        {
            if (_headerCell == null)
            {
                _headerCell = (DataGridViewRowHeaderCell)Activator.CreateInstance(DefaultHeaderCellType)!;
                _headerCell.OwningRow = this;
                _headerCell.SetDataGridView(DataGridView);
            }
            return _headerCell;
        }
        set
        {
            if (ReferenceEquals(value, _headerCell)) return;
            if (value?.OwningRow is { } previous) previous.HeaderCell = null;
            if (_headerCell != null)
            {
                _headerCell.OwningRow = null;
                _headerCell.SetDataGridView(null);
            }
            _headerCell = value;
            if (value != null)
            {
                value.OwningRow = this;
                value.SetDataGridView(DataGridView);
            }
            DataGridView?.NotifyRowHeaderCellChanged(this);
        }
    }

    internal object? HeaderCellValue => _headerCell?.Value;

    protected override void OnDataGridViewChanged()
    {
        _headerCell?.SetDataGridView(DataGridView);
        _cells.Rebind();
        base.OnDataGridViewChanged();
    }

    [Category("Appearance")]
    [Description("The current height of the row.")]
    public int Height
    {
        get => HeightAt(Index);
        set
        {
            RequireIndividualRow();
            value = Math.Max(value, _minimumHeight);
            if (_height == value) return;
            if (value > 65536) throw new ArgumentOutOfRangeException(nameof(value));
            _height = value;
            DataGridView?.InvalidateGridLayout();
            DataGridView?.NotifyRowHeightChanged(this);
        }
    }

    [Category("Appearance")]
    [DefaultValue(0)]
    public int DividerHeight
    {
        get => _dividerHeight;
        set
        {
            RequireIndividualRow();
            if ((uint)value > 65536) throw new ArgumentOutOfRangeException(nameof(value));
            if (_dividerHeight == value) return;
            _dividerHeight = value;
            DataGridView?.Invalidate();
            DataGridView?.NotifyRowDividerHeightChanged(this);
        }
    }

    private int _dividerHeight;

    /// <summary>A row's height before anyone sets it, as in WinForms: the default font's height + 9.</summary>
    internal static int DefaultHeight => Control.DefaultFont.Height + 9;

    internal bool ShouldSerializeHeight() => Height != DefaultHeight;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int MinimumHeight
    {
        get => DataGridView?.GetRowHeight(Index, _height >= 0 ? _height : DefaultHeight, _minimumHeight).Minimum ?? _minimumHeight;
        set
        {
            RequireIndividualRow();
            if (value < 2 || value > 65536) throw new ArgumentOutOfRangeException(nameof(value));
            if (_minimumHeight == value) return;
            _minimumHeight = value;
            if (Height < value) Height = value;
            DataGridView?.NotifyRowMinimumHeightChanged(this);
        }
    }

    private int _minimumHeight = 3;

    /// <summary>True for the blank row at the bottom that AllowUserToAddRows offers.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsNewRow => DataGridView != null && DataGridView.NewRowIndex == Index;

    [Browsable(false)]
    public override DataGridViewCellStyle InheritedStyle
    {
        get { RequireIndividualRow(); return StyleAt(Index); }
    }

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override bool Selected
    {
        get { RequireIndividualRow(); return DataGridView != null ? DataGridView.IsRowSelected(Index) : base.Selected; }
        set
        {
            RequireIndividualRow();
            if (DataGridView != null) DataGridView.SetRowSelected(Index, value);
            else base.Selected = value;
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override bool Displayed { get { RequireIndividualRow(); return base.Displayed; } }

    [Browsable(false)]
    public object? DataBoundItem => IsNewRow ? null : DataGridView?.GetBoundItem(Index);

    public ContextMenuStrip? GetContextMenuStrip(int rowIndex) =>
        DataGridView is { } grid ? grid.GetRowMenu(rowIndex, StoredMenu) : StoredMenu;
    public string GetErrorText(int rowIndex) => DataGridView?.GetRowError(rowIndex, _errorText) ?? _errorText;
    public virtual DataGridViewElementStates GetState(int rowIndex)
    {
        ValidateRowIndex(rowIndex);
        if (DataGridView is not { } grid) return State;
        var target = grid.Rows.SharedRow(rowIndex);
        return target.IsShared ? target.StateAt(rowIndex, DataGridViewElementStates.Displayed | DataGridViewElementStates.Selected)
                               : target.State;
    }

    public virtual int GetPreferredHeight(int rowIndex, DataGridViewAutoSizeRowMode autoSizeRowMode, bool fixedWidth)
    {
        if (DataGridView == null) return -1;
        if ((uint)rowIndex >= (uint)DataGridView.RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        return DataGridView.MeasureRow(DataGridView.Rows.SharedRow(rowIndex), rowIndex, autoSizeRowMode, fixedWidth);
    }

    public void CreateCells(DataGridView dataGridView)
    {
        ArgumentNullException.ThrowIfNull(dataGridView);
        if (DataGridView != null) throw new InvalidOperationException("The row already belongs to a grid.");
        _cells.Clear();
        foreach (DataGridViewColumn column in dataGridView.Columns) _cells.Add(column.CreateCell());
    }

    public void CreateCells(DataGridView dataGridView, params object?[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        CreateCells(dataGridView);
        SetValues(values);
    }

    public bool SetValues(params object?[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (DataGridView?.VirtualMode == true) throw new InvalidOperationException("SetValues cannot be used in virtual mode.");
        for (int i = 0; i < values.Length && i < _cells.Count; i++) _cells[i].Value = values[i];
        return values.Length <= _cells.Count;
    }

    public DataGridViewCell? GetCell(string columnName)
    {
        int index = DataGridView?.Columns.IndexOfName(columnName) ?? -1;
        return index >= 0 && index < _cells.Count ? _cells[index] : null;
    }

    public Rectangle GetRowBounds() => DataGridView?.GetRowDisplayRectangle(Index, false) ?? Rectangle.Empty;

    public override object Clone()
    {
        var copy = (DataGridViewRow)base.Clone();
        copy._minimumHeight = _minimumHeight;
        copy._height = _height;
        copy._dividerHeight = _dividerHeight;
        if (_headerCell != null) copy.HeaderCell = (DataGridViewRowHeaderCell)_headerCell.Clone();
        foreach (DataGridViewCell cell in _cells) copy.Cells.Add((DataGridViewCell)cell.Clone());
        return copy;
    }

    public override string ToString() => $"DataGridViewRow {{ Index={Index} }}";

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new DataGridView? DataGridView => base.DataGridView;

    [Category("Appearance")]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public override DataGridViewCellStyle DefaultCellStyle { get => base.DefaultCellStyle; set => base.DefaultCellStyle = value; }

    [DefaultValue(null)]
    [Category("Behavior")]
    public override ContextMenuStrip? ContextMenuStrip {
        get { RequireIndividualRow(); return base.ContextMenuStrip; }
        set { RequireIndividualRow(); base.ContextMenuStrip = value; }
    }

    [DefaultValue(false)]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool Frozen {
        get { RequireIndividualRow(); return base.Frozen; }
        set { RequireIndividualRow(); base.Frozen = value; }
    }

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new bool HasDefaultCellStyle => base.HasDefaultCellStyle;

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new int Index => base.Index;

    [Category("Behavior")]
    [DefaultValue(false)]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool ReadOnly {
        get { RequireIndividualRow(); return base.ReadOnly; }
        set { RequireIndividualRow(); base.ReadOnly = value; }
    }

    [Category("Behavior")]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override DataGridViewTriState Resizable
    {
        get { RequireIndividualRow(); return ResizableCore; }
        set { RequireIndividualRow(); base.Resizable = value; }
    }

    internal bool ShouldSerializeResizable() => base.Resizable != DataGridViewTriState.NotSet;

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override DataGridViewElementStates State => base.State;

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new object? Tag { get => base.Tag; set => base.Tag = value; }

    [DefaultValue(true)]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool Visible {
        get { RequireIndividualRow(); return base.Visible; }
        set { RequireIndividualRow(); base.Visible = value; }
    }
}

public class DataGridViewCellCollection : BaseCollection, IList, IList<DataGridViewCell>
{
    private readonly DataGridViewRow _owner;
    protected override ArrayList List => field ??= ArrayList.Adapter(_cells);
    private readonly List<DataGridViewCell> _cells = new();

    public DataGridViewCellCollection(DataGridViewRow dataGridViewRow) =>
        _owner = dataGridViewRow ?? throw new ArgumentNullException(nameof(dataGridViewRow));

    public event CollectionChangeEventHandler? CollectionChanged;
    protected void OnCollectionChanged(CollectionChangeEventArgs e) => CollectionChanged?.Invoke(this, e);

    private void CheckMutable()
    {
        if (_owner.DataGridView != null)
            throw new InvalidOperationException("The number of cells in an attached row is controlled by the grid's columns.");
    }

    private static void CheckAvailable(DataGridViewCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (cell.OwningRow != null || cell.DataGridView != null)
            throw new InvalidOperationException("The cell already belongs to a row or grid.");
    }

    public override int Count => _cells.Count;

    public DataGridViewCell this[int index]
    {
        get => _cells[index];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            CheckAvailable(value);
            var previous = _cells[index];
            var grid = _owner.DataGridView;
            bool current = grid?.CurrentCell == previous;
            if (current && grid!.IsCurrentCellInEditMode && !grid.EndEdit())
                throw new InvalidOperationException("The current cell edit could not be committed.");
            Detach(previous);
            Attach(value, index);
            _cells[index] = value;
            if (current) grid!.ReplacedCurrentCell(value);
            grid?.InvalidateGridLayout();
        }
    }

    public DataGridViewCell this[string columnName]
    {
        get
        {
            int index = _owner.DataGridView?.Columns.IndexOfName(columnName) ?? -1;
            if (index < 0) throw new ArgumentException("No column named '" + columnName + "'.", nameof(columnName));
            return _cells[index];
        }
        set
        {
            int index = _owner.DataGridView?.Columns.IndexOfName(columnName) ?? -1;
            if (index < 0) throw new ArgumentException("No column named '" + columnName + "'.", nameof(columnName));
            this[index] = value;
        }
    }

    public virtual int Add(DataGridViewCell dataGridViewCell)
    {
        CheckMutable();
        CheckAvailable(dataGridViewCell);
        int index = _cells.Count;
        InsertInternal(index, dataGridViewCell);
        return index;
    }

    void ICollection<DataGridViewCell>.Add(DataGridViewCell item) => Add(item);

    public virtual void AddRange(params DataGridViewCell[] dataGridViewCells)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewCells);
        CheckMutable();
        var seen = new HashSet<DataGridViewCell>(ReferenceEqualityComparer.Instance);
        foreach (var cell in dataGridViewCells)
        {
            CheckAvailable(cell);
            if (!seen.Add(cell)) throw new InvalidOperationException("The same cell cannot be added twice.");
        }
        foreach (var cell in dataGridViewCells)
        {
            Attach(cell, _cells.Count);
            _cells.Add(cell);
        }
        OnCollectionChanged(new CollectionChangeEventArgs(CollectionChangeAction.Refresh, null));
    }

    private void Attach(DataGridViewCell cell, int index)
    {
        cell.OwningRow = _owner;
        var grid = _owner.DataGridView;
        cell.OwningColumn = grid != null && index < grid.Columns.Count ? grid.Columns[index] : null;
        cell.SetDataGridView(grid);
    }

    private static void Detach(DataGridViewCell cell)
    {
        cell.OwningRow = null;
        cell.OwningColumn = null;
        cell.SetDataGridView(null);
    }

    internal void Rebind()
    {
        for (int i = 0; i < _cells.Count; i++) Attach(_cells[i], i);
    }

    public virtual void Clear()
    {
        CheckMutable();
        ClearInternal();
    }

    internal void ClearInternal()
    {
        foreach (var cell in _cells) Detach(cell);
        _cells.Clear();
        OnCollectionChanged(new CollectionChangeEventArgs(CollectionChangeAction.Refresh, null));
    }

    public virtual bool Contains(DataGridViewCell dataGridViewCell) => _cells.Contains(dataGridViewCell);
    public int IndexOf(DataGridViewCell dataGridViewCell) => _cells.IndexOf(dataGridViewCell);

    public virtual void Insert(int index, DataGridViewCell dataGridViewCell)
    {
        CheckMutable();
        CheckAvailable(dataGridViewCell);
        InsertInternal(index, dataGridViewCell);
    }

    internal void InsertInternal(int index, DataGridViewCell cell)
    {
        _cells.Insert(index, cell);
        for (int i = index; i < _cells.Count; i++) Attach(_cells[i], i);
        OnCollectionChanged(new CollectionChangeEventArgs(CollectionChangeAction.Add, cell));
    }

    public virtual void Remove(DataGridViewCell cell)
    {
        CheckMutable();
        int index = _cells.IndexOf(cell);
        if (index < 0) throw new ArgumentException("The specified cell does not belong to this collection.");
        RemoveAtInternal(index);
    }

    bool ICollection<DataGridViewCell>.Remove(DataGridViewCell item)
    {
        if (!Contains(item)) return false;
        Remove(item);
        return true;
    }

    public virtual void RemoveAt(int index)
    {
        CheckMutable();
        RemoveAtInternal(index);
    }

    internal void RemoveAtInternal(int index)
    {
        var cell = _cells[index];
        Detach(cell);
        _cells.RemoveAt(index);
        for (int i = index; i < _cells.Count; i++) Attach(_cells[i], i);
        OnCollectionChanged(new CollectionChangeEventArgs(CollectionChangeAction.Remove, cell));
    }

    public void CopyTo(DataGridViewCell[] array, int index) => _cells.CopyTo(array, index);
    public new IEnumerator<DataGridViewCell> GetEnumerator() => _cells.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _cells.GetEnumerator();

    bool IList.IsFixedSize => false;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    object? IList.this[int index] { get => _cells[index]; set => this[index] = (DataGridViewCell)value!; }
    int IList.Add(object? value) => Add((DataGridViewCell)value!);
    bool IList.Contains(object? value) => value is DataGridViewCell c && Contains(c);
    int IList.IndexOf(object? value) => value is DataGridViewCell c ? IndexOf(c) : -1;
    void IList.Insert(int index, object? value) => Insert(index, (DataGridViewCell)value!);
    void IList.Remove(object? value) { if (value is DataGridViewCell c) Remove(c); }
    void ICollection.CopyTo(Array array, int index) => ((ICollection)_cells).CopyTo(array, index);
}

public class DataGridViewColumnCollection : BaseCollection, IList, IList<DataGridViewColumn>
{
    private readonly DataGridView _owner;
    protected override ArrayList List => field ??= ArrayList.Adapter(_columns);
    protected DataGridView DataGridView => _owner;
    private readonly List<DataGridViewColumn> _columns = new();
    // Row cells are indexed by collection position. Only presentation and navigation use this order.
    private readonly List<DataGridViewColumn> _displayOrder = new();
    internal IReadOnlyList<DataGridViewColumn> DisplayOrder => _displayOrder;

    public event CollectionChangeEventHandler? CollectionChanged;
    protected virtual void OnCollectionChanged(CollectionChangeEventArgs e) => CollectionChanged?.Invoke(this, e);

    public DataGridViewColumnCollection(DataGridView dataGridView) => _owner = dataGridView;

    public override int Count => _columns.Count;

    public DataGridViewColumn this[int index] => _columns[index];

    DataGridViewColumn IList<DataGridViewColumn>.this[int index]
    {
        get => _columns[index];
        set => throw new NotSupportedException();
    }

    public DataGridViewColumn this[string columnName]
    {
        get
        {
            int i = IndexOfName(columnName);
            if (i < 0) throw new ArgumentException("No column named '" + columnName + "'.", nameof(columnName));
            return _columns[i];
        }
    }

    public virtual int Add(DataGridViewColumn dataGridViewColumn)
    {
        int index = Count;
        InsertCore(index, dataGridViewColumn);
        return index;
    }

    private void InsertCore(int index, DataGridViewColumn dataGridViewColumn)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewColumn);
        if ((uint)index > (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (dataGridViewColumn.DataGridView != null) throw new InvalidOperationException("The column already belongs to a grid.");
        int display = dataGridViewColumn.DisplayIndex;
        if (display < 0 || display > Count) display = index;
        _columns.Insert(index, dataGridViewColumn);
        _displayOrder.Insert(display, dataGridViewColumn);
        Reindex();
        dataGridViewColumn.SetDataGridView(_owner);
        _owner.ColumnsChanged(dataGridViewColumn);
        NotifyShiftedColumns(display + 1, Count - 1);
        _owner.NotifyColumnAdded(dataGridViewColumn);
        OnCollectionChanged(new CollectionChangeEventArgs(CollectionChangeAction.Add, dataGridViewColumn));
    }

    internal void MoveDisplayIndex(DataGridViewColumn column, int value)
    {
        int old = column.DisplayIndex;
        if (_displayOrder[value].Frozen != column.Frozen)
            throw new InvalidOperationException("Frozen columns cannot be moved across the frozen boundary.");
        _displayOrder.RemoveAt(old);
        _displayOrder.Insert(value, column);
        Reindex();
        _owner.InvalidateGridLayout();
        _owner.NotifyColumnDisplayIndexChanged(column);
        NotifyShiftedColumns(Math.Min(old, value), Math.Max(old, value), column);
    }

    private void NotifyShiftedColumns(int first, int last, DataGridViewColumn? moved = null)
    {
        if (first > last) return;
        // WinForms raises the event for the moved column first, then in collection order.
        foreach (var column in _columns.ToArray())
        {
            if (column != moved && column.DisplayIndex >= first && column.DisplayIndex <= last)
                _owner.NotifyColumnDisplayIndexChanged(column);
        }
    }

    public virtual int Add(string? columnName, string? headerText)
    {
        var column = new DataGridViewTextBoxColumn { Name = columnName ?? string.Empty, HeaderText = headerText ?? string.Empty };
        return Add(column);
    }

    void ICollection<DataGridViewColumn>.Add(DataGridViewColumn item) => Add(item);

    public virtual void AddRange(params DataGridViewColumn[] dataGridViewColumns)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewColumns);
        foreach (var column in dataGridViewColumns) Add(column);
    }

    public virtual void Clear()
    {
        if (Count == 0) return;
        var removed = _columns.ToArray();
        _owner.BeforeRemovingColumn(null);
        _columns.Clear();
        _displayOrder.Clear();
        foreach (var column in removed) column.SetDataGridView(null);
        _owner.ColumnsChanged(null);
        foreach (var column in removed) _owner.NotifyColumnRemoved(column);
        OnCollectionChanged(new CollectionChangeEventArgs(CollectionChangeAction.Refresh, null));
    }

    public virtual bool Contains(DataGridViewColumn dataGridViewColumn) => _columns.Contains(dataGridViewColumn);

    public virtual bool Contains(string columnName) => IndexOfName(columnName) >= 0;

    public int IndexOf(DataGridViewColumn dataGridViewColumn) => _columns.IndexOf(dataGridViewColumn);

    internal int IndexOfName(string? columnName)
    {
        if (string.IsNullOrEmpty(columnName)) return -1;
        for (int i = 0; i < _columns.Count; i++)
        {
            if (string.Equals(_columns[i].Name, columnName, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    public virtual void Insert(int columnIndex, DataGridViewColumn dataGridViewColumn) => InsertCore(columnIndex, dataGridViewColumn);

    public virtual void Remove(DataGridViewColumn dataGridViewColumn)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewColumn);
        if (!Contains(dataGridViewColumn)) throw new ArgumentException("The column does not belong to this grid.", nameof(dataGridViewColumn));
        RemoveAt(dataGridViewColumn.Index);
    }

    bool ICollection<DataGridViewColumn>.Remove(DataGridViewColumn column)
    {
        if (!Contains(column)) return false;
        Remove(column);
        return true;
    }

    public virtual void Remove(string columnName) => Remove(this[columnName]);

    public virtual void RemoveAt(int index)
    {
        var column = _columns[index];
        _owner.BeforeRemovingColumn(column);
        int display = column.DisplayIndex;
        _columns.RemoveAt(index);
        _displayOrder.RemoveAt(display);
        column.SetDataGridView(null);
        Reindex();
        _owner.ColumnsChanged(null, index);
        NotifyShiftedColumns(display, Count - 1);
        _owner.NotifyColumnRemoved(column);
        OnCollectionChanged(new CollectionChangeEventArgs(CollectionChangeAction.Remove, column));
    }

    public int GetColumnCount(DataGridViewElementStates includeFilter)
    {
        DataGridViewBand.ValidateFilter(includeFilter);
        int count = 0;
        foreach (var column in _columns) if (column.Matches(includeFilter)) count++;
        return count;
    }

    public int GetColumnsWidth(DataGridViewElementStates includeFilter)
    {
        DataGridViewBand.ValidateFilter(includeFilter);
        int width = 0;
        foreach (var column in _columns) if (column.Matches(includeFilter)) width += column.Width;
        return width;
    }

    public DataGridViewColumn? GetFirstColumn(DataGridViewElementStates includeFilter) =>
        GetFirstColumn(includeFilter, DataGridViewElementStates.None);

    public DataGridViewColumn? GetFirstColumn(DataGridViewElementStates includeFilter, DataGridViewElementStates excludeFilter) =>
        Find(-1, 1, includeFilter, excludeFilter);

    public DataGridViewColumn? GetLastColumn(DataGridViewElementStates includeFilter, DataGridViewElementStates excludeFilter) =>
        Find(Count, -1, includeFilter, excludeFilter);

    public DataGridViewColumn? GetNextColumn(DataGridViewColumn dataGridViewColumnStart, DataGridViewElementStates includeFilter, DataGridViewElementStates excludeFilter)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewColumnStart);
        return Find(dataGridViewColumnStart.DisplayIndex, 1, includeFilter, excludeFilter);
    }

    public DataGridViewColumn? GetPreviousColumn(DataGridViewColumn dataGridViewColumnStart, DataGridViewElementStates includeFilter, DataGridViewElementStates excludeFilter)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewColumnStart);
        return Find(dataGridViewColumnStart.DisplayIndex, -1, includeFilter, excludeFilter);
    }

    private DataGridViewColumn? Find(int start, int step, DataGridViewElementStates include, DataGridViewElementStates exclude)
    {
        DataGridViewBand.ValidateFilter(include);
        DataGridViewBand.ValidateFilter(exclude);
        for (int i = start + step; (uint)i < (uint)Count; i += step)
        {
            var column = _displayOrder[i];
            if (column.Matches(include, exclude)) return column;
        }
        return null;
    }

    private void Reindex()
    {
        for (int i = 0; i < _columns.Count; i++)
        {
            ((DataGridViewBand)_columns[i]).Index = i;
            _displayOrder[i].SetDisplayIndex(i);
        }
    }

    public void CopyTo(DataGridViewColumn[] array, int index) => _columns.CopyTo(array, index);
    public new IEnumerator<DataGridViewColumn> GetEnumerator() => _columns.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _columns.GetEnumerator();

    bool IList.IsFixedSize => false;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    object? IList.this[int index] { get => _columns[index]; set => throw new NotSupportedException(); }
    int IList.Add(object? value) => Add((DataGridViewColumn)value!);
    void IList.Clear() => Clear();
    bool IList.Contains(object? value) => value is DataGridViewColumn c && Contains(c);
    int IList.IndexOf(object? value) => value is DataGridViewColumn c ? IndexOf(c) : -1;
    void IList.Insert(int index, object? value) => Insert(index, (DataGridViewColumn)value!);
    void IList.Remove(object? value) { if (value is DataGridViewColumn c) Remove(c); }
    void ICollection.CopyTo(Array array, int index) => ((ICollection)_columns).CopyTo(array, index);
}

public partial class DataGridViewRowCollection : IList, IList<DataGridViewRow>
{
    private readonly DataGridView _owner;
    protected ArrayList List => field ??= ArrayList.Adapter(_rows);
    protected DataGridView DataGridView => _owner;
    private readonly List<DataGridViewRow> _rows = new();

    public event CollectionChangeEventHandler? CollectionChanged;
    protected virtual void OnCollectionChanged(CollectionChangeEventArgs e) => CollectionChanged?.Invoke(this, e);

    public DataGridViewRow SharedRow(int rowIndex) => _rows[rowIndex];
    internal bool IsVisible(int index) => _rows[index].VisibleCore;
    public virtual DataGridViewElementStates GetRowState(int rowIndex) => _rows[rowIndex].GetState(rowIndex);

    public DataGridViewRowCollection(DataGridView dataGridView) => _owner = dataGridView;

    public int Count => _rows.Count;
    public bool IsReadOnly => false;

    public DataGridViewRow this[int index] => Unshare(index);

    DataGridViewRow IList<DataGridViewRow>.this[int index]
    {
        get => this[index];
        set => throw new NotSupportedException();
    }

    /// <summary>Adds an empty row built from the column templates.</summary>
    public virtual int Add() => Add(_owner.CreateRowFromTemplate());

    public virtual int Add(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        int start = AddIndex;
        Insert(start, count);
        return start + count - 1;
    }

    private int AddIndex => _owner.NewRowIndex >= 0 ? _owner.NewRowIndex : Count;

    public virtual int Add(DataGridViewRow dataGridViewRow)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewRow);
        CheckInsert(AddIndex);
        return AddCore(dataGridViewRow);
    }

    public virtual int Add(params object?[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (_owner.VirtualMode) throw new InvalidOperationException("Values cannot be specified in virtual mode.");
        var row = _owner.CreateRowFromTemplate();
        row.SetValues(values);
        return Add(row);
    }

    internal int AddCore(DataGridViewRow row)
    {
        int index = AddIndex;
        InsertCore(index, new[] { row });
        return index;
    }

    public virtual int AddCopy(int indexSource) => AddCopies(indexSource, 1);

    public virtual int AddCopies(int indexSource, int count)
    {
        int start = AddIndex;
        InsertCopies(indexSource, start, count);
        return start + count - 1;
    }

    void ICollection<DataGridViewRow>.Add(DataGridViewRow item) => Add(item);

    public virtual void AddRange(params DataGridViewRow[] dataGridViewRows) => InsertRange(AddIndex, dataGridViewRows);

    private void CheckInsert(int rowIndex)
    {
        if ((uint)rowIndex > (uint)Count) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        if (_owner.IsBound) throw new InvalidOperationException("Rows cannot be added to a data-bound DataGridView.");
        if (_owner.ColumnCount == 0) throw new InvalidOperationException("Rows cannot be added to a DataGridView that has no columns.");
        if (rowIndex > AddIndex) throw new InvalidOperationException("No row can be inserted after the uncommitted new row.");
    }

    private void InsertCore(int index, DataGridViewRow[] rows)
    {
        if (rows.Length == 0) return;
        var seen = rows.Length > 1 ? new HashSet<DataGridViewRow>() : null;
        foreach (var row in rows)
        {
            ArgumentNullException.ThrowIfNull(row);
            if (row.DataGridView != null || seen?.Add(row) == false)
                throw new InvalidOperationException("The row already belongs to a grid.");
            if (row.Cells.Count > _owner.ColumnCount) throw new ArgumentException("The row has more cells than the grid has columns.");
        }
        foreach (var row in rows)
        {
            while (row.Cells.Count < _owner.ColumnCount) row.Cells.Add(_owner.Columns[row.Cells.Count].CreateCell());
        }
        _rows.InsertRange(index, rows);
        Reindex(index + rows.Length);
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            bool share = CollectionChanged == null;
            for (int c = 0; share && c < row.Cells.Count; c++) share = row.Cells[c].CanShare;
            if (share) row.ShareCount = 1;
            else ((DataGridViewBand)row).Index = index + i;
            row.SetDataGridView(_owner);
        }
        NotifyInsertion(index, rows.Length, rows.Length == 1 ? rows[0] : null);
    }

    /// <summary>Removes the records through the source when bound, and keeps any row for new records.</summary>
    public virtual void Clear()
    {
        if (_owner.IsBound)
        {
            _owner.RemovableList.Clear();
            return;
        }
        _owner.PrepareRowsClear();
        int count = _rows.Count;
        foreach (var row in _rows) Detach(row);
        _rows.Clear();
        OnCollectionChanged(new CollectionChangeEventArgs(CollectionChangeAction.Refresh, null));
        if (count > 0) _owner.NotifyRowsRemoved(new DataGridViewRowsRemovedEventArgs(0, count));
        _owner.RowsCleared();
    }

    internal void InsertBound(int index) => InsertShared(index, _owner.CreateRowFromTemplate(), 1);

    // Bound values belong to the list. One row template suffices until a caller
    // requests an individual row. The insertion row has its own default values.
    internal void ResetBound(int count, bool newRow)
    {
        foreach (var row in _rows) Detach(row);
        _rows.Clear();
        _rows.EnsureCapacity(checked(count + (newRow ? 1 : 0)));
        if (count > 0) AddTemplate(count);
        if (newRow) AddTemplate(1);
        OnCollectionChanged(new CollectionChangeEventArgs(CollectionChangeAction.Refresh, null));

        void AddTemplate(int copies)
        {
            var shared = _owner.CreateRowFromTemplate();
            shared.ShareCount = copies;
            shared.SetDataGridView(_owner);
            for (int i = 0; i < copies; i++) _rows.Add(shared);
        }
    }

    private static void Detach(DataGridViewRow row)
    {
        if (row.IsShared && --row.ShareCount > 0) return;
        ((DataGridViewBand)row).Index = -1;
        row.SetDataGridView(null);
    }

    public virtual bool Contains(DataGridViewRow dataGridViewRow) => _rows.Contains(dataGridViewRow);

    public int IndexOf(DataGridViewRow dataGridViewRow) => _rows.IndexOf(dataGridViewRow);

    public virtual void Insert(int rowIndex, DataGridViewRow dataGridViewRow)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewRow);
        CheckInsert(rowIndex);
        InsertCore(rowIndex, new[] { dataGridViewRow });
    }

    public virtual void Insert(int rowIndex, params object?[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (_owner.VirtualMode) throw new InvalidOperationException("Values cannot be specified in virtual mode.");
        var row = _owner.CreateRowFromTemplate();
        row.SetValues(values);
        Insert(rowIndex, row);
    }

    public virtual void Insert(int rowIndex, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        CheckInsert(rowIndex);
        InsertShared(rowIndex, _owner.CreateRowFromTemplate(), count);
    }

    public virtual void InsertRange(int rowIndex, params DataGridViewRow[] dataGridViewRows)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewRows);
        CheckInsert(rowIndex);
        InsertCore(rowIndex, dataGridViewRows);
    }

    public virtual void InsertCopy(int indexSource, int indexDestination) => InsertCopies(indexSource, indexDestination, 1);

    public virtual void InsertCopies(int indexSource, int indexDestination, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        CheckInsert(indexDestination);
        var source = _rows[indexSource];
        if (count == 1 && CollectionChanged != null)
        {
            if (source.IsShared) throw new InvalidOperationException("The source row is shared.");
            InsertCore(indexDestination, new[] { (DataGridViewRow)source.Clone() });
        }
        else
        {
            InsertShared(indexDestination, source.IsShared ? source : (DataGridViewRow)source.Clone(), count);
        }
    }

    public virtual void Remove(DataGridViewRow dataGridViewRow)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewRow);
        int index = _rows.IndexOf(dataGridViewRow);
        if (index < 0) throw new ArgumentException("The row does not belong to this grid.", nameof(dataGridViewRow));
        RemoveAt(index);
    }

    bool ICollection<DataGridViewRow>.Remove(DataGridViewRow row)
    {
        if (!Contains(row)) return false;
        Remove(row);
        return true;
    }

    public virtual void RemoveAt(int index)
    {
        if (index < 0 || index >= _rows.Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (index == _owner.NewRowIndex) throw new InvalidOperationException("Uncommitted new row cannot be deleted.");
        if (_owner.IsBound)
        {
            _owner.RemovableList.RemoveAt(index);
            return;
        }
        RemoveAtCore(index);
    }

    internal void RemoveAtCore(int index)
    {
        var row = _owner.HasRowUnsharedHandlers || CollectionChanged != null ? this[index] : _rows[index];
        _rows.RemoveAt(index);
        Detach(row);
        Reindex(index);
        _owner.ShiftSelection(index, -1, columns: false);
        _owner.InvalidateGridLayout();
        OnCollectionChanged(new CollectionChangeEventArgs(CollectionChangeAction.Remove, row));
        _owner.NotifyRowsRemoved(new DataGridViewRowsRemovedEventArgs(index, 1));
    }

    public int GetRowCount(DataGridViewElementStates includeFilter)
    {
        DataGridViewBand.ValidateFilter(includeFilter);
        int count = 0;
        if (includeFilter == DataGridViewElementStates.None) return Count;
        for (int i = 0; i < Count; i++) if (Matches(i, includeFilter)) count++;
        return count;
    }

    public int GetRowsHeight(DataGridViewElementStates includeFilter)
    {
        DataGridViewBand.ValidateFilter(includeFilter);
        int height = 0;
        for (int i = 0; i < Count; i++) if (Matches(i, includeFilter)) height += _rows[i].HeightAt(i);
        return height;
    }

    public int GetFirstRow(DataGridViewElementStates includeFilter) => GetFirstRow(includeFilter, DataGridViewElementStates.None);

    public int GetFirstRow(DataGridViewElementStates includeFilter, DataGridViewElementStates excludeFilter) =>
        Find(-1, 1, includeFilter, excludeFilter);

    public int GetLastRow(DataGridViewElementStates includeFilter) =>
        Find(Count, -1, includeFilter, DataGridViewElementStates.None);

    public int GetNextRow(int indexStart, DataGridViewElementStates includeFilter) =>
        GetNextRow(indexStart, includeFilter, DataGridViewElementStates.None);

    public int GetNextRow(int indexStart, DataGridViewElementStates includeFilter, DataGridViewElementStates excludeFilter) =>
        Find(indexStart, 1, includeFilter, excludeFilter);

    public int GetPreviousRow(int indexStart, DataGridViewElementStates includeFilter) =>
        GetPreviousRow(indexStart, includeFilter, DataGridViewElementStates.None);

    public int GetPreviousRow(int indexStart, DataGridViewElementStates includeFilter, DataGridViewElementStates excludeFilter) =>
        Find(indexStart, -1, includeFilter, excludeFilter);

    private int Find(int start, int step, DataGridViewElementStates include, DataGridViewElementStates exclude)
    {
        DataGridViewBand.ValidateFilter(include);
        DataGridViewBand.ValidateFilter(exclude);
        if (step > 0 && start < -1 || step < 0 && start > Count) throw new ArgumentOutOfRangeException(nameof(start));
        for (int i = start + step; (uint)i < (uint)Count; i += step)
            if (Matches(i, include, exclude)) return i;
        return -1;
    }

    /// <summary>Sorts the rows; the row for new records stays last.</summary>
    internal void SortCore(Comparison<int> comparison)
    {
        int count = _owner.NewRowIndex >= 0 ? _rows.Count - 1 : _rows.Count;
        // Compare original row indices even for rows sharing a template. No
        // partially sorted collection is exposed to user SortCompare code.
        var order = new int[count];
        for (int i = 0; i < count; i++) order[i] = i;
        Array.Sort(order, comparison);
        var rows = new DataGridViewRow[count];
        for (int i = 0; i < count; i++) rows[i] = _rows[order[i]];
        for (int i = 0; i < count; i++) _rows[i] = rows[i];
        Reindex();
    }

    private void Reindex(int start = 0)
    {
        for (int i = start; i < _rows.Count; i++)
            if (!_rows[i].IsShared) ((DataGridViewBand)_rows[i]).Index = i;
    }

    public void CopyTo(DataGridViewRow[] array, int index) => _rows.CopyTo(array, index);
    public IEnumerator<DataGridViewRow> GetEnumerator()
    {
        for (int i = 0; i < Count; i++) yield return this[i];
    }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    bool IList.IsFixedSize => false;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    object? IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
    int IList.Add(object? value) => Add((DataGridViewRow)value!);
    void IList.Clear() => Clear();
    bool IList.Contains(object? value) => value is DataGridViewRow r && Contains(r);
    int IList.IndexOf(object? value) => value is DataGridViewRow r ? IndexOf(r) : -1;
    void IList.Insert(int index, object? value) => Insert(index, (DataGridViewRow)value!);
    void IList.Remove(object? value) { if (value is DataGridViewRow r) Remove(r); }
    void ICollection.CopyTo(Array array, int index) => ((ICollection)_rows).CopyTo(array, index);
}

/// <summary>A read-only snapshot of selected cells, rows or columns.</summary>
public class DataGridViewSelectedCellCollection : BaseCollection, IList, IReadOnlyList<DataGridViewCell>
{
    private readonly List<DataGridViewCell> _cells;
    protected override ArrayList List => field ??= ArrayList.Adapter(_cells);

    internal DataGridViewSelectedCellCollection(List<DataGridViewCell> cells) => _cells = cells;

    public override int Count => _cells.Count;
    public DataGridViewCell this[int index] => _cells[index];
    public bool Contains(DataGridViewCell dataGridViewCell) => _cells.Contains(dataGridViewCell);
    public int IndexOf(DataGridViewCell dataGridViewCell) => _cells.IndexOf(dataGridViewCell);
    public void CopyTo(DataGridViewCell[] array, int index) => _cells.CopyTo(array, index);
    public void Clear() => throw new NotSupportedException();
    public void Insert(int index, DataGridViewCell dataGridViewCell) => throw new NotSupportedException();
    public new IEnumerator<DataGridViewCell> GetEnumerator() => _cells.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _cells.GetEnumerator();

    bool IList.IsFixedSize => true;
    bool IList.IsReadOnly => true;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    object? IList.this[int index] { get => _cells[index]; set => throw new NotSupportedException(); }
    int IList.Add(object? value) => throw new NotSupportedException();
    bool IList.Contains(object? value) => value is DataGridViewCell c && Contains(c);
    int IList.IndexOf(object? value) => value is DataGridViewCell c ? IndexOf(c) : -1;
    void IList.Insert(int index, object? value) => throw new NotSupportedException();
    void IList.Remove(object? value) => throw new NotSupportedException();
    void IList.RemoveAt(int index) => throw new NotSupportedException();
}

public class DataGridViewSelectedRowCollection : BaseCollection, IList, IReadOnlyList<DataGridViewRow>
{
    private readonly List<DataGridViewRow> _rows;
    protected override ArrayList List => field ??= ArrayList.Adapter(_rows);

    internal DataGridViewSelectedRowCollection(List<DataGridViewRow> rows) => _rows = rows;

    public override int Count => _rows.Count;
    public DataGridViewRow this[int index] => _rows[index];
    public bool Contains(DataGridViewRow dataGridViewRow) => _rows.Contains(dataGridViewRow);
    public int IndexOf(DataGridViewRow dataGridViewRow) => _rows.IndexOf(dataGridViewRow);
    public void CopyTo(DataGridViewRow[] array, int index) => _rows.CopyTo(array, index);
    public void Clear() => throw new NotSupportedException();
    public void Insert(int index, DataGridViewRow dataGridViewRow) => throw new NotSupportedException();
    public new IEnumerator<DataGridViewRow> GetEnumerator() => _rows.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _rows.GetEnumerator();

    bool IList.IsFixedSize => true;
    bool IList.IsReadOnly => true;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    object? IList.this[int index] { get => _rows[index]; set => throw new NotSupportedException(); }
    int IList.Add(object? value) => throw new NotSupportedException();
    bool IList.Contains(object? value) => value is DataGridViewRow r && Contains(r);
    int IList.IndexOf(object? value) => value is DataGridViewRow r ? IndexOf(r) : -1;
    void IList.Insert(int index, object? value) => throw new NotSupportedException();
    void IList.Remove(object? value) => throw new NotSupportedException();
    void IList.RemoveAt(int index) => throw new NotSupportedException();
}

public class DataGridViewSelectedColumnCollection : BaseCollection, IList, IReadOnlyList<DataGridViewColumn>
{
    private readonly List<DataGridViewColumn> _columns;
    protected override ArrayList List => field ??= ArrayList.Adapter(_columns);

    internal DataGridViewSelectedColumnCollection(List<DataGridViewColumn> columns) => _columns = columns;

    public override int Count => _columns.Count;
    public DataGridViewColumn this[int index] => _columns[index];
    public bool Contains(DataGridViewColumn dataGridViewColumn) => _columns.Contains(dataGridViewColumn);
    public int IndexOf(DataGridViewColumn dataGridViewColumn) => _columns.IndexOf(dataGridViewColumn);
    public void CopyTo(DataGridViewColumn[] array, int index) => _columns.CopyTo(array, index);
    public void Clear() => throw new NotSupportedException();
    public void Insert(int index, DataGridViewColumn dataGridViewColumn) => throw new NotSupportedException();
    public new IEnumerator<DataGridViewColumn> GetEnumerator() => _columns.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _columns.GetEnumerator();

    bool IList.IsFixedSize => true;
    bool IList.IsReadOnly => true;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    object? IList.this[int index] { get => _columns[index]; set => throw new NotSupportedException(); }
    int IList.Add(object? value) => throw new NotSupportedException();
    bool IList.Contains(object? value) => value is DataGridViewColumn c && Contains(c);
    int IList.IndexOf(object? value) => value is DataGridViewColumn c ? IndexOf(c) : -1;
    void IList.Insert(int index, object? value) => throw new NotSupportedException();
    void IList.Remove(object? value) => throw new NotSupportedException();
    void IList.RemoveAt(int index) => throw new NotSupportedException();
}

/// <summary>NetForms convenience lookup by name. As an extension it cannot make
/// the WinForms call <c>columns.IndexOf(null)</c> ambiguous on older C# compilers.</summary>
public static class DataGridViewColumnCollectionExtensions
{
    public static int IndexOf(this DataGridViewColumnCollection columns, string? columnName)
    {
        ArgumentNullException.ThrowIfNull(columns);
        return columns.IndexOfName(columnName);
    }
}
