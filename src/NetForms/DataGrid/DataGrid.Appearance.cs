using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class DataGrid
{
    [DefaultValue(true)]
    public bool AllowNavigation
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            RefreshGridStyle();
            OnAllowNavigationChanged(EventArgs.Empty);
        }
    } = true;

    [DefaultValue(true)]
    public bool AllowSorting
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            RefreshGridStyle();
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
            RefreshGridStyle();
        }
    } = SystemColors.Window;

    public Color BackgroundColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
            OnBackgroundColorChanged(EventArgs.Empty);
        }
    } = SystemColors.AppWorkspace;

    [Browsable(false)]
    public override Image? BackgroundImage { get => base.BackgroundImage; set => base.BackgroundImage = value; }

    [Browsable(false)]
    public override ImageLayout BackgroundImageLayout { get => base.BackgroundImageLayout; set => base.BackgroundImageLayout = value; }

    [DefaultValue(BorderStyle.Fixed3D)]
    public BorderStyle BorderStyle
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(BorderStyle));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
            OnBorderStyleChanged(EventArgs.Empty);
        }
    } = BorderStyle.Fixed3D;

    public Color CaptionBackColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = SystemColors.ActiveCaption;

    public Color CaptionForeColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = SystemColors.ActiveCaptionText;

    [Localizable(true)]
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public Font CaptionFont
    {
        get => _captionFont ?? Font;
        set
        {
            if (_captionFont == value) return;
            _captionFont = value;
            RefreshGridStyle();
        }
    }

    private Font? _captionFont;

    [DefaultValue("")]
    [Localizable(true)]
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public string CaptionText
    {
        get;
        set
        {
            value ??= string.Empty;
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = string.Empty;

    [DefaultValue(true)]
    public bool CaptionVisible
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            RefreshGridStyle();
            OnCaptionVisibleChanged(EventArgs.Empty);
        }
    } = true;

    [DefaultValue(true)]
    public bool ColumnHeadersVisible
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = true;

    [Browsable(false)]
    public override Cursor Cursor { get => base.Cursor; set => base.Cursor = value; }

    public Color SelectionBackColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = SystemColors.ActiveCaption;

    public Color SelectionForeColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = SystemColors.ActiveCaptionText;

    public Color GridLineColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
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
            RefreshGridStyle();
        }
    } = DataGridLineStyle.Solid;

    [DefaultValue(DataGridParentRowsLabelStyle.Both)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DataGridParentRowsLabelStyle ParentRowsLabelStyle
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DataGridParentRowsLabelStyle));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
            OnParentRowsLabelStyleChanged(EventArgs.Empty);
        }
    } = DataGridParentRowsLabelStyle.Both;

    [DefaultValue(false)]
    public bool FlatMode
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            RefreshGridStyle();
            OnFlatModeChanged(EventArgs.Empty);
        }
    }

    public Color HeaderBackColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = SystemColors.Control;

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public Font HeaderFont
    {
        get => _headerFont ?? Font;
        set
        {
            if (_headerFont == value) return;
            _headerFont = value;
            RefreshGridStyle();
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
            RefreshGridStyle();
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
            RefreshGridStyle();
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
            RefreshGridStyle();
        }
    } = SystemColors.HotTrack;

    public Color ParentRowsBackColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = SystemColors.Control;

    public Color ParentRowsForeColor
    {
        get;
        set
        {
            if (value.IsEmpty) throw new ArgumentException("A grid color cannot be empty.", nameof(value));
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = SystemColors.ControlText;

    [TypeConverter(typeof(DataGridPreferredColumnWidthTypeConverter))]
    [DefaultValue(75)]
    public int PreferredColumnWidth
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = 75;
    public int PreferredRowHeight
    {
        get => _preferredRowHeight ?? (Font).Height + 3;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (_preferredRowHeight == value) return;
            _preferredRowHeight = value;
            RefreshGridStyle();
        }
    }

    private int? _preferredRowHeight;

    [DefaultValue(false)]
    public bool ReadOnly
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            RefreshGridStyle();
            OnReadOnlyChanged(EventArgs.Empty);
        }
    }

    [DefaultValue(true)]
    public bool ParentRowsVisible
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            RefreshGridStyle();
            OnParentRowsVisibleChanged(EventArgs.Empty);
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
            RefreshGridStyle();
        }
    } = true;

    [DefaultValue(35)]
    public int RowHeaderWidth
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (field == value) return;
            field = value;
            RefreshGridStyle();
        }
    } = 35;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => base.Text; set => base.Text = value ?? string.Empty; }

    public void ResetAlternatingBackColor() => AlternatingBackColor = SystemColors.Window;
    public void ResetGridLineColor() => GridLineColor = SystemColors.Control;
    public void ResetHeaderBackColor() => HeaderBackColor = SystemColors.Control;
    public void ResetHeaderFont() => HeaderFont = null;
    public void ResetSelectionBackColor() => SelectionBackColor = SystemColors.ActiveCaption;
    public void ResetSelectionForeColor() => SelectionForeColor = SystemColors.ActiveCaptionText;
    protected bool ShouldSerializeSelectionBackColor() => SelectionBackColor != SystemColors.ActiveCaption;
    protected virtual bool ShouldSerializeSelectionForeColor() => SelectionForeColor != SystemColors.ActiveCaptionText;
    protected virtual bool ShouldSerializeGridLineColor() => GridLineColor != SystemColors.Control;
    protected virtual bool ShouldSerializeCaptionBackColor() => CaptionBackColor != SystemColors.ActiveCaption;
    protected virtual bool ShouldSerializeAlternatingBackColor() => AlternatingBackColor != SystemColors.Window;
    protected virtual bool ShouldSerializeCaptionForeColor() => CaptionForeColor != SystemColors.ActiveCaptionText;
    protected virtual bool ShouldSerializeHeaderBackColor() => HeaderBackColor != SystemColors.Control;
    protected virtual bool ShouldSerializeBackgroundColor() => BackgroundColor != SystemColors.AppWorkspace;
    protected bool ShouldSerializeHeaderFont() => _headerFont != null;
    protected virtual bool ShouldSerializeHeaderForeColor() => HeaderForeColor != SystemColors.ControlText;
    public void ResetHeaderForeColor() => HeaderForeColor = SystemColors.ControlText;
    public void ResetLinkColor() => LinkColor = SystemColors.HotTrack;
    protected virtual bool ShouldSerializeLinkHoverColor() => LinkHoverColor != SystemColors.HotTrack;
    public void ResetLinkHoverColor() => LinkHoverColor = SystemColors.HotTrack;
    protected virtual bool ShouldSerializeParentRowsBackColor() => ParentRowsBackColor != SystemColors.Control;
    protected virtual bool ShouldSerializeParentRowsForeColor() => ParentRowsForeColor != SystemColors.ControlText;
    protected bool ShouldSerializePreferredRowHeight() => _preferredRowHeight.HasValue;
    private bool ShouldSerializeCaptionFont() => _captionFont != null;
    private bool ShouldSerializeLinkColor() => LinkColor != SystemColors.HotTrack;

    public event EventHandler? BorderStyleChanged;
    public event EventHandler? CaptionVisibleChanged;
    public event EventHandler? DataSourceChanged;
    public event EventHandler? CurrentCellChanged;
    [Browsable(false)]
    public new event EventHandler? CursorChanged
    {
        add => base.CursorChanged += value;
        remove => base.CursorChanged -= value;
    }

    public event EventHandler? ParentRowsLabelStyleChanged;
    public event EventHandler? FlatModeChanged;
    public event EventHandler? BackgroundColorChanged;
    [Browsable(false)]
    public new event EventHandler? BackgroundImageChanged
    {
        add => base.BackgroundImageChanged += value;
        remove => base.BackgroundImageChanged -= value;
    }

    [Browsable(false)]
    public new event EventHandler? BackgroundImageLayoutChanged
    {
        add => base.BackgroundImageLayoutChanged += value;
        remove => base.BackgroundImageLayoutChanged -= value;
    }

    public event EventHandler? AllowNavigationChanged;
    public event EventHandler? ReadOnlyChanged;
    public event EventHandler? ParentRowsVisibleChanged;
    public event NavigateEventHandler? Navigate;
    public event EventHandler? RowHeaderClick;
    public event EventHandler? Scroll;
    public event EventHandler? BackButtonClick;
    public event EventHandler? ShowParentDetailsButtonClick;
    [Browsable(false)]
    public new event EventHandler? TextChanged
    {
        add => base.TextChanged += value;
        remove => base.TextChanged -= value;
    }

    protected virtual void OnBorderStyleChanged(EventArgs e) => BorderStyleChanged?.Invoke(this, e);
    protected virtual void OnCaptionVisibleChanged(EventArgs e) => CaptionVisibleChanged?.Invoke(this, e);
    protected virtual void OnCurrentCellChanged(EventArgs e) => CurrentCellChanged?.Invoke(this, e);
    protected virtual void OnFlatModeChanged(EventArgs e) => FlatModeChanged?.Invoke(this, e);
    protected virtual void OnBackgroundColorChanged(EventArgs e) => BackgroundColorChanged?.Invoke(this, e);
    protected virtual void OnAllowNavigationChanged(EventArgs e) => AllowNavigationChanged?.Invoke(this, e);
    protected virtual void OnParentRowsVisibleChanged(EventArgs e) => ParentRowsVisibleChanged?.Invoke(this, e);
    protected virtual void OnParentRowsLabelStyleChanged(EventArgs e) => ParentRowsLabelStyleChanged?.Invoke(this, e);
    protected virtual void OnReadOnlyChanged(EventArgs e) => ReadOnlyChanged?.Invoke(this, e);
    protected void OnNavigate(NavigateEventArgs e) => Navigate?.Invoke(this, e);
    protected void OnRowHeaderClick(EventArgs e) => RowHeaderClick?.Invoke(this, e);
    protected void OnScroll(EventArgs e) => Scroll?.Invoke(this, e);
    protected void OnBackButtonClicked(object sender, EventArgs e) => BackButtonClick?.Invoke(this, e);
    protected virtual void OnDataSourceChanged(EventArgs e) => DataSourceChanged?.Invoke(this, e);
    protected void OnShowParentDetailsButtonClicked(object sender, EventArgs e) => ShowParentDetailsButtonClick?.Invoke(this, e);
}
