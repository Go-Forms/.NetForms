using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Parts = System.Windows.Forms.DataGridViewPaintParts;

namespace System.Windows.Forms;

/// <summary>
/// The grid. Columns own the width policy, rows own the cells, and the control owns the viewport:
/// headers are fixed, the cell area scrolls under them in pixels. Values live in the cells for an
/// unbound grid and in the bound objects otherwise, so binding never duplicates the data.
/// </summary>
[DefaultEvent(nameof(CellContentClick))]
[Docking(DockingBehavior.Ask)]
public partial class DataGridView : Control, ISupportInitialize
{
    protected override bool CanEnableIme => false;

    // Members WinForms hides from the designer on this control (Browsable(false)); checked against the real
    // WinForms by AttributeDiffTests.

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override Image? BackgroundImage
    {
        get => base.BackgroundImage;
        set => base.BackgroundImage = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override ImageLayout BackgroundImageLayout
    {
        get => base.BackgroundImageLayout;
        set => base.BackgroundImageLayout = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageChanged
    {
        add => base.BackgroundImageChanged += value;
        remove => base.BackgroundImageChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageLayoutChanged
    {
        add => base.BackgroundImageLayoutChanged += value;
        remove => base.BackgroundImageLayoutChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? StyleChanged
    {
        add => base.StyleChanged += value;
        remove => base.StyleChanged -= value;
    }

    private readonly DataGridViewColumnCollection _columns;
    private readonly DataGridViewRowCollection _rows;
    private readonly VScrollBar _vscroll = new() { Visible = false };
    private readonly HScrollBar _hscroll = new() { Visible = false };

    private Point _scroll;
    private Size _content;
    private bool _vVisible;
    private bool _hVisible;
    private bool _layoutDirty = true;

    private object? _dataSource;
    private string _dataMember = string.Empty;
    private IList? _boundList;
    private CurrencyManager? _currencyManager;
    private PropertyDescriptorCollection? _boundProperties;
    private bool _inBindingUpdate;
    private bool _syncingPosition;

    private DataGridViewCell? _currentCell;
    private (int Column, int Row) _anchor = (-1, -1);
    private int _pressedColumnHeader = -1;
    private int _hotColumnHeader = -1;
    private DataGridViewColumn? _sortedColumn;
    private SortOrder _sortOrder = SortOrder.None;
    private int _rowHeadersWidth = 41;
    private int _columnHeadersHeight = 23;
    private int _cachedColumnHeadersHeight = 23;
    private DataGridViewColumnHeadersHeightSizeMode _columnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.EnableResizing;
    private ScrollBars _scrollBars = ScrollBars.Both;

    public DataGridView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.StandardClick | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        _columns = CreateColumnsInstance();
        _rows = CreateRowsInstance();

        RowTemplate = new DataGridViewRow();
        // WinForms sizes the default row from the font: Font.Height + 9 (25 at 9pt Segoe UI).
        RowTemplate.Height = Font.Height + 9;
        BackColor = SystemColors.Window;

        _defaultCellStyle = DefaultDefaultCellStyle();
        _ambientFont = _defaultCellStyle.Font;
        _columnHeadersDefaultCellStyle = DefaultColumnHeadersDefaultCellStyle();
        _ambientColumnHeadersFont = _columnHeadersDefaultCellStyle.Font;
        _rowHeadersDefaultCellStyle = DefaultRowHeadersDefaultCellStyle();
        _ambientRowHeadersFont = _rowHeadersDefaultCellStyle.Font;
        _defaultCellStyle.Attach(this, DataGridViewCellStyleScopes.DataGridView);
        _columnHeadersDefaultCellStyle.Attach(this, DataGridViewCellStyleScopes.ColumnHeaders);
        _rowHeadersDefaultCellStyle.Attach(this, DataGridViewCellStyleScopes.RowHeaders);
        _rowsDefaultCellStyle.Attach(this, DataGridViewCellStyleScopes.Rows);
        _alternatingRowsDefaultCellStyle.Attach(this, DataGridViewCellStyleScopes.AlternatingRows);
        _vscroll.Left = Width - _vscroll.Width;
        _hscroll.Top = Height - _hscroll.Height;
        _vscroll.Scroll += ScrollBarScrolled;
        _hscroll.Scroll += ScrollBarScrolled;
        Controls.AddRange(_hscroll, _vscroll);
    }

    // --- design-time serialization ---------------------------------------------------------------
    // A style is written only when it differs from what a new grid starts with (WinForms compares
    // against its DefaultXxxCellStyle the same way).

    private static readonly DataGridViewCellStyle s_emptyStyle = new();

    internal bool ShouldSerializeDefaultCellStyle() => !DefaultCellStyle.IsEquivalentTo(DefaultDefaultCellStyle());

    internal bool ShouldSerializeColumnHeadersDefaultCellStyle() => !ColumnHeadersDefaultCellStyle.IsEquivalentTo(DefaultColumnHeadersDefaultCellStyle());

    internal bool ShouldSerializeRowHeadersDefaultCellStyle() => !RowHeadersDefaultCellStyle.IsEquivalentTo(DefaultRowHeadersDefaultCellStyle());

    internal bool ShouldSerializeRowsDefaultCellStyle() => !RowsDefaultCellStyle.IsEquivalentTo(s_emptyStyle);

    internal bool ShouldSerializeAlternatingRowsDefaultCellStyle() => !AlternatingRowsDefaultCellStyle.IsEquivalentTo(s_emptyStyle);

    internal bool ShouldSerializeBackgroundColor() => BackgroundColor != SystemColors.ControlDark;

    internal bool ShouldSerializeGridColor() => GridColor != SystemColors.WindowFrame;

    internal bool ShouldSerializeColumnHeadersHeight() =>
        _columnHeadersHeightSizeMode != DataGridViewColumnHeadersHeightSizeMode.AutoSize && _columnHeadersHeight != 23;

    internal bool ShouldSerializeRowHeadersWidth() => !RowHeadersAutoSized && _rowHeadersWidth != 41;

    protected override Size DefaultSize => new Size(240, 150);

    // --- model ---------------------------------------------------------------------------------

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public DataGridViewColumnCollection Columns => _columns;

    [Browsable(false)]
    public DataGridViewRowCollection Rows => _rows;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DataGridViewCell this[int columnIndex, int rowIndex]
    {
        get => _rows[rowIndex].Cells[columnIndex];
        set => _rows[rowIndex].Cells[columnIndex] = value;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DataGridViewCell this[string columnName, int rowIndex]
    {
        get => _rows[rowIndex].Cells[columnName];
        set => _rows[rowIndex].Cells[columnName] = value;
    }

    /// <summary>The number of rows; setting it adds rows from the template or removes them from the end (VirtualMode grids size themselves this way).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [DefaultValue(0)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public int RowCount
    {
        get => _rows.Count;
        set
        {
            if (value < (AllowUserToAddRows ? 1 : 0)) throw new ArgumentOutOfRangeException(nameof(value));
            if (value == _rows.Count) return;
            if (IsBound) throw new InvalidOperationException("RowCount property cannot be set on a data-bound DataGridView control.");
            if (value > 0 && _columns.Count == 0) ColumnCount = 1;
            if (value > _rows.Count) _rows.Add(value - _rows.Count);
            else while (_rows.Count > value) _rows.RemoveAt(_rows.Count - (_hasNewRow ? 2 : 1));
        }
    }

    /// <summary>The number of columns; setting it adds text box columns or removes them from the end.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [DefaultValue(0)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public int ColumnCount
    {
        get => _columns.Count;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (value == _columns.Count) return;
            if (IsBound) throw new InvalidOperationException("ColumnCount property cannot be set on a data-bound DataGridView control.");
            while (_columns.Count < value) _columns.Add(new DataGridViewTextBoxColumn());
            while (_columns.Count > value) _columns.RemoveAt(_columns.Count - 1);
        }
    }

    [Category("Appearance")]
    [Description("Identifies the template row whose characteristics are used as the basis for all new implicitly added rows.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public DataGridViewRow RowTemplate { get; set; }

    /// <summary>
    /// Index of the row for new records at the bottom, or -1 when the grid has none (decision 147). As in WinForms
    /// it is a real row: an unbound grid with columns and AllowUserToAddRows has it, Rows.Count counts it, rows
    /// added in code go above it, and typing into it turns it into an ordinary row with a fresh new row below.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int NewRowIndex => _hasNewRow ? _rows.Count - 1 : -1;

    private bool _hasNewRow;
    private bool _addingNewRow;

    /// <summary>Adds or drops the new row after whatever decides it changed (columns, AllowUserToAddRows, DataSource).</summary>
    internal void UpdateNewRow()
    {
        bool want = WantsNewRow;
        if (want == _hasNewRow) return;
        if (want)
        {
            AppendNewRow();
        }
        else
        {
            if (_currentCell?.OwningRow?.Index == _rows.Count - 1)
            {
                _pendingNewRow = null;
                SetCurrentCell(null, validate: false);
            }
            _hasNewRow = false;
            _rows.RemoveAtCore(_rows.Count - 1);
        }
    }

    private void AppendNewRow()
    {
        _hasNewRow = false;
        _addingNewRow = true;
        try
        {
            _rows.AddCore(CreateRowFromTemplate());
        }
        finally
        {
            _addingNewRow = false;
        }
        _hasNewRow = true;
    }

    internal void PrepareRowsClear()
    {
        if (_currentCell != null) SetCurrentCell(null, validate: false);
    }

    internal void RowsCleared()
    {
        _hasNewRow = false;
        UpdateNewRow();
    }

    /// <summary>
    /// A shown grid with rows and no current cell makes its first cell current, as WinForms'
    /// MakeFirstDisplayedCellCurrentCell on handle creation, binding and the first rows added - the row for new
    /// records alone does not count.
    /// </summary>
    private void MakeFirstDisplayedCellCurrentCell()
    {
        if (_currentCell != null || !Created || _addingNewRow || IsCurrentCellInEditMode) return;
        int column = FirstVisibleColumnIndex(), row = -1;
        for (int r = 0; r < _rows.Count && row < 0; r++)
        {
            if (_rows.IsVisible(r) && r != NewRowIndex) row = r;
        }
        if (column < 0 || row < 0) return;
        if (!SetCurrentCell(column, row, validate: false)) return;
        SelectOnlyCell(column, row);
        _anchor = (column, row);
    }

    protected override void OnCreateControl()
    {
        base.OnCreateControl();
        EnsureLayout();
        if (IsBound) OnBoundPositionChanged(_currencyManager, EventArgs.Empty);
        else MakeFirstDisplayedCellCurrentCell();
    }

    internal DataGridViewRow CreateRowFromTemplate()
    {
        var row = (DataGridViewRow)RowTemplate.Clone();
        row.Cells.Clear();
        foreach (DataGridViewColumn column in _columns) row.Cells.Add(column.CreateCell());
        return row;
    }

    // --- appearance ------------------------------------------------------------------------------

    // The three default styles start with the grid's font, as in WinForms (DefaultDefaultCellStyle): a cell's
    // InheritedStyle, and so the cellStyle a custom cell's Paint gets, always has a Font. The font is "ambient" -
    // it follows the grid's Font - until the style is given a font of its own.
    private DataGridViewCellStyle _defaultCellStyle;
    private DataGridViewCellStyle _columnHeadersDefaultCellStyle;
    private DataGridViewCellStyle _rowHeadersDefaultCellStyle;
    private Font? _ambientFont, _ambientColumnHeadersFont, _ambientRowHeadersFont;

    private DataGridViewCellStyle DefaultDefaultCellStyle() => new()
    {
        BackColor = SystemColors.Window,
        ForeColor = SystemColors.ControlText,
        SelectionBackColor = Theme.Highlight,
        SelectionForeColor = Theme.HighlightText,
        Font = Font,
        Alignment = DataGridViewContentAlignment.MiddleLeft,
        WrapMode = DataGridViewTriState.False,
    };

    private DataGridViewCellStyle DefaultColumnHeadersDefaultCellStyle() => new()
    {
        BackColor = Theme.StripBackground,
        ForeColor = SystemColors.ControlText,
        SelectionBackColor = Theme.StripItemPressed,
        SelectionForeColor = SystemColors.ControlText,
        Font = Font,
        Alignment = DataGridViewContentAlignment.MiddleLeft,
        WrapMode = DataGridViewTriState.True,
    };

    private DataGridViewCellStyle DefaultRowHeadersDefaultCellStyle() => new()
    {
        BackColor = Theme.StripBackground,
        ForeColor = SystemColors.ControlText,
        SelectionBackColor = Theme.StripItemPressed,
        SelectionForeColor = SystemColors.ControlText,
        Font = Font,
        Alignment = DataGridViewContentAlignment.MiddleLeft,
        WrapMode = DataGridViewTriState.True,
    };

    /// <summary>
    /// The style every cell inherits from. A style assigned with members unset gets them from the defaults
    /// (WinForms returns a filled copy from the getter instead - a deliberate difference, so that editing the
    /// returned style is never lost); null restores the default style.
    /// </summary>
    [Category("Appearance")]
    [Description("The DataGridViewBand.DefaultCellStyle to be applied to the DataGridView if no other style is set.")]
    [AmbientValue(null)]
    [AllowNull]
    public DataGridViewCellStyle DefaultCellStyle
    {
        get => _defaultCellStyle;
        set
        {
            var defaults = DefaultDefaultCellStyle();
            if (value == null) value = defaults;
            else
            {
                if (value.BackColor.IsEmpty) value.BackColor = defaults.BackColor;
                if (value.ForeColor.IsEmpty) value.ForeColor = defaults.ForeColor;
                if (value.SelectionBackColor.IsEmpty) value.SelectionBackColor = defaults.SelectionBackColor;
                if (value.SelectionForeColor.IsEmpty) value.SelectionForeColor = defaults.SelectionForeColor;
                value.Font ??= defaults.Font;
                if (value.Alignment == DataGridViewContentAlignment.NotSet) value.Alignment = defaults.Alignment;
                if (value.WrapMode == DataGridViewTriState.NotSet) value.WrapMode = defaults.WrapMode;
            }
            bool changed = ReplaceStyle(ref _defaultCellStyle, value, DataGridViewCellStyleScopes.DataGridView);
            _ambientFont = ReferenceEquals(value.Font, Font) ? Font : null;
            if (changed) OnDefaultCellStyleChanged(EventArgs.Empty);
        }
    }

    [Category("Appearance")]
    [Description("The default column header style.")]
    [AmbientValue(null)]
    [AllowNull]
    public DataGridViewCellStyle ColumnHeadersDefaultCellStyle
    {
        get => _columnHeadersDefaultCellStyle;
        set
        {
            bool changed = ReplaceStyle(ref _columnHeadersDefaultCellStyle, value ?? DefaultColumnHeadersDefaultCellStyle(), DataGridViewCellStyleScopes.ColumnHeaders);
            _ambientColumnHeadersFont = ReferenceEquals(_columnHeadersDefaultCellStyle.Font, Font) ? Font : null;
            if (changed) OnColumnHeadersDefaultCellStyleChanged(EventArgs.Empty);
        }
    }

    [Category("Appearance")]
    [Description("The default style applied to the row header cells.")]
    [AmbientValue(null)]
    [AllowNull]
    public DataGridViewCellStyle RowHeadersDefaultCellStyle
    {
        get => _rowHeadersDefaultCellStyle;
        set
        {
            bool changed = ReplaceStyle(ref _rowHeadersDefaultCellStyle, value ?? DefaultRowHeadersDefaultCellStyle(), DataGridViewCellStyleScopes.RowHeaders);
            _ambientRowHeadersFont = ReferenceEquals(_rowHeadersDefaultCellStyle.Font, Font) ? Font : null;
            if (changed) OnRowHeadersDefaultCellStyleChanged(EventArgs.Empty);
        }
    }

    [Category("Appearance")]
    [Description("The default style applied to the row cells of the DataGridView.")]
    public DataGridViewCellStyle RowsDefaultCellStyle
    {
        get => _rowsDefaultCellStyle;
        set
        {
            if (ReplaceStyle(ref _rowsDefaultCellStyle, value ?? new DataGridViewCellStyle(), DataGridViewCellStyleScopes.Rows))
                OnRowsDefaultCellStyleChanged(EventArgs.Empty);
        }
    }

    private DataGridViewCellStyle _rowsDefaultCellStyle = new();

    [Category("Appearance")]
    [Description("The default cell style applied to odd-numbered rows.")]
    public DataGridViewCellStyle AlternatingRowsDefaultCellStyle
    {
        get => _alternatingRowsDefaultCellStyle;
        set
        {
            if (ReplaceStyle(ref _alternatingRowsDefaultCellStyle, value ?? new DataGridViewCellStyle(), DataGridViewCellStyleScopes.AlternatingRows))
                OnAlternatingRowsDefaultCellStyleChanged(EventArgs.Empty);
        }
    }

    private DataGridViewCellStyle _alternatingRowsDefaultCellStyle = new();

    [Category("Appearance")]
    [Description("The color of the grid lines separating the cells of the DataGridView.")]
    public Color GridColor
    {
        get;
        set
        {
            if (field == value) return;
            if (value.IsEmpty || value.A != 255) throw new ArgumentException("The grid requires an opaque color.");
            field = value;
            OnGridColorChanged(EventArgs.Empty);
            Invalidate();
        }
    } = SystemColors.WindowFrame;

    [Category("Appearance")]
    [Description("The background color of the DataGridView.")]
    public Color BackgroundColor
    {
        get;
        set
        {
            if (field == value) return;
            if (value.IsEmpty || value.A != 255) throw new ArgumentException("The grid requires an opaque color.");
            field = value;
            OnBackgroundColorChanged(EventArgs.Empty);
            Invalidate();
        }
    } = SystemColors.ControlDark;

    [Category("Appearance")]
    [Description("The border style for the DataGridView.")]
    [DefaultValue(BorderStyle.FixedSingle)]
    public BorderStyle BorderStyle
    {
        get;
        set
        {
            if (field == value) return;
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(BorderStyle));
            field = value;
            OnBorderStyleChanged(EventArgs.Empty);
            InvalidateGridLayout();
        }
    } = BorderStyle.FixedSingle;

    [Category("Appearance")]
    [Description("The cell border style for the DataGridView.")]
    [DefaultValue(DataGridViewCellBorderStyle.Single)]
    public DataGridViewCellBorderStyle CellBorderStyle
    {
        get => AdvancedCellBorderStyle.CellStyle;
        set => AdvancedCellBorderStyle.SetCell(value);
    }

    [Category("Appearance")]
    [Description("The border style applied to the column headers.")]
    [DefaultValue(DataGridViewHeaderBorderStyle.Raised)]
    public DataGridViewHeaderBorderStyle ColumnHeadersBorderStyle
    {
        get => AdvancedColumnHeadersBorderStyle.HeaderStyle;
        set => AdvancedColumnHeadersBorderStyle.SetHeader(value);
    }

    [Category("Appearance")]
    [Description("The border style of the row header cells.")]
    [DefaultValue(DataGridViewHeaderBorderStyle.Raised)]
    public DataGridViewHeaderBorderStyle RowHeadersBorderStyle
    {
        get => AdvancedRowHeadersBorderStyle.HeaderStyle;
        set => AdvancedRowHeadersBorderStyle.SetHeader(value);
    }

    [Category("Appearance")]
    [Description("Indicates whether the column headers row is displayed.")]
    [DefaultValue(true)]
    public bool ColumnHeadersVisible
    {
        get => _columnHeadersVisible;
        set
        {
            if (_columnHeadersVisible == value) return;
            if (!value && AutoSizeColumnsMode == DataGridViewAutoSizeColumnsMode.ColumnHeader)
                throw new InvalidOperationException("The column widths depend on the headers.");
            _columnHeadersVisible = value;
            InvalidateGridLayout();
        }
    }

    private bool _columnHeadersVisible = true;

    [Category("Appearance")]
    [Description("Indicates whether the column that contains row headers is displayed.")]
    [DefaultValue(true)]
    public bool RowHeadersVisible
    {
        get => _rowHeadersVisible;
        set
        {
            if (_rowHeadersVisible == value) return;
            if (!value && AutoSizeRowsMode is DataGridViewAutoSizeRowsMode.AllHeaders or DataGridViewAutoSizeRowsMode.DisplayedHeaders)
                throw new InvalidOperationException("The row heights depend on the headers.");
            _rowHeadersVisible = value;
            InvalidateGridLayout();
        }
    }

    private bool _rowHeadersVisible = true;

    [Category("Appearance")]
    [Description("The height, in pixels, of the column headers row.")]
    [Localizable(true)]
    public int ColumnHeadersHeight
    {
        get => _columnHeadersHeight;
        set
        {
            if (value < 4 || value > 32768) throw new ArgumentOutOfRangeException(nameof(value));
            // While the headers size themselves the value is kept for when they stop (as WinForms).
            if (_columnHeadersHeightSizeMode == DataGridViewColumnHeadersHeightSizeMode.AutoSize)
            {
                _cachedColumnHeadersHeight = value;
                return;
            }
            if (_columnHeadersHeight == value) return;
            _columnHeadersHeight = value;
            InvalidateGridLayout();
            OnColumnHeadersHeightChanged(EventArgs.Empty);
        }
    }

    [Category("Property Changed")]
    [Description("Event raised when the value of the ColumnHeadersHeight property changes.")]
    public event EventHandler? ColumnHeadersHeightChanged;

    protected virtual void OnColumnHeadersHeightChanged(EventArgs e) => ColumnHeadersHeightChanged?.Invoke(this, e);

    [Category("Behavior")]
    [Description("Determines the behavior for adjusting the column headers height.")]
    [DefaultValue(DataGridViewColumnHeadersHeightSizeMode.EnableResizing)]
    [RefreshProperties(RefreshProperties.All)]
    public DataGridViewColumnHeadersHeightSizeMode ColumnHeadersHeightSizeMode
    {
        get => _columnHeadersHeightSizeMode;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewColumnHeadersHeightSizeMode));
            if (_columnHeadersHeightSizeMode == value) return;
            var e = new DataGridViewAutoSizeModeEventArgs(_columnHeadersHeightSizeMode == DataGridViewColumnHeadersHeightSizeMode.AutoSize);
            _columnHeadersHeightSizeMode = value;
            OnColumnHeadersHeightSizeModeChanged(e);
        }
    }

    [Category("Property Changed")]
    [Description("Occurs when the value of the ColumnHeadersHeightSizeMode property changes.")]
    public event DataGridViewAutoSizeModeEventHandler? ColumnHeadersHeightSizeModeChanged;

    protected virtual void OnColumnHeadersHeightSizeModeChanged(DataGridViewAutoSizeModeEventArgs e)
    {
        if (_columnHeadersHeightSizeMode == DataGridViewColumnHeadersHeightSizeMode.AutoSize)
        {
            if (!e.PreviousModeAutoSized) _cachedColumnHeadersHeight = _columnHeadersHeight;
            AutoResizeColumnHeadersHeight();
        }
        else if (e.PreviousModeAutoSized)
        {
            ColumnHeadersHeight = _cachedColumnHeadersHeight;
        }
        ColumnHeadersHeightSizeModeChanged?.Invoke(this, e);
    }

    private int HeaderWidth => RowHeadersVisible ? RowHeadersWidth : 0;
    private int HeaderHeight => ColumnHeadersVisible ? ColumnHeadersHeight : 0;

    [Category("Layout")]
    [Description("The scroll bars the DataGridView shows when its content does not fit.")]
    [DefaultValue(ScrollBars.Both)]
    [Localizable(true)]
    public ScrollBars ScrollBars
    {
        get => _scrollBars;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ScrollBars));
            if (_scrollBars == value) return;
            // WinForms scrolls to the top-left first, so no scroll offset outlives its bar.
            _scroll = Point.Empty;
            _scrollBars = value;
            InvalidateGridLayout();
        }
    }

    [Category("Layout")]
    [Description("The width, in pixels, of the column that contains the row headers.")]
    [Localizable(true)]
    public int RowHeadersWidth
    {
        get => _rowHeadersWidth;
        set
        {
            if (value < 4 || value > 32768) throw new ArgumentOutOfRangeException(nameof(value));
            if (RowHeadersAutoSized) _cachedRowHeadersWidth = value;
            else SetRowHeadersWidth(value);
        }
    }

    [Category("Layout")]
    [Description("Determines the auto size mode for the visible columns.")]
    [DefaultValue(DataGridViewAutoSizeColumnsMode.None)]
    public DataGridViewAutoSizeColumnsMode AutoSizeColumnsMode
    {
        get => _autoSizeColumnsMode;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewAutoSizeColumnsMode));
            if (value == _autoSizeColumnsMode) return;
            if (!ColumnHeadersVisible && value == DataGridViewAutoSizeColumnsMode.ColumnHeader)
                throw new InvalidOperationException("The column headers must be visible to use this sizing mode.");
            var previous = new DataGridViewAutoSizeColumnMode[ColumnCount];
            foreach (var column in _columns) previous[column.Index] = column.InheritedAutoSizeMode;
            _autoSizeColumnsMode = value;
            InvalidateGridLayout();
            OnAutoSizeColumnsModeChanged(new DataGridViewAutoSizeColumnsModeEventArgs(previous));
        }
    }

    [Category("Behavior")]
    [Description("Indicates how the cells of the DataGridView can be selected.")]
    [DefaultValue(DataGridViewSelectionMode.RowHeaderSelect)]
    public DataGridViewSelectionMode SelectionMode
    {
        get => _selectionMode;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewSelectionMode));
            if (value == _selectionMode) return;
            if (value is DataGridViewSelectionMode.ColumnHeaderSelect or DataGridViewSelectionMode.FullColumnSelect)
            {
                foreach (var column in _columns)
                    if (column.SortMode == DataGridViewColumnSortMode.Automatic)
                        throw new InvalidOperationException("Automatic column sorting conflicts with column selection.");
            }
            ClearSelection();
            _selectionMode = value;
        }
    }

    private DataGridViewSelectionMode _selectionMode = DataGridViewSelectionMode.RowHeaderSelect;
    private bool RowSelectionEnabled => SelectionMode is DataGridViewSelectionMode.RowHeaderSelect or DataGridViewSelectionMode.FullRowSelect;
    private bool ColumnSelectionEnabled => SelectionMode is DataGridViewSelectionMode.ColumnHeaderSelect or DataGridViewSelectionMode.FullColumnSelect;

    [Category("Behavior")]
    [Description("Identifies the mode that determines how cell editing is started.")]
    [DefaultValue(DataGridViewEditMode.EditOnKeystrokeOrF2)]
    public DataGridViewEditMode EditMode
    {
        get => _editMode;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridViewEditMode));
            if (_editMode == value) return;
            _editMode = value;
            OnEditModeChanged(EventArgs.Empty);
        }
    }

    private DataGridViewEditMode _editMode = DataGridViewEditMode.EditOnKeystrokeOrF2;

    [Category("Property Changed")]
    [Description("Occurs when the value of the DataGridView.EditMode property changes.")]
    public event EventHandler? EditModeChanged;

    protected virtual void OnEditModeChanged(EventArgs e)
    {
        // EditOnEnter edits the current cell at once; leaving it ends a pending edit.
        if (Focused && _editMode == DataGridViewEditMode.EditOnEnter && _currentCell != null && !IsCurrentCellInEditMode) BeginEditInternal(selectAll: true);
        else if (_editMode != DataGridViewEditMode.EditOnEnter && _editingControl != null && !IsCurrentCellDirty) EndEdit();
        EditModeChanged?.Invoke(this, e);
    }

    /// <summary>Whether the row header shows the pencil while the current row is being edited.</summary>
    [Category("Appearance")]
    [DefaultValue(true)]
    [Description("Indicates whether or not the editing glyph is visible in the row header of the cell being edited.")]
    public bool ShowEditingIcon { get; set; } = true;

    public void InvalidateCell(DataGridViewCell dataGridViewCell)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewCell);
        if (dataGridViewCell.DataGridView != this) throw new ArgumentException("The cell does not belong to this DataGridView.");
        Invalidate();
    }

    public void InvalidateCell(int columnIndex, int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(columnIndex, -1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(columnIndex, _columns.Count);
        ArgumentOutOfRangeException.ThrowIfLessThan(rowIndex, -1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowIndex, _rows.Count);
        Invalidate();
    }

    public void InvalidateColumn(int columnIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(columnIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(columnIndex, _columns.Count);
        Invalidate();
    }

    public void InvalidateRow(int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowIndex, _rows.Count);
        Invalidate();
    }

    [Category("Behavior")]
    [Description("Indicates whether the option to add rows is displayed to the user.")]
    [DefaultValue(true)]
    public bool AllowUserToAddRows
    {
        get => _allowUserToAddRows;
        set
        {
            if (_allowUserToAddRows == value) return;
            _allowUserToAddRows = value;
            UpdateNewRow();
            if (value && IsBound) MakeFirstDisplayedCellCurrentCell();
            OnAllowUserToAddRowsChanged(EventArgs.Empty);
            InvalidateGridLayout();
        }
    }

    private bool _allowUserToAddRows = true;

    [Category("Behavior")]
    [Description("Indicates whether the user is allowed to delete rows from the DataGridView.")]
    [DefaultValue(true)]
    public bool AllowUserToDeleteRows
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            OnAllowUserToDeleteRowsChanged(EventArgs.Empty);
            Invalidate();
        }
    } = true;

    [Category("Behavior")]
    [Description("Indicates whether users can resize columns.")]
    [DefaultValue(true)]
    public bool AllowUserToResizeColumns
    {
        get => _allowUserToResizeColumns;
        set
        {
            if (_allowUserToResizeColumns == value) return;
            _allowUserToResizeColumns = value;
            OnAllowUserToResizeColumnsChanged(EventArgs.Empty);
        }
    }

    private bool _allowUserToResizeColumns = true;

    [Category("Behavior")]
    [Description("Indicates whether users can resize rows.")]
    [DefaultValue(true)]
    public bool AllowUserToResizeRows
    {
        get => _allowUserToResizeRows;
        set
        {
            if (_allowUserToResizeRows == value) return;
            _allowUserToResizeRows = value;
            OnAllowUserToResizeRowsChanged(EventArgs.Empty);
        }
    }

    private bool _allowUserToResizeRows = true;

    [Category("Behavior")]
    [Description("Indicates whether manual column repositioning is enabled.")]
    [DefaultValue(false)]
    public bool AllowUserToOrderColumns
    {
        get => _allowUserToOrderColumns;
        set
        {
            if (_allowUserToOrderColumns == value) return;
            _allowUserToOrderColumns = value;
            OnAllowUserToOrderColumnsChanged(EventArgs.Empty);
        }
    }

    private bool _allowUserToOrderColumns;

    [Category("Behavior")]
    [Description("Indicates whether the user is allowed to select more than one cell, row, or column of the DataGridView at a time.")]
    [DefaultValue(true)]
    public bool MultiSelect
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (!value && _selectedCells.Count + _selectedRows.Count + _selectedColumns.Count > 1) ClearSelection();
            OnMultiSelectChanged(EventArgs.Empty);
            Invalidate();
        }
    } = true;

    [Category("Behavior")]
    [Description("Indicates whether the user can edit the cells of the DataGridView control.")]
    [DefaultValue(false)]
    public bool ReadOnly
    {
        get;
        set
        {
            if (field == value) return;
            if (value && IsCurrentCellInEditMode && !EndEdit()) throw new InvalidOperationException("The current edit could not be committed.");
            field = value;
            OnReadOnlyChanged(EventArgs.Empty);
            Invalidate();
        }
    }

    [Category("Behavior")]
    [Description("Indicates whether you have provided your own data-management operations for the DataGridView control.")]
    [DefaultValue(false)]
    public bool VirtualMode { get; set; }

    [Category("Appearance")]
    [Description("Indicates whether or not ToolTips will show when the mouse pointer pauses on a cell.")]
    [DefaultValue(true)]
    public bool ShowCellToolTips { get; set; } = true;

    [Category("Appearance")]
    [Description("Shows an error icon in cells with error text.")]
    [DefaultValue(true)]
    public bool ShowCellErrors
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Invalidate();
        }
    } = true;

    [Category("Appearance")]
    [Description("Shows an error icon in row headers with error text.")]
    [DefaultValue(true)]
    public bool ShowRowErrors
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Invalidate();
        }
    } = true;

    [Category("Appearance")]
    [Description("Indicates whether row and column headers use the visual styles of the user's current theme if visual styles are enabled for the application.")]
    [DefaultValue(true)]
    public bool EnableHeadersVisualStyles { get; set; } = true;

    [Category("Behavior")]
    [Description("Indicates whether the TAB key moves the focus to the next control in the tab order rather than moving focus to the next cell in the control.")]
    [DefaultValue(false)]
    public bool StandardTab { get; set; }

    [Browsable(false)]
    public DataGridViewColumn? SortedColumn => _sortedColumn;

    [Browsable(false)]
    public SortOrder SortOrder => _sortOrder;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public DataGridViewHeaderCell TopLeftHeaderCell
    {
        get
        {
            if (_topLeftHeaderCell == null)
            {
                _topLeftHeaderCell = new DataGridViewTopLeftHeaderCell();
                _topLeftHeaderCell.SetDataGridView(this);
            }
            return _topLeftHeaderCell;
        }
        set
        {
            if (ReferenceEquals(value, _topLeftHeaderCell)) return;
            if (value?.DataGridView != null) throw new InvalidOperationException("The header already belongs to a grid.");
            _topLeftHeaderCell?.SetDataGridView(null);
            _topLeftHeaderCell = value;
            value?.SetDataGridView(this);
            Invalidate();
        }
    }

    private DataGridViewHeaderCell? _topLeftHeaderCell;

    // --- data binding --------------------------------------------------------------------------------

    [Category("Data")]
    [Description("Indicates the source of data for the DataGridView control.")]
    [DefaultValue(null)]
    public object? DataSource
    {
        get => _dataSource;
        set
        {
            if (ReferenceEquals(_dataSource, value)) return;
            DetachDataSource();
            _dataSource = value;
            AttachDataSource();
            UpdateNewRow();
            OnDataSourceChanged(EventArgs.Empty);
            NotifyBindingReset();
        }
    }

    [Category("Data")]
    [Description("Indicates a sub-list of the DataSource to show in the DataGridView control.")]
    [DefaultValue("")]
    public string DataMember
    {
        get => _dataMember;
        set
        {
            if (_dataMember == value) return;
            _dataMember = value ?? string.Empty;
            DetachDataSource();
            AttachDataSource();
            OnDataMemberChanged(EventArgs.Empty);
            NotifyBindingReset();
        }
    }

    [DefaultValue(true)]
    [Browsable(false)]
    public bool AutoGenerateColumns
    {
        get => _autoGenerateColumns;
        set
        {
            if (_autoGenerateColumns == value) return;
            _autoGenerateColumns = value;
            if (value && IsBound)
            {
                GenerateColumns();
                if (Created) OnBoundPositionChanged(_currencyManager, EventArgs.Empty);
            }
            OnAutoGenerateColumnsChanged(EventArgs.Empty);
        }
    }

    private bool _autoGenerateColumns = true;

    internal bool IsBound => _boundList != null;

    internal object? GetBoundItem(int index) => _boundList != null && (uint)index < (uint)_boundList.Count ? _boundList[index] : null;

    /// <summary>
    /// The bound list is <c>BindingContext[DataSource, DataMember]</c>, as in WinForms: so a DataSet with a table
    /// name, a relation as the DataMember (master-detail) and a BindingSource all resolve the way they do there,
    /// and the grid shares the current item with every other control bound to the same source. Without a
    /// binding context (a grid not yet in a form) there is nothing to show until it gets one.
    /// </summary>
    private void DetachDataSource()
    {
        if (IsBound) EndStaleCellEdit();
        if (_pendingNewRow != null) FinishBoundRow(_pendingNewRow, _currentRowDirty);
        if (_currencyManager != null)
        {
            _currencyManager.ListChanged -= OnBoundListChanged;
            _currencyManager.PositionChanged -= OnBoundPositionChanged;
            _currencyManager.MetaDataChanged -= OnBoundMetaDataChanged;
        }
        _currencyManager = null;
        _boundList = null;
        _boundProperties = null;
    }

    private void AttachDataSource()
    {
        var context = BindingContext;
        _currencyManager = _dataSource != null && _dataSource != DBNull.Value && context != null
            ? context[_dataSource, _dataMember] as CurrencyManager
            : null;
        _boundList = _currencyManager?.List;
        if (_currencyManager == null || _boundList == null)
        {
            _currencyManager = null;
            _boundList = null;
            if (_dataSource == null)
            {
                RemoveGeneratedColumns();
                _rows.Clear();
            }
            InvalidateGridLayout();
            return;
        }

        _boundProperties = _currencyManager.GetItemProperties();
        if (AutoGenerateColumns) GenerateColumns();
        _currencyManager.ListChanged += OnBoundListChanged;
        _currencyManager.PositionChanged += OnBoundPositionChanged;
        _currencyManager.MetaDataChanged += OnBoundMetaDataChanged;
        RebuildBoundRows();
        if (Created) OnBoundPositionChanged(_currencyManager, EventArgs.Empty);
    }

    protected override void OnBindingContextChanged(EventArgs e)
    {
        if (_dataSource != null)
        {
            DetachDataSource();
            AttachDataSource();
            NotifyBindingReset();
        }
        base.OnBindingContextChanged(e);
    }

    private void NotifyBindingReset()
    {
        if (IsBound) OnDataBindingComplete(new DataGridViewBindingCompleteEventArgs(ListChangedType.Reset));
    }

    private void OnBoundMetaDataChanged(object? sender, EventArgs e)
    {
        if (_currencyManager == null) return;
        _boundProperties = _currencyManager.GetItemProperties();
        if (AutoGenerateColumns) GenerateColumns();
        RebuildBoundRows();
    }

    /// <summary>The data source's current item moved (another control, or code): the current row follows.</summary>
    private void OnBoundPositionChanged(object? sender, EventArgs e) => FollowBoundPosition(select: true);

    private void FollowBoundPosition(bool select)
    {
        if (_currencyManager == null || _syncingPosition || _inBindingUpdate) return;
        // CurrencyManager can move before it sends the corresponding ListChanged.
        if (_currencyManager.Count != BoundRowCount) return;
        int row = _currencyManager.Position;
        if (row < 0 || row >= _rows.Count || _currentCell?.RowIndex == row) return;
        int column = _currentCell?.ColumnIndex ?? -1;
        if (column < 0 || column >= _columns.Count || !_columns[column].Visible) column = FirstVisibleColumnIndex();
        if (column < 0) return;
        _syncingPosition = true;
        try
        {
            if (SetCurrentCell(column, row, validate: false))
            {
                if (select) SelectOnlyCell(column, row);
                _anchor = (column, row);
            }
        }
        finally
        {
            _syncingPosition = false;
        }
    }

    private int FirstVisibleColumnIndex() => _columns.GetFirstColumn(DataGridViewElementStates.Visible)?.Index ?? -1;

    private void RemoveGeneratedColumns()
    {
        for (int i = _columns.Count - 1; i >= 0; i--)
            if (_columns[i].IsAutoGenerated) _columns.RemoveAt(i);
    }

    /// <summary>
    /// WinForms' auto-generation: the columns it made before go, the ones the form made stay - a column whose
    /// DataPropertyName names a property shows it (the columns the designer writes) - and a column is added for
    /// each property no column shows yet.
    /// </summary>
    private void GenerateColumns()
    {
        if (_boundProperties == null) return;
        RemoveGeneratedColumns();
        int first = _columns.Count;
        foreach (PropertyDescriptor property in _boundProperties)
        {
            if (!property.IsBrowsable) continue;
            bool shown = false;
            for (int i = 0; i < first && !shown; i++)
                shown = string.Equals(_columns[i].DataPropertyName, property.Name, StringComparison.OrdinalIgnoreCase);
            if (shown) continue;
            // A child list (a DataRelation of a DataTable, a collection property) is not a column (WinForms).
            if (typeof(IList).IsAssignableFrom(property.PropertyType)
                && !TypeDescriptor.GetConverter(typeof(Image)).CanConvertFrom(property.PropertyType)) continue;
            // Pictures, and what converts to one (the byte[] of a database image column), get an image column (WinForms).
            if (typeof(Image).IsAssignableFrom(property.PropertyType)
                || TypeDescriptor.GetConverter(typeof(Image)).CanConvertFrom(property.PropertyType))
            {
                _columns.Add(new DataGridViewImageColumn
                {
                    IsAutoGenerated = true,
                    Name = property.Name,
                    HeaderText = property.DisplayName,
                    DataPropertyName = property.Name,
                    ValueType = property.PropertyType,
                    ReadOnly = property.IsReadOnly,
                });
                continue;
            }
            if (property.PropertyType == typeof(bool))
            {
                _columns.Add(new DataGridViewCheckBoxColumn
                {
                    IsAutoGenerated = true,
                    Name = property.Name,
                    HeaderText = property.DisplayName,
                    DataPropertyName = property.Name,
                    ValueType = property.PropertyType,
                    ReadOnly = property.IsReadOnly,
                });
                continue;
            }
            _columns.Add(new DataGridViewTextBoxColumn
            {
                IsAutoGenerated = true,
                Name = property.Name,
                HeaderText = property.DisplayName,
                DataPropertyName = property.Name,
                ValueType = property.PropertyType,
                ReadOnly = property.IsReadOnly,
            });
        }
    }

    private void OnBoundListChanged(object? sender, ListChangedEventArgs e)
    {
        // A related manager (a relation as the DataMember) swaps its list when the parent moves.
        if (_currencyManager != null) _boundList = _currencyManager.List;
        if (_inBindingUpdate) return;
        if (_boundList == null) return;
        int count = _boundList.Count;
        bool removedLastCurrent = false;
        if (e.ListChangedType == ListChangedType.ItemChanged && e.NewIndex >= 0 && e.NewIndex < RowCount)
            InvalidateGridLayout();
        else if (e.ListChangedType == ListChangedType.ItemAdded && count == BoundRowCount + 1 && (uint)e.NewIndex < (uint)count)
            _rows.InsertBound(e.NewIndex);
        else if (e.ListChangedType == ListChangedType.ItemDeleted && count == BoundRowCount - 1 && (uint)e.NewIndex <= (uint)count)
        {
            removedLastCurrent = _currentCell?.RowIndex == e.NewIndex && e.NewIndex == count;
            if (_currentCell?.RowIndex >= e.NewIndex) EndStaleCellEdit();
            if (_pendingNewRow?.Index == e.NewIndex) _pendingNewRow = null;
            _rows.RemoveAtCore(e.NewIndex);
        }
        else RebuildBoundRows();
        if (e.ListChangedType != ListChangedType.ItemChanged)
            FollowBoundPosition(select: !removedLastCurrent);
        OnDataBindingComplete(new DataGridViewBindingCompleteEventArgs(e.ListChangedType));
    }

    private void RebuildBoundRows()
    {
        if (_boundList == null) return;
        var current = CurrentCellAddress;
        EndStaleCellEdit();
        _pendingNewRow = null;
        _hasNewRow = WantsNewRow;
        _rows.ResetBound(_boundList.Count, _hasNewRow);
        InvalidateGridLayout();
        TrimSelection();
        // The current cell stays at its address in the new rows (or goes, when the list got shorter).
        if (_currentCell != null && !IsCurrentCellInEditMode)
        {
            var moved = current.Y >= 0 && current.Y < _boundList.Count && current.X >= 0 && current.X < _columns.Count
                ? _rows[current.Y].Cells[current.X]
                : null;
            _currentCell = moved;
            if (moved == null)
            {
                ClearSelection();
                OnCurrentCellChanged(EventArgs.Empty);
            }
        }
        InvalidateGridLayout();
    }

    private PropertyDescriptor? PropertyFor(int columnIndex)
    {
        if (_boundProperties == null || columnIndex < 0 || columnIndex >= _columns.Count) return null;
        var name = _columns[columnIndex].DataPropertyName;
        return string.IsNullOrEmpty(name) ? null : _boundProperties.Find(name, true);
    }

    internal object? GetBoundValue(int rowIndex, int columnIndex)
    {
        if (_boundList == null || rowIndex < 0 || rowIndex >= _boundList.Count) return null;
        var property = PropertyFor(columnIndex);
        var item = _boundList[rowIndex];
        return item == null || property == null ? null : property.GetValue(item);
    }

    internal bool SetBoundValue(int rowIndex, int columnIndex, object? value)
    {
        if (_boundList == null || rowIndex < 0 || rowIndex >= _boundList.Count) return false;
        var property = PropertyFor(columnIndex);
        var item = _boundList[rowIndex];
        if (item == null || property == null || property.IsReadOnly) return false;
        try
        {
            _inBindingUpdate = true;
            property.SetValue(item, ConvertForProperty(value, property.PropertyType));
            if (_currentCell?.RowIndex == rowIndex) _currentRowDirty = true;
            return true;
        }
        catch (Exception ex)
        {
            var error = new DataGridViewDataErrorEventArgs(ex, columnIndex, rowIndex, DataGridViewDataErrorContexts.Commit);
            OnDataError(error);
            if (error.ThrowException) throw;
            return false;
        }
        finally
        {
            _inBindingUpdate = false;
        }
    }

    private static object? ConvertForProperty(object? value, Type target)
    {
        if (value == null) return null;
        var underlying = Nullable.GetUnderlyingType(target) ?? target;
        if (underlying.IsInstanceOfType(value)) return value;
        if (value is CheckState state && underlying == typeof(bool)) return state == CheckState.Checked;
        return Convert.ChangeType(value, underlying, CultureInfo.CurrentCulture);
    }

    // --- events -------------------------------------------------------------------------------------

    [Category("Mouse")]
    [Description("Occurs when any part of the cell is clicked.")]
    public event DataGridViewCellEventHandler? CellClick;

    [Category("Mouse")]
    [Description("Occurs when the content within a cell is clicked.")]
    public event DataGridViewCellEventHandler? CellContentClick;

    [Category("Mouse")]
    [Description("Occurs when the user double-clicks anywhere in a cell.")]
    public event DataGridViewCellEventHandler? CellDoubleClick;

    [Category("Action")]
    [Description("Occurs when the value of a cell changes.")]
    public event DataGridViewCellEventHandler? CellValueChanged;

    [Category("Data")]
    [Description("Occurs when edit mode stops for the currently selected cell.")]
    public event DataGridViewCellEventHandler? CellEndEdit;

    [Category("Data")]
    [Description("Occurs when edit mode starts for the selected cell.")]
    public event DataGridViewCellCancelEventHandler? CellBeginEdit;

    [Category("Display")]
    [Description("Occurs when the contents of a cell need to be formatted for display.")]
    public event DataGridViewCellFormattingEventHandler? CellFormatting;

    [Category("Display")]
    [Description("Occurs when a cell needs to be drawn.")]
    public event DataGridViewCellPaintingEventHandler? CellPainting;

    [Category("Mouse")]
    [Description("Occurs whenever a mouse clicks anywhere on a cell.")]
    public event DataGridViewCellMouseEventHandler? CellMouseClick;

    [Category("Data")]
    [Description("Occurs when the DataGridView.VirtualMode property of the DataGridView control is true and the DataGridView requires a value for a cell in order to format and display the cell.")]
    public event DataGridViewCellValueEventHandler? CellValueNeeded;

    [Category("Data")]
    [Description("Occurs when the DataGridView.VirtualMode property of the DataGridView control is true, and a cell value has changed and requires storage in the underlying data source.")]
    public event DataGridViewCellValueEventHandler? CellValuePushed;

    [Category("Action")]
    [Description("Occurs when the current selection changes.")]
    public event EventHandler? SelectionChanged;

    [Category("Action")]
    [Description("Occurs when DataGridView.CurrentCell changes.")]
    public event EventHandler? CurrentCellChanged;

    [Category("Mouse")]
    [Description("Occurs when the user clicks a column header.")]
    public event DataGridViewCellMouseEventHandler? ColumnHeaderMouseClick;

    [Category("Action")]
    [Description("Event raised when one or more rows are added to the rows collection.")]
    public event DataGridViewRowsAddedEventHandler? RowsAdded;

    [Category("Action")]
    [Description("Event raised when one or more rows are removed from the rows collection.")]
    public event DataGridViewRowsRemovedEventHandler? RowsRemoved;

    [Category("Data")]
    [Description("Occurs when the DataGridView compares two cell values to perform a sort operation.")]
    public event DataGridViewSortCompareEventHandler? SortCompare;

    [Category("Behavior")]
    [Description("Occurs when an external data-parsing or validation operation throws an exception, or when an attempt to commit data to a data source does not succeed.")]
    public event DataGridViewDataErrorEventHandler? DataError;

    [Category("Action")]
    [Description("Occurs when the user deletes a row from the DataGridView control.")]
    public event DataGridViewRowCancelEventHandler? UserDeletingRow;

    [Category("Action")]
    [Description("Occurs when the user has finished deleting a row from the DataGridView control.")]
    public event DataGridViewRowEventHandler? UserDeletedRow;

    [Category("Action")]
    [Description("Occurs when the user has finished adding a row to the DataGridView control.")]
    public event DataGridViewRowEventHandler? UserAddedRow;

    [Category("Data")]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Description("Occurs when the user enters the row for new records so that it can be populated with default values.")]
    public event DataGridViewRowEventHandler? DefaultValuesNeeded;

    [Category("Data")]
    [Description("Occurs when the DataGridView.VirtualMode property of the DataGridView is true and the user navigates to the new row at the bottom of the DataGridView.")]
    public event DataGridViewRowEventHandler? NewRowNeeded;

    [Category("Data")]
    [Description("Occurs when the DataGridView control completes a sorting operation.")]
    public event EventHandler? Sorted;

    [Category("Focus")]
    [Description("Occurs when the cell receives input focus, becoming the current cell in the DataGridView.")]
    public event DataGridViewCellEventHandler? CellEnter;

    [Category("Focus")]
    [Description("Occurs when a cell loses input focus and is no longer the current cell.")]
    public event DataGridViewCellEventHandler? CellLeave;

    [Category("Focus")]
    [Description("Occurs when a row receives input focus and becomes the current row.")]
    public event DataGridViewCellEventHandler? RowEnter;

    [Category("Focus")]
    [Description("Occurs when a row loses input focus and is no longer the current row.")]
    public event DataGridViewCellEventHandler? RowLeave;

    [Category("Focus")]
    [Description("Occurs when the cell is validating.")]
    public event DataGridViewCellValidatingEventHandler? CellValidating;

    [Category("Focus")]
    [Description("Occurs after the cell has finished validating.")]
    public event DataGridViewCellEventHandler? CellValidated;

    [Category("Focus")]
    [Description("Occurs when a row is validating.")]
    public event DataGridViewCellCancelEventHandler? RowValidating;

    [Category("Focus")]
    [Description("Occurs after a row has finished validating.")]
    public event DataGridViewCellEventHandler? RowValidated;

    [Category("Display")]
    [Description("Occurs when the user leaves edit mode, regardless of whether the value of the current cell has been modified.")]
    public event DataGridViewCellParsingEventHandler? CellParsing;

    [Category("Action")]
    [Description("Occurs when a control for editing a cell is showing.")]
    public event DataGridViewEditingControlShowingEventHandler? EditingControlShowing;

    [Category("Behavior")]
    [Description("Occurs when the state of a cell changes in relation to a change in its contents.")]
    public event EventHandler? CurrentCellDirtyStateChanged;

    [Category("Data")]
    [Description("Occurs when the DataGridView.VirtualMode property of the DataGridView control is true and the DataGridView needs to determine whether the current row has uncommitted changes.")]
    public event QuestionEventHandler? RowDirtyStateNeeded;

    [Category("Action")]
    [Description("Occurs when the DataGridView.VirtualMode property of a DataGridView control is true and a row edit should be canceled.")]
    public event QuestionEventHandler? CancelRowEdit;

    protected virtual void OnCellClick(DataGridViewCellEventArgs e) => CellClick?.Invoke(this, e);
    protected virtual void OnCellContentClick(DataGridViewCellEventArgs e) => CellContentClick?.Invoke(this, e);
    protected virtual void OnCellDoubleClick(DataGridViewCellEventArgs e) => CellDoubleClick?.Invoke(this, e);
    protected virtual void OnCellValueChanged(DataGridViewCellEventArgs e) => CellValueChanged?.Invoke(this, e);
    protected virtual void OnCellEndEdit(DataGridViewCellEventArgs e) => CellEndEdit?.Invoke(this, e);
    protected virtual void OnCellBeginEdit(DataGridViewCellCancelEventArgs e) => CellBeginEdit?.Invoke(this, e);
    protected virtual void OnCellFormatting(DataGridViewCellFormattingEventArgs e) => CellFormatting?.Invoke(this, e);
    protected internal virtual void OnCellPainting(DataGridViewCellPaintingEventArgs e) => CellPainting?.Invoke(this, e);
    protected virtual void OnCellMouseClick(DataGridViewCellMouseEventArgs e) => CellMouseClick?.Invoke(this, e);
    protected virtual void OnCellValueNeeded(DataGridViewCellValueEventArgs e) => CellValueNeeded?.Invoke(this, e);
    protected virtual void OnCellValuePushed(DataGridViewCellValueEventArgs e) => CellValuePushed?.Invoke(this, e);
    protected virtual void OnSelectionChanged(EventArgs e) => SelectionChanged?.Invoke(this, e);
    protected virtual void OnCurrentCellChanged(EventArgs e) => CurrentCellChanged?.Invoke(this, e);
    protected virtual void OnColumnHeaderMouseClick(DataGridViewCellMouseEventArgs e) => ColumnHeaderMouseClick?.Invoke(this, e);
    protected virtual void OnRowsAdded(DataGridViewRowsAddedEventArgs e) => RowsAdded?.Invoke(this, e);
    protected virtual void OnRowsRemoved(DataGridViewRowsRemovedEventArgs e) => RowsRemoved?.Invoke(this, e);
    protected virtual void OnSortCompare(DataGridViewSortCompareEventArgs e) => SortCompare?.Invoke(this, e);
    protected virtual void OnDataError(DataGridViewDataErrorEventArgs e) => OnDataError(true, e);
    protected virtual void OnDataError(bool displayErrorDialogIfNoHandler, DataGridViewDataErrorEventArgs e) => DataError?.Invoke(this, e);
    protected virtual void OnUserDeletingRow(DataGridViewRowCancelEventArgs e) => UserDeletingRow?.Invoke(this, e);
    protected virtual void OnUserDeletedRow(DataGridViewRowEventArgs e) => UserDeletedRow?.Invoke(this, e);
    protected virtual void OnSorted(EventArgs e) => Sorted?.Invoke(this, e);
    protected virtual void OnCellEnter(DataGridViewCellEventArgs e) => CellEnter?.Invoke(this, e);
    protected virtual void OnCellLeave(DataGridViewCellEventArgs e) => CellLeave?.Invoke(this, e);
    protected virtual void OnRowEnter(DataGridViewCellEventArgs e) => RowEnter?.Invoke(this, e);
    protected virtual void OnRowLeave(DataGridViewCellEventArgs e) => RowLeave?.Invoke(this, e);
    protected virtual void OnCellValidating(DataGridViewCellValidatingEventArgs e) => CellValidating?.Invoke(this, e);
    protected virtual void OnCellValidated(DataGridViewCellEventArgs e) => CellValidated?.Invoke(this, e);
    protected virtual void OnRowValidating(DataGridViewCellCancelEventArgs e) => RowValidating?.Invoke(this, e);
    protected virtual void OnRowValidated(DataGridViewCellEventArgs e) => RowValidated?.Invoke(this, e);
    protected virtual void OnCellParsing(DataGridViewCellParsingEventArgs e) => CellParsing?.Invoke(this, e);
    protected virtual void OnEditingControlShowing(DataGridViewEditingControlShowingEventArgs e) => EditingControlShowing?.Invoke(this, e);
    /// <summary>
    /// The first edit of the row for new records turns it into an ordinary row and appends a new one - before the
    /// handlers run, as WinForms (UserAddedRow gets the new row for new records).
    /// </summary>
    protected virtual void OnCurrentCellDirtyStateChanged(EventArgs e)
    {
        if (_currentCellDirty && _currentCell != null && _currentCell.RowIndex >= 0 && _currentCell.RowIndex == NewRowIndex)
        {
            AppendNewRow();
            OnUserAddedRow(new DataGridViewRowEventArgs(_rows[NewRowIndex]));
        }
        if (RowHeadersVisible && ShowEditingIcon) Invalidate();
        CurrentCellDirtyStateChanged?.Invoke(this, e);
    }

    protected virtual void OnUserAddedRow(DataGridViewRowEventArgs e) => UserAddedRow?.Invoke(this, e);
    protected virtual void OnDefaultValuesNeeded(DataGridViewRowEventArgs e) => DefaultValuesNeeded?.Invoke(this, e);
    protected virtual void OnNewRowNeeded(DataGridViewRowEventArgs e) => NewRowNeeded?.Invoke(this, e);
    protected virtual void OnRowDirtyStateNeeded(QuestionEventArgs e) => RowDirtyStateNeeded?.Invoke(this, e);
    protected virtual void OnCancelRowEdit(QuestionEventArgs e) => CancelRowEdit?.Invoke(this, e);

    internal void NotifyCellValueChanged(int columnIndex, int rowIndex)
    {
        OnCellValueChanged(new DataGridViewCellEventArgs(columnIndex, rowIndex));
        InvalidateGridLayout();
    }

    internal void BeforeRemovingColumn(DataGridViewColumn? column)
    {
        if (column == null || _currentCell?.OwningColumn == column) SetCurrentCell(null, validate: false);
        if (column == null || _sortedColumn == column)
        {
            _sortedColumn = null;
            _sortOrder = SortOrder.None;
        }
    }

    internal void ColumnsChanged(DataGridViewColumn? added, int removedIndex = -1)
    {
        // A structural edit changes the physical cell indices. DisplayIndex never moves cells.
        if (added != null) ShiftSelection(added.Index, 1, columns: true);
        else if (removedIndex >= 0) ShiftSelection(removedIndex, -1, columns: true);
        else
        {
            _selectedCells.Clear();
            _selectedRows.Clear();
            _selectedColumns.Clear();
            _anchor = (-1, -1);
        }
        foreach (DataGridViewRow row in _rows.DistinctRows())
        {
            if (added != null) row.Cells.InsertInternal(added.Index, added.CreateCell());
            else if (removedIndex >= 0) row.Cells.RemoveAtInternal(removedIndex);
            else row.Cells.ClearInternal();
        }

        if (_columns.Count == 0 && _dataSource == null && _rows.Count > 0)
        {
            // No columns, no rows: WinForms clears the rows with the last column.
            _hasNewRow = false;
            _rows.Clear();
        }
        UpdateNewRow();
        InvalidateGridLayout();
        if (_columnHeadersHeightSizeMode == DataGridViewColumnHeadersHeightSizeMode.AutoSize) AutoResizeColumnHeadersHeight();
    }

    internal void RowsChanged(DataGridViewRowsAddedEventArgs e)
    {
        OnRowsAdded(e);
        InvalidateGridLayout();
        MakeFirstDisplayedCellCurrentCell();
    }

    internal void NotifyRowsRemoved(DataGridViewRowsRemovedEventArgs e)
    {
        TrimSelection();
        if (_currentCell != null && _currentCell.RowIndex < 0) SetCurrentCell(null);
        OnRowsRemoved(e);
        InvalidateGridLayout();
    }

    // --- layout -----------------------------------------------------------------------------------------

    internal void InvalidateGridLayout()
    {
        _layoutDirty = true;
        Invalidate();
    }

    private int BorderSize => BorderStyle switch { BorderStyle.None => 0, BorderStyle.FixedSingle => 1, _ => 2 };

    private Rectangle InnerRectangle
    {
        get
        {
            int b = BorderSize;
            return new Rectangle(b, b, Math.Max(0, Width - 2 * b), Math.Max(0, Height - 2 * b));
        }
    }

    private Rectangle ViewportRectangle
    {
        get
        {
            var r = InnerRectangle;
            if (_vVisible) r.Width = Math.Max(0, r.Width - ScrollBarCore.Thickness);
            if (_hVisible) r.Height = Math.Max(0, r.Height - ScrollBarCore.Thickness);
            return r;
        }
    }

    /// <summary>The scrolling part: everything right of the row headers and below the column headers.</summary>
    private Rectangle CellsRectangle
    {
        get
        {
            var v = ViewportRectangle;
            return new Rectangle(v.X + HeaderWidth, v.Y + HeaderHeight,
                Math.Max(0, v.Width - HeaderWidth), Math.Max(0, v.Height - HeaderHeight));
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Created && !Disposing && !IsDisposed) EnsureLayout();
    }

    private void EnsureLayout()
    {
        if (!_layoutDirty || _measuringBands) return;
        _measuringBands = true;
        try
        {
            // Displayed-only sizing needs a provisional viewport before measuring any content.
            MeasureBands();
            UpdateScrollBars();
            if (RowHeadersAutoSized) AutoResizeRowHeadersWidth(_rowHeadersWidthSizeMode);
            bool fill = ApplyAutoSizeColumns();
            if (_columnHeadersHeightSizeMode == DataGridViewColumnHeadersHeightSizeMode.AutoSize)
                AutoResizeColumnHeadersHeight();
            if (_autoSizeRowsMode != DataGridViewAutoSizeRowsMode.None) AutoResizeRows(_autoSizeRowsMode);
            bool vertical = _vVisible;
            MeasureBands();
            UpdateScrollBars();
            if (fill && vertical != _vVisible)
            {
                DistributeFillWidth();
                MeasureBands();
                UpdateScrollBars();
            }
            _layoutDirty = false;
            LayoutScrollBars();
        }
        finally
        {
            _measuringBands = false;
        }
        if (_editingControl != null) PositionEditingControl(setLocation: true, setSize: true, setFocus: false);
    }

    private bool ApplyAutoSizeColumns()
    {
        bool fill = false;
        foreach (var column in _columns)
        {
            if (!column.Visible) continue;
            var mode = column.InheritedAutoSizeMode;
            if (mode == DataGridViewAutoSizeColumnMode.Fill) fill = true;
            else if (mode != DataGridViewAutoSizeColumnMode.None)
                column.Width = column.GetPreferredWidth(mode, true);
        }
        if (fill) DistributeFillWidth();
        return fill;
    }

    /// <summary>
    /// Fill mode: fixed columns keep their width, Fill columns share what is left in proportion to
    /// their FillWeight - the policy GoForms' DataGridView used, and the one WinForms documents.
    /// </summary>
    private void DistributeFillWidth()
    {
        var fill = new List<DataGridViewColumn>();
        long fixedWidth = 0;
        double totalWeight = 0;
        foreach (DataGridViewColumn column in _columns)
        {
            if (!column.Visible) continue;
            if (column.InheritedAutoSizeMode != DataGridViewAutoSizeColumnMode.Fill)
            {
                fixedWidth += column.Width;
                continue;
            }

            fill.Add(column);
            totalWeight += column.FillWeight;
        }
        if (fill.Count == 0 || totalWeight <= 0) return;

        // The native grid reserves a single divider when row headers are
        // hidden and one border pixel per side for either frame style.
        int header = RowHeadersVisible ? HeaderWidth : 1;
        int border = BorderStyle == BorderStyle.None ? 0 : 2;
        int available = (int)Math.Max(0, (long)Width - border - header - fixedWidth - (_vVisible ? ScrollBarCore.Thickness : 0));
        // Reserve columns that would not fit their minimum before dividing
        // the remaining pixels. A wider minimum can constrain the next one.
        fill.Sort(static (a, b) => ((double)b.MinimumWidth / b.FillWeight).CompareTo((double)a.MinimumWidth / a.FillWeight));
        int constrained = 0;
        while (constrained < fill.Count)
        {
            var column = fill[constrained];
            if (available * (double)column.FillWeight >= column.MinimumWidth * totalWeight) break;
            column.Width = column.MinimumWidth;
            available = Math.Max(0, available - column.MinimumWidth);
            totalWeight -= column.FillWeight;
            constrained++;
        }
        if (constrained == fill.Count) return;

        // Round the cumulative boundary, not each width independently.
        // For example, 197 pixels split three ways gives 66, 65 and 66.
        fill.Sort(constrained, fill.Count - constrained, DisplayOrderComparer);
        double weight = 0;
        int used = 0;
        for (int i = constrained; i < fill.Count; i++)
        {
            weight += fill[i].FillWeight;
            int edge = i == fill.Count - 1 ? available
                : (int)Math.Round(available * weight / totalWeight, MidpointRounding.AwayFromZero);
            fill[i].Width = Math.Clamp(edge - used, fill[i].MinimumWidth, 65536);
            used += fill[i].Width;
        }
    }

    private static readonly IComparer<DataGridViewColumn> DisplayOrderComparer =
        Comparer<DataGridViewColumn>.Create(static (a, b) => a.DisplayIndex.CompareTo(b.DisplayIndex));

    private void UpdateScrollBars()
    {
        var inner = InnerRectangle;
        int headerWidth = HeaderWidth;
        int headerHeight = HeaderHeight;

        bool allowV = (_scrollBars & ScrollBars.Vertical) != 0, allowH = (_scrollBars & ScrollBars.Horizontal) != 0;
        bool v = allowV && _content.Height > inner.Height - headerHeight;
        bool h = allowH && _content.Width > inner.Width - headerWidth - (v ? ScrollBarCore.Thickness : 0);
        if (h && !v) v = allowV && _content.Height > inner.Height - headerHeight - ScrollBarCore.Thickness;
        _vVisible = v;
        _hVisible = h;

        var cells = CellsRectangle;
        int maxX = Math.Max(0, _content.Width - cells.Width);
        _scroll = new Point(Math.Clamp(_scroll.X, 0, maxX), AlignedRowOffset(_scroll.Y));
    }

    protected ScrollBar HorizontalScrollBar
    {
        get { if (Created) EnsureLayout(); return _hscroll; }
    }

    protected ScrollBar VerticalScrollBar
    {
        get { if (Created) EnsureLayout(); return _vscroll; }
    }

    protected override ControlCollection CreateControlsInstance() => new DataGridViewControlCollection(this);

    public class DataGridViewControlCollection : ControlCollection
    {
        public DataGridViewControlCollection(DataGridView owner) : base(owner) { }

        public void Insert(int index, Control value) => throw new NotSupportedException();

        public override void Remove(Control? value)
        {
            var grid = (DataGridView)Owner;
            if (!grid.Disposing && (value == grid._hscroll || value == grid._vscroll
                || value == grid._editingPanel && !grid._ignoringEditingChanges)) return;
            base.Remove(value);
        }

        public override void Clear() => base.Clear();
    }

    private void LayoutScrollBars()
    {
        var inner = InnerRectangle;
        var viewport = ViewportRectangle;
        var cells = CellsRectangle;
        const int thickness = ScrollBarCore.Thickness;
        UpdateBar(_vscroll, _vVisible, new Rectangle(inner.Right - thickness, inner.Y, thickness, viewport.Height),
            _content.Height, cells.Height, _scroll.Y);
        UpdateBar(_hscroll, _hVisible, new Rectangle(inner.X, inner.Bottom - thickness, viewport.Width, thickness),
            _content.Width, cells.Width, _scroll.X);

        static void UpdateBar(ScrollBar bar, bool visible, Rectangle bounds, int maximum, int page, int value)
        {
            if (visible) bar.Bounds = bounds;
            bar.Maximum = visible ? maximum : 1;
            bar.LargeChange = visible ? Math.Max(1, page) : 1;
            bar.Value = visible ? value : 0;
            bar.Enabled = visible;
            bar.Visible = visible;
        }
    }

    private void ScrollBarScrolled(object? sender, ScrollEventArgs e)
    {
        if (e.Type == ScrollEventType.EndScroll) return;
        if (sender == _vscroll)
        {
            int y = e.NewValue;
            if (e.Type is ScrollEventType.SmallIncrement or ScrollEventType.SmallDecrement && _visibleRows.Count > _frozenRowCount)
            {
                int index = Math.Clamp(FirstRowPosition + (e.NewValue - e.OldValue), _frozenRowCount, _visibleRows.Count - 1);
                y = _rowOffsets[_visibleRows[index]] - _frozenHeight;
            }
            ScrollTo(_scroll.X, y, e.Type);
            e.NewValue = _scroll.Y;
        }
        else
        {
            ScrollTo(e.NewValue, _scroll.Y, e.Type);
            e.NewValue = _scroll.X;
        }
    }

    private void ScrollTo(int x, int y, ScrollEventType? type = null)
    {
        EnsureLayout();
        int maxX = Math.Max(0, _content.Width - CellsRectangle.Width);
        var next = new Point(Math.Clamp(x, 0, maxX), AlignedRowOffset(y));
        if (next == _scroll) return;
        var previous = _scroll;
        int oldRow = FirstScrollingRow() ?? -1;
        _scroll = next;
        if (_vVisible) _vscroll.Value = next.Y;
        if (_hVisible) _hscroll.Value = next.X;
        PositionEditingControl(setLocation: true, setSize: true, setFocus: false);
        Invalidate();
        if (previous.Y != next.Y)
        {
            int row = FirstScrollingRow() ?? -1;
            var change = type ?? (Math.Abs(oldRow - row) > 1
                ? row > oldRow ? ScrollEventType.LargeIncrement : ScrollEventType.LargeDecrement
                : row > oldRow ? ScrollEventType.SmallIncrement : ScrollEventType.SmallDecrement);
            OnScroll(new ScrollEventArgs(change, oldRow, row, ScrollOrientation.VerticalScroll));
        }
        if (previous.X != next.X)
        {
            var change = type ?? (next.X > previous.X ? ScrollEventType.SmallIncrement : ScrollEventType.SmallDecrement);
            OnScroll(new ScrollEventArgs(change, previous.X, next.X, ScrollOrientation.HorizontalScroll));
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        InvalidateGridLayout();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        // An ambient font follows the grid's; one the style was given (a different Font object) stays.
        if (_ambientFont != null && ReferenceEquals(_defaultCellStyle.Font, _ambientFont)) _defaultCellStyle.Font = _ambientFont = Font;
        if (_ambientColumnHeadersFont != null && ReferenceEquals(_columnHeadersDefaultCellStyle.Font, _ambientColumnHeadersFont))
            _columnHeadersDefaultCellStyle.Font = _ambientColumnHeadersFont = Font;
        if (_ambientRowHeadersFont != null && ReferenceEquals(_rowHeadersDefaultCellStyle.Font, _ambientRowHeadersFont))
            _rowHeadersDefaultCellStyle.Font = _ambientRowHeadersFont = Font;
        InvalidateGridLayout();
    }

    // --- cell geometry ---------------------------------------------------------------------------------

    private int ColumnLeft(int columnIndex) => _columns[columnIndex].LayoutOffset;
    private int RowTop(int rowIndex) => _rowOffsets[rowIndex];

    internal void ReplacedCurrentCell(DataGridViewCell cell)
    {
        _currentCell = cell;
        OnCurrentCellChanged(EventArgs.Empty);
    }

    internal bool IsCellPressed(DataGridViewCell cell) => _pressedCell == cell;
    internal bool IsCellHot(DataGridViewCell cell, int rowIndex) =>
        _hoverAddress == new Point(cell.ColumnIndex, rowIndex) && (cell is not DataGridViewLinkCell || _hotLink);

    /// <summary>Scroll just enough to put the current cell inside the viewport.</summary>
    private void EnsureCellVisible(int columnIndex, int rowIndex)
    {
        EnsureLayout();
        var cells = CellsRectangle;
        int x = _scroll.X, y = _scroll.Y;
        var row = _rows[rowIndex];
        if (!row.Frozen)
        {
            int top = RowTop(rowIndex);
            if (top < y + _frozenHeight || row.Height >= cells.Height - _frozenHeight) y = top - _frozenHeight;
            else if (top + row.Height > y + cells.Height) y = top + row.Height - cells.Height;
        }
        var column = _columns[columnIndex];
        if (!column.Frozen)
        {
            int left = ColumnLeft(columnIndex);
            if (left < x + _frozenWidth || column.Width >= cells.Width - _frozenWidth) x = left - _frozenWidth;
            else if (left + column.Width > x + cells.Width) x = left + column.Width - cells.Width;
        }
        ScrollTo(x, y);
    }

    // --- current cell ----------------------------------------------------------------------------------------

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DataGridViewCell? CurrentCell
    {
        get => _currentCell;
        set
        {
            if (ReferenceEquals(value, _currentCell)) return;
            if (value != null && value.DataGridView != this) throw new ArgumentException("The cell does not belong to this DataGridView.");
            // WinForms validates here too: ScrollIntoView commits the edit through CommitEditForOperation (CellLeave,
            // CellValidating, CellValidated, RowValidating when the row changes) before the cell moves.
            if (!SetCurrentCellAddressCore(value?.ColumnIndex ?? -1, value?.RowIndex ?? -1, true, true, false))
            {
                throw new InvalidOperationException("Operation did not succeed because the program cannot commit or quit a cell value change.");
            }
            if (value == null) ClearSelection();
            else if (_currentCell == value) SelectOnlyCell(value.ColumnIndex, value.RowIndex);
        }
    }

    [Browsable(false)]
    public DataGridViewRow? CurrentRow => _currentCell?.OwningRow;

    [Browsable(false)]
    public Point CurrentCellAddress => _currentCell != null ? new Point(_currentCell.ColumnIndex, _currentCell.RowIndex) : new Point(-1, -1);

    /// <summary>
    /// Moves the current cell as WinForms' SetCurrentCellAddressCore: the edit of the old cell is committed (with
    /// <paramref name="validate"/>: CellLeave, RowLeave, CellValidating/CellValidated, then RowValidating/
    /// RowValidated when the row changes), then RowEnter, CurrentCellChanged, CellEnter on the new one. A cancelled
    /// validation (or a failed commit) leaves the current cell where it was and returns false.
    /// </summary>
    private bool MoveToCell(DataGridViewCell? cell, bool validate)
    {
        if (ReferenceEquals(_currentCell, cell))
        {
            BeginEditOnEnter();
            return true;
        }
        var old = _currentCell;
        if (old != null && old.RowIndex >= 0 && old.ColumnIndex >= 0)
        {
            bool rowChange = cell == null || cell.RowIndex != old.RowIndex;
            if (!EndEditCore(DataGridViewDataErrorContexts.Parsing | DataGridViewDataErrorContexts.Commit | DataGridViewDataErrorContexts.CurrentCellChange,
                    validate ? ValidateCell.Always : ValidateCell.Never, keepFocus: EditMode != DataGridViewEditMode.EditOnEnter,
                    fireLeave: validate, rowChange: rowChange))
            {
                return false;
            }
            if (!ReferenceEquals(_currentCell, old)) return false; // a handler moved it
            if (rowChange && validate)
            {
                var rowValidating = new DataGridViewCellCancelEventArgs(old.ColumnIndex, old.RowIndex);
                OnRowValidating(rowValidating);
                if (rowValidating.Cancel)
                {
                    OnRowEnter(new DataGridViewCellEventArgs(old.ColumnIndex, old.RowIndex));
                    old.DispatchEnter(old.RowIndex, _throughMouseClick);
                    OnCellEnter(new DataGridViewCellEventArgs(old.ColumnIndex, old.RowIndex));
                    return false;
                }
                if (!FinishBoundRow(old.OwningRow, IsCurrentRowDirty)) return false;
                OnRowValidated(new DataGridViewCellEventArgs(old.ColumnIndex, old.RowIndex));
            }
            if (rowChange) _currentRowDirty = false;
        }
        if (cell != null && (old == null || old.RowIndex != cell.RowIndex))
        {
            // The new row is filled before RowEnter (WinForms' OnRowEnter; checked by the oracle, dgv-newrow/enter).
            if (cell.RowIndex >= 0 && cell.RowIndex == NewRowIndex)
            {
                if (IsBound && !BeginBoundRow(cell.OwningRow!)) return false;
                if (VirtualMode) OnNewRowNeeded(new DataGridViewRowEventArgs(_rows[cell.RowIndex]));
                OnDefaultValuesNeeded(new DataGridViewRowEventArgs(_rows[cell.RowIndex]));
            }
            OnRowEnter(new DataGridViewCellEventArgs(cell.ColumnIndex, cell.RowIndex));
        }

        _currentCell = cell;
        if (cell != null) EnsureCellVisible(cell.ColumnIndex, cell.RowIndex);
        // The bound source's current item follows the current row (and so does every control bound to it).
        if (cell != null && !_syncingPosition && _currencyManager != null && cell.RowIndex >= 0
            && cell.RowIndex < _currencyManager.Count && _currencyManager.Position != cell.RowIndex)
        {
            _syncingPosition = true;
            try
            {
                _currencyManager.Position = cell.RowIndex;
            }
            finally
            {
                _syncingPosition = false;
            }
        }
        OnCurrentCellChanged(EventArgs.Empty);
        if (cell != null && ReferenceEquals(_currentCell, cell))
        {
            cell.DispatchEnter(cell.RowIndex, _throughMouseClick);
            OnCellEnter(new DataGridViewCellEventArgs(cell.ColumnIndex, cell.RowIndex));
            AccessibilityNotifyCurrentCellChanged(CurrentCellAddress);
            BeginEditOnEnter();
        }
        Invalidate();
        return true;
    }

    /// <summary>EditOnEnter edits every cell that becomes current; a cell that edits itself (the check box) is always in edit mode.</summary>
    private void BeginEditOnEnter()
    {
        var cell = _currentCell;
        if (cell == null || IsCurrentCellInEditMode || !ContainsFocus || cell.ReadOnly) return;
        if (EditMode == DataGridViewEditMode.EditOnEnter || (EditMode != DataGridViewEditMode.EditProgrammatically && cell.EditType == null))
        {
            BeginEditInternal(selectAll: true);
        }
    }

    private bool SetCurrentCell(int column, int row, bool validate = true)
    {
        if (column < 0 || column >= _columns.Count || row < 0 || row >= _rows.Count) return SetCurrentCell(null, validate);
        return SetCurrentCell(_rows[row].Cells[column], validate);
    }

    // --- editing ------------------------------------------------------------------------------------------------
    // The WinForms editing model (DataGridView.Methods.cs in dotnet/winforms): a cell edits through a control of
    // its EditType (an IDataGridViewEditingControl hosted in EditingPanel) or edits itself (IDataGridViewEditingCell,
    // the check box). Typing makes the current cell dirty; the edited value reaches the cell on commit - leaving the
    // cell, EndEdit or CommitEdit - through CellValidating, CellParsing, ParseFormattedValue and CellValidated, and a
    // failed parse raises DataError.

    private Control? _editingControl;
    private Control? _latestEditingControl;
    private Panel? _editingPanel;
    private bool _editingCellInEditMode;
    private bool _currentCellDirty;
    private bool _currentRowDirty;
    private bool _ignoringEditingChanges;
    private bool _inBeginEdit;
    private bool _inCellValidating;
    private object? _uneditedFormattedValue;

    /// <summary>The control editing the current cell, or null.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public Control? EditingControl => _editingControl;

    /// <summary>The panel that holds the editing control over the cell.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public Panel EditingPanel => _editingPanel ??= new Panel { Visible = false, TabStop = false };

    internal bool IsCellInEditMode(int columnIndex, int rowIndex) =>
        IsCurrentCellInEditMode && _currentCell != null && _currentCell.ColumnIndex == columnIndex && _currentCell.RowIndex == rowIndex;

    [Browsable(false)]
    public bool IsCurrentCellInEditMode => _editingControl != null || _editingCellInEditMode;

    [Browsable(false)]
    public bool IsCurrentCellDirty => _currentCellDirty;

    /// <summary>Whether the current row has changes not committed yet; VirtualMode asks through RowDirtyStateNeeded.</summary>
    [Browsable(false)]
    public bool IsCurrentRowDirty
    {
        get
        {
            if (!VirtualMode) return _currentRowDirty || _currentCellDirty;
            var e = new QuestionEventArgs(_currentRowDirty || _currentCellDirty);
            OnRowDirtyStateNeeded(e);
            return e.Response;
        }
    }

    private bool IsCurrentCellDirtyInternal
    {
        set
        {
            if (_currentCellDirty == value) return;
            _currentCellDirty = value;
            OnCurrentCellDirtyStateChanged(EventArgs.Empty);
        }
    }

    /// <summary>The editing control (or editing cell) reports a change: the current cell becomes dirty.</summary>
    public virtual void NotifyCurrentCellDirty(bool dirty)
    {
        if (_ignoringEditingChanges) return;
        IsCurrentCellDirtyInternal = dirty;
        if (dirty && _editingControl is IDataGridViewEditingControl { RepositionEditingControlOnValueChange: true })
        {
            PositionEditingControl(setLocation: true, setSize: true, setFocus: false);
        }
    }

    public virtual bool BeginEdit(bool selectAll)
    {
        if (_currentCell == null) throw new InvalidOperationException("Operation cannot be performed because there is no current cell.");
        return IsCurrentCellInEditMode || BeginEditInternal(selectAll);
    }

    private bool BeginEditInternal(bool selectAll)
    {
        if (_inBeginEdit) throw new InvalidOperationException("BeginEdit cannot be called while in the CellBeginEdit event.");
        var cell = _currentCell;
        if (cell == null || cell.ReadOnly) return false;
        var editType = cell.EditType;
        if (editType == null && cell is not IDataGridViewEditingCell) return false;

        _inBeginEdit = true;
        try
        {
            var args = new DataGridViewCellCancelEventArgs(cell.ColumnIndex, cell.RowIndex);
            OnCellBeginEdit(args);
            if (args.Cancel) return false;
            if (_currentCell == null) return false;
            if (!ReferenceEquals(_currentCell, cell))
            {
                // The handler moved the current cell: everything checked above is about another cell.
                cell = _currentCell;
                editType = cell.EditType;
                if (cell.ReadOnly || (editType == null && cell is not IDataGridViewEditingCell)) return false;
            }

            var style = cell.InheritedStyle;
            if (editType == null)
            {
                _editingCellInEditMode = true;
                InitializeEditingCellValue(cell);
                ((IDataGridViewEditingCell)cell).PrepareEditingCellForEdit(selectAll);
                Invalidate();
                return true;
            }

            if (!typeof(Control).IsAssignableFrom(editType) || !typeof(IDataGridViewEditingControl).IsAssignableFrom(editType))
            {
                throw new InvalidCastException("The editing control must derive from Control and implement IDataGridViewEditingControl.");
            }
            if (_latestEditingControl != null && editType.IsInstanceOfType(_latestEditingControl) && !_latestEditingControl.GetType().IsSubclassOf(editType))
            {
                _editingControl = _latestEditingControl;
            }
            else
            {
                _editingControl = (Control)Activator.CreateInstance(editType)!;
                ((IDataGridViewEditingControl)_editingControl).EditingControlDataGridView = this;
                _latestEditingControl?.Dispose();
                _latestEditingControl = null;
            }
            var editing = (IDataGridViewEditingControl)_editingControl;
            editing.EditingControlRowIndex = cell.RowIndex;
            if (!InitializeEditingControlValue(ref style, cell)) return false;

            var showing = new DataGridViewEditingControlShowingEventArgs(_editingControl, style);
            OnEditingControlShowing(showing);
            if (_editingControl == null) return false;
            EditingPanel.BackColor = showing.CellStyle.BackColor;
            editing.ApplyCellStyleToEditingControl(showing.CellStyle);
            PositionEditingControl(setLocation: true, setSize: true, setFocus: true);
            if (_editingControl == null) return false;
            editing.PrepareEditingControlForEdit(selectAll);
            Invalidate();
            return true;
        }
        finally
        {
            _inBeginEdit = false;
        }
    }

    /// <summary>The value the edit starts from, remembered to restore it on cancel.</summary>
    private bool InitializeEditingControlValue(ref DataGridViewCellStyle style, DataGridViewCell cell)
    {
        object? initial = FormattedValueOf(cell, cell.RowIndex, ref style, DataGridViewDataErrorContexts.Formatting);
        _ignoringEditingChanges = true;
        try
        {
            cell.InitializeEditingControl(cell.RowIndex, initial, style);
            ((IDataGridViewEditingControl)_editingControl!).EditingControlValueChanged = false;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            var error = new DataGridViewDataErrorEventArgs(ex, cell.ColumnIndex, cell.RowIndex, DataGridViewDataErrorContexts.InitialValueRestoration);
            OnDataErrorInternal(error);
            if (error.ThrowException) throw error.Exception!;
            return !error.Cancel;
        }
        finally
        {
            _ignoringEditingChanges = false;
        }
        _uneditedFormattedValue = initial;
        return true;
    }

    private void InitializeEditingCellValue(DataGridViewCell cell)
    {
        var style = cell.InheritedStyle;
        _uneditedFormattedValue = FormattedValueOf(cell, cell.RowIndex, ref style, DataGridViewDataErrorContexts.Formatting);
        _ignoringEditingChanges = true;
        try
        {
            var editingCell = (IDataGridViewEditingCell)cell;
            if (!Equals(editingCell.GetEditingCellFormattedValue(DataGridViewDataErrorContexts.Formatting), _uneditedFormattedValue))
            {
                editingCell.EditingCellFormattedValue = _uneditedFormattedValue;
            }
            editingCell.EditingCellValueChanged = false;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            var error = new DataGridViewDataErrorEventArgs(ex, cell.ColumnIndex, cell.RowIndex, DataGridViewDataErrorContexts.InitialValueRestoration);
            OnDataErrorInternal(error);
            if (error.ThrowException) throw error.Exception!;
        }
        finally
        {
            _ignoringEditingChanges = false;
        }
    }

    /// <summary>A cell's value: the cell's own, or in VirtualMode what CellValueNeeded supplies.</summary>
    internal object? ValueOf(DataGridViewCell cell, int rowIndex) => cell.GetValueAt(rowIndex);

    internal object? RequestCellValue(int columnIndex, int rowIndex)
    {
        var needed = new DataGridViewCellValueEventArgs(columnIndex, rowIndex);
        OnCellValueNeeded(needed);
        return needed.Value;
    }

    /// <summary>
    /// A cell's formatted value as WinForms makes it: CellFormatting gets the raw value; unless it applied its own
    /// formatting, the cell formats what the handler left (and a string stays as it is).
    /// </summary>
    internal object? FormattedValueOf(DataGridViewCell cell, int rowIndex, ref DataGridViewCellStyle style, DataGridViewDataErrorContexts context) =>
        FormattedValueOf(cell, ValueOf(cell, rowIndex), rowIndex, ref style, context);

    internal object? FormattedValueOf(DataGridViewCell cell, object? value, int rowIndex, ref DataGridViewCellStyle style, DataGridViewDataErrorContexts context) =>
        cell.GetFormattedValueInternal(value, rowIndex, ref style, context);

    internal DataGridViewCellFormattingEventArgs RaiseCellFormatting(int columnIndex, int rowIndex, object? value, Type? desiredType, DataGridViewCellStyle style)
    {
        var e = new DataGridViewCellFormattingEventArgs(columnIndex, rowIndex, value, desiredType, style);
        OnCellFormatting(e);
        return e;
    }

    internal void RaiseDataError(DataGridViewDataErrorEventArgs e) => OnDataErrorInternal(e);

    internal void RaiseCellValuePushed(int columnIndex, int rowIndex, object? value)
    {
        var e = new DataGridViewCellValueEventArgs(columnIndex, rowIndex) { Value = value };
        OnCellValuePushed(e);
    }

    /// <summary>Puts the editing control over the current cell (and hides it while the cell is scrolled away).</summary>
    private void PositionEditingControl(bool setLocation, bool setSize, bool setFocus)
    {
        if (_editingControl == null || _currentCell == null || _editingControl.Parent != _editingPanel) return;
        var cell = _currentCell;
        var cellBounds = GetCellDisplayRectangle(cell.ColumnIndex, cell.RowIndex, false);
        var clip = Rectangle.Intersect(cellBounds, CellsRectangle);
        if (clip.Width <= 0 || clip.Height <= 0)
        {
            // Scrolled out of sight: the panel stays (it may hold the focus), out of the way.
            EditingPanel.Bounds = new Rectangle(-10000, -10000, Math.Max(1, cellBounds.Width), Math.Max(1, cellBounds.Height));
            return;
        }
        cell.PositionEditingControl(setLocation, setSize, cellBounds, clip, cell.InheritedStyle,
            singleVerticalBorderAdded: false, singleHorizontalBorderAdded: false,
            isFirstDisplayedColumn: cell.ColumnIndex == FirstVisibleColumnIndex(), isFirstDisplayedRow: cell.RowIndex == 0);
        EditingPanel.Visible = true;
        _editingControl.Visible = true;
        if (setFocus && _editingControl.CanFocus) _editingControl.Focus();
    }

    public bool EndEdit() => EndEdit(DataGridViewDataErrorContexts.Parsing | DataGridViewDataErrorContexts.Commit);

    public bool EndEdit(DataGridViewDataErrorContexts context) => EditMode == DataGridViewEditMode.EditOnEnter
        ? CommitEdit(context)
        : EndEditCore(context, ValidateCell.Never, keepFocus: true);

    /// <summary>Pushes the edited value into the cell and stays in edit mode.</summary>
    public bool CommitEdit(DataGridViewDataErrorContexts context)
    {
        if (!IsCurrentCellInEditMode) return true;
        var error = CommitEditCore(context, ValidateCell.Never, fireLeave: false, rowChange: false);
        if (error != null)
        {
            if (error.ThrowException) throw error.Exception!;
            if (error.Cancel) return false;
        }
        return true;
    }

    private enum ValidateCell { Never, Always, WhenChanged }

    /// <summary>Commits the edit (see CommitEditCore) and leaves edit mode; false keeps the cell in edit mode.</summary>
    private bool EndEditCore(DataGridViewDataErrorContexts context, ValidateCell validate, bool keepFocus, bool fireLeave = false, bool rowChange = false)
    {
        var cell = _currentCell;
        if (cell == null) return true;
        var error = CommitEditCore(context, validate, fireLeave, rowChange);
        if (error != null)
        {
            if (error.ThrowException) throw error.Exception!;
            if (error.Cancel) return false;
            // The DataError handler said: give up the edit and restore the old value.
            CancelEditPrivate();
        }
        if (!IsCurrentCellInEditMode || !ReferenceEquals(_currentCell, cell)) return true;

        int column = cell.ColumnIndex, row = cell.RowIndex;
        if (_editingControl != null)
        {
            bool hadFocus = _editingControl.ContainsFocus;
            _ignoringEditingChanges = true;
            try
            {
                cell.DetachEditingControl();
            }
            finally
            {
                _ignoringEditingChanges = false;
            }
            _latestEditingControl = _editingControl;
            _editingControl = null;
            if (keepFocus && hadFocus && CanFocus) Focus();
        }
        else
        {
            _editingCellInEditMode = false;
        }
        Invalidate();
        if (column >= 0 && column < _columns.Count && row >= 0 && row < _rows.Count)
        {
            OnCellEndEdit(new DataGridViewCellEventArgs(column, row));
        }
        return true;
    }

    /// <summary>
    /// WinForms' CommitEdit: with <paramref name="validate"/> Always, CellLeave (and RowLeave), then CellValidating
    /// - cancelled, the cell stays and gets CellEnter again. A dirty cell then gets its edited formatted value parsed
    /// (CellParsing, ParseFormattedValue) and stored; a failure raises DataError. CellValidated closes a validation.
    /// </summary>
    private DataGridViewDataErrorEventArgs? CommitEditCore(DataGridViewDataErrorContexts context, ValidateCell validate, bool fireLeave, bool rowChange)
    {
        var cell = _currentCell;
        if (cell == null) return null;
        int column = cell.ColumnIndex, row = cell.RowIndex;
        if (validate == ValidateCell.Always)
        {
            if (fireLeave)
            {
                cell.DispatchLeave(row, _throughMouseClick);
                OnCellLeave(new DataGridViewCellEventArgs(column, row));
                if (rowChange) OnRowLeave(new DataGridViewCellEventArgs(column, row));
            }
            if (_currentCell == null) return null;
            if (RaiseCellValidating(cell, context))
            {
                if (fireLeave)
                {
                    if (rowChange) OnRowEnter(new DataGridViewCellEventArgs(column, row));
                    cell.DispatchEnter(row, _throughMouseClick);
                    OnCellEnter(new DataGridViewCellEventArgs(column, row));
                }
                return new DataGridViewDataErrorEventArgs(null, column, row, context) { Cancel = true };
            }
            if (!IsCurrentCellInEditMode || !IsCurrentCellDirty) OnCellValidated(new DataGridViewCellEventArgs(column, row));
        }

        if (_currentCell == null || !IsCurrentCellInEditMode) return null;
        if (!IsCurrentCellDirty) return null;

        if (validate == ValidateCell.WhenChanged && RaiseCellValidating(cell, context))
        {
            return new DataGridViewDataErrorEventArgs(null, column, row, context) { Cancel = true };
        }

        object? formattedValue = _editingControl is IDataGridViewEditingControl editing
            ? editing.GetEditingControlFormattedValue(context)
            : ((IDataGridViewEditingCell)cell).GetEditingCellFormattedValue(context);
        if (!PushFormattedValue(cell, formattedValue, out var exception))
        {
            var error = new DataGridViewDataErrorEventArgs(exception, column, row, context) { Cancel = true };
            OnDataErrorInternal(error);
            return error;
        }
        if (!IsCurrentCellInEditMode) return null;
        _uneditedFormattedValue = formattedValue;
        if (_editingControl is IDataGridViewEditingControl ec) ec.EditingControlValueChanged = false;
        else if (cell is IDataGridViewEditingCell editingCell) editingCell.EditingCellValueChanged = false;
        IsCurrentCellDirtyInternal = false;
        _currentRowDirty = true;
        if (validate is ValidateCell.Always or ValidateCell.WhenChanged) OnCellValidated(new DataGridViewCellEventArgs(column, row));
        return null;
    }

    /// <summary>CellValidating with the edited formatted value; true when a handler cancelled.</summary>
    private bool RaiseCellValidating(DataGridViewCell cell, DataGridViewDataErrorContexts context)
    {
        if (_inCellValidating) return false;
        var e = new DataGridViewCellValidatingEventArgs(cell.ColumnIndex, cell.RowIndex, cell.GetEditedFormattedValue(cell.RowIndex, context));
        _inCellValidating = true;
        try
        {
            OnCellValidating(e);
        }
        finally
        {
            _inCellValidating = false;
        }
        return e.Cancel;
    }

    /// <summary>CellParsing first; unless it parsed the value, the cell's ParseFormattedValue. Then the value is stored.</summary>
    private bool PushFormattedValue(DataGridViewCell cell, object? formattedValue, out Exception? exception)
    {
        exception = null;
        var style = cell.InheritedStyle;
        var parsing = new DataGridViewCellParsingEventArgs(cell.RowIndex, cell.ColumnIndex, formattedValue, cell.ValueType, style);
        OnCellParsing(parsing);
        object? value;
        if (parsing.ParsingApplied && parsing.Value != null && cell.ValueType != null && cell.ValueType.IsInstanceOfType(parsing.Value))
        {
            value = parsing.Value;
        }
        else
        {
            try
            {
                value = cell.ParseFormattedValue(formattedValue, parsing.InheritedCellStyle ?? style, null, null);
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                exception = ex;
                return false;
            }
        }
        return cell.SetValueInternal(cell.RowIndex, value);
    }

    /// <summary>Discards the edit: the editing control (or cell) gets the value it started from, and stays in edit mode.</summary>
    public bool CancelEdit() => CancelEdit(endEdit: false);

    private bool CancelEdit(bool endEdit)
    {
        if (_currentCell == null) return true;
        CancelEditPrivate();
        if (_pendingNewRow != null) return CancelBoundRow();
        if (!IsCurrentCellInEditMode && _currentRowDirty && _currencyManager != null)
        {
            _currencyManager.CancelCurrentEdit();
            _currentRowDirty = false;
        }
        if (!IsCurrentCellInEditMode) return true;
        if (endEdit && EditMode != DataGridViewEditMode.EditOnEnter && _editingControl != null)
        {
            return EndEditCore(DataGridViewDataErrorContexts.Parsing | DataGridViewDataErrorContexts.InitialValueRestoration, ValidateCell.Never, keepFocus: true);
        }
        _ignoringEditingChanges = true;
        try
        {
            if (_editingControl is IDataGridViewEditingControl editing)
            {
                editing.EditingControlFormattedValue = _uneditedFormattedValue;
                editing.EditingControlValueChanged = false;
            }
            else if (_currentCell is IDataGridViewEditingCell editingCell)
            {
                editingCell.EditingCellFormattedValue = _uneditedFormattedValue;
                editingCell.EditingCellValueChanged = false;
            }
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            var error = new DataGridViewDataErrorEventArgs(ex, _currentCell.ColumnIndex, _currentCell.RowIndex, DataGridViewDataErrorContexts.InitialValueRestoration);
            OnDataErrorInternal(error);
            if (error.ThrowException) throw error.Exception!;
        }
        finally
        {
            _ignoringEditingChanges = false;
        }
        if (_editingControl is IDataGridViewEditingControl prepared) prepared.PrepareEditingControlForEdit(selectAll: true);
        else if (_currentCell is IDataGridViewEditingCell preparedCell) preparedCell.PrepareEditingCellForEdit(selectAll: true);
        Invalidate();
        return true;
    }

    private void CancelEditPrivate()
    {
        if (VirtualMode && _currentRowDirty && !_currentCellDirty)
        {
            // Escape on a row whose cells were committed: VirtualMode gives the row's edits back (WinForms' CancelRowEdit).
            _currentRowDirty = false;
            OnCancelRowEdit(new QuestionEventArgs(false));
        }
        if (!IsCurrentCellInEditMode) return;
        if (_editingControl is IDataGridViewEditingControl editing) editing.EditingControlValueChanged = false;
        else if (_currentCell is IDataGridViewEditingCell editingCell) editingCell.EditingCellValueChanged = false;
        IsCurrentCellDirtyInternal = false;
    }

    /// <summary>Reloads the current cell's value into the editing control, discarding what was typed.</summary>
    public bool RefreshEdit()
    {
        var cell = _currentCell;
        if (cell == null || !IsCurrentCellInEditMode) return true;
        var style = cell.InheritedStyle;
        if (_editingControl is IDataGridViewEditingControl editing)
        {
            if (!InitializeEditingControlValue(ref style, cell)) return false;
            if (editing.RepositionEditingControlOnValueChange) PositionEditingControl(setLocation: true, setSize: true, setFocus: false);
            editing.PrepareEditingControlForEdit(selectAll: true);
            editing.EditingControlValueChanged = false;
        }
        else
        {
            InitializeEditingCellValue(cell);
            ((IDataGridViewEditingCell)cell).PrepareEditingCellForEdit(selectAll: true);
        }
        IsCurrentCellDirtyInternal = false;
        Invalidate();
        return true;
    }

    /// <summary>
    /// The focus leaves the grid (or its editing control) for another control: the edit is committed with validation
    /// (CellValidating, CellValidated), then the row validates; a cancel keeps the focus here.
    /// </summary>
    protected override void OnValidating(CancelEventArgs e)
    {
        var cell = _currentCell;
        if (cell != null && cell.RowIndex >= 0)
        {
            if (!EndEditCore(DataGridViewDataErrorContexts.Parsing | DataGridViewDataErrorContexts.Commit | DataGridViewDataErrorContexts.LeaveControl,
                    ValidateCell.Always, keepFocus: false))
            {
                e.Cancel = true;
                return;
            }
            if (_currentCell != null)
            {
                var rowValidating = new DataGridViewCellCancelEventArgs(_currentCell.ColumnIndex, _currentCell.RowIndex);
                OnRowValidating(rowValidating);
                if (rowValidating.Cancel)
                {
                    e.Cancel = true;
                    return;
                }
                if (!FinishBoundRow(_currentCell.OwningRow, IsCurrentRowDirty))
                {
                    e.Cancel = true;
                    return;
                }
                OnRowValidated(new DataGridViewCellEventArgs(_currentCell.ColumnIndex, _currentCell.RowIndex));
            }
        }
        base.OnValidating(e);
    }

    /// <summary>DataError; WinForms shows a message box when nobody handles it - NetForms leaves it to the handler.</summary>
    private void OnDataErrorInternal(DataGridViewDataErrorEventArgs e) => OnDataError(e);

    internal void OnMouseWheelInternal(MouseEventArgs e) => OnMouseWheel(e);

    // --- sorting ---------------------------------------------------------------------------------------------------

    public virtual void Sort(DataGridViewColumn dataGridViewColumn, ListSortDirection direction)
    {
        ArgumentNullException.ThrowIfNull(dataGridViewColumn);
        if (dataGridViewColumn.DataGridView != this)
            throw new ArgumentException("The column does not belong to this grid.", nameof(dataGridViewColumn));
        if (direction is not (ListSortDirection.Ascending or ListSortDirection.Descending))
            throw new InvalidEnumArgumentException(nameof(direction), (int)direction, typeof(ListSortDirection));
        if (IsBound)
        {
            if (_boundList is not IBindingList { SupportsSorting: true } list || PropertyFor(dataGridViewColumn.Index) is not { } property)
                throw new InvalidOperationException("The data source does not support sorting by this column.");
            list.ApplySort(property, direction);
        }
        else
        {
            int index = dataGridViewColumn.Index;
            int sign = direction == ListSortDirection.Ascending ? 1 : -1;
            _rows.SortCore((i, j) =>
            {
                object? x = _rows.SharedRow(i).Cells[index].GetValueAt(i);
                object? y = _rows.SharedRow(j).Cells[index].GetValueAt(j);
                var e = new DataGridViewSortCompareEventArgs(dataGridViewColumn, x, y, i, j);
                OnSortCompare(e);
                if (e.Handled) return sign * e.SortResult;
                return sign * CompareValues(x, y);
            });
        }
        _sortedColumn = dataGridViewColumn;
        _sortOrder = direction == ListSortDirection.Ascending ? SortOrder.Ascending : SortOrder.Descending;
        dataGridViewColumn.HeaderCell.SortGlyphDirection = _sortOrder;
        foreach (DataGridViewColumn column in _columns)
        {
            if (column != dataGridViewColumn) column.HeaderCell.SortGlyphDirection = SortOrder.None;
        }
        OnSorted(EventArgs.Empty);
        InvalidateGridLayout();
    }

    public virtual void Sort(IComparer comparer)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        if (IsBound || VirtualMode) throw new InvalidOperationException("Custom sorting requires an unbound grid without virtual mode.");
        _rows.SortCore((i, j) => comparer.Compare(_rows[i], _rows[j]));
        InvalidateGridLayout();
    }

    private static int CompareValues(object? x, object? y)
    {
        if (x == null && y == null) return 0;
        if (x == null) return -1;
        if (y == null) return 1;
        if (x is IComparable comparable && x.GetType() == y.GetType()) return comparable.CompareTo(y);
        return string.Compare(x.ToString(), y.ToString(), StringComparison.CurrentCulture);
    }

    // --- input --------------------------------------------------------------------------------------------------------

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) switch
    {
        Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown => true,
        _ => base.IsInputKey(keyData),
    };

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _tipTimer?.Stop();
        _cellToolTip?.Hide(this);
        _pressedCell = null;
        _pressedColumnHeader = -1;
        _editOnClick = _pressedContent = false;
        if (CanFocus) Focus();

        var hit = HitTest(e.X, e.Y);
        if (e.Button == MouseButtons.Left && DividerAt(hit, e.Location, beginResize: true) is { } divider)
        {
            StartResize(divider, e);
            base.OnMouseDown(e);
            return;
        }
        _pressedCell = CellAt(hit);
        if (e.Button == MouseButtons.Left) switch (hit.Type)
        {
            case DataGridViewHitTestType.ColumnHeader:
                _pressedColumnHeader = hit.ColumnIndex;
                Invalidate();
                break;

            case DataGridViewHitTestType.RowHeader:
                if (SelectionMode is DataGridViewSelectionMode.RowHeaderSelect or DataGridViewSelectionMode.FullRowSelect)
                {
                    if (MultiSelect && (ModifierKeys & Keys.Shift) != 0) SelectRangeTo(-1, hit.RowIndex);
                    else if (MultiSelect && (ModifierKeys & Keys.Control) != 0)
                    {
                        SetRowSelected(hit.RowIndex, !IsRowSelected(hit.RowIndex));
                        _anchor = (FirstVisibleColumnIndex(), hit.RowIndex);
                    }
                    else
                    {
                        SelectOnlyCell(-1, hit.RowIndex);
                        _anchor = (FirstVisibleColumnIndex(), hit.RowIndex);
                    }
                    if (!SetCurrentCell(FirstVisibleColumnIndex(), hit.RowIndex)) break;
                }
                break;

            case DataGridViewHitTestType.Cell:
                {
                    var cell = _rows[hit.RowIndex].Cells[hit.ColumnIndex];
                    bool control = (ModifierKeys & Keys.Control) != 0;
                    bool shift = (ModifierKeys & Keys.Shift) != 0;
                    bool wasCurrent = ReferenceEquals(_currentCell, cell);
                    // The old cell's edit is committed and validated first; a cancelled validation keeps everything.
                    if (!SetCurrentCell(cell, throughMouseClick: true)) { _pressedCell = null; break; }

                    if (MultiSelect && shift) SelectRangeTo(hit.ColumnIndex, hit.RowIndex);
                    else if (MultiSelect && control)
                    {
                        SetCellSelected(hit.ColumnIndex, hit.RowIndex, !cell.Selected);
                        _anchor = (hit.ColumnIndex, hit.RowIndex);
                    }
                    else
                    {
                        SelectOnlyCell(hit.ColumnIndex, hit.RowIndex);
                        _anchor = (hit.ColumnIndex, hit.RowIndex);
                    }

                    _editOnClick = wasCurrent;
                    if (cell.DataGridView == this) _pressedContent = IsContentClick(cell, e.Location);
                    break;
                }
        }
        if (_pressedCell is { } pressed && pressed.DataGridView == this)
        {
            var args = MouseArgs(pressed, e);
            pressed.DispatchMouseDown(args);
            OnCellMouseDown(args);
        }
        base.OnMouseDown(e);
    }

    /// <summary>True when the click landed on the interactive part of the cell (a check box, a button, a link).</summary>
    private bool IsContentClick(DataGridViewCell cell, Point point)
    {
        var bounds = GetCellDisplayRectangle(cell.ColumnIndex, cell.RowIndex, false);
        return cell switch
        {
            DataGridViewCheckBoxCell or DataGridViewButtonCell or DataGridViewLinkCell =>
                cell.GetContentBounds(cell.RowIndex).Contains(point.X - bounds.X, point.Y - bounds.Y),
            _ => false,
        };
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool left = (e.Button & MouseButtons.Left) != 0;

        var hit = HitTest(e.X, e.Y);
        if (left && _resizingBand != null)
        {
            ResizeTo(e.Location);
            base.OnMouseMove(e);
            return;
        }
        var over = UpdateHoverCell(hit);
        var args = over == null ? null : MouseArgs(hit.ColumnIndex, hit.RowIndex, e);
        if (over?.DataGridView == this && args != null)
        {
            over.DispatchMouseMove(args);
            if (over is DataGridViewLinkCell && CellAt(hit.ColumnIndex, hit.RowIndex) is DataGridViewLinkCell current)
            {
                bool link = current.GetContentBounds(hit.RowIndex).Contains(args.Location);
                if (link != _hotLink) { _hotLink = link; Invalidate(); }
            }
            OnCellMouseMove(args);
        }
        UseMouseCursor(DividerAt(hit, e.Location) switch
        {
            DataGridViewColumn => Cursors.VSplit,
            DataGridViewRow => Cursors.HSplit,
            _ when _hotLink => Cursors.Hand,
            _ => null,
        });
        int hot = hit.Type == DataGridViewHitTestType.ColumnHeader ? hit.ColumnIndex : -1;
        if (hot != _hotColumnHeader)
        {
            _hotColumnHeader = hot;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (_resizingBand != null)
            {
                ResizeTo(e.Location);
                _resizingBand = null;
                base.OnMouseUp(e);
                return;
            }

            if (_pressedColumnHeader >= 0)
            {
                int pressed = _pressedColumnHeader;
                _pressedColumnHeader = -1;
                var hit = HitTest(e.X, e.Y);
                if (AllowUserToOrderColumns && hit.Type == DataGridViewHitTestType.ColumnHeader &&
                    hit.ColumnIndex != pressed && pressed < _columns.Count && _columns[pressed].Frozen == _columns[hit.ColumnIndex].Frozen)
                {
                    _columns[pressed].DisplayIndex = _columns[hit.ColumnIndex].DisplayIndex;
                }
                else if (hit.Type == DataGridViewHitTestType.ColumnHeader && hit.ColumnIndex == pressed && pressed < _columns.Count)
                {
                    var column = _columns[pressed];
                    if (column.SortMode == DataGridViewColumnSortMode.Automatic)
                    {
                        SortByColumn(column);
                    }
                    else if (SelectionMode is DataGridViewSelectionMode.ColumnHeaderSelect or DataGridViewSelectionMode.FullColumnSelect)
                    {
                        SelectOnlyCell(pressed, -1);
                    }
                }
                Invalidate();
            }
        }
        if (e.Button == MouseButtons.Right) ClickCell(e, e.Clicks >= 2);
        _pressedCell = null;
        if (CellAt(HitTest(e.X, e.Y)) is { } released)
        {
            var args = MouseArgs(released, e);
            released.DispatchMouseUp(args);
            OnCellMouseUp(args);
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        UpdateHoverCell(null);
        if (_resizingBand == null) UseMouseCursor(null);
        if (_hotColumnHeader != -1)
        {
            _hotColumnHeader = -1;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int notches = e.Delta / 120;
        if (notches == 0) notches = Math.Sign(e.Delta);
        if (_vVisible) ScrollTo(_scroll.X, _scroll.Y - notches * RowTemplate.Height * 3);
        base.OnMouseWheel(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && _currentCell is { } current) current.DispatchKeyDown(e, current.RowIndex);
        if (e.Handled) return;
        if (ProcessDataGridViewKey(e))
        {
            e.Handled = true;
            return;
        }
        // EditOnKeystroke: a key that the current cell takes as input starts the edit; the character that follows
        // goes to the editing control, which has the focus by then.
        var cell = _currentCell;
        if (cell != null && !IsCurrentCellInEditMode && !cell.ReadOnly
            && EditMode is DataGridViewEditMode.EditOnKeystroke or DataGridViewEditMode.EditOnKeystrokeOrF2
            && cell.KeyEntersEditMode(e))
        {
            if (BeginEditInternal(selectAll: true)) e.Handled = _editingControl != null;
        }
    }

    /// <summary>The Enter, Escape and Tab keys of the grid - and of its editing control, whose dialog keys come here.</summary>
    protected override bool ProcessDialogKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Enter:
                if (ProcessEnterKey(keyData)) return true;
                break;
            case Keys.Escape:
                if (ProcessEscapeKey(keyData)) return true;
                break;
            case Keys.Tab:
                if (!StandardTab && ProcessTabKey(keyData)) return true;
                break;
        }
        return base.ProcessDialogKey(keyData);
    }

    /// <summary>
    /// The keys typed into the editing control: the ones the grid navigates with (arrows, Home/End, Page Up/Down,
    /// Enter, Escape, Tab, F2, Delete, Space) go to the grid unless the control wants them (EditingControlWantsInputKey).
    /// </summary>
    protected override bool ProcessKeyPreview(ref Message m)
    {
        if (m.Msg == Message.WM_KEYDOWN && _editingControl is IDataGridViewEditingControl editing && _editingControl.ContainsFocus)
        {
            var e = new KeyEventArgs((Keys)(int)m.WParam | ModifierKeys);
            bool gridWantsInputKey = e.KeyCode is Keys.Delete or Keys.Down or Keys.End or Keys.Enter or Keys.Escape or Keys.F2 or Keys.F3
                or Keys.Home or Keys.Left or Keys.Next or Keys.Prior or Keys.Right or Keys.Space or Keys.Tab or Keys.Up;
            if (gridWantsInputKey && !editing.EditingControlWantsInputKey(e.KeyData, gridWantsInputKey) && ProcessDataGridViewKey(e))
            {
                return true;
            }
        }
        return base.ProcessKeyPreview(ref m);
    }

    /// <summary>The grid's keyboard: moving the current cell, F2, Space and Ctrl+A. True when the key was used.</summary>
    protected virtual bool ProcessDataGridViewKey(KeyEventArgs e)
    {
        EnsureLayout();
        return e.KeyCode switch
        {
            Keys.Up => ProcessUpKey(e.KeyData),
            Keys.Down => ProcessDownKey(e.KeyData),
            Keys.Left => ProcessLeftKey(e.KeyData),
            Keys.Right => ProcessRightKey(e.KeyData),
            Keys.Home => ProcessHomeKey(e.KeyData),
            Keys.End => ProcessEndKey(e.KeyData),
            Keys.PageUp => ProcessPriorKey(e.KeyData),
            Keys.PageDown => ProcessNextKey(e.KeyData),
            Keys.Enter => ProcessEnterKey(e.KeyData),
            Keys.Escape => ProcessEscapeKey(e.KeyData),
            Keys.Tab => !StandardTab && ProcessTabKey(e.KeyData),
            Keys.F2 => ProcessF2Key(e.KeyData),
            Keys.F3 => ProcessF3Key(e.KeyData),
            Keys.F10 => ProcessControlShiftF10Keys(e.KeyData),
            Keys.Space => ProcessSpaceKey(e.KeyData),
            Keys.C or Keys.Insert => ProcessInsertKey(e.KeyData),
            Keys.A => ProcessAKey(e.KeyData),
            Keys.Delete => ProcessDeleteKey(e.KeyData),
            Keys.D0 or Keys.NumPad0 => ProcessZeroKey(e.KeyData),
            _ => false,
        };
    }

    /// <summary>F2 starts editing with the caret at the end of the text.</summary>
    protected bool ProcessF2Key(Keys keyData)
    {
        if (_currentCell == null || IsCurrentCellInEditMode || (keyData & Keys.Modifiers) != 0) return false;
        if (EditMode is not (DataGridViewEditMode.EditOnF2 or DataGridViewEditMode.EditOnKeystrokeOrF2)) return false;
        BeginEditInternal(selectAll: false);
        return true;
    }

    /// <summary>Enter commits the edit and moves to the cell below (Ctrl+Enter commits and stays).</summary>
    protected bool ProcessEnterKey(Keys keyData)
    {
        if (_currentCell == null) return false;
        if (IsCurrentCellInEditMode
            && !EndEditCore(DataGridViewDataErrorContexts.Parsing | DataGridViewDataErrorContexts.Commit, ValidateCell.WhenChanged, keepFocus: true))
        {
            return true; // the value did not commit: the cell stays in edit mode
        }
        if ((keyData & Keys.Control) == 0 && _currentCell != null && _currentCell.RowIndex < _rows.Count - 1) MoveCurrentCell(Keys.Down, Keys.None);
        return true;
    }

    /// <summary>Escape gives up the edit: the old value comes back and edit mode ends.</summary>
    protected bool ProcessEscapeKey(Keys keyData)
    {
        if (!IsCurrentCellInEditMode && _pendingNewRow == null) return false;
        CancelEdit(endEdit: true);
        if (CanFocus && !Focused) Focus();
        return true;
    }

    /// <summary>Tab moves to the next cell (Shift+Tab to the previous), wrapping to the next row.</summary>
    protected bool ProcessTabKey(Keys keyData)
    {
        if (_columns.Count == 0 || _rows.Count == 0 || (keyData & Keys.Control) != 0) return false;
        const DataGridViewElementStates visible = DataGridViewElementStates.Visible;
        const DataGridViewElementStates none = DataGridViewElementStates.None;
        bool backwards = (keyData & Keys.Shift) != 0;
        var current = _currentCell?.OwningColumn;
        var column = current == null ? null : backwards
            ? _columns.GetPreviousColumn(current, visible, none)
            : _columns.GetNextColumn(current, visible, none);
        int row = CurrentCellAddress.Y;
        if (column == null)
        {
            row = backwards ? _rows.GetPreviousRow(row, visible) : _rows.GetNextRow(row, visible);
            column = backwards ? _columns.GetLastColumn(visible, none) : _columns.GetFirstColumn(visible);
        }
        if (row < 0 || column == null) return false;
        SelectAndMove(column.Index, row, Keys.None);
        return true;
    }

    private bool MoveCurrentCell(Keys key, Keys modifiers)
    {
        const DataGridViewElementStates visible = DataGridViewElementStates.Visible;
        const DataGridViewElementStates none = DataGridViewElementStates.None;
        var column = _currentCell?.OwningColumn ?? _columns.GetFirstColumn(visible);
        int row = _currentCell?.RowIndex ?? _rows.GetFirstRow(visible);
        if (column == null || row < 0) return false;
        bool ctrl = (modifiers & Keys.Control) != 0;
        switch (key)
        {
            case Keys.Up: row = ctrl ? _rows.GetFirstRow(visible) : _rows.GetPreviousRow(row, visible); break;
            case Keys.Down: row = ctrl ? _rows.GetLastRow(visible) : _rows.GetNextRow(row, visible); break;
            case Keys.Left: column = ctrl ? _columns.GetFirstColumn(visible) : _columns.GetPreviousColumn(column, visible, none); break;
            case Keys.Right: column = ctrl ? _columns.GetLastColumn(visible, none) : _columns.GetNextColumn(column, visible, none); break;
            case Keys.Home: column = _columns.GetFirstColumn(visible); if (ctrl) row = _rows.GetFirstRow(visible); break;
            case Keys.End: column = _columns.GetLastColumn(visible, none); if (ctrl) row = _rows.GetLastRow(visible); break;
            case Keys.PageUp:
            case Keys.PageDown:
                int count = Math.Max(1, DisplayedRowCount(false) - _frozenRowCount);
                for (int i = 0; i < count; i++)
                {
                    int next = key == Keys.PageUp ? _rows.GetPreviousRow(row, visible) : _rows.GetNextRow(row, visible);
                    if (next < 0) break;
                    row = next;
                }
                break;
        }
        if (column != null && row >= 0) SelectAndMove(column.Index, row, modifiers);
        return true;
    }

    private void SelectAndMove(int column, int row, Keys modifiers)
    {
        if (!SetCurrentCell(column, row)) return;
        if (MultiSelect && (modifiers & Keys.Shift) != 0) SelectRangeTo(column, row);
        else
        {
            SelectOnlyCell(column, row);
            _anchor = (column, row);
        }
    }

    private void DeleteSelectedRows()
    {
        var rows = new List<DataGridViewRow>(SelectedRows);
        foreach (var row in rows)
        {
            if (row.IsNewRow || row.Index < 0) continue;
            var e = new DataGridViewRowCancelEventArgs(row);
            OnUserDeletingRow(e);
            if (e.Cancel) continue;
            _rows.Remove(row);
            OnUserDeletedRow(new DataGridViewRowEventArgs(row));
        }
    }

    // --- painting ---------------------------------------------------------------------------------------------------------

    internal TextFormatFlags TranslateAlignment(DataGridViewCellStyle style)
    {
        var alignment = style.Alignment == DataGridViewContentAlignment.NotSet
            ? DataGridViewContentAlignment.MiddleLeft
            : style.Alignment;
        var flags = alignment switch
        {
            DataGridViewContentAlignment.TopCenter or DataGridViewContentAlignment.MiddleCenter or DataGridViewContentAlignment.BottomCenter => TextFormatFlags.HorizontalCenter,
            DataGridViewContentAlignment.TopRight or DataGridViewContentAlignment.MiddleRight or DataGridViewContentAlignment.BottomRight => TextFormatFlags.Right,
            _ => TextFormatFlags.Left,
        };
        flags |= alignment switch
        {
            DataGridViewContentAlignment.MiddleLeft or DataGridViewContentAlignment.MiddleCenter or DataGridViewContentAlignment.MiddleRight => TextFormatFlags.VerticalCenter,
            DataGridViewContentAlignment.BottomLeft or DataGridViewContentAlignment.BottomCenter or DataGridViewContentAlignment.BottomRight => TextFormatFlags.Bottom,
            _ => TextFormatFlags.Top,
        };
        if (RightToLeft == RightToLeft.Yes)
        {
            flags |= TextFormatFlags.RightToLeft;
            if ((flags & TextFormatFlags.HorizontalCenter) == 0) flags ^= TextFormatFlags.Right;
        }
        return flags;
    }

    protected override void OnPaintBackground(PaintEventArgs pevent) =>
        PaintBackground(pevent.Graphics, pevent.ClipRectangle, ClientRectangle);

    protected virtual void PaintBackground(Graphics graphics, Rectangle clipBounds, Rectangle gridBounds)
    {
        using var brush = new SolidBrush(BackgroundColor);
        graphics.FillRectangle(brush, Rectangle.Intersect(clipBounds, gridBounds));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        EnsureLayout();
        var g = e.Graphics;
        if (ColumnHeadersVisible) PaintColumnHeaders(g, e.ClipRectangle);
        PaintRows(g, e.ClipRectangle);

        if (BorderStyle != BorderStyle.None)
        {
            using var pen = new Pen(BorderStyle == BorderStyle.Fixed3D ? Theme.WindowBorder : Theme.ButtonBorder);
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
        base.OnPaint(e);
    }

    private void PaintColumnHeaders(Graphics graphics, Rectangle clip)
    {
        const Parts headers = Parts.All & ~Parts.Focus;
        if (RowHeadersVisible)
        {
            var corner = GetCellDisplayRectangle(-1, -1, false);
            if (clip.IntersectsWith(corner))
                PaintHeaderCell(graphics, Rectangle.Intersect(clip, corner), TopLeftHeaderCell, corner,
                    DataGridViewElementStates.None, AdjustedTopLeftHeaderBorderStyle, headers);
        }

        var cells = CellsRectangle;
        var strip = new Rectangle(cells.Left, ViewportRectangle.Top, cells.Width, ColumnHeadersHeight);
        clip.Intersect(strip);
        if (clip.Width <= 0 || clip.Height <= 0) return;
        bool first = true;
        foreach (var column in DisplayedColumns())
        {
            var bounds = GetCellDisplayRectangle(column.Index, -1, false);
            if (bounds.IntersectsWith(clip))
            {
                var border = AdjustColumnHeaderBorderStyle(AdvancedColumnHeadersBorderStyle, new(), first,
                    column == _visibleColumns[^1]);
                PaintHeaderCell(graphics, clip, column.HeaderCell, bounds, PaintState(column), border, headers);
            }
            first = false;
        }
    }

    private static DataGridViewElementStates PaintState(DataGridViewBand band)
    {
        var state = band.State | DataGridViewElementStates.Displayed;
        if (band.Selected) state |= DataGridViewElementStates.Selected;
        if (band.ReadOnly) state |= DataGridViewElementStates.ReadOnly;
        return state;
    }

    private void PaintRows(Graphics graphics, Rectangle clip)
    {
        var viewport = ViewportRectangle;
        var save = graphics.Save();
        try
        {
            graphics.IntersectClip(Rectangle.FromLTRB(viewport.Left, CellsRectangle.Top, viewport.Right, viewport.Bottom));
            bool first = true;
            foreach (int index in DisplayedRows())
            {
                var bounds = GetRowDisplayRectangle(index, false);
                if (clip.IntersectsWith(bounds))
                {
                    var row = _rows.SharedRow(index);
                    var state = _rows.GetRowState(index) | DataGridViewElementStates.Displayed;
                    if (row.ReadOnlyCore) state |= DataGridViewElementStates.ReadOnly;
                    row.Paint(graphics, clip, bounds, index, state, first, index == _visibleRows[^1]);
                }
                first = false;
            }
        }
        finally { graphics.Restore(save); }
    }

    internal void PaintRowCells(Graphics graphics, Rectangle clip, DataGridViewRow row, Rectangle rowBounds,
        int rowIndex, bool isFirstDisplayedRow, Parts paintParts)
    {
        bool first = true;
        foreach (var column in DisplayedColumns())
        {
            var columnBounds = GetColumnDisplayRectangle(column.Index, false);
            var bounds = new Rectangle(columnBounds.Left, rowBounds.Top, columnBounds.Width, rowBounds.Height);
            if (bounds.IntersectsWith(clip))
            {
                var cell = row.Cells[column.Index];
                var style = cell.GetInheritedStyle(null, rowIndex, true);
                object? value = ValueOf(cell, rowIndex);
                object? formatted = FormattedValueOf(cell, value, rowIndex, ref style, DataGridViewDataErrorContexts.Display);
                if (cell is IDataGridViewEditingCell editing && _editingCellInEditMode && ReferenceEquals(cell, _currentCell))
                    formatted = editing.GetEditingCellFormattedValue(DataGridViewDataErrorContexts.Display);
                var border = cell.AdjustCellBorderStyle(AdvancedCellBorderStyle, new(), !RowHeadersVisible,
                    !ColumnHeadersVisible, first, isFirstDisplayedRow);
                var state = cell.GetInheritedState(rowIndex) | DataGridViewElementStates.Displayed;
                if (ReadOnly) state |= DataGridViewElementStates.ReadOnly;
                PaintCell(new DataGridViewCellPaintingEventArgs(this, graphics, clip, bounds, rowIndex, column.Index,
                    state, value, formatted, cell.GetErrorText(rowIndex), style, border, paintParts));
            }
            first = false;
        }
    }

    internal void PaintHeaderCell(Graphics graphics, Rectangle clip, DataGridViewHeaderCell header,
        Rectangle bounds, DataGridViewElementStates state, DataGridViewAdvancedBorderStyle border, Parts parts, int rowIndex = -1)
    {
        var value = header.Value;
        var error = header.OwningRow?.GetErrorText(rowIndex) ?? header.ErrorText;
        PaintCell(new DataGridViewCellPaintingEventArgs(this, graphics, clip, bounds, rowIndex, header.ColumnIndex,
            state, value, value?.ToString(), error, header.GetInheritedStyle(null, rowIndex, true), border, parts));
    }

    private void PaintCell(DataGridViewCellPaintingEventArgs e)
    {
        OnCellPainting(e);
        if (!e.Handled) PaintCellParts(e, e.ClipBounds, e.PaintParts);
    }

    internal void PaintCellParts(DataGridViewCellPaintingEventArgs e, Rectangle clipBounds, Parts parts)
    {
        if (CellAt(e.ColumnIndex, e.RowIndex) is not { } cell)
            throw new InvalidOperationException("The cell is no longer in the grid.");
        var graphics = e.Graphics;
        var save = graphics.Save();
        try
        {
            graphics.IntersectClip(Rectangle.Intersect(clipBounds, e.CellBounds));
            cell.PaintCell(graphics, clipBounds, e.CellBounds, e.RowIndex, e.State, e.Value, e.FormattedValue,
                e.ErrorText, e.CellStyle, e.AdvancedBorderStyle, parts);
            if ((parts & Parts.Focus) != 0 && _currentCell == cell && Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(e.CellBounds, -1, -1));
        }
        finally { graphics.Restore(save); }
    }

    internal void PaintHeaderContents(Graphics g, DataGridViewHeaderCell header, int r, Rectangle bounds, DataGridViewElementStates state,
        object? formattedValue, string? errorText, DataGridViewCellStyle style, Parts parts)
    {
        bool selected = (state & DataGridViewElementStates.Selected) != 0;
        if ((parts & Parts.Background) != 0)
        {
            int c = header.ColumnIndex;
            var back = c >= 0 && c == _pressedColumnHeader ? Theme.StripItemPressed
                : c >= 0 && c == _hotColumnHeader ? Theme.StripItemHot
                : selected && (parts & Parts.SelectionBackground) != 0 ? style.SelectionBackColor
                : style.BackColor;
            using var brush = new SolidBrush(back);
            g.FillRectangle(brush, bounds);
        }

        if (r >= 0 && ShowRowErrors && !string.IsNullOrEmpty(errorText) && (parts & Parts.ErrorIcon) != 0)
            PaintErrorGlyph(g, new Point(bounds.Right - 10, bounds.Top + bounds.Height / 2));
        if ((parts & Parts.ContentForeground) == 0) return;

        var title = formattedValue?.ToString();
        var fore = selected ? style.SelectionForeColor : style.ForeColor;
        if (fore.IsEmpty) fore = ForeColor;
        if (r == -1)
        {
            var order = (header as DataGridViewColumnHeaderCell)?.SortGlyphDirection ?? SortOrder.None;
            var text = new Rectangle(bounds.X + 4, bounds.Y,
                Math.Max(0, bounds.Width - 8 - (order != SortOrder.None ? 12 : 0)), bounds.Height);
            var wrap = style.WrapMode == DataGridViewTriState.True && title?.Contains(' ') == true;
            TextRenderer.DrawText(g, title, style.Font ?? Font, text, fore,
                TranslateAlignment(style) | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis
                | (wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine));
            if (order != SortOrder.None)
                PaintSortGlyph(g, new Rectangle(bounds.Right - 14, bounds.Y, 10, bounds.Height), order);
            return;
        }

        var middle = new Point(bounds.Left + 10, bounds.Top + bounds.Height / 2);
        bool current = _currentCell != null && _currentCell.RowIndex == r;
        bool editing = current && ShowEditingIcon && (_currentCellDirty || _currentRowDirty);
        if (editing) PaintPencilGlyph(g, middle);
        else if (current)
        {
            using var arrow = new SolidBrush(fore);
            g.FillPolygon(arrow, new[]
            {
                new Point(middle.X - 3, middle.Y - 4), new Point(middle.X + 3, middle.Y), new Point(middle.X - 3, middle.Y + 4),
            });
        }
        if (r == NewRowIndex && !editing) PaintStarGlyph(g, current ? new Point(middle.X + 9, middle.Y) : middle);
        if (!string.IsNullOrEmpty(title))
            TextRenderer.DrawText(g, title, style.Font ?? Font,
                new Rectangle(bounds.X + 18, bounds.Y, Math.Max(0, bounds.Width - 20), bounds.Height), fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    private void PaintSortGlyph(Graphics g, Rectangle bounds, SortOrder order)
    {
        var middle = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        using var brush = new SolidBrush(ForeColor);
        var points = order == SortOrder.Ascending
            ? new[] { new Point(middle.X - 4, middle.Y + 2), new Point(middle.X + 4, middle.Y + 2), new Point(middle.X, middle.Y - 3) }
            : new[] { new Point(middle.X - 4, middle.Y - 2), new Point(middle.X + 4, middle.Y - 2), new Point(middle.X, middle.Y + 3) };
        g.FillPolygon(brush, points);
    }

    private void PaintPencilGlyph(Graphics g, Point middle)
    {
        using var pen = new Pen(ForeColor);
        g.DrawLine(pen, middle.X - 4, middle.Y + 4, middle.X + 3, middle.Y - 3);
        g.DrawLine(pen, middle.X - 3, middle.Y + 5, middle.X + 4, middle.Y - 2);
        g.DrawLine(pen, middle.X + 3, middle.Y - 3, middle.X + 4, middle.Y - 2);
        g.DrawLine(pen, middle.X - 5, middle.Y + 5, middle.X - 4, middle.Y + 4);
    }

    private void PaintStarGlyph(Graphics g, Point middle)
    {
        using var pen = new Pen(ForeColor);
        g.DrawLine(pen, middle.X, middle.Y - 4, middle.X, middle.Y + 4);
        g.DrawLine(pen, middle.X - 3, middle.Y - 2, middle.X + 3, middle.Y + 2);
        g.DrawLine(pen, middle.X - 3, middle.Y + 2, middle.X + 3, middle.Y - 2);
    }

    /// <summary>The red error mark WinForms shows for a row with ErrorText.</summary>
    internal static void PaintErrorGlyph(Graphics g, Point middle)
    {
        using var brush = new SolidBrush(Color.FromArgb(0xD1, 0x34, 0x38));
        g.FillEllipse(brush, middle.X - 6, middle.Y - 6, 12, 12);
        using var pen = new Pen(Color.White, 2);
        g.DrawLine(pen, middle.X, middle.Y - 3, middle.X, middle.Y + 1);
        g.DrawLine(pen, middle.X, middle.Y + 3, middle.X, middle.Y + 4);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DetachDataSource();
            _cellToolTip?.Dispose();
            _tipTimer?.Dispose();
            _measurementGraphics?.Dispose();
            _measurementBitmap?.Dispose();
            // The editing controls live outside Controls between edits (WinForms keeps the last one for reuse).
            _latestEditingControl?.Dispose();
            _latestEditingControl = null;
            _editingControl?.Dispose();
            _editingControl = null;
            _editingPanel?.Dispose();
            _editingPanel = null;
        }
        base.Dispose(disposing);
    }

    public override string ToString() => base.ToString() + ", Rows.Count: " + _rows.Count;

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Appearance")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color BackColor { get => base.BackColor; set => base.BackColor = value; }

    [Category("Appearance")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override Font Font { get => base.Font; set => base.Font = value; }

    [Category("Appearance")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color ForeColor { get => base.ForeColor; set => base.ForeColor = value; }

    [Category("Layout")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Padding Padding { get => base.Padding; set => base.Padding = value; }

    [Category("Appearance")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override string Text { get => base.Text; set => base.Text = value; }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? BackColorChanged
    {
        add => base.BackColorChanged += value;
        remove => base.BackColorChanged -= value;
    }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? FontChanged
    {
        add => base.FontChanged += value;
        remove => base.FontChanged -= value;
    }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? ForeColorChanged
    {
        add => base.ForeColorChanged += value;
        remove => base.ForeColorChanged -= value;
    }

    [Category("Layout")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? PaddingChanged
    {
        add => base.PaddingChanged += value;
        remove => base.PaddingChanged -= value;
    }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? TextChanged
    {
        add => base.TextChanged += value;
        remove => base.TextChanged -= value;
    }

    // WinForms implements these explicitly; the designer writes ((ISupportInitialize)x).BeginInit().
    void ISupportInitialize.BeginInit() { }

    void ISupportInitialize.EndInit() { }
}
