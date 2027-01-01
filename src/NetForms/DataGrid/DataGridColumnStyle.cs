using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;

namespace System.Windows.Forms;

public abstract class DataGridColumnStyle : Component, IDataGridColumnStyleEditingNotificationService
{
    private DataGrid? _grid;
    private DataGridTableStyle? _table;
    private AccessibleObject? _accessibility;
    private int _updates;
    private int? _width;
    private PropertyDescriptor? _descriptor;

    public DataGridColumnStyle() { }
    public DataGridColumnStyle(PropertyDescriptor? prop)
    {
        _descriptor = prop;
        if (prop == null) return;
        MappingName = prop.Name;
        HeaderText = prop.DisplayName;
        ReadOnly = prop.IsReadOnly;
    }

    [DefaultValue(HorizontalAlignment.Left)]
    [Localizable(true)]
    public virtual HorizontalAlignment Alignment
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(HorizontalAlignment));
            if (field == value) return;
            field = value;
            AlignmentChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    [Browsable(false)]
    public AccessibleObject HeaderAccessibleObject => _accessibility ??= CreateHeaderAccessibleObject();

    [Browsable(false)]
    [DefaultValue(null)]
    public virtual PropertyDescriptor? PropertyDescriptor
    {
        get => _descriptor;
        set
        {
            if (_descriptor == value) return;
            _descriptor = value;
            PropertyDescriptorChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    [Browsable(false)]
    public virtual DataGridTableStyle? DataGridTableStyle => _table;

    internal Font GridFont => _grid?.Font ?? Control.DefaultFont;
    protected int FontHeight => GridFont.Height;
    internal DataGrid? OwnerGrid => _grid;

    [Localizable(true)]
    [AllowNull]
    public virtual string HeaderText
    {
        get;
        set
        {
            value ??= string.Empty;
            if (field == value) return;
            field = value;
            HeaderTextChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    } = string.Empty;

    public void ResetHeaderText() => HeaderText = string.Empty;
    private bool ShouldSerializeHeaderText() => HeaderText.Length > 0;

    [DefaultValue("")]
    [Localizable(true)]
    [AllowNull]
    public string MappingName
    {
        get;
        set
        {
            value ??= string.Empty;
            if (field == value) return;
            _table?.GridColumnStyles.CheckName(this, value);
            field = value;
            _table?.ColumnsChanged();
            MappingNameChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    } = string.Empty;

    [Localizable(true)]
    [AllowNull]
    public virtual string NullText
    {
        get;
        set
        {
            value ??= string.Empty;
            if (field == value) return;
            field = value;
            NullTextChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    } = "(null)";
    private bool ShouldSerializeNullText() => NullText != "(null)";

    [DefaultValue(false)]
    public virtual bool ReadOnly
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            ReadOnlyChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    [DefaultValue(100)]
    [Localizable(true)]
    public virtual int Width
    {
        get => _width ?? 100;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (_width == value) return;
            _width = value;
            WidthChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    internal int WidthOrDefault(int fallback) => _width.HasValue ? Width : fallback;
    public event EventHandler? AlignmentChanged;
    [Browsable(false)]
    public event EventHandler? PropertyDescriptorChanged;
    public event EventHandler? FontChanged;
    public event EventHandler? HeaderTextChanged;
    public event EventHandler? MappingNameChanged;
    public event EventHandler? NullTextChanged;
    public event EventHandler? ReadOnlyChanged;
    public event EventHandler? WidthChanged;

    internal void Attach(DataGridTableStyle? table)
    {
        _table = table;
        Connect(table?.DataGrid);
    }

    internal void Connect(DataGrid? grid)
    {
        if (_grid == grid) return;
        if (_grid != null)
        {
            _grid.ColumnDisconnecting(this);
            _grid.FontChanged -= GridFontChanged;
            ReleaseHostedControl();
        }
        _grid = grid;
        if (grid != null)
        {
            grid.FontChanged += GridFontChanged;
            SetDataGrid(grid);
        }
    }

    private void GridFontChanged(object? sender, EventArgs e)
    {
        FontChanged?.Invoke(this, e);
        Invalidate();
    }

    protected virtual void SetDataGrid(DataGrid value) => SetDataGridInColumn(value);
    protected virtual void SetDataGridInColumn(DataGrid value) { }
    protected virtual AccessibleObject CreateHeaderAccessibleObject() => new DataGridColumnHeaderAccessibleObject(this);

    protected class CompModSwitches
    {
        public static Diagnostics.TraceSwitch DGEditColumnEditing { get; } =
            new("DGEditColumnEditing", "Trace editing in DataGrid columns.");
    }

    protected class DataGridColumnHeaderAccessibleObject : AccessibleObject
    {
        public DataGridColumnHeaderAccessibleObject() { }
        public DataGridColumnHeaderAccessibleObject(DataGridColumnStyle owner) => Owner = owner;
        protected DataGridColumnStyle? Owner { get; }
        public override AccessibleRole Role => AccessibleRole.ColumnHeader;
        public override string? Name
        {
            get => Owner?.HeaderText ?? base.Name;
            set { if (Owner != null) Owner.HeaderText = value; else base.Name = value; }
        }
        public override AccessibleObject? Parent => Owner?.OwnerGrid?.AccessibilityObject;
        public override Rectangle Bounds => Owner?.OwnerGrid?.HeaderScreenBounds(Owner) ?? Rectangle.Empty;
        public override void DoDefaultAction() => Owner?.OwnerGrid?.SortBy(Owner);
    }

    protected void BeginUpdate() => _updates++;
    protected void EndUpdate()
    {
        if (_updates > 0 && --_updates == 0) Invalidate();
    }

    protected virtual void Invalidate()
    {
        if (_updates == 0) _grid?.RefreshGridStyle();
    }

    protected void CheckValidDataSource(CurrencyManager value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (PropertyDescriptor == null)
            throw new InvalidOperationException($"Column '{MappingName}' is not bound to a property.");
    }

    protected internal virtual object? GetColumnValueAtRow(CurrencyManager source, int rowNum)
    {
        CheckValidDataSource(source);
        return PropertyDescriptor!.GetValue(source.List[rowNum]);
    }

    protected internal virtual void SetColumnValueAtRow(CurrencyManager source, int rowNum, object? value)
    {
        CheckValidDataSource(source);
        var item = source.List[rowNum];
        if (item is IEditableObject editable) editable.BeginEdit();
        if (CompModSwitches.DGEditColumnEditing.TraceInfo)
            Diagnostics.Trace.WriteLine($"DataGrid editing {MappingName} at row {rowNum}.", "DGEditColumnEditing");
        PropertyDescriptor!.SetValue(item, value);
    }

    protected internal abstract Size GetPreferredSize(Graphics g, object? value);
    protected internal abstract int GetMinimumHeight();
    protected internal abstract int GetPreferredHeight(Graphics g, object? value);
    protected internal abstract void Abort(int rowNum);
    protected internal abstract bool Commit(CurrencyManager dataSource, int rowNum);
    protected internal virtual void Edit(CurrencyManager source, int rowNum, Rectangle bounds, bool readOnly) =>
        Edit(source, rowNum, bounds, readOnly, null);
    protected internal virtual void Edit(CurrencyManager source, int rowNum, Rectangle bounds, bool readOnly, string? displayText) =>
        Edit(source, rowNum, bounds, readOnly, displayText, true);
    protected internal abstract void Edit(CurrencyManager source, int rowNum, Rectangle bounds, bool readOnly,
        string? displayText, bool cellIsVisible);
    protected internal virtual void EnterNullValue() { }
    protected internal virtual void ConcedeFocus() { }
    protected internal virtual void ReleaseHostedControl() { }
    protected internal virtual void UpdateUI(CurrencyManager source, int rowNum, string? displayText) { }
    protected internal virtual void ColumnStartedEditing(Control editingControl) => _grid?.NotifyEditing(editingControl);
    void IDataGridColumnStyleEditingNotificationService.ColumnStartedEditing(Control editingControl) =>
        ColumnStartedEditing(editingControl);

    protected internal abstract void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum, bool alignToRight);
    protected internal abstract void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum);
    protected internal virtual void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum,
        Brush backBrush, Brush foreBrush, bool alignToRight)
    {
        g.FillRectangle(backBrush, bounds);
        Paint(g, bounds, source, rowNum, alignToRight);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _table?.GridColumnStyles.Remove(this);
        base.Dispose(disposing);
    }
}
