using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class DataGridTableStyle
{
    [DefaultValue(true)]
    public bool AllowSorting
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnAllowSortingChanged(EventArgs.Empty);
        }
    } = true;

    public Color AlternatingBackColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnAlternatingBackColorChanged(EventArgs.Empty);
        }
    } = SystemColors.Window;

    public Color BackColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnBackColorChanged(EventArgs.Empty);
        }
    } = SystemColors.Window;

    public Color ForeColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnForeColorChanged(EventArgs.Empty);
        }
    } = SystemColors.WindowText;

    public Color GridLineColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnGridLineColorChanged(EventArgs.Empty);
        }
    } = SystemColors.Control;

    [DefaultValue(DataGridLineStyle.Solid)]
    [Browsable(false)]
    public DataGridLineStyle GridLineStyle
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridLineStyle));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnGridLineStyleChanged(EventArgs.Empty);
        }
    } = DataGridLineStyle.Solid;

    public Color HeaderBackColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnHeaderBackColorChanged(EventArgs.Empty);
        }
    } = SystemColors.Control;

    [Localizable(true)]
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public Font HeaderFont
    {
        get => _headerFont ?? DataGrid?.Font ?? Control.DefaultFont;
        set
        {
            if (_headerFont == value) return;
            _headerFont = value;
            DataGrid?.RefreshGridStyle();
            OnHeaderFontChanged(EventArgs.Empty);
        }
    }

    private Font? _headerFont;

    public Color HeaderForeColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnHeaderForeColorChanged(EventArgs.Empty);
        }
    } = SystemColors.ControlText;

    public Color LinkColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnLinkColorChanged(EventArgs.Empty);
        }
    } = SystemColors.HotTrack;

    [Browsable(false)]
    public Color LinkHoverColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnLinkHoverColorChanged(EventArgs.Empty);
        }
    } = SystemColors.HotTrack;

    [TypeConverter(typeof(DataGridPreferredColumnWidthTypeConverter))]
    [DefaultValue(75)]
    [Localizable(true)]
    public int PreferredColumnWidth
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnPreferredColumnWidthChanged(EventArgs.Empty);
        }
    } = 75;

    [Localizable(true)]
    public int PreferredRowHeight
    {
        get => _preferredRowHeight ?? (DataGrid?.Font ?? Control.DefaultFont).Height + 3;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (_preferredRowHeight == value) return;
            _preferredRowHeight = value;
            DataGrid?.RefreshGridStyle();
            OnPreferredRowHeightChanged(EventArgs.Empty);
        }
    }

    private int? _preferredRowHeight;

    [DefaultValue(true)]
    public bool ColumnHeadersVisible
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnColumnHeadersVisibleChanged(EventArgs.Empty);
        }
    } = true;

    [DefaultValue(true)]
    public bool RowHeadersVisible
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnRowHeadersVisibleChanged(EventArgs.Empty);
        }
    } = true;

    [DefaultValue(35)]
    [Localizable(true)]
    public int RowHeaderWidth
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnRowHeaderWidthChanged(EventArgs.Empty);
        }
    } = 35;

    public Color SelectionBackColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnSelectionBackColorChanged(EventArgs.Empty);
        }
    } = SystemColors.ActiveCaption;

    [Description("The foreground color of selected cells.")]
    public Color SelectionForeColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnSelectionForeColorChanged(EventArgs.Empty);
        }
    } = SystemColors.ActiveCaptionText;

    [DefaultValue("")]
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public string MappingName
    {
        get;
        set
        {
            value ??= string.Empty;
            if (field == value) return;
            DataGrid?.TableStyles.CheckName(this, value);
            field = value;
            DataGrid?.StylesChanged();
            OnMappingNameChanged(EventArgs.Empty);
        }
    } = string.Empty;

    [DefaultValue(false)]
    public virtual bool ReadOnly
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            DataGrid?.RefreshGridStyle();
            OnReadOnlyChanged(EventArgs.Empty);
        }
    }

    public void ResetAlternatingBackColor() => AlternatingBackColor = SystemColors.Window;
    protected virtual bool ShouldSerializeAlternatingBackColor() => AlternatingBackColor != SystemColors.Window;
    protected bool ShouldSerializeBackColor() => BackColor != SystemColors.Window;
    protected bool ShouldSerializeForeColor() => ForeColor != SystemColors.WindowText;
    public void ResetBackColor() => BackColor = SystemColors.Window;
    public void ResetForeColor() => ForeColor = SystemColors.WindowText;
    protected virtual bool ShouldSerializeGridLineColor() => GridLineColor != SystemColors.Control;
    public void ResetGridLineColor() => GridLineColor = SystemColors.Control;
    protected virtual bool ShouldSerializeHeaderBackColor() => HeaderBackColor != SystemColors.Control;
    public void ResetHeaderBackColor() => HeaderBackColor = SystemColors.Control;
    public void ResetHeaderFont() => HeaderFont = null;
    protected virtual bool ShouldSerializeHeaderForeColor() => HeaderForeColor != SystemColors.ControlText;
    public void ResetHeaderForeColor() => HeaderForeColor = SystemColors.ControlText;
    protected virtual bool ShouldSerializeLinkColor() => LinkColor != SystemColors.HotTrack;
    public void ResetLinkColor() => LinkColor = SystemColors.HotTrack;
    protected virtual bool ShouldSerializeLinkHoverColor() => LinkHoverColor != SystemColors.HotTrack;
    public void ResetLinkHoverColor() => LinkHoverColor = SystemColors.HotTrack;
    protected bool ShouldSerializePreferredRowHeight() => _preferredRowHeight.HasValue;
    protected bool ShouldSerializeSelectionBackColor() => SelectionBackColor != SystemColors.ActiveCaption;
    public void ResetSelectionBackColor() => SelectionBackColor = SystemColors.ActiveCaption;
    protected virtual bool ShouldSerializeSelectionForeColor() => SelectionForeColor != SystemColors.ActiveCaptionText;
    public void ResetSelectionForeColor() => SelectionForeColor = SystemColors.ActiveCaptionText;

    public event EventHandler? AllowSortingChanged;
    public event EventHandler? AlternatingBackColorChanged;
    public event EventHandler? BackColorChanged;
    public event EventHandler? ForeColorChanged;
    public event EventHandler? GridLineColorChanged;
    public event EventHandler? GridLineStyleChanged;
    public event EventHandler? HeaderBackColorChanged;
    public event EventHandler? HeaderFontChanged;
    public event EventHandler? HeaderForeColorChanged;
    public event EventHandler? LinkColorChanged;
    public event EventHandler? LinkHoverColorChanged;
    public event EventHandler? PreferredColumnWidthChanged;
    public event EventHandler? PreferredRowHeightChanged;
    public event EventHandler? ColumnHeadersVisibleChanged;
    public event EventHandler? RowHeadersVisibleChanged;
    public event EventHandler? RowHeaderWidthChanged;
    public event EventHandler? SelectionBackColorChanged;
    public event EventHandler? SelectionForeColorChanged;
    public event EventHandler? MappingNameChanged;
    public event EventHandler? ReadOnlyChanged;

    protected virtual void OnReadOnlyChanged(EventArgs e) => ReadOnlyChanged?.Invoke(this, e);
    protected virtual void OnMappingNameChanged(EventArgs e) => MappingNameChanged?.Invoke(this, e);
    protected virtual void OnAlternatingBackColorChanged(EventArgs e) => AlternatingBackColorChanged?.Invoke(this, e);
    protected virtual void OnForeColorChanged(EventArgs e) => ForeColorChanged?.Invoke(this, e);
    protected virtual void OnBackColorChanged(EventArgs e) => BackColorChanged?.Invoke(this, e);
    protected virtual void OnAllowSortingChanged(EventArgs e) => AllowSortingChanged?.Invoke(this, e);
    protected virtual void OnGridLineColorChanged(EventArgs e) => GridLineColorChanged?.Invoke(this, e);
    protected virtual void OnGridLineStyleChanged(EventArgs e) => GridLineStyleChanged?.Invoke(this, e);
    protected virtual void OnHeaderBackColorChanged(EventArgs e) => HeaderBackColorChanged?.Invoke(this, e);
    protected virtual void OnHeaderFontChanged(EventArgs e) => HeaderFontChanged?.Invoke(this, e);
    protected virtual void OnHeaderForeColorChanged(EventArgs e) => HeaderForeColorChanged?.Invoke(this, e);
    protected virtual void OnLinkColorChanged(EventArgs e) => LinkColorChanged?.Invoke(this, e);
    protected virtual void OnLinkHoverColorChanged(EventArgs e) => LinkHoverColorChanged?.Invoke(this, e);
    protected virtual void OnPreferredRowHeightChanged(EventArgs e) => PreferredRowHeightChanged?.Invoke(this, e);
    protected virtual void OnPreferredColumnWidthChanged(EventArgs e) => PreferredColumnWidthChanged?.Invoke(this, e);
    protected virtual void OnColumnHeadersVisibleChanged(EventArgs e) => ColumnHeadersVisibleChanged?.Invoke(this, e);
    protected virtual void OnRowHeadersVisibleChanged(EventArgs e) => RowHeadersVisibleChanged?.Invoke(this, e);
    protected virtual void OnRowHeaderWidthChanged(EventArgs e) => RowHeaderWidthChanged?.Invoke(this, e);
    protected virtual void OnSelectionForeColorChanged(EventArgs e) => SelectionForeColorChanged?.Invoke(this, e);
    protected virtual void OnSelectionBackColorChanged(EventArgs e) => SelectionBackColorChanged?.Invoke(this, e);
}
