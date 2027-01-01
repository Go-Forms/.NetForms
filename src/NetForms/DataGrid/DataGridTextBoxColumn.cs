using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms;

[DefaultProperty(null)]
public class DataGridTextBox : TextBox
{
    private DataGrid? _grid;
    public void SetDataGrid(DataGrid? parentGrid) => _grid = parentGrid;
    public bool IsInEditOrNavigateMode { get; set; } = true;

    private bool Navigate(Keys key)
    {
        if (_grid == null) return false;
        switch (key & Keys.KeyCode)
        {
            case Keys.Left when !IsInEditOrNavigateMode && SelectionStart != 0:
            case Keys.Right when !IsInEditOrNavigateMode && SelectionStart + SelectionLength < TextLength:
                return false;
            case Keys.Tab:
            case Keys.Return:
            case Keys.Escape:
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
            case Keys.PageUp:
            case Keys.PageDown:
                return _grid.EditorKey(key);
            default:
                return false;
        }
    }

    protected override bool ProcessDialogKey(Keys keyData) => Navigate(keyData) || base.ProcessDialogKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Navigate(e.KeyData)) e.SuppressKeyPress = true;
        else base.OnKeyDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (_grid != null) _grid.EditorWheel(e);
        else base.OnMouseWheel(e);
    }
}

public class DataGridTextBoxColumn : DataGridColumnStyle
{
    private DataGridTextBox? _editor;
    private bool _changing;
    private bool _dirty;
    private bool _null;

    public DataGridTextBoxColumn() { }
    public DataGridTextBoxColumn(PropertyDescriptor? prop) : base(prop) { }
    public DataGridTextBoxColumn(PropertyDescriptor? prop, string? format) : base(prop) => Format = format;
    public DataGridTextBoxColumn(PropertyDescriptor? prop, string? format, bool isDefault) : this(prop, format) { }
    public DataGridTextBoxColumn(PropertyDescriptor? prop, bool isDefault) : base(prop) { }

    [Browsable(false)]
    [Description("The text box used to edit the current cell.")]
    public virtual TextBox TextBox
    {
        get
        {
            if (_editor == null)
            {
                _editor = new DataGridTextBox
                {
                    BorderStyle = BorderStyle.None, Visible = false, TabStop = false, AutoSize = false
                };
                _editor.SetDataGrid(OwnerGrid);
                _editor.TextChanged += TextEdited;
            }
            return _editor;
        }
    }

    [DefaultValue(null)]
    public string? Format
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Invalidate();
        }
    }

    [Browsable(false)]
    public IFormatProvider? FormatInfo
    {
        get;
        set { field = value; Invalidate(); }
    }

    [Browsable(false)]
    [DefaultValue(null)]
    public override PropertyDescriptor? PropertyDescriptor
    {
        set => base.PropertyDescriptor = value;
    }

    protected override void SetDataGridInColumn(DataGrid value) => _editor?.SetDataGrid(value);

    private string Display(object? value)
    {
        if (value is null or DBNull) return NullText;
        if (value is IFormattable formattable) return formattable.ToString(Format, FormatInfo ?? CultureInfo.CurrentCulture);
        var converter = base.PropertyDescriptor?.Converter;
        if (converter?.CanConvertTo(typeof(string)) == true)
            return converter.ConvertToString(null, FormatInfo as CultureInfo ?? CultureInfo.CurrentCulture, value) ?? string.Empty;
        return Convert.ToString(value, FormatInfo) ?? string.Empty;
    }

    private object? Parse(string text, object? previous)
    {
        var property = base.PropertyDescriptor!;
        var target = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (_null || text == NullText && target != typeof(string)
            || text.Length == 0 && Nullable.GetUnderlyingType(property.PropertyType) != null)
            return previous is DBNull || property.ComponentType == typeof(System.Data.DataRowView) ? DBNull.Value : null;
        if (target == typeof(string) || target == typeof(object)) return text;
        var culture = FormatInfo as CultureInfo ?? CultureInfo.CurrentCulture;
        if (target == typeof(DateTime) && !string.IsNullOrEmpty(Format)
            && DateTime.TryParseExact(text, Format, FormatInfo ?? culture, DateTimeStyles.None, out var date)) return date;
        if (property.Converter.CanConvertFrom(typeof(string)))
            return property.Converter.ConvertFromString(null, culture, text);
        return Convert.ChangeType(text, target, FormatInfo ?? culture);
    }

    protected internal override Size GetPreferredSize(Graphics g, object? value) =>
        TextRenderer.MeasureText(g, Display(value), GridFont) + new Size(6, 3);

    protected internal override int GetMinimumHeight() => FontHeight + 3;
    protected internal override int GetPreferredHeight(Graphics g, object? value) => GetMinimumHeight();

    protected internal override void Edit(CurrencyManager source, int rowNum, Rectangle bounds, bool readOnly,
        string? displayText, bool cellIsVisible)
    {
        var box = TextBox;
        if (OwnerGrid != null && box.Parent != OwnerGrid) OwnerGrid.Controls.Add(box);
        box.ReadOnly = readOnly || ReadOnly;
        box.TextAlign = Alignment;
        box.Font = GridFont;
        UpdateUI(source, rowNum, displayText);
        PositionEditor(bounds, cellIsVisible);
        if (!cellIsVisible) return;
        box.BringToFront();
        box.Focus();
        if (displayText == null) box.SelectAll();
        else box.Select(box.TextLength, 0);
    }

    internal void PositionEditor(Rectangle bounds, bool visible)
    {
        if (_editor == null) return;
        _editor.Bounds = visible ? Rectangle.Inflate(bounds, -1, -1) : Rectangle.Empty;
        _editor.Visible = visible;
    }

    protected internal override void UpdateUI(CurrencyManager source, int rowNum, string? displayText)
    {
        var box = TextBox;
        _changing = true;
        try
        {
            box.Text = displayText ?? Display(GetColumnValueAtRow(source, rowNum));
            _null = false;
            _dirty = displayText != null;
            if (_editor != null) _editor.IsInEditOrNavigateMode = !_dirty;
        }
        finally { _changing = false; }
        if (_dirty) ColumnStartedEditing(box);
    }

    private void TextEdited(object? sender, EventArgs e)
    {
        if (_changing || _editor == null || _editor.ReadOnly) return;
        _null = false;
        _editor.IsInEditOrNavigateMode = false;
        if (!_dirty)
        {
            _dirty = true;
            ColumnStartedEditing(_editor);
        }
    }

    protected internal override void EnterNullValue()
    {
        if (_editor == null || _editor.ReadOnly) return;
        _editor.Text = NullText;
        _dirty = _null = true;
    }

    protected internal override bool Commit(CurrencyManager dataSource, int rowNum)
    {
        if (_dirty && _editor != null && !_editor.ReadOnly)
        {
            try
            {
                var old = GetColumnValueAtRow(dataSource, rowNum);
                var value = Parse(_editor.Text, old);
                if (!Equals(value, old)) SetColumnValueAtRow(dataSource, rowNum, value);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _editor.SelectAll();
                return false;
            }
        }
        EndEdit();
        return true;
    }

    protected internal override void Abort(int rowNum) => EndEdit();
    protected internal override void ConcedeFocus() => HideEditBox();

    protected void HideEditBox()
    {
        if (_editor == null) return;
        _editor.Visible = false;
        _editor.Bounds = Rectangle.Empty;
    }

    protected void EndEdit()
    {
        HideEditBox();
        _dirty = false;
        _null = false;
    }

    protected internal override void ReleaseHostedControl()
    {
        if (_editor == null) return;
        EndEdit();
        _editor.Parent?.Controls.Remove(_editor);
        _editor.SetDataGrid(null);
    }

    protected internal override void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum) =>
        Paint(g, bounds, source, rowNum, false);
    protected internal override void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum, bool alignToRight) =>
        PaintText(g, bounds, Display(GetColumnValueAtRow(source, rowNum)), alignToRight);
    protected internal override void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum,
        Brush backBrush, Brush foreBrush, bool alignToRight) =>
        PaintText(g, bounds, Display(GetColumnValueAtRow(source, rowNum)), backBrush, foreBrush, alignToRight);

    protected void PaintText(Graphics g, Rectangle bounds, string text, bool alignToRight)
    {
        using var back = new SolidBrush(OwnerGrid?.BackColor ?? SystemColors.Window);
        using var fore = new SolidBrush(OwnerGrid?.ForeColor ?? SystemColors.WindowText);
        PaintText(g, bounds, text, back, fore, alignToRight);
    }

    protected void PaintText(Graphics g, Rectangle textBounds, string text, Brush backBrush, Brush foreBrush, bool alignToRight)
    {
        g.FillRectangle(backBrush, textBounds);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        if (Alignment == HorizontalAlignment.Center) flags |= TextFormatFlags.HorizontalCenter;
        else if (alignToRight != (Alignment == HorizontalAlignment.Right)) flags |= TextFormatFlags.Right;
        if (alignToRight) flags |= TextFormatFlags.RightToLeft;
        TextRenderer.DrawText(g, text, GridFont, Rectangle.Inflate(textBounds, -2, 0),
            (foreBrush as SolidBrush)?.Color ?? SystemColors.WindowText, flags);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseHostedControl();
            _editor?.Dispose();
            _editor = null;
        }
        base.Dispose(disposing);
    }
}
