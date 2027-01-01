using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

public class DataGridBoolColumn : DataGridColumnStyle
{
    private int _row = -1;
    private object? _pending;
    private bool _canToggle;

    public DataGridBoolColumn() { }
    public DataGridBoolColumn(PropertyDescriptor? prop) : base(prop) { }
    public DataGridBoolColumn(PropertyDescriptor? prop, bool isDefault) : base(prop) { }

    [DefaultValue(true)]
    public bool AllowNull
    {
        get;
        set
        {
            if (value == field) return;
            field = value;
            AllowNullChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    } = true;

    [DefaultValue(true)]
    public object? TrueValue
    {
        get;
        set
        {
            if (Equals(field, value)) return;
            field = value;
            TrueValueChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    } = true;

    [DefaultValue(false)]
    public object? FalseValue
    {
        get;
        set
        {
            if (Equals(field, value)) return;
            field = value;
            FalseValueChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    } = false;

    public object? NullValue
    {
        get;
        set { field = value; Invalidate(); }
    } = DBNull.Value;
    private bool ShouldSerializeNullValue() => NullValue != DBNull.Value;

    public event EventHandler? AllowNullChanged;
    public event EventHandler? TrueValueChanged;
    public event EventHandler? FalseValueChanged;

    protected internal override Size GetPreferredSize(Graphics g, object? value) => new(18, 18);
    protected internal override int GetMinimumHeight() => 16;
    protected internal override int GetPreferredHeight(Graphics g, object? value) => 18;

    protected internal override void Edit(CurrencyManager source, int rowNum, Rectangle bounds, bool readOnly,
        string? displayText, bool cellIsVisible)
    {
        _pending = GetColumnValueAtRow(source, rowNum);
        _row = rowNum;
        _canToggle = !readOnly && !ReadOnly;
    }

    private bool Nullable => AllowNull && (PropertyDescriptor == null ||
        !PropertyDescriptor.PropertyType.IsValueType || System.Nullable.GetUnderlyingType(PropertyDescriptor.PropertyType) != null
        || PropertyDescriptor.ComponentType == typeof(System.Data.DataRowView));

    internal void Toggle()
    {
        if (!_canToggle) return;
        _pending = Equals(_pending, TrueValue) ? FalseValue : Equals(_pending, FalseValue) && Nullable ? NullValue : TrueValue;
    }

    protected internal override void EnterNullValue()
    {
        if (_canToggle && Nullable) _pending = NullValue;
    }

    protected internal override void Abort(int rowNum)
    {
        _row = -1;
        _canToggle = false;
        _pending = null;
    }

    protected internal override bool Commit(CurrencyManager dataSource, int rowNum)
    {
        if (_row == rowNum && _canToggle)
        {
            var value = _pending is DBNull && PropertyDescriptor?.ComponentType != typeof(System.Data.DataRowView)
                ? null : _pending;
            try
            {
                if (!Equals(value, GetColumnValueAtRow(dataSource, rowNum)))
                    SetColumnValueAtRow(dataSource, rowNum, value);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
        }
        Abort(rowNum);
        return true;
    }

    protected internal override void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum) =>
        Paint(g, bounds, source, rowNum, false);

    protected internal override void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum, bool alignToRight)
    {
        var value = _row == rowNum ? _pending : GetColumnValueAtRow(source, rowNum);
        var state = Equals(TrueValue, value) ? CheckBoxState.CheckedNormal
            : Equals(FalseValue, value) || !AllowNull ? CheckBoxState.UncheckedNormal : CheckBoxState.MixedNormal;
        CheckBoxRenderer.DrawCheckBox(g, new Point(bounds.X + (bounds.Width - 13) / 2,
            bounds.Y + (bounds.Height - 13) / 2), state);
    }
}
