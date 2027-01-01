using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>Anything that belongs to a <see cref="DataGridView"/> and carries element state.</summary>
public class DataGridViewElement
{
    public DataGridView? DataGridView { get; internal set; }

    internal DataGridViewElementStates LocalState { get; set; }

    public virtual DataGridViewElementStates State => LocalState;

    protected virtual void OnDataGridViewChanged() { }

    protected void RaiseCellClick(DataGridViewCellEventArgs e) => DataGridView?.RaiseCellClick(e);
    protected void RaiseCellContentClick(DataGridViewCellEventArgs e) => DataGridView?.RaiseCellContentClick(e);
    protected void RaiseCellContentDoubleClick(DataGridViewCellEventArgs e) => DataGridView?.RaiseCellContentDoubleClick(e);
    protected void RaiseCellValueChanged(DataGridViewCellEventArgs e) => DataGridView?.RaiseCellValueChanged(e);
    protected void RaiseDataError(DataGridViewDataErrorEventArgs e) => DataGridView?.RaiseDataError(e);
    protected void RaiseMouseWheel(MouseEventArgs e) => DataGridView?.OnMouseWheelInternal(e);

    internal void SetDataGridView(DataGridView? grid)
    {
        if (ReferenceEquals(DataGridView, grid)) return;
        if (this is DataGridViewCell cell) cell.ChangeStyleOwner(DataGridView, grid);
        else if (this is DataGridViewBand band) band.ChangeStyleOwner(DataGridView, grid);
        DataGridView = grid;
        OnDataGridViewChanged();
    }
}

/// <summary>
/// One cell. The value lives in the cell only for an unbound grid; when the grid has a
/// <see cref="DataGridView.DataSource"/> the cell reads and writes the bound object's property,
/// so the grid and the data stay in step without a second copy of the values.
/// </summary>
public abstract partial class DataGridViewCell : DataGridViewElement, ICloneable, IDisposable
{
    private object? _value;
    internal bool CanShare => _value == null && _menu == null && _toolTipText.Length == 0;
    private DataGridViewCellStyle? _style;

    protected DataGridViewCell() { }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing) { }

    private ContextMenuStrip? _menu;
    private string _toolTipText = string.Empty, _errorText = string.Empty;

    public virtual ContextMenuStrip? ContextMenuStrip
    {
        get => DataGridView is { } grid ? grid.GetCellMenu(ColumnIndex, RowIndex, _menu) : _menu;
        set
        {
            if (_menu == value) return;
            _menu = value;
            DataGridView?.NotifyCellContextMenuChanged(this);
        }
    }

    public virtual ContextMenuStrip? GetInheritedContextMenuStrip(int rowIndex) =>
        ContextMenuStrip ?? OwningRow?.ContextMenuStrip ?? OwningColumn?.ContextMenuStrip ?? DataGridView?.ContextMenuStrip;

    public DataGridViewColumn? OwningColumn { get; internal set; }

    public DataGridViewRow? OwningRow { get; internal set; }

    public int ColumnIndex => OwningColumn?.Index ?? -1;

    public int RowIndex => OwningRow?.Index ?? -1;

    public object? Tag { get; set; }

    internal string ToolTipAt(int rowIndex) => DataGridView?.GetCellToolTip(ColumnIndex, rowIndex, _toolTipText) ?? _toolTipText;

    public string ToolTipText
    {
        get => ToolTipAt(RowIndex);
        set
        {
            value ??= string.Empty;
            if (_toolTipText == value) return;
            _toolTipText = value;
            DataGridView?.NotifyCellToolTipChanged(this);
        }
    }

    public string ErrorText
    {
        get => GetErrorText(RowIndex);
        set
        {
            value ??= string.Empty;
            if (_errorText == value) return;
            _errorText = value;
            DataGridView?.NotifyCellErrorChanged(this);
        }
    }

    protected internal virtual string GetErrorText(int rowIndex) =>
        DataGridView?.GetCellError(ColumnIndex, rowIndex, _errorText) ?? _errorText;

    public Rectangle ErrorIconBounds => DataGridView is { ShowCellErrors: true } grid
        ? GetErrorIconBounds(grid.MeasurementGraphics, InheritedStyle, RowIndex) : Rectangle.Empty;

    internal Rectangle ErrorBoundsAt(int rowIndex) => DataGridView is { } grid
        ? GetErrorIconBounds(grid.MeasurementGraphics, GetInheritedStyle(null, rowIndex, false), rowIndex) : Rectangle.Empty;

    private static Rectangle ErrorBounds(Rectangle bounds) =>
        bounds.Width < 20 || bounds.Height < 15 ? Rectangle.Empty :
        new Rectangle(bounds.Right - 17, bounds.Top + (bounds.Height - 12) / 2, 12, 11);

    protected virtual Rectangle GetErrorIconBounds(Graphics graphics, DataGridViewCellStyle cellStyle, int rowIndex)
    {
        if (DataGridView?.ShowCellErrors != true || string.IsNullOrEmpty(GetErrorText(rowIndex))) return Rectangle.Empty;
        return ErrorBounds(new Rectangle(Point.Empty, GetSize(rowIndex)));
    }

    protected virtual void PaintErrorIcon(Graphics graphics, Rectangle clipBounds, Rectangle cellValueBounds, string errorText)
    {
        var icon = ErrorBounds(cellValueBounds);
        if (!icon.IsEmpty && icon.IntersectsWith(clipBounds))
            DataGridView.PaintErrorGlyph(graphics, new Point(icon.Left + 6, icon.Top + 5));
    }

    /// <summary>The type a cell of this kind holds when its column does not say (WinForms: the column's ValueType is null until set).</summary>
    internal virtual Type DefaultValueType => typeof(object);

    private protected void SetAppearance<T>(ref T storage, T value) where T : struct, Enum
    {
        if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));
        if (EqualityComparer<T>.Default.Equals(storage, value)) return;
        storage = value;
        DataGridView?.Invalidate();
    }

    private Type? _cellValueType;

    public virtual Type ValueType
    {
        get => _cellValueType ?? OwningColumn?.ValueType ?? DefaultValueType;
        set => _cellValueType = value;
    }

    public virtual Type FormattedValueType => typeof(string);

    /// <summary>The control type used to edit this cell, or null when it is not edited through a control.</summary>
    public virtual Type? EditType => typeof(DataGridViewTextBoxEditingControl);

    /// <summary>The value the cell of the new row starts with.</summary>
    public virtual object? DefaultNewRowValue => null;

    internal TypeConverter? ValueTypeConverter => ValueType is { } type ? TypeDescriptor.GetConverter(type) : null;

    internal TypeConverter? FormattedValueTypeConverter => FormattedValueType is { } type ? TypeDescriptor.GetConverter(type) : null;

    public virtual object? Value
    {
        get => GetValue(RowIndex);
        set => SetValue(RowIndex, value);
    }

    internal object? GetValueAt(int rowIndex) => OwningRow?.IsShared == true ? GetValue(rowIndex) : Value;

    protected virtual object? GetValue(int rowIndex)
    {
        if (OwningRow?.IsShared == true) OwningRow.ValidateRowIndex(rowIndex);
        if (DataGridView is { } grid && rowIndex >= 0 && ColumnIndex >= 0)
        {
            if (grid.IsBoundColumn(ColumnIndex)) return grid.HasBoundRecord(rowIndex) ? grid.GetBoundValue(rowIndex, ColumnIndex) : _value;
            if (grid.VirtualMode) return grid.RequestCellValue(ColumnIndex, rowIndex);
        }
        return _value;
    }

    /// <summary>
    /// Stores a value: into the bound item, through CellValuePushed in VirtualMode, or into the cell. Then
    /// CellValueChanged.
    /// </summary>
    protected virtual bool SetValue(int rowIndex, object? value)
    {
        if (OwningRow?.IsShared == true) OwningRow.ValidateRowIndex(rowIndex);
        var grid = DataGridView;
        if (grid != null && grid.IsBoundColumn(ColumnIndex) && grid.HasBoundRecord(rowIndex))
        {
            if (!grid.SetBoundValue(rowIndex, ColumnIndex, value)) return false;
        }
        else if (grid != null && grid.VirtualMode && rowIndex >= 0 && ColumnIndex >= 0)
        {
            grid.RaiseCellValuePushed(ColumnIndex, rowIndex, value);
        }
        else
        {
            if (Equals(_value, value)) return true;
            _value = value;
        }
        grid?.NotifyCellValueChanged(ColumnIndex, rowIndex);
        return true;
    }

    internal bool SetValueInternal(int rowIndex, object? value) => SetValue(rowIndex, value);

    internal void ClearPlaceholderValue() => _value = null;

    /// <summary>The value as the cell shows it: <see cref="Value"/> through CellFormatting and the style's format.</summary>
    [Browsable(false)]
    public object? FormattedValue
    {
        get
        {
            if (DataGridView == null) return null;
            var style = InheritedStyle;
            return DataGridView.FormattedValueOf(this, RowIndex, ref style, DataGridViewDataErrorContexts.Formatting);
        }
    }

    /// <summary>
    /// The formatted value of <paramref name="value"/>, as in WinForms: CellFormatting first (it may change the style
    /// or format the value itself); unless it did, the WinForms Formatter (Format, FormatProvider, NullValue,
    /// the type converters). A formatting failure raises DataError.
    /// </summary>
    protected virtual object? GetFormattedValue(object? value, int rowIndex, ref DataGridViewCellStyle cellStyle,
        TypeConverter? valueTypeConverter, TypeConverter? formattedValueTypeConverter, DataGridViewDataErrorContexts context)
    {
        var grid = DataGridView;
        if (grid == null) return null;
        var formatting = grid.RaiseCellFormatting(ColumnIndex, rowIndex, value, FormattedValueType, cellStyle);
        cellStyle = formatting.CellStyle ?? cellStyle;
        object? formatted = formatting.Value;
        if (formatting.FormattingApplied) return formatted;
        if (FormattedValueType is { } formattedType && (formatted == null || !formattedType.IsInstanceOfType(formatted)))
        {
            try
            {
                formatted = FormatValue(formatted, rowIndex, cellStyle, valueTypeConverter, formattedValueTypeConverter, context);
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                var error = new DataGridViewDataErrorEventArgs(ex, ColumnIndex, rowIndex, context);
                grid.RaiseDataError(error);
                if (error.ThrowException) throw error.Exception!;
            }
        }
        return formatted;
    }

    /// <summary>What <see cref="GetFormattedValue(object?, int, ref DataGridViewCellStyle, TypeConverter?, TypeConverter?, DataGridViewDataErrorContexts)"/> does after CellFormatting.</summary>
    private protected virtual object? FormatValue(object? value, int rowIndex, DataGridViewCellStyle cellStyle,
        TypeConverter? valueTypeConverter, TypeConverter? formattedValueTypeConverter, DataGridViewDataErrorContexts context) =>
        Formatter.FormatObject(value, FormattedValueType!, valueTypeConverter ?? ValueTypeConverter, formattedValueTypeConverter ?? FormattedValueTypeConverter,
            cellStyle.Format, cellStyle.FormatProvider, cellStyle.NullValue, cellStyle.DataSourceNullValue);

    internal object? GetFormattedValueInternal(object? value, int rowIndex, ref DataGridViewCellStyle cellStyle, DataGridViewDataErrorContexts context) =>
        GetFormattedValue(value, rowIndex, ref cellStyle, null, null, context);

    /// <summary>The value being edited when this is the cell in edit mode, otherwise the formatted value.</summary>
    [Browsable(false)]
    public object? EditedFormattedValue => DataGridView == null ? null : GetEditedFormattedValue(RowIndex, DataGridViewDataErrorContexts.Formatting);

    public object? GetEditedFormattedValue(int rowIndex, DataGridViewDataErrorContexts context)
    {
        var grid = DataGridView;
        if (grid == null) return null;
        var current = grid.CurrentCellAddress;
        if (current.X == ColumnIndex && current.Y == rowIndex)
        {
            if (grid.EditingControl is IDataGridViewEditingControl editing) return editing.GetEditingControlFormattedValue(context);
            if (this is IDataGridViewEditingCell editingCell && grid.IsCurrentCellInEditMode) return editingCell.GetEditingCellFormattedValue(context);
        }
        var style = GetInheritedStyle(null, rowIndex, true);
        return grid.FormattedValueOf(this, rowIndex, ref style, context);
    }

    /// <summary>
    /// Turns an edited formatted value back into a value of <see cref="ValueType"/> through the WinForms Formatter;
    /// text that does not parse throws (the grid reports it as a DataError).
    /// </summary>
    public virtual object? ParseFormattedValue(object? formattedValue, DataGridViewCellStyle cellStyle,
        TypeConverter? formattedValueTypeConverter, TypeConverter? valueTypeConverter)
    {
        ArgumentNullException.ThrowIfNull(cellStyle);
        var formattedType = FormattedValueType ?? throw new FormatException("Formatted value type property cannot be null.");
        var valueType = ValueType ?? throw new FormatException("Value type property cannot be null.");
        if (formattedValue == null || !formattedType.IsInstanceOfType(formattedValue))
        {
            throw new ArgumentException("Formatted value has the wrong type.", nameof(formattedValue));
        }
        return Formatter.ParseObject(formattedValue, valueType, formattedType,
            valueTypeConverter ?? ValueTypeConverter, formattedValueTypeConverter ?? FormattedValueTypeConverter,
            cellStyle.FormatProvider, cellStyle.NullValue,
            cellStyle.DataSourceNullValue == DBNull.Value ? Formatter.GetDefaultDataSourceNullValue(valueType) : cellStyle.DataSourceNullValue);
    }

    // --- editing: what WinForms' editing model asks of a cell -------------------------------------------------

    /// <summary>Hosts the grid's editing control over this cell and gives it the value to edit (subclasses fill it in).</summary>
    public virtual void InitializeEditingControl(int rowIndex, object? initialFormattedValue, DataGridViewCellStyle dataGridViewCellStyle)
    {
        var grid = DataGridView;
        if (grid?.EditingControl == null) throw new InvalidOperationException();
        if (grid.EditingControl.Parent == null)
        {
            grid.EditingControl.CausesValidation = grid.CausesValidation;
            grid.EditingPanel.CausesValidation = grid.CausesValidation;
            grid.EditingControl.Visible = true;
            grid.EditingPanel.Visible = false;
            if (grid.EditingPanel.Parent == null) grid.Controls.Add(grid.EditingPanel);
            grid.EditingPanel.Controls.Add(grid.EditingControl);
        }
    }

    /// <summary>Takes the editing control off the cell when the edit ends.</summary>
    public virtual void DetachEditingControl()
    {
        var grid = DataGridView;
        if (grid?.EditingControl == null) throw new InvalidOperationException();
        if (grid.EditingControl.Parent != null)
        {
            if (grid.EditingControl.ContainsFocus && grid.CanFocus) grid.Focus();
            grid.EditingPanel.Controls.Remove(grid.EditingControl);
        }
        if (grid.EditingPanel.Parent != null)
        {
            grid.EditingPanel.Visible = false;
            grid.Controls.Remove(grid.EditingPanel);
        }
    }

    /// <summary>Whether this key, pressed on the current cell, starts editing it (EditOnKeystroke).</summary>
    public virtual bool KeyEntersEditMode(KeyEventArgs e) => false;

    /// <summary>Places the editing panel over the cell and the editing control inside it.</summary>
    public virtual void PositionEditingControl(bool setLocation, bool setSize, Rectangle cellBounds, Rectangle cellClip,
        DataGridViewCellStyle cellStyle, bool singleVerticalBorderAdded, bool singleHorizontalBorderAdded,
        bool isFirstDisplayedColumn, bool isFirstDisplayedRow)
    {
        var bounds = PositionEditingPanel(cellBounds, cellClip, cellStyle, singleVerticalBorderAdded, singleHorizontalBorderAdded,
            isFirstDisplayedColumn, isFirstDisplayedRow);
        if (DataGridView?.EditingControl is { } control)
        {
            if (setLocation) control.Location = bounds.Location;
            if (setSize) control.Size = bounds.Size;
        }
    }

    /// <summary>
    /// Positions the editing panel on the visible part of the cell, inside its grid lines and padding, and returns
    /// the editing control's bounds within the panel.
    /// </summary>
    public virtual Rectangle PositionEditingPanel(Rectangle cellBounds, Rectangle cellClip, DataGridViewCellStyle cellStyle,
        bool singleVerticalBorderAdded, bool singleHorizontalBorderAdded, bool isFirstDisplayedColumn, bool isFirstDisplayedRow)
    {
        var grid = DataGridView ?? throw new InvalidOperationException();
        var padding = cellStyle.Padding;
        // The grid lines are the cell's last column and row of pixels.
        var inner = new Rectangle(cellBounds.X + padding.Left, cellBounds.Y + padding.Top,
            Math.Max(0, cellBounds.Width - 1 - padding.Horizontal), Math.Max(0, cellBounds.Height - 1 - padding.Vertical));
        var panel = Rectangle.Intersect(inner, cellClip);
        grid.EditingPanel.Bounds = panel;
        return new Rectangle(inner.X - panel.X, inner.Y - panel.Y, inner.Width, inner.Height);
    }

    public DataGridViewCellStyle Style
    {
        get
        {
            if (_style == null)
            {
                _style = new DataGridViewCellStyle();
                _style.Attach(DataGridView, DataGridViewCellStyleScopes.Cell);
            }
            return _style;
        }
        set
        {
            if (ReferenceEquals(_style, value)) return;
            _style?.Detach(DataGridView, DataGridViewCellStyleScopes.Cell);
            _style = value;
            _style?.Attach(DataGridView, DataGridViewCellStyleScopes.Cell);
            DataGridView?.NotifyCellStyleChanged(this);
        }
    }

    internal void ChangeStyleOwner(DataGridView? previous, DataGridView? next)
    {
        _style?.Detach(previous, DataGridViewCellStyleScopes.Cell);
        _style?.Attach(next, DataGridViewCellStyleScopes.Cell);
    }

    public bool HasStyle => _style != null;

    /// <summary>Grid default → column → row (or alternating row) → cell, each overriding the last.</summary>
    public virtual DataGridViewCellStyle InheritedStyle => GetInheritedStyle(null, RowIndex, true);

    public virtual DataGridViewCellStyle GetInheritedStyle(DataGridViewCellStyle? inheritedCellStyle, int rowIndex, bool includeColors)
    {
        if (OwningRow?.IsShared == true) OwningRow.ValidateRowIndex(rowIndex);
        var style = inheritedCellStyle ?? new DataGridViewCellStyle();
        var grid = DataGridView;
        if (grid != null)
        {
            style.ApplyStyle(grid.DefaultCellStyle);
            if (this is DataGridViewHeaderCell)
                style.ApplyStyle(OwningRow == null ? grid.ColumnHeadersDefaultCellStyle : grid.RowHeadersDefaultCellStyle);
            else
            {
                if (OwningColumn?.HasDefaultCellStyle == true) style.ApplyStyle(OwningColumn.DefaultCellStyle);
                style.ApplyStyle(grid.RowsDefaultCellStyle);
                if (rowIndex >= 0 && rowIndex % 2 == 1) style.ApplyStyle(grid.AlternatingRowsDefaultCellStyle);
                if (OwningRow?.HasDefaultCellStyle == true) style.ApplyStyle(OwningRow.DefaultCellStyle);
            }
        }
        if (_style != null) style.ApplyStyle(_style);
        if (!includeColors)
        {
            style.BackColor = style.ForeColor = Color.Empty;
            style.SelectionBackColor = style.SelectionForeColor = Color.Empty;
        }
        return style;
    }

    public override DataGridViewElementStates State => LocalState
        | (DataGridView?.IsExplicitlySelected(ColumnIndex, RowIndex) == true ? DataGridViewElementStates.Selected : 0);

    public DataGridViewElementStates InheritedState => GetInheritedState(RowIndex);

    public virtual DataGridViewElementStates GetInheritedState(int rowIndex)
    {
        var state = DataGridViewElementStates.ResizableSet;
        if (OwningRow is { IsShared: true } shared && OwningColumn is { } column)
        {
            if ((uint)rowIndex >= (uint)DataGridView!.RowCount) throw new ArgumentOutOfRangeException(nameof(rowIndex));
            if (!ReferenceEquals(DataGridView.Rows.SharedRow(rowIndex), shared))
                throw new ArgumentException("This cell does not belong to the requested row.");
            var row = shared.GetState(rowIndex);
            if ((row & DataGridViewElementStates.Visible) != 0 && column.Visible) state |= DataGridViewElementStates.Visible;
            if ((row & DataGridViewElementStates.Displayed) != 0 && column.Displayed) state |= DataGridViewElementStates.Displayed;
            if ((row & DataGridViewElementStates.Frozen) != 0 && column.Frozen) state |= DataGridViewElementStates.Frozen;
            if (((row | LocalState | column.LocalState) & DataGridViewElementStates.ReadOnly) != 0)
                state |= DataGridViewElementStates.ReadOnly;
            if (column.Resizable == DataGridViewTriState.True || shared.ResizableCore == DataGridViewTriState.True)
                state |= DataGridViewElementStates.Resizable;
            if (DataGridView!.IsCellSelected(ColumnIndex, rowIndex)) state |= DataGridViewElementStates.Selected;
            return state;
        }
        if (Visible) state |= DataGridViewElementStates.Visible;
        if (Displayed) state |= DataGridViewElementStates.Displayed;
        if (((LocalState | (OwningColumn?.LocalState ?? 0) | (OwningRow?.LocalState ?? 0)) & DataGridViewElementStates.ReadOnly) != 0)
            state |= DataGridViewElementStates.ReadOnly;
        if (Resizable) state |= DataGridViewElementStates.Resizable;
        if (Selected) state |= DataGridViewElementStates.Selected;
        if (Frozen) state |= DataGridViewElementStates.Frozen;
        return state;
    }

    public virtual bool ReadOnly
    {
        get => (LocalState & DataGridViewElementStates.ReadOnly) != 0
            || (OwningRow?.IsShared != true && (OwningColumn?.ReadOnly == true || OwningRow?.ReadOnly == true || DataGridView?.ReadOnly == true));
        set
        {
            if (value == ((LocalState & DataGridViewElementStates.ReadOnly) != 0)) return;
            LocalState = value ? LocalState | DataGridViewElementStates.ReadOnly : LocalState & ~DataGridViewElementStates.ReadOnly;
            DataGridView?.NotifyStateChanged(this, DataGridViewElementStates.ReadOnly);
        }
    }

    public virtual bool Selected
    {
        get => DataGridView != null && DataGridView.IsCellSelected(ColumnIndex, RowIndex);
        set
        {
            if (DataGridView != null) DataGridView.SetCellSelected(ColumnIndex, RowIndex, value);
            else if (value) throw new InvalidOperationException("The cell does not belong to a grid.");
        }
    }

    public virtual bool Visible => OwningRow?.IsShared != true && OwningColumn?.Visible != false && OwningRow?.Visible == true;

    public virtual bool Displayed => Visible && OwningColumn?.Displayed == true && OwningRow?.Displayed == true;

    public virtual bool Frozen => OwningRow?.IsShared != true && OwningColumn?.Frozen == true && OwningRow?.Frozen == true;

    public virtual bool Resizable => OwningRow?.IsShared != true &&
        (OwningColumn?.Resizable == DataGridViewTriState.True || OwningRow?.Resizable == DataGridViewTriState.True);

    public virtual Size Size => GetSize(RowIndex);

    protected virtual Size GetSize(int rowIndex)
    {
        if (DataGridView == null || OwningColumn == null || OwningRow == null) return new Size(-1, -1);
        if (rowIndex == -1) throw new InvalidOperationException("The size of a shared cell is not defined.");
        return new Size(OwningColumn.Width, OwningRow.HeightAt(rowIndex));
    }

    internal object? ClipboardValue(int rowIndex, bool firstCell, bool lastCell, bool inFirstRow, bool inLastRow, string format) =>
        GetClipboardContent(rowIndex, firstCell, lastCell, inFirstRow, inLastRow, format);

    protected virtual object? GetClipboardContent(int rowIndex, bool firstCell, bool lastCell, bool inFirstRow, bool inLastRow, string format)
    {
        if (DataGridView == null) return null;
        bool header = this is DataGridViewHeaderCell;
        var value = header ? Value : DataGridView.IsCellSelected(ColumnIndex, rowIndex)
            ? GetEditedFormattedValue(rowIndex, DataGridViewDataErrorContexts.ClipboardContent) : null;
        string text = value?.ToString() ?? string.Empty;
        if (format == DataFormats.Html)
        {
            string content = text.Length == 0 ? "&nbsp;" : System.Net.WebUtility.HtmlEncode(text).ReplaceLineEndings("<br>");
            bool heading = rowIndex < 0;
            string start = firstCell ? (inFirstRow ? "<TABLE>" : "") + (heading ? "<THEAD>" : "<TR>") : "";
            string end = lastCell ? (heading ? "</THEAD>" : "</TR>") + (inLastRow ? "</TABLE>" : "") : "";
            string field = heading ? $"<TH>{content}</TH>" : header
                ? $"<TD ALIGN=\"center\"><B>{content}</B></TD>" : $"<TD>{content}</TD>";
            return start + field + end;
        }
        bool csv = format == DataFormats.CommaSeparatedValue;
        if (!csv && format != DataFormats.Text && format != DataFormats.UnicodeText) return null;
        if (csv && (text.Contains(',') || text.Contains('"'))) text = "\"" + text.Replace("\"", "\"\"") + "\"";
        if (!csv) text = text.Replace('\t', ' ');
        return text + (lastCell ? inLastRow ? "" : "\r\n" : csv ? "," : "\t");
    }

    public Rectangle ContentBounds => GetContentBounds(RowIndex);

    public Rectangle GetContentBounds(int rowIndex)
    {
        if (DataGridView == null) return Rectangle.Empty;
        return GetContentBounds(DataGridView.MeasurementGraphics, GetInheritedStyle(null, rowIndex, false), rowIndex);
    }

    protected virtual Rectangle GetContentBounds(Graphics graphics, DataGridViewCellStyle cellStyle, int rowIndex)
    {
        if (DataGridView == null) return Rectangle.Empty;
        var flags = DataGridView.TranslateAlignment(cellStyle) | TextFormatFlags.NoPrefix |
            (cellStyle.WrapMode == DataGridViewTriState.True ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
        var bounds = TextArea(new Rectangle(Point.Empty, GetSize(rowIndex)), cellStyle, flags);
        if (bounds.Width <= 0 || bounds.Height <= 0) return Rectangle.Empty;
        var text = this is DataGridViewHeaderCell ? Value?.ToString() :
            GetEditedFormattedValue(rowIndex, DataGridViewDataErrorContexts.Formatting)?.ToString();
        var size = TextRenderer.MeasureText(graphics, text, cellStyle.Font, bounds.Size, flags);
        return Place(bounds, new Size(Math.Min(size.Width, bounds.Width), Math.Min(size.Height, bounds.Height)), flags);
    }

    public bool IsInEditMode => OwningRow?.IsShared == true
        ? throw new InvalidOperationException("The edit state of a shared cell is not defined.")
        : DataGridView?.IsCellInEditMode(ColumnIndex, RowIndex) == true;

    public Size PreferredSize
    {
        get
        {
            if (DataGridView == null) return new Size(-1, -1);
            using var bitmap = new Bitmap(1, 1);
            using var graphics = Graphics.FromImage(bitmap);
            return MeasurePreferredSize(graphics, Size.Empty);
        }
    }

    internal Size MeasurePreferredSize(Graphics graphics, Size constraintSize) =>
        MeasurePreferredSize(graphics, constraintSize, RowIndex);

    internal Size MeasurePreferredSize(Graphics graphics, Size constraintSize, int rowIndex) =>
        GetPreferredSize(graphics, GetInheritedStyle(null, rowIndex, false), rowIndex, constraintSize);

    protected virtual Size GetPreferredSize(Graphics graphics, DataGridViewCellStyle cellStyle, int rowIndex, Size constraintSize)
    {
        var grid = DataGridView;
        if (grid == null) return new Size(-1, -1);
        object? formatted = this is DataGridViewHeaderCell ? Value :
            grid.FormattedValueOf(this, rowIndex, ref cellStyle, DataGridViewDataErrorContexts.PreferredSize);
        var padding = cellStyle.Padding;
        if (this is not DataGridViewHeaderCell) return PreferredDataSize(graphics, cellStyle, constraintSize, formatted);
        var text = formatted?.ToString() ?? string.Empty;
        var font = cellStyle.Font ?? grid.Font;
        int horizontal = 8, vertical = 5, minimumWidth = 21;
        if (this is DataGridViewColumnHeaderCell)
        {
            horizontal = 13 + (OwningColumn?.SortMode != DataGridViewColumnSortMode.NotSortable ? 19 : 0);
            vertical = 8;
            minimumWidth = 19;
        }
        else if (this is DataGridViewRowHeaderCell)
        {
            horizontal = 58;
            vertical = 4;
            minimumWidth = 42;
        }
        bool wrap = cellStyle.WrapMode == DataGridViewTriState.True && constraintSize.Width > 0;
        // A single word in a heading is ellipsized, not split across two lines.
        if (this is DataGridViewHeaderCell && text.AsSpan().IndexOfAny(' ', '\n', '\t') < 0) wrap = false;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | (wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
        int width = wrap ? Math.Max(1, constraintSize.Width - horizontal - padding.Horizontal) : int.MaxValue;
        var size = TextRenderer.MeasureText(graphics, text.Length == 0 ? " " : text, font, new Size(width, int.MaxValue), flags);
        if (text.Length == 0 && this is DataGridViewHeaderCell)
            return new Size(minimumWidth + padding.Horizontal, padding.Vertical + (this is DataGridViewRowHeaderCell ? 17 : 15));
        return new Size(Math.Max(minimumWidth, size.Width + horizontal) + padding.Horizontal, size.Height + vertical + padding.Vertical);
    }

    /// <summary>How the grid calls <see cref="Paint"/>, which is protected in WinForms (and so overridable as protected from any assembly).</summary>
    internal void PaintCell(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates cellState, object? value, object? formattedValue, string? errorText,
        DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts) =>
        Paint(graphics, clipBounds, cellBounds, rowIndex, cellState, value, formattedValue, errorText, cellStyle, advancedBorderStyle, paintParts);

    /// <summary>Draws the cell; the base class paints background, border and text.</summary>
    protected virtual void Paint(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates cellState, object? value, object? formattedValue, string? errorText,
        DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts)
    {
        var grid = DataGridView;
        if (grid == null) return;
        bool selected = (cellState & DataGridViewElementStates.Selected) != 0;

        if ((paintParts & DataGridViewPaintParts.Background) != 0)
        {
            var back = selected && (paintParts & DataGridViewPaintParts.SelectionBackground) != 0
                ? cellStyle.SelectionBackColor : cellStyle.BackColor;
            if (!back.IsEmpty)
            {
                using var brush = new SolidBrush(back);
                graphics.FillRectangle(brush, cellBounds);
            }
        }

        if ((paintParts & DataGridViewPaintParts.ContentForeground) != 0)
        {
            PaintContentForeground(graphics, cellBounds, rowIndex, selected, formattedValue, cellStyle);
        }

        if (grid.ShowCellErrors && (paintParts & DataGridViewPaintParts.ErrorIcon) != 0 && !string.IsNullOrEmpty(errorText))
            PaintErrorIcon(graphics, clipBounds, cellBounds, errorText);

        if ((paintParts & DataGridViewPaintParts.Border) != 0)
            PaintBorder(graphics, clipBounds, cellBounds, cellStyle, advancedBorderStyle);
    }

    private protected virtual void PaintContentForeground(Graphics graphics, Rectangle cellBounds, int rowIndex, bool selected,
        object? formattedValue, DataGridViewCellStyle cellStyle)
    {
        var text = formattedValue as string ?? formattedValue?.ToString();
        if (string.IsNullOrEmpty(text)) return;
        var color = selected ? cellStyle.SelectionForeColor : cellStyle.ForeColor;
        if (color.IsEmpty) color = DataGridView?.ForeColor ?? Control.DefaultForeColor;
        var font = cellStyle.Font ?? DataGridView?.Font ?? Control.DefaultFont;
        TextRenderer.DrawText(graphics, text, font, ContentRectangle(cellBounds, cellStyle), color,
            DataGridView!.TranslateAlignment(cellStyle) | TextFormatFlags.EndEllipsis
            | (cellStyle.WrapMode == DataGridViewTriState.True ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine));
    }

    private protected static Rectangle ContentRectangle(Rectangle cellBounds, DataGridViewCellStyle style)
    {
        var p = style.Padding;
        return new Rectangle(cellBounds.X + 2 + p.Left, cellBounds.Y + p.Top,
            Math.Max(0, cellBounds.Width - 5 - p.Horizontal), Math.Max(0, cellBounds.Height - 1 - p.Vertical));
    }

    /// <summary>Called when the cell is clicked; the base does nothing.</summary>
    protected virtual void OnClick(DataGridViewCellEventArgs e) { }

    /// <summary>Called for a click inside the cell's content area (a button's face, a check box).</summary>
    protected virtual void OnContentClick(DataGridViewCellEventArgs e) { }

    public virtual object Clone()
    {
        var copy = (DataGridViewCell)Activator.CreateInstance(GetType())!;
        if (_style != null) copy._style = (DataGridViewCellStyle)_style.Clone();
        copy._menu = _menu;
        copy._cellValueType = _cellValueType;
        copy.LocalState = LocalState;
        copy._toolTipText = _toolTipText;
        copy._errorText = _errorText;
        copy.Tag = Tag;
        return copy;
    }

    public override string ToString() => $"DataGridViewCell {{ ColumnIndex={ColumnIndex}, RowIndex={RowIndex} }}";
}

/// <summary>A plain text cell, edited with a text box; the grid's default.</summary>
public partial class DataGridViewTextBoxCell : DataGridViewCell
{
    public override Type ValueType => base.ValueType;

    private const int HorizontalTextOffsetLeft = 3;
    private const int HorizontalTextOffsetRight = 4;
    private const int VerticalTextOffsetTop = 2;
    private const int VerticalTextOffsetBottom = 1;

    public virtual int MaxInputLength { get; set; } = 32767;

    public override Type? EditType => typeof(DataGridViewTextBoxEditingControl);

    public override void InitializeEditingControl(int rowIndex, object? initialFormattedValue, DataGridViewCellStyle dataGridViewCellStyle)
    {
        base.InitializeEditingControl(rowIndex, initialFormattedValue, dataGridViewCellStyle);
        if (DataGridView!.EditingControl is TextBox textBox)
        {
            textBox.BorderStyle = BorderStyle.None;
            textBox.AcceptsReturn = textBox.Multiline = dataGridViewCellStyle.WrapMode == DataGridViewTriState.True;
            textBox.MaxLength = MaxInputLength;
            textBox.Text = initialFormattedValue as string ?? string.Empty;
        }
    }

    public override void DetachEditingControl()
    {
        if (DataGridView?.EditingControl is TextBox textBox) textBox.ClearUndo();
        base.DetachEditingControl();
    }

    /// <summary>Letters, digits, punctuation and Space (without Ctrl or Alt) start editing the text.</summary>
    public override bool KeyEntersEditMode(KeyEventArgs e)
    {
        if (((char.IsLetterOrDigit((char)e.KeyCode) && !(e.KeyCode >= Keys.F1 && e.KeyCode <= Keys.F24))
                || (e.KeyCode >= Keys.NumPad0 && e.KeyCode <= Keys.Divide)
                || (e.KeyCode >= Keys.OemSemicolon && e.KeyCode <= Keys.Oem102)
                || (e.KeyCode == Keys.Space && !e.Shift))
            && !e.Alt && !e.Control)
        {
            return true;
        }
        return base.KeyEntersEditMode(e);
    }

    /// <summary>The text box sits where the cell draws its text (WinForms' offsets), vertically as the alignment says.</summary>
    public override void PositionEditingControl(bool setLocation, bool setSize, Rectangle cellBounds, Rectangle cellClip,
        DataGridViewCellStyle cellStyle, bool singleVerticalBorderAdded, bool singleHorizontalBorderAdded,
        bool isFirstDisplayedColumn, bool isFirstDisplayedRow)
    {
        var bounds = PositionEditingPanel(cellBounds, cellClip, cellStyle, singleVerticalBorderAdded, singleHorizontalBorderAdded,
            isFirstDisplayedColumn, isFirstDisplayedRow);
        var control = DataGridView!.EditingControl!;
        if (control is TextBox textBox)
        {
            const DataGridViewContentAlignment anyLeft = DataGridViewContentAlignment.TopLeft | DataGridViewContentAlignment.MiddleLeft | DataGridViewContentAlignment.BottomLeft;
            const DataGridViewContentAlignment anyCenter = DataGridViewContentAlignment.TopCenter | DataGridViewContentAlignment.MiddleCenter | DataGridViewContentAlignment.BottomCenter;
            const DataGridViewContentAlignment anyTop = DataGridViewContentAlignment.TopLeft | DataGridViewContentAlignment.TopCenter | DataGridViewContentAlignment.TopRight;
            const DataGridViewContentAlignment anyMiddle = DataGridViewContentAlignment.MiddleLeft | DataGridViewContentAlignment.MiddleCenter | DataGridViewContentAlignment.MiddleRight;
            var align = cellStyle.Alignment;
            if ((align & anyLeft) != 0)
            {
                bounds.X += HorizontalTextOffsetLeft;
                bounds.Width = Math.Max(0, bounds.Width - HorizontalTextOffsetLeft - 1);
            }
            else if ((align & anyCenter) != 0)
            {
                bounds.X += 1;
                bounds.Width = Math.Max(0, bounds.Width - 3);
            }
            else
            {
                bounds.X += 1;
                bounds.Width = Math.Max(0, bounds.Width - HorizontalTextOffsetRight - 1);
            }
            if ((align & anyTop) != 0)
            {
                bounds.Y += VerticalTextOffsetTop;
                bounds.Height = Math.Max(0, bounds.Height - VerticalTextOffsetTop);
            }
            else if ((align & anyMiddle) != 0)
            {
                bounds.Height++;
            }
            else
            {
                bounds.Height = Math.Max(0, bounds.Height - VerticalTextOffsetBottom);
            }
            int preferred = cellStyle.WrapMode == DataGridViewTriState.True ? bounds.Height : textBox.PreferredSize.Height;
            if (preferred < bounds.Height)
            {
                if ((align & anyMiddle) != 0) bounds.Y += (bounds.Height - preferred) / 2;
                else if ((align & anyTop) == 0) bounds.Y += bounds.Height - preferred;
                bounds.Height = preferred;
            }
        }
        if (setLocation) control.Location = bounds.Location;
        if (setSize) control.Size = bounds.Size;
    }

    public override object Clone()
    {
        var copy = (DataGridViewTextBoxCell)base.Clone();
        copy.MaxInputLength = MaxInputLength;
        return copy;
    }
}

/// <summary>
/// A check box cell. It edits itself (IDataGridViewEditingCell): a click on its box, or Space, toggles the edited
/// value and makes the cell dirty; the value is committed when the cell is left (or on EndEdit/CommitEdit), as in
/// WinForms - handle CurrentCellDirtyStateChanged and call CommitEdit to take it at once.
/// </summary>
public partial class DataGridViewCheckBoxCell : DataGridViewCell, IDataGridViewEditingCell
{
    public FlatStyle FlatStyle
    {
        get;
        set => SetAppearance(ref field, value);
    } = FlatStyle.Standard;

    private CheckState _editingState;
    private bool _editingValueChanged;

    public DataGridViewCheckBoxCell() { }

    public DataGridViewCheckBoxCell(bool threeState) => ThreeState = threeState;

    public bool ThreeState { get; set; }

    public object? TrueValue { get; set; }
    public object? FalseValue { get; set; }
    public object? IndeterminateValue { get; set; }

    internal override Type DefaultValueType => ThreeState ? typeof(CheckState) : typeof(bool);

    public override Type FormattedValueType => ThreeState ? typeof(CheckState) : typeof(bool);

    public override Type? EditType => null;

    public virtual object? EditingCellFormattedValue
    {
        get => GetEditingCellFormattedValue(DataGridViewDataErrorContexts.Formatting);
        set => _editingState = value switch
        {
            CheckState state => state,
            bool b => b ? CheckState.Checked : CheckState.Unchecked,
            _ => throw new ArgumentException("The value provided for the DataGridViewCheckBoxCell has the wrong type."),
        };
    }

    public virtual bool EditingCellValueChanged
    {
        get => _editingValueChanged;
        set => _editingValueChanged = value;
    }

    public virtual object? GetEditingCellFormattedValue(DataGridViewDataErrorContexts context) =>
        FormattedValueType == typeof(CheckState) ? _editingState : _editingState == CheckState.Checked;

    public virtual void PrepareEditingCellForEdit(bool selectAll)
    {
    }

    /// <summary>Two-state: a bool; three-state: a CheckState (TrueValue, FalseValue, IndeterminateValue map to them).</summary>
    private protected override object? FormatValue(object? value, int rowIndex, DataGridViewCellStyle cellStyle,
        TypeConverter? valueTypeConverter, TypeConverter? formattedValueTypeConverter, DataGridViewDataErrorContexts context)
    {
        if (value is not (null or DBNull))
        {
            if (Equals(value, TrueValue)) return ThreeState ? CheckState.Checked : true;
            if (Equals(value, FalseValue)) return ThreeState ? CheckState.Unchecked : false;
            if (ThreeState && Equals(value, IndeterminateValue)) return CheckState.Indeterminate;
            if (value is int n)
            {
                if (!ThreeState) return n != 0;
                if ((uint)n <= 2) return (CheckState)n;
            }
        }
        return base.FormatValue(value, rowIndex, cellStyle, valueTypeConverter, formattedValueTypeConverter, context);
    }

    /// <summary>The edited check state back to a value: TrueValue/FalseValue/IndeterminateValue when set.</summary>
    public override object? ParseFormattedValue(object? formattedValue, DataGridViewCellStyle cellStyle,
        TypeConverter? formattedValueTypeConverter, TypeConverter? valueTypeConverter)
    {
        var state = formattedValue switch
        {
            bool b => b ? CheckState.Checked : CheckState.Unchecked,
            CheckState s => s,
            _ => (CheckState?)null,
        };
        if (state is { } checkState)
        {
            var valueType = ValueType;
            switch (checkState)
            {
                case CheckState.Checked:
                    if (TrueValue != null) return TrueValue;
                    if (valueType != null && valueType.IsAssignableFrom(typeof(bool))) return true;
                    if (valueType != null && valueType.IsAssignableFrom(typeof(CheckState))) return CheckState.Checked;
                    break;
                case CheckState.Unchecked:
                    if (FalseValue != null) return FalseValue;
                    if (valueType != null && valueType.IsAssignableFrom(typeof(bool))) return false;
                    if (valueType != null && valueType.IsAssignableFrom(typeof(CheckState))) return CheckState.Unchecked;
                    break;
                case CheckState.Indeterminate:
                    if (IndeterminateValue != null) return IndeterminateValue;
                    if (valueType != null && valueType.IsAssignableFrom(typeof(CheckState))) return CheckState.Indeterminate;
                    break;
            }
        }
        return base.ParseFormattedValue(formattedValue, cellStyle, formattedValueTypeConverter, valueTypeConverter);
    }

    public override object Clone()
    {
        var copy = (DataGridViewCheckBoxCell)base.Clone();
        copy.FlatStyle = FlatStyle;
        copy.ThreeState = ThreeState;
        copy.TrueValue = TrueValue;
        copy.FalseValue = FalseValue;
        copy.IndeterminateValue = IndeterminateValue;
        return copy;
    }

    protected override void Paint(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates elementState, object? value, object? formattedValue, string? errorText,
        DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts) =>
        base.Paint(graphics, clipBounds, cellBounds, rowIndex, elementState, value, formattedValue, errorText,
            cellStyle, advancedBorderStyle, paintParts);

    private protected override void PaintContentForeground(Graphics graphics, Rectangle cellBounds, int rowIndex, bool selected,
        object? formattedValue, DataGridViewCellStyle cellStyle)
    {
        // A non-throwing DataError can leave the unformatted input in place.
        var state = formattedValue switch { CheckState s => s, true => CheckState.Checked, _ => CheckState.Unchecked };
        CheckBox.PaintBox(graphics, BoxBounds(cellBounds, cellStyle), state, DataGridView?.Enabled ?? true,
            hot: DataGridView?.IsCellHot(this, rowIndex) == true, pressed: DataGridView?.IsCellPressed(this) == true,
            flat: FlatStyle is FlatStyle.Flat or FlatStyle.Popup, cellStyle.ForeColor);
    }

    /// <summary>A click on the box of the cell being edited toggles the edited value (WinForms' OnCommonContentClick).</summary>
    protected override void OnContentClick(DataGridViewCellEventArgs e)
    {
        var grid = DataGridView;
        if (grid == null) return;
        var current = grid.CurrentCellAddress;
        if (current.X != ColumnIndex || current.Y != e.RowIndex || !grid.IsCurrentCellInEditMode) return;
        _editingState = _editingState switch
        {
            CheckState.Unchecked => CheckState.Checked,
            CheckState.Checked => ThreeState ? CheckState.Indeterminate : CheckState.Unchecked,
            _ => CheckState.Unchecked,
        };
        _editingValueChanged = true;
        grid.NotifyCurrentCellDirty(true);
        grid.Invalidate();
    }
}

/// <summary>A push button inside a cell; clicking it raises CellContentClick on the grid.</summary>
public partial class DataGridViewButtonCell : DataGridViewCell
{
    public FlatStyle FlatStyle
    {
        get;
        set => SetAppearance(ref field, value);
    } = FlatStyle.Standard;

    public override Type ValueType => base.ValueType;

    public bool UseColumnTextForButtonValue { get; set; }

    public override Type? EditType => null;

    protected override object? GetValue(int rowIndex) =>
        UseColumnTextForButtonValue && OwningColumn is DataGridViewButtonColumn column && (DataGridView == null || rowIndex != DataGridView.NewRowIndex)
            ? column.Text : base.GetValue(rowIndex);

    public override object Clone()
    {
        var copy = (DataGridViewButtonCell)base.Clone();
        copy.FlatStyle = FlatStyle;
        copy.UseColumnTextForButtonValue = UseColumnTextForButtonValue;
        return copy;
    }

    protected override void Paint(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates elementState, object? value, object? formattedValue, string? errorText,
        DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts) =>
        base.Paint(graphics, clipBounds, cellBounds, rowIndex, elementState, value, formattedValue, errorText,
            cellStyle, advancedBorderStyle, paintParts);

    private protected override void PaintContentForeground(Graphics graphics, Rectangle cellBounds, int rowIndex, bool selected,
        object? formattedValue, DataGridViewCellStyle cellStyle)
    {
        var face = ButtonBounds(cellBounds, cellStyle);
        if (face.Width <= 0 || face.Height <= 0) return;
        bool pressed = DataGridView?.IsCellPressed(this) == true;
        bool hot = DataGridView?.IsCellHot(this, rowIndex) == true;
        bool flat = FlatStyle == FlatStyle.Flat || FlatStyle == FlatStyle.Popup && !hot;
        var back = pressed ? Theme.ButtonFacePressed : hot ? Theme.ButtonFaceHot : flat ? cellStyle.BackColor : Theme.ButtonFace;
        using (var brush = new SolidBrush(back))
        {
            graphics.FillRectangle(brush, face);
        }
        using (var pen = new Pen(flat ? cellStyle.ForeColor : Theme.ButtonBorder))
        {
            graphics.DrawRectangle(pen, face.X, face.Y, face.Width - 1, face.Height - 1);
        }
        var text = formattedValue as string ?? formattedValue?.ToString();
        if (string.IsNullOrEmpty(text)) return;
        TextRenderer.DrawText(graphics, text, cellStyle.Font ?? DataGridView?.Font ?? Control.DefaultFont, face,
            cellStyle.ForeColor.IsEmpty ? Control.DefaultForeColor : cellStyle.ForeColor,
            DataGridView!.TranslateAlignment(cellStyle) | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>A cell that picks from a list; the drop-down is a real ComboBox hosted over the cell.</summary>
public partial class DataGridViewComboBoxCell : DataGridViewCell
{
    public FlatStyle FlatStyle
    {
        get;
        set => SetAppearance(ref field, value);
    } = FlatStyle.Standard;

    public override Type ValueType => base.ValueType;

    internal DataGridViewComboBoxColumn? TemplateOwner { get; set; }
    private ObjectCollection? _items;

    public virtual ObjectCollection Items => _items ??= new ObjectCollection(this);

    public virtual object? DataSource
    {
        get;
        set
        {
            if (ReferenceEquals(value, field)) return;
            if (value is not (null or IList or IListSource))
                throw new ArgumentException("Expected an IList or IListSource.", nameof(value));
            field = value;
            _items?.Reset(null);
            DataGridView?.InvalidateGridLayout();
        }
    }

    public virtual string DisplayMember { get; set; } = string.Empty;
    public virtual string ValueMember { get; set; } = string.Empty;
    public virtual bool AutoComplete { get; set; } = true;

    public virtual int DropDownWidth
    {
        get;
        set => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(DropDownWidth));
    } = 1;

    public virtual int MaxDropDownItems
    {
        get;
        set => field = value is >= 1 and <= 100 ? value : throw new ArgumentOutOfRangeException(nameof(MaxDropDownItems));
    } = 8;

    public bool DisplayStyleForCurrentCellOnly
    {
        get;
        set { field = value; DataGridView?.Invalidate(); }
    }

    public DataGridViewComboBoxDisplayStyle DisplayStyle
    {
        get;
        set => SetAppearance(ref field, value);
    } = DataGridViewComboBoxDisplayStyle.DropDownButton;

    public virtual bool Sorted
    {
        get;
        set
        {
            if (value && DataSource != null)
                throw new ArgumentException("Sorting is controlled by the bound data source.");
            if (field == value) return;
            if (value) _items?.Sort();
            field = value;
            DataGridView?.Invalidate();
        }
    }

    public override Type? EditType => typeof(DataGridViewComboBoxEditingControl);

    internal IList EditItems => _items?.Inner ?? Array.Empty<object>();

    internal void CopyItemsFrom(DataGridViewComboBoxCell source)
    {
        if (source._items == null && _items == null) return;
        Items.Reset(source._items);
    }

    /// <summary>The items to pick from: the data source's list, or the items.</summary>
    private IList PickList
    {
        get
        {
            if (DataSource != null)
            {
                var list = DataGridView?.BindingContext is { } context
                    ? (context[DataSource] as CurrencyManager)?.List
                    : ListBindingHelper.GetList(DataSource) as IList;
                if (list != null) return list;
            }
            return EditItems;
        }
    }

    private object? ItemMember(object? item, string member)
    {
        if (item == null || string.IsNullOrEmpty(member)) return item;
        var property = TypeDescriptor.GetProperties(item).Find(new BindingMemberInfo(member).BindingField, true);
        return property == null ? item : property.GetValue(item);
    }

    private string ItemText(object? item) => Convert.ToString(ItemMember(item, DisplayMember), CultureInfo.CurrentCulture) ?? string.Empty;

    /// <summary>
    /// The text of the item whose value (ValueMember) is <paramref name="value"/>, as WinForms shows it. A value that
    /// is in no item is an error (WinForms' "DataGridViewComboBoxCell value is not valid.", through DataError).
    /// </summary>
    private protected override object? FormatValue(object? value, int rowIndex, DataGridViewCellStyle cellStyle,
        TypeConverter? valueTypeConverter, TypeConverter? formattedValueTypeConverter, DataGridViewDataErrorContexts context)
    {
        if (value == null || value == DBNull.Value)
        {
            return base.FormatValue(value, rowIndex, cellStyle, valueTypeConverter, formattedValueTypeConverter, context);
        }
        var list = PickList;
        if (list.Count == 0 && DataSource == null && string.IsNullOrEmpty(ValueMember))
        {
            return base.FormatValue(value, rowIndex, cellStyle, valueTypeConverter, formattedValueTypeConverter, context);
        }
        foreach (var item in list)
        {
            if (Equals(ItemMember(item, ValueMember), value)) return ItemText(item);
        }
        throw new ArgumentException("DataGridViewComboBoxCell value is not valid.");
    }

    /// <summary>The picked text back to the value: the ValueMember of the item with that text.</summary>
    public override object? ParseFormattedValue(object? formattedValue, DataGridViewCellStyle cellStyle,
        TypeConverter? formattedValueTypeConverter, TypeConverter? valueTypeConverter)
    {
        ArgumentNullException.ThrowIfNull(cellStyle);
        if (formattedValue is string text)
        {
            if (text.Length == 0 || Equals(text, cellStyle.NullValue))
            {
                return cellStyle.DataSourceNullValue == DBNull.Value ? Formatter.GetDefaultDataSourceNullValue(ValueType) : cellStyle.DataSourceNullValue;
            }
            foreach (var item in PickList)
            {
                if (string.Equals(ItemText(item), text, StringComparison.CurrentCultureIgnoreCase)) return ItemMember(item, ValueMember);
            }
        }
        return base.ParseFormattedValue(formattedValue, cellStyle, formattedValueTypeConverter, valueTypeConverter);
    }

    /// <summary>The combo box gets the items (or the data source), and the item with the cell's text is selected.</summary>
    public override void InitializeEditingControl(int rowIndex, object? initialFormattedValue, DataGridViewCellStyle dataGridViewCellStyle)
    {
        base.InitializeEditingControl(rowIndex, initialFormattedValue, dataGridViewCellStyle);
        if (DataGridView!.EditingControl is not ComboBox comboBox) return;
        comboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        comboBox.FormattingEnabled = true;
        comboBox.MaxDropDownItems = MaxDropDownItems;
        comboBox.DataSource = null;
        comboBox.Sorted = DataSource == null && Sorted;
        comboBox.DropDownWidth = DropDownWidth == 1 ? Math.Max(1, OwningColumn?.Width ?? comboBox.Width) : DropDownWidth;
        comboBox.FlatStyle = FlatStyle;
        comboBox.AutoCompleteMode = AutoComplete ? AutoCompleteMode.Append : AutoCompleteMode.None;
        comboBox.AutoCompleteSource = AutoComplete ? AutoCompleteSource.ListItems : AutoCompleteSource.None;
        comboBox.ValueMember = string.Empty;
        comboBox.DisplayMember = string.Empty;
        comboBox.Items.Clear();
        if (DataSource != null)
        {
            comboBox.DataSource = DataSource;
            comboBox.DisplayMember = DisplayMember;
            comboBox.ValueMember = ValueMember;
        }
        else
        {
            comboBox.DisplayMember = DisplayMember;
            comboBox.ValueMember = ValueMember;
            foreach (var item in EditItems) if (item != null) comboBox.Items.Add(item);
        }
        comboBox.SelectedIndex = initialFormattedValue is string text ? comboBox.FindStringExact(text) : -1;
    }

    public override void DetachEditingControl()
    {
        if (DataGridView?.EditingControl is ComboBox comboBox)
        {
            comboBox.DataSource = null;
            comboBox.Items.Clear();
        }
        base.DetachEditingControl();
    }

    /// <summary>F4 and Alt+Down open the list (WinForms); typing selects by the first letters.</summary>
    public override bool KeyEntersEditMode(KeyEventArgs e) =>
        ((char.IsLetterOrDigit((char)e.KeyCode) && !(e.KeyCode >= Keys.F1 && e.KeyCode <= Keys.F24))
            || (e.KeyCode >= Keys.NumPad0 && e.KeyCode <= Keys.Divide)
            || (e.KeyCode >= Keys.OemSemicolon && e.KeyCode <= Keys.Oem102)
            || (e.KeyCode == Keys.Space && !e.Shift)
            || e.KeyCode == Keys.F4
            || ((e.KeyCode == Keys.Down || e.KeyCode == Keys.Up) && e.Alt))
        && (!e.Alt || e.KeyCode is Keys.Down or Keys.Up) && !e.Control;

    public override object Clone()
    {
        var copy = (DataGridViewComboBoxCell)base.Clone();
        copy.AutoComplete = AutoComplete;
        copy.DisplayStyle = DisplayStyle;
        copy.DropDownWidth = DropDownWidth;
        copy.FlatStyle = FlatStyle;
        copy.Sorted = Sorted;
        copy.CopyItemsFrom(this);
        copy.DataSource = DataSource;
        copy.DisplayMember = DisplayMember;
        copy.ValueMember = ValueMember;
        copy.MaxDropDownItems = MaxDropDownItems;
        copy.DisplayStyleForCurrentCellOnly = DisplayStyleForCurrentCellOnly;
        return copy;
    }

    protected override void Paint(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates elementState, object? value, object? formattedValue, string? errorText,
        DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts) =>
        base.Paint(graphics, clipBounds, cellBounds, rowIndex, elementState, value, formattedValue, errorText,
            cellStyle, advancedBorderStyle, paintParts);

    private protected override void PaintContentForeground(Graphics graphics, Rectangle cellBounds, int rowIndex, bool selected,
        object? formattedValue, DataGridViewCellStyle cellStyle)
    {
        var display = DisplayStyleForCurrentCellOnly && DataGridView?.CurrentCell != this
            ? DataGridViewComboBoxDisplayStyle.Nothing : DisplayStyle;
        var textBounds = cellBounds;
        if (display != DataGridViewComboBoxDisplayStyle.Nothing)
        {
            bool rtl = DataGridView?.RightToLeft == RightToLeft.Yes;
            var arrow = new Rectangle(rtl ? cellBounds.X + 1 : cellBounds.Right - 18, cellBounds.Y + 1,
                16, Math.Max(0, cellBounds.Height - 3));
            bool hot = DataGridView?.IsCellHot(this, rowIndex) == true;
            bool flat = FlatStyle == FlatStyle.Flat || (FlatStyle == FlatStyle.Popup && !hot);
            using var pen = new Pen(Theme.ButtonBorder);
            if (display == DataGridViewComboBoxDisplayStyle.ComboBox)
                graphics.DrawRectangle(pen, cellBounds.X, cellBounds.Y, cellBounds.Width - 2, cellBounds.Height - 2);
            if (!flat)
            {
                using var background = new SolidBrush(hot ? Theme.ButtonFaceHot : Theme.ButtonFace);
                graphics.FillRectangle(background, arrow);
                graphics.DrawRectangle(pen, arrow.X, arrow.Y, arrow.Width - 1, Math.Max(0, arrow.Height - 1));
            }
            var middle = new Point(arrow.Left + arrow.Width / 2, arrow.Top + arrow.Height / 2);
            using var brush = new SolidBrush(flat && selected ? cellStyle.SelectionForeColor : SystemColors.ControlText);
            graphics.FillPolygon(brush, new[]
            {
                new Point(middle.X - 3, middle.Y - 2), new Point(middle.X + 3, middle.Y - 2), new Point(middle.X, middle.Y + 2),
            });
            textBounds.Width = Math.Max(0, textBounds.Width - 18);
            if (rtl) textBounds.X += 18;
        }
        if (textBounds.Width > 4)
            base.PaintContentForeground(graphics, textBounds, rowIndex, selected, formattedValue, cellStyle);
    }

    public class ObjectCollection : IList
    {
        private readonly List<object> _items = new();
        private readonly DataGridViewComboBoxCell _owner;

        public ObjectCollection(DataGridViewComboBoxCell owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

        internal IList Inner => _items;

        public int Count => _items.Count;
        public bool IsReadOnly => false;
        public bool IsFixedSize => false;
        public bool IsSynchronized => false;
        public object SyncRoot => this;

        private void CheckMutable()
        {
            if (_owner.DataSource != null) throw new ArgumentException("Cannot modify items while a data source is assigned.");
        }

        private void Changed()
        {
            _owner.TemplateOwner?.ReplicateItems();
            _owner.DataGridView?.InvalidateGridLayout();
        }

        internal void Sort() => _items.Sort((x, y) => string.Compare(_owner.ItemText(x), _owner.ItemText(y), StringComparison.CurrentCulture));

        internal void Reset(ObjectCollection? source)
        {
            if (ReferenceEquals(this, source)) return;
            _items.Clear();
            if (source != null) _items.AddRange(source._items);
        }

        public virtual object? this[int index]
        {
            get => _items[index];
            set
            {
                CheckMutable();
                ArgumentNullException.ThrowIfNull(value);
                _items[index] = value;
                Changed();
            }
        }

        public int Add(object? item)
        {
            CheckMutable();
            ArgumentNullException.ThrowIfNull(item);
            int index = _items.Count;
            if (_owner.Sorted)
            {
                var text = _owner.ItemText(item);
                int low = 0;
                while (low < index)
                {
                    int mid = low + (index - low) / 2;
                    if (string.Compare(_owner.ItemText(_items[mid]), text, StringComparison.CurrentCulture) <= 0) low = mid + 1;
                    else index = mid;
                }
            }
            _items.Insert(index, item);
            Changed();
            return index;
        }

        public void AddRange(ObjectCollection value)
        {
            ArgumentNullException.ThrowIfNull(value);
            AddRange(value._items.ToArray());
        }

        public void AddRange(params object[] items)
        {
            CheckMutable();
            ArgumentNullException.ThrowIfNull(items);
            foreach (var item in items) ArgumentNullException.ThrowIfNull(item);
            _items.AddRange(items);
            if (_owner.Sorted) Sort();
            Changed();
        }

        public void Clear()
        {
            CheckMutable();
            _items.Clear();
            Changed();
        }

        public bool Contains(object? value) => value != null && _items.Contains(value);
        public void CopyTo(object[] destination, int arrayIndex) => _items.CopyTo(destination, arrayIndex);
        public void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
        public IEnumerator GetEnumerator() => _items.GetEnumerator();
        public int IndexOf(object? value) => value == null ? -1 : _items.IndexOf(value);

        public void Insert(int index, object? item)
        {
            CheckMutable();
            ArgumentNullException.ThrowIfNull(item);
            if (_owner.Sorted) { Add(item); return; }
            _items.Insert(index, item);
            Changed();
        }

        public void Remove(object? value)
        {
            CheckMutable();
            if (value != null && _items.Remove(value)) Changed();
        }

        public void RemoveAt(int index)
        {
            CheckMutable();
            _items.RemoveAt(index);
            Changed();
        }
    }
}

/// <summary>A cell that shows an image scaled into its bounds.</summary>
public partial class DataGridViewImageCell : DataGridViewCell
{
    private static readonly Lazy<Icon> s_missingIcon = new(() => new Icon(SystemIcons.Error, 16, 16));
    private static readonly Lazy<Bitmap> s_missingImage = new(() => s_missingIcon.Value.ToBitmap());
    internal static object DefaultImage(bool icon) => icon ? s_missingIcon.Value : s_missingImage.Value;

    public DataGridViewImageCell() { }

    public DataGridViewImageCell(bool valueIsIcon) => ValueIsIcon = valueIsIcon;

    public bool ValueIsIcon
    {
        get;
        set { field = value; DataGridView?.InvalidateGridLayout(); }
    }

    public DataGridViewImageCellLayout ImageLayout
    {
        get;
        set => SetAppearance(ref field, value);
    } = DataGridViewImageCellLayout.Normal;

    protected override object? GetValue(int rowIndex)
    {
        var value = base.GetValue(rowIndex);
        if (value != null || OwningColumn is not DataGridViewImageColumn column) return value;
        return ValueIsIcon ? column.Icon : column.Image;
    }

    public string Description { get; set; } = string.Empty;

    internal override Type DefaultValueType => ValueIsIcon ? typeof(Icon) : typeof(Image);

    public override Type FormattedValueType => DefaultValueType;

    protected override object? GetFormattedValue(object? value, int rowIndex, ref DataGridViewCellStyle cellStyle,
        TypeConverter? valueTypeConverter, TypeConverter? formattedValueTypeConverter, DataGridViewDataErrorContexts context)
    {
        var result = base.GetFormattedValue(value, rowIndex, ref cellStyle, valueTypeConverter, formattedValueTypeConverter, context);
        return result == null || FormattedValueType.IsInstanceOfType(result) ? result : DefaultImage(ValueIsIcon);
    }

    public override Type? EditType => null;

    private protected override object? FormatValue(object? value, int rowIndex, DataGridViewCellStyle cellStyle,
        TypeConverter? valueTypeConverter, TypeConverter? formattedValueTypeConverter, DataGridViewDataErrorContexts context) =>
        value switch
        {
            Image image => image,
            Icon icon when ValueIsIcon => icon,
            Icon icon => icon.ToBitmap(),
            byte[] bytes => ImageFromBytes(bytes),
            null or DBNull => cellStyle.NullValue is Image or Icon ? cellStyle.NullValue : null,
            _ => throw new FormatException("The cell value cannot be displayed as an image."),
        };

    private static Image? ImageFromBytes(byte[] bytes)
    {
        try
        {
            using var stream = new System.IO.MemoryStream(bytes);
            return Image.FromStream(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public override object Clone()
    {
        var copy = (DataGridViewImageCell)base.Clone();
        copy.ValueIsIcon = ValueIsIcon;
        copy.ImageLayout = ImageLayout;
        copy.Description = Description;
        return copy;
    }

    protected override Rectangle GetContentBounds(Graphics graphics, DataGridViewCellStyle cellStyle, int rowIndex) =>
        DataGridView == null ? Rectangle.Empty : ImageBounds(new Rectangle(Point.Empty, GetSize(rowIndex)),
            GetEditedFormattedValue(rowIndex, DataGridViewDataErrorContexts.Formatting), cellStyle);

    private Rectangle ImageBounds(Rectangle cellBounds, object? value, DataGridViewCellStyle style)
    {
        var size = value switch { Image image => image.Size, Icon icon => icon.Size, _ => Size.Empty };
        if (size.Width <= 0 || size.Height <= 0) return Rectangle.Empty;
        var area = InnerBounds(cellBounds, style);
        if (area.Width <= 0 || area.Height <= 0) return Rectangle.Empty;
        var layout = ImageLayout == DataGridViewImageCellLayout.NotSet && OwningColumn is DataGridViewImageColumn column
            ? column.ImageLayout : ImageLayout;
        if (layout == DataGridViewImageCellLayout.Stretch) return area;
        if (layout == DataGridViewImageCellLayout.Zoom)
        {
            double ratio = Math.Min((double)area.Width / size.Width, (double)area.Height / size.Height);
            size = new Size(Math.Max(1, (int)(ratio * size.Width)), Math.Max(1, (int)(ratio * size.Height)));
        }
        var flags = DataGridView?.TranslateAlignment(style) ?? (TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return Place(area, size, flags);
    }

    protected override void Paint(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates elementState, object? value, object? formattedValue, string? errorText,
        DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts) =>
        base.Paint(graphics, clipBounds, cellBounds, rowIndex, elementState, value, formattedValue, errorText,
            cellStyle, advancedBorderStyle, paintParts);

    private protected override void PaintContentForeground(Graphics graphics, Rectangle cellBounds, int rowIndex, bool selected,
        object? formattedValue, DataGridViewCellStyle cellStyle)
    {
        var destination = ImageBounds(cellBounds, formattedValue, cellStyle);
        if (destination.IsEmpty) return;
        if (formattedValue is Image image) graphics.DrawImage(image, destination);
        else if (formattedValue is Icon icon) graphics.DrawIcon(icon, destination);
    }
}

/// <summary>A cell whose text is a link; clicking it raises CellContentClick.</summary>
public partial class DataGridViewLinkCell : DataGridViewCell
{
    public override Type ValueType => base.ValueType;

    protected override bool MouseMoveUnsharesRow(DataGridViewCellMouseEventArgs e) =>
        GetContentBounds(e.RowIndex).Contains(e.Location);

    internal static Color DefaultLinkColor => Color.FromArgb(0, 0, 255);
    public Color LinkColor { get; set; } = DefaultLinkColor;
    public Color ActiveLinkColor { get; set; } = Color.Red;
    public Color VisitedLinkColor { get; set; } = Theme.LinkVisited;
    public bool LinkVisited { get; set; }
    public bool TrackVisitedState { get; set; } = true;
    public LinkBehavior LinkBehavior { get; set => SetAppearance(ref field, value); } = LinkBehavior.SystemDefault;
    public bool UseColumnTextForLinkValue { get; set; }

    public override Type? EditType => null;

    protected override object? GetValue(int rowIndex) =>
        UseColumnTextForLinkValue && OwningColumn is DataGridViewLinkColumn column && (DataGridView == null || rowIndex != DataGridView.NewRowIndex)
            ? column.Text : base.GetValue(rowIndex);

    public override object Clone()
    {
        var copy = (DataGridViewLinkCell)base.Clone();
        copy.LinkColor = LinkColor;
        copy.ActiveLinkColor = ActiveLinkColor;
        copy.VisitedLinkColor = VisitedLinkColor;
        copy.TrackVisitedState = TrackVisitedState;
        copy.LinkBehavior = LinkBehavior;
        copy.UseColumnTextForLinkValue = UseColumnTextForLinkValue;
        return copy;
    }

    private protected override void PaintContentForeground(Graphics graphics, Rectangle cellBounds, int rowIndex, bool selected,
        object? formattedValue, DataGridViewCellStyle cellStyle)
    {
        var text = formattedValue as string ?? formattedValue?.ToString();
        if (string.IsNullOrEmpty(text)) return;
        var baseFont = cellStyle.Font ?? DataGridView?.Font ?? Control.DefaultFont;
        bool hot = DataGridView?.IsCellHot(this, rowIndex) == true;
        bool underline = LinkBehavior is LinkBehavior.SystemDefault or LinkBehavior.AlwaysUnderline ||
            LinkBehavior == LinkBehavior.HoverUnderline && hot;
        using var decorated = underline && !baseFont.Underline ? new Font(baseFont, baseFont.Style | FontStyle.Underline) : null;
        TextRenderer.DrawText(graphics, text, decorated ?? baseFont, ContentRectangle(cellBounds, cellStyle),
            DataGridView?.IsCellPressed(this) == true ? ActiveLinkColor : LinkVisited ? VisitedLinkColor : LinkColor,
            DataGridView!.TranslateAlignment(cellStyle) | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    protected override void OnContentClick(DataGridViewCellEventArgs e)
    {
        if (TrackVisitedState) LinkVisited = true;
    }
}

/// <summary>A header has its own value, independent of the bound or virtual cells of its row.</summary>
public partial class DataGridViewHeaderCell : DataGridViewCell
{
    protected override void Paint(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates dataGridViewElementState, object? value, object? formattedValue, string? errorText,
        DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts)
    {
        DataGridView?.PaintHeaderContents(graphics, this, rowIndex, cellBounds, dataGridViewElementState, formattedValue, errorText, cellStyle, paintParts);
        if ((paintParts & DataGridViewPaintParts.Border) != 0)
            PaintBorder(graphics, clipBounds, cellBounds, cellStyle, advancedBorderStyle);
    }

    protected override Size GetSize(int rowIndex) => DataGridView is { } grid
        ? new Size(OwningColumn?.Width ?? grid.RowHeadersWidth, OwningRow?.HeightAt(rowIndex) ?? grid.ColumnHeadersHeight)
        : new Size(-1, -1);

    protected ButtonState ButtonState => DataGridView?.IsCellPressed(this) == true ? ButtonState.Pushed : ButtonState.Normal;

    private object? _headerValue;
    private Type _valueType = typeof(object);

    public override object? Value
    {
        get => _headerValue;
        set
        {
            if (Equals(_headerValue, value)) return;
            _headerValue = value;
            DataGridView?.NotifyCellValueChanged(ColumnIndex, RowIndex);
        }
    }

    public override bool Displayed => Visible && DataGridView?.Created == true &&
        (OwningColumn?.Displayed ?? OwningRow?.Displayed ?? true);
    public override bool Visible => OwningColumn is { } column
        ? column.Visible && DataGridView?.ColumnHeadersVisible == true
        : OwningRow is { } row ? row.Visible && DataGridView?.RowHeadersVisible == true
        : DataGridView is { ColumnHeadersVisible: true, RowHeadersVisible: true };
    public override bool Frozen => OwningColumn?.Frozen ?? OwningRow?.Frozen ?? (DataGridView != null);
    public override bool Resizable => OwningColumn?.Resizable == DataGridViewTriState.True ||
        OwningRow?.Resizable == DataGridViewTriState.True || (OwningRow == null && OwningColumn == null && DataGridView != null);
    public override bool ReadOnly
    {
        get => true;
        set => throw new InvalidOperationException("The read-only state of a header cell cannot be changed.");
    }
    public override bool Selected
    {
        get => OwningColumn?.Selected ?? OwningRow?.Selected ?? false;
        set => throw new InvalidOperationException("The selected state of a header cell cannot be changed.");
    }
    public override Type ValueType { get => _valueType; set => _valueType = value ?? typeof(object); }
    public override Type FormattedValueType => typeof(string);

    public override object Clone()
    {
        var copy = (DataGridViewHeaderCell)base.Clone();
        copy._headerValue = _headerValue;
        copy._valueType = _valueType;
        return copy;
    }

    public override string ToString() => $"DataGridViewHeaderCell {{ ColumnIndex={ColumnIndex}, RowIndex={RowIndex} }}";
}

public partial class DataGridViewColumnHeaderCell : DataGridViewHeaderCell
{
    public SortOrder SortGlyphDirection { get; set; } = SortOrder.None;

    internal string HeaderText => base.Value as string ?? string.Empty;

    public override object? Value
    {
        get => base.Value ?? OwningColumn?.Name;
        set => base.Value = value;
    }
}

public partial class DataGridViewRowHeaderCell : DataGridViewHeaderCell
{
    protected override void Paint(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates cellState, object? value, object? formattedValue, string? errorText,
        DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts) =>
        base.Paint(graphics, clipBounds, cellBounds, rowIndex, cellState, value, formattedValue, errorText,
            cellStyle, advancedBorderStyle, paintParts);
}

public partial class DataGridViewTopLeftHeaderCell : DataGridViewColumnHeaderCell
{
    protected override void Paint(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates cellState, object? value, object? formattedValue, string? errorText,
        DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts) =>
        base.Paint(graphics, clipBounds, cellBounds, rowIndex, cellState, value, formattedValue, errorText,
            cellStyle, advancedBorderStyle, paintParts);
}
