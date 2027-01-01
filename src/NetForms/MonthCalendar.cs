using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms;

public enum Day
{
    Monday = 0,
    Tuesday = 1,
    Wednesday = 2,
    Thursday = 3,
    Friday = 4,
    Saturday = 5,
    Sunday = 6,
    Default = 7,
}

/// <summary>A range of dates: what a MonthCalendar has selected.</summary>
[TypeConverter(typeof(SelectionRangeConverter))]
public sealed class SelectionRange
{
    public SelectionRange() { }

    public SelectionRange(DateTime lower, DateTime upper)
    {
        if (lower < upper)
        {
            Start = lower.Date;
            End = upper.Date;
        }
        else
        {
            Start = upper.Date;
            End = lower.Date;
        }
    }

    public SelectionRange(SelectionRange range)
    {
        ArgumentNullException.ThrowIfNull(range);
        Start = range.Start;
        End = range.End;
    }

    public DateTime Start { get; set; } = DateTime.MinValue.Date;

    public DateTime End { get; set; } = DateTime.MaxValue.Date;

    public override string ToString() => $"SelectionRange: Start: {Start}, End: {End}";
}

public class DateRangeEventArgs : EventArgs
{
    public DateRangeEventArgs(DateTime start, DateTime end)
    {
        Start = start;
        End = end;
    }

    public DateTime Start { get; }
    public DateTime End { get; }
}

public delegate void DateRangeEventHandler(object? sender, DateRangeEventArgs e);

/// <summary>
/// A calendar with up to twelve months, the
/// title with previous/next arrows, the day grid with the neighbouring months' days, today circled and
/// the "Today:" line, a range selection up to MaxSelectionCount days, bolded dates, the keyboard
/// (arrows, Page Up/Down, Home/End, Shift to extend).
/// </summary>
[DefaultProperty("SelectionRange")]
[DefaultEvent("DateChanged")]
[DefaultBindingProperty("SelectionRange")]
public class MonthCalendar : Control
{
    protected override ImeMode DefaultImeMode => ImeMode.Disable;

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
    public new ImeMode ImeMode
    {
        get => base.ImeMode;
        set => base.ImeMode = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Padding Padding
    {
        get => base.Padding;
        set => base.Padding = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Localizable(false)]
    public new Size Size
    {
        get => base.Size;
        set => base.Size = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public override string Text
    {
        get => base.Text;
        set => base.Text = value ?? string.Empty;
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
    public new event EventHandler? Click
    {
        add => base.Click += value;
        remove => base.Click -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? DoubleClick
    {
        add => base.DoubleClick += value;
        remove => base.DoubleClick -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? ImeModeChanged
    {
        add => base.ImeModeChanged += value;
        remove => base.ImeModeChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event MouseEventHandler? MouseClick
    {
        add => base.MouseClick += value;
        remove => base.MouseClick -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event MouseEventHandler? MouseDoubleClick
    {
        add => base.MouseDoubleClick += value;
        remove => base.MouseDoubleClick -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? PaddingChanged
    {
        add => base.PaddingChanged += value;
        remove => base.PaddingChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event PaintEventHandler? Paint
    {
        add => base.Paint += value;
        remove => base.Paint -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? TextChanged
    {
        add => base.TextChanged += value;
        remove => base.TextChanged -= value;
    }

    private const int DefaultMaxSelectionCount = 7;
    private const Day DefaultFirstDayOfWeek = Day.Default;
    private const int DefaultScrollChange = 0;
    private const int Inset = 4;
    private const int MonthGap = 6;
    private const int OuterBorder = 2;

    private static readonly DateTime s_minDate = new(1753, 1, 1);
    private static readonly DateTime s_maxDate = new(9998, 12, 31);

    private DateTime _selectionStart;
    private DateTime _selectionEnd;
    private DateTime _anchor;
    private DateTime _displayMonth;
    private int _maxSelectionCount = DefaultMaxSelectionCount;
    private DateTime _minDate = s_minDate;
    private DateTime _maxDate = s_maxDate;
    private DateTime? _todayDate;
    private bool _showToday = true;
    private bool _showTodayCircle = true;
    private bool _showWeekNumbers;
    private Day _firstDayOfWeek = DefaultFirstDayOfWeek;
    private int _scrollChange = DefaultScrollChange;
    private Size _dimensions = new(1, 1);
    private readonly List<DateTime> _bolded = new();
    private readonly List<DateTime> _annuallyBolded = new();
    private readonly List<DateTime> _monthlyBolded = new();
    private Color _titleBackColor = SystemColors.ActiveCaption;
    private Color _titleForeColor = SystemColors.ActiveCaptionText;
    private Color _trailingForeColor = SystemColors.GrayText;

    public MonthCalendar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.ResizeRedraw, true);
        _selectionStart = _selectionEnd = _anchor = DateTime.Today;
        _displayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        TabStop = true;
    }

    // The pre-creation metrics are the WinForms design-time dimensions.
    // Once created, use the day cells and a shared footer for the actual grid.
    private static readonly Size s_designMonth = new(176, 153);
    protected override Size DefaultSize => s_designMonth + new Size(OuterBorder, OuterBorder);

    protected override Padding DefaultMargin => new(9);

    [Browsable(false)]
    [Category("Appearance")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Size SingleMonthSize
    {
        get
        {
            if (!IsHandleCreated) return s_designMonth;
            var (cell, row) = CellSize();
            return new Size(2 * Inset + (_showWeekNumbers ? 8 : 7) * cell,
                2 * Inset + TitleHeight + 7 * row + (_showToday ? row + 1 : 0));
        }
    }

    private (int Cell, int Row)? _cellSize;
    private (int Cell, int Row) CellSize()
    {
        if (_cellSize is { } cached) return cached;
        int digits = TextRenderer.MeasureText("88", Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;
        _cellSize = (Math.Max(22, digits + 5), Math.Max(16, Font.Height));
        return _cellSize.Value;
    }

    private int TitleHeight => CellSize().Row + 7;

    protected override void OnHandleCreated(EventArgs e)
    {
        ResizeCalendar();
        base.OnHandleCreated(e);
    }

    // --- selection ----------------------------------------------------------------------------------------

    [Category("Behavior")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Description("The start date in a range of dates selected in a month calendar control.")]
    public DateTime SelectionStart
    {
        get => _selectionStart;
        set => SetSelection(value, value > _selectionEnd || (_selectionEnd - value).Days >= _maxSelectionCount ? value : _selectionEnd);
    }

    [Category("Behavior")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Description("The end date in a range of dates selected in a month calendar control.")]
    public DateTime SelectionEnd
    {
        get => _selectionEnd;
        set => SetSelection(value < _selectionStart || (value - _selectionStart).Days >= _maxSelectionCount ? value : _selectionStart, value);
    }

    [Category("Behavior")]
    [Description("The range of dates selected in a month calendar control.")]
    [Bindable(true)]
    public SelectionRange SelectionRange
    {
        get => new(_selectionStart, _selectionEnd);
        set => SetSelectionRange(value.Start, value.End);
    }

    internal bool ShouldSerializeSelectionRange() => _selectionStart != DateTime.Today || _selectionEnd != DateTime.Today;

    public void SetDate(DateTime date) => SetSelectionRange(date, date);

    public void SetSelectionRange(DateTime date1, DateTime date2)
    {
        if (date1 < _minDate || date1 > _maxDate) throw new ArgumentOutOfRangeException(nameof(date1));
        if (date2 < _minDate || date2 > _maxDate) throw new ArgumentOutOfRangeException(nameof(date2));
        if (date1 > date2) (date1, date2) = (date2, date1);
        // A range longer than MaxSelectionCount keeps its start (WinForms).
        if ((date2.Date - date1.Date).Days >= _maxSelectionCount) date2 = date1.Date.AddDays(_maxSelectionCount - 1);
        SetSelection(date1, date2);
    }

    private void SetSelection(DateTime start, DateTime end)
    {
        start = Clamp(start.Date);
        end = Clamp(end.Date);
        if (start == _selectionStart && end == _selectionEnd) return;
        _selectionStart = start;
        _selectionEnd = end;
        _anchor = start;
        EnsureVisible(start);
        Invalidate();
        OnDateChanged(new DateRangeEventArgs(start, end));
    }

    private DateTime Clamp(DateTime d) => d < _minDate ? _minDate.Date : d > _maxDate ? _maxDate.Date : d;

    private void EnsureVisible(DateTime date)
    {
        var month = MonthStart(date);
        if (month >= _displayMonth && month < _displayMonth.AddMonths(MonthCount)) return;
        if (month > _displayMonth) month = month.AddMonths(1 - MonthCount);
        if (month != _displayMonth)
        {
            _displayMonth = month;
            Invalidate();
        }
    }

    [Category("Behavior")]
    [DefaultValue(DefaultMaxSelectionCount)]
    [Description("The total number of days that can be selected for the control.")]
    public int MaxSelectionCount
    {
        get => _maxSelectionCount;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxSelectionCount = value;
        }
    }

    [Category("Behavior")]
    [Description("The minimum date that can be selected for a month calendar control.")]
    public DateTime MinDate
    {
        get => _minDate;
        set
        {
            if (value < s_minDate) throw new ArgumentOutOfRangeException(nameof(value));
            if (value > _maxDate) throw new ArgumentOutOfRangeException(nameof(value));
            _minDate = value;
            if (_selectionStart < value) SetSelection(value, _selectionEnd < value ? value : _selectionEnd);
            Invalidate();
        }
    }

    internal bool ShouldSerializeMinDate() => _minDate != s_minDate;

    [Category("Behavior")]
    [Description("The maximum date that can be selected for a month calendar control.")]
    public DateTime MaxDate
    {
        get => _maxDate;
        set
        {
            if (value > s_maxDate) throw new ArgumentOutOfRangeException(nameof(value));
            if (value < _minDate) throw new ArgumentOutOfRangeException(nameof(value));
            _maxDate = value;
            if (_selectionEnd > value) SetSelection(_selectionStart > value ? value : _selectionStart, value);
            Invalidate();
        }
    }

    internal bool ShouldSerializeMaxDate() => _maxDate != s_maxDate;

    [Category("Behavior")]
    [Description("The current day.")]
    public DateTime TodayDate
    {
        get => (_todayDate ?? DateTime.Today).Date;
        set
        {
            _todayDate = value.Date;
            Invalidate();
        }
    }

    [Browsable(false)]
    [Category("Behavior")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool TodayDateSet => _todayDate.HasValue;

    internal bool ShouldSerializeTodayDate() => _todayDate.HasValue;

    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Indicates whether the month calendar control will display the \"today\" date at the bottom of the control.")]
    public bool ShowToday
    {
        get => _showToday;
        set
        {
            if (_showToday == value) return;
            _showToday = value;
            ResizeCalendar();
        }
    }

    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Indicates whether the month calendar control will circle the \"today\" date.")]
    public bool ShowTodayCircle
    {
        get => _showTodayCircle;
        set
        {
            _showTodayCircle = value;
            Invalidate();
        }
    }

    [Category("Behavior")]
    [Localizable(true)]
    [DefaultValue(false)]
    [Description("Indicates whether the month calendar control will display week numbers (1 to 52) to the left of each row of days.")]
    public bool ShowWeekNumbers
    {
        get => _showWeekNumbers;
        set
        {
            if (_showWeekNumbers == value) return;
            _showWeekNumbers = value;
            ResizeCalendar();
        }
    }

    [Category("Behavior")]
    [Localizable(true)]
    [DefaultValue(DefaultFirstDayOfWeek)]
    [Description("The first day of the week.")]
    public Day FirstDayOfWeek
    {
        get => _firstDayOfWeek;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(Day));
            _firstDayOfWeek = value;
            Invalidate();
        }
    }

    [Category("Behavior")]
    [DefaultValue(DefaultScrollChange)]
    [Description("The number of months that a single click on a next/previous button moves the display by.")]
    public int ScrollChange
    {
        get => _scrollChange;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 20000);
            _scrollChange = value;
        }
    }

    [Category("Appearance")]
    [Localizable(true)]
    [Description("The number of rows and columns of months in a month calendar.")]
    public Size CalendarDimensions
    {
        get => _dimensions;
        set => SetCalendarDimensions(value.Width, value.Height);
    }

    private const int MaxMonths = 12;
    private int MonthCount => _dimensions.Width * _dimensions.Height;

    public void SetCalendarDimensions(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(x);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(y);
        var dimensions = LimitDimensions(x, y);
        if (dimensions == _dimensions) return;
        _dimensions = dimensions;
        EnsureVisible(_selectionStart);
        ResizeCalendar();
    }

    private static Size LimitDimensions(int x, int y)
    {
        x = Math.Min(x, MaxMonths);
        y = Math.Min(y, MaxMonths);
        while (x * y > MaxMonths)
        {
            if (x > y) x--;
            else y--;
        }
        return new Size(x, y);
    }

    private int FooterHeight => TextRenderer.CellHeight(Font) + 4;
    private int MonthHeight => Math.Max(1, SingleMonthSize.Height - (_showToday ? FooterHeight : 0));
    private int ColumnPitch => SingleMonthSize.Width + MonthGap;
    private int RowPitch => MonthHeight + MonthGap;
    private Size CalendarSize => new(_dimensions.Width * ColumnPitch - MonthGap + OuterBorder,
        _dimensions.Height * RowPitch - MonthGap + FooterHeight + OuterBorder);

    private void ResizeCalendar()
    {
        Size = CalendarSize;
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        _cellSize = null;
        base.OnFontChanged(e);
        ResizeCalendar();
    }

    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if ((specified & BoundsSpecified.Size) != 0 && (width != Width || height != Height))
        {
            var dimensions = LimitDimensions(
                (int)Math.Max(1, ((long)width + MonthGap - OuterBorder) / ColumnPitch),
                (int)Math.Max(1, ((long)height + MonthGap - OuterBorder - FooterHeight) / RowPitch));
            if (dimensions != _dimensions)
            {
                _dimensions = dimensions;
                EnsureVisible(_selectionStart);
            }
            var size = CalendarSize;
            width = size.Width;
            height = size.Height;
        }
        base.SetBoundsCore(x, y, width, height, specified);
    }

    private bool _rightToLeftLayout;

    [Category("Appearance")]
    [Description("Mirror the calendar layout for right-to-left languages.")]
    [DefaultValue(false)]
    [Localizable(true)]
    public virtual bool RightToLeftLayout
    {
        get => _rightToLeftLayout;
        set
        {
            if (_rightToLeftLayout == value) return;
            _rightToLeftLayout = value;
            OnRightToLeftLayoutChanged(EventArgs.Empty);
        }
    }

    [Category("Property Changed")]
    [Description("Occurs when the RightToLeftLayout property changes.")]
    public event EventHandler? RightToLeftLayoutChanged;

    protected virtual void OnRightToLeftLayoutChanged(EventArgs e)
    {
        Invalidate();
        RightToLeftLayoutChanged?.Invoke(this, e);
    }

    private bool Mirrored => RightToLeftLayout && RightToLeft == RightToLeft.Yes;

    internal bool ShouldSerializeCalendarDimensions() => _dimensions != new Size(1, 1);

    [Category("Appearance")]
    [Description("The background color displayed in the calendar's title.")]
    public Color TitleBackColor
    {
        get => _titleBackColor;
        set
        {
            _titleBackColor = value;
            Invalidate();
        }
    }

    internal bool ShouldSerializeTitleBackColor() => _titleBackColor != SystemColors.ActiveCaption;

    [Category("Appearance")]
    [Description("The color used to display text within the calendar's title.")]
    public Color TitleForeColor
    {
        get => _titleForeColor;
        set
        {
            _titleForeColor = value;
            Invalidate();
        }
    }

    internal bool ShouldSerializeTitleForeColor() => _titleForeColor != SystemColors.ActiveCaptionText;

    [Category("Appearance")]
    [Description("The color used to display the previous and following months that appear on the month calendar.")]
    public Color TrailingForeColor
    {
        get => _trailingForeColor;
        set
        {
            _trailingForeColor = value;
            Invalidate();
        }
    }

    internal bool ShouldSerializeTrailingForeColor() => _trailingForeColor != SystemColors.GrayText;

    public override Color BackColor
    {
        get => IsBackColorSet ? base.BackColor : SystemColors.Window;
        set => base.BackColor = value;
    }

    // --- bolded dates -------------------------------------------------------------------------------------

    [Localizable(true)]
    public DateTime[] BoldedDates
    {
        get => _bolded.ToArray();
        set { _bolded.Clear(); if (value != null) _bolded.AddRange(value); Invalidate(); }
    }

    [Localizable(true)]
    [Description("Indicates which annual dates should be boldface.")]
    public DateTime[] AnnuallyBoldedDates
    {
        get => _annuallyBolded.ToArray();
        set { _annuallyBolded.Clear(); if (value != null) _annuallyBolded.AddRange(value); Invalidate(); }
    }

    [Localizable(true)]
    [Description("Indicates which monthly dates to bold.")]
    public DateTime[] MonthlyBoldedDates
    {
        get => _monthlyBolded.ToArray();
        set { _monthlyBolded.Clear(); if (value != null) _monthlyBolded.AddRange(value); Invalidate(); }
    }

    internal bool ShouldSerializeBoldedDates() => _bolded.Count > 0;
    internal bool ShouldSerializeAnnuallyBoldedDates() => _annuallyBolded.Count > 0;
    internal bool ShouldSerializeMonthlyBoldedDates() => _monthlyBolded.Count > 0;

    public void AddBoldedDate(DateTime date) => _bolded.Add(date);
    public void AddAnnuallyBoldedDate(DateTime date) => _annuallyBolded.Add(date);
    public void AddMonthlyBoldedDate(DateTime date) => _monthlyBolded.Add(date);
    public void RemoveBoldedDate(DateTime date) => _bolded.RemoveAll(d => d.Date == date.Date);
    public void RemoveAnnuallyBoldedDate(DateTime date) => _annuallyBolded.RemoveAll(d => d.Month == date.Month && d.Day == date.Day);
    public void RemoveMonthlyBoldedDate(DateTime date) => _monthlyBolded.RemoveAll(d => d.Day == date.Day);
    public void RemoveAllBoldedDates() => _bolded.Clear();
    public void RemoveAllAnnuallyBoldedDates() => _annuallyBolded.Clear();
    public void RemoveAllMonthlyBoldedDates() => _monthlyBolded.Clear();
    public void UpdateBoldedDates() => Invalidate();

    // One bit per day, including the leading and trailing days from adjacent months.
    // Build these masks once for the view, rather than scanning three lists for every cell.
    internal DateBoldEventArgs? GetDayState()
    {
        if (_bolded.Count == 0 && _annuallyBolded.Count == 0 && _monthlyBolded.Count == 0) return null;
        var state = new DateBoldEventArgs(_displayMonth.AddMonths(-1), MonthCount + 2);
        var masks = new int[state.Size];
        state.DaysToBold = masks;
        int monthly = 0;
        foreach (var date in _monthlyBolded) monthly |= 1 << (date.Day - 1);
        if (monthly != 0) Array.Fill(masks, monthly);
        foreach (var date in _annuallyBolded)
        {
            int first = (date.Month - state.StartDate.Month + 12) % 12;
            for (int i = first; i < masks.Length; i += 12)
                masks[i] |= 1 << (date.Day - 1);
        }
        foreach (var date in _bolded)
        {
            int index = state.IndexOf(date);
            if ((uint)index < (uint)masks.Length) masks[index] |= 1 << (date.Day - 1);
        }
        return state;
    }

    /// <summary>The first and last day of the months shown (only the visible month's own days, or with the trailing ones).</summary>
    public SelectionRange GetDisplayRange(bool visible) => visible
        ? new SelectionRange(_displayMonth, _displayMonth.AddMonths(MonthCount).AddDays(-1))
        : new SelectionRange(GridStart(_displayMonth), GridStart(_displayMonth.AddMonths(MonthCount - 1)).AddDays(41));

    // --- layout -------------------------------------------------------------------------------------------

    private DayOfWeek FirstDay => _firstDayOfWeek == Day.Default
        ? CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek
        : (DayOfWeek)(((int)_firstDayOfWeek + 1) % 7);

    private static DateTime MonthStart(DateTime date) => new(date.Year, date.Month, 1);

    private DateTime GridStart(DateTime month)
    {
        int offset = ((int)month.DayOfWeek - (int)FirstDay + 7) % 7;
        return month.AddDays(offset == 0 ? -7 : -offset);
    }

    private Rectangle GridBounds
    {
        get
        {
            var (cell, row) = CellSize();
            return new Rectangle(Inset + (_showWeekNumbers ? cell : 0), Inset + TitleHeight + row, 7 * cell, 6 * row);
        }
    }

    private Rectangle PreviousButton => new(Inset, Inset + 4, TitleHeight - 8, TitleHeight - 8);
    private Rectangle NextButton => new(CalendarSize.Width - Inset - (TitleHeight - 8), Inset + 4, TitleHeight - 8, TitleHeight - 8);
    private Rectangle TodayLine => new(Inset, CalendarSize.Height - FooterHeight - OuterBorder, CalendarSize.Width - 2 * Inset, FooterHeight);

    // Keep all calculations in reading order. Mirroring the final rectangles and the
    // input point keeps day numbers, month order and navigation in sync.
    private Rectangle Physical(Rectangle r)
    {
        if (Mirrored) r.X = Width - r.Right;
        return r;
    }

    public enum HitArea
    {
        Nowhere, TitleBackground, TitleMonth, TitleYear, NextMonthButton, PrevMonthButton,
        CalendarBackground, Date, NextMonthDate, PrevMonthDate, DayOfWeek, WeekNumbers, TodayLink,
    }

    public sealed class HitTestInfo
    {
        internal HitTestInfo(Point point, HitArea area, DateTime date)
        {
            Point = point;
            HitArea = area;
            Time = area is HitArea.Date or HitArea.WeekNumbers ? date : DateTime.MinValue;
        }

        public Point Point { get; }
        public HitArea HitArea { get; }
        public DateTime Time { get; }
    }

    public HitTestInfo HitTest(int x, int y) => HitTest(new Point(x, y));

    public new HitTestInfo HitTest(Point point)
    {
        if (!IsHandleCreated) EnsureControlHandle();
        var area = Locate(point, out var date);
        return new HitTestInfo(point, area, date);
    }

    private HitArea Locate(Point p, out DateTime date)
    {
        date = default;
        if (!ClientRectangle.Contains(p)) return HitArea.Nowhere;
        if (Mirrored) p.X = Width - 1 - p.X;
        if (PreviousButton.Contains(p)) return HitArea.PrevMonthButton;
        if (NextButton.Contains(p)) return HitArea.NextMonthButton;
        if (_showToday && TodayLine.Contains(p)) return HitArea.TodayLink;
        int w = ColumnPitch, h = RowPitch;
        int x = p.X / w, y = p.Y / h;
        if (x >= _dimensions.Width || y >= _dimensions.Height) return HitArea.Nowhere;

        int index = y * _dimensions.Width + x;
        var month = _displayMonth.AddMonths(index);
        p.Offset(-x * w, -y * h);
        var grid = GridBounds;
        var (cell, row) = CellSize();
        if (p.X < Inset || p.X >= grid.Right || p.Y < Inset || p.Y >= grid.Bottom) return HitArea.Nowhere;
        if (p.Y < grid.Y - row) return HitArea.TitleBackground;
        if (p.Y < grid.Y) return p.X < grid.X ? HitArea.CalendarBackground : HitArea.DayOfWeek;

        date = GridStart(month).AddDays((p.Y - grid.Y) / row * 7);
        if (p.X < grid.X) return HitArea.WeekNumbers;
        date = date.AddDays((p.X - grid.X) / cell);
        if (date < month) return index == 0 ? HitArea.PrevMonthDate : HitArea.CalendarBackground;
        if (date.Month != month.Month) return index == MonthCount - 1 ? HitArea.NextMonthDate : HitArea.CalendarBackground;
        return HitArea.Date;
    }

    private DateTime? DateAt(Point p)
    {
        var area = Locate(p, out var date);
        return area is HitArea.Date or HitArea.NextMonthDate or HitArea.PrevMonthDate
            && date >= _minDate.Date && date <= _maxDate.Date ? date : null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);
        using var bold = new Font(Font, FontStyle.Bold);
        var dayState = GetDayState();
        for (int i = 0; i < MonthCount; i++)
            DrawMonth(g, bold, dayState, i, i % _dimensions.Width * ColumnPitch, i / _dimensions.Width * RowPitch);

        DrawArrow(g, Physical(PreviousButton), left: !Mirrored, _displayMonth > _minDate);
        DrawArrow(g, Physical(NextButton), left: Mirrored, _displayMonth.AddMonths(MonthCount) <= _maxDate);
        if (_showToday)
            TextRenderer.DrawText(g, SystemStrings.Get("Today:") + " " + TodayDate.ToString("d", CultureInfo.CurrentCulture),
                bold, Physical(TodayLine), ForeColor, Centered);
        base.OnPaint(e);
    }

    private const TextFormatFlags Centered = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;

    private void DrawMonth(Graphics g, Font bold, DateBoldEventArgs? dayState, int index, int x, int y)
    {
        var month = _displayMonth.AddMonths(index);
        var start = GridStart(month);
        var culture = CultureInfo.CurrentCulture;
        string title = month.ToString("MMMM yyyy", culture);
        title = char.ToUpper(title[0], culture) + title.Substring(1);
        var titleBounds = new Rectangle(x + Inset, y + Inset, SingleMonthSize.Width - 2 * Inset, TitleHeight);
        TextRenderer.DrawText(g, title, bold, Physical(titleBounds), ForeColor, Centered);

        var grid = GridBounds;
        grid.Offset(x, y);
        var (cell, row) = CellSize();
        var names = culture.DateTimeFormat.AbbreviatedDayNames;
        for (int i = 0; i < 7; i++)
        {
            var rect = new Rectangle(grid.X + i * cell, grid.Y - row, cell, row);
            int day = ((int)FirstDay + i) % 7;
            var name = names[day];
            // Use the culture's short form if its abbreviation would clip.
            if (TextRenderer.MeasureText(name, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width > cell)
                name = culture.DateTimeFormat.ShortestDayNames[day];
            TextRenderer.DrawText(g, name, Font, Physical(rect), ForeColor, Centered | TextFormatFlags.NoPadding);
        }
        var bounds = Physical(grid);
        using (var pen = new Pen(SystemColors.ControlDark))
            g.DrawLine(pen, bounds.X, bounds.Y - 1, bounds.Right, bounds.Y - 1);

        var today = TodayDate;
        using var highlight = new SolidBrush(Focused ? SystemColors.Highlight : SystemColors.ControlLight);
        for (int i = 0; i < 42; i++)
        {
            var date = start.AddDays(i);
            var r = Physical(new Rectangle(grid.X + i % 7 * cell, grid.Y + i / 7 * row, cell, row));
            if (_showWeekNumbers && i % 7 == 0)
            {
                int week = culture.Calendar.GetWeekOfYear(date, culture.DateTimeFormat.CalendarWeekRule, FirstDay);
                var wr = new Rectangle(x + Inset, r.Y, cell, row);
                TextRenderer.DrawText(g, week.ToString(culture), Font, Physical(wr), _trailingForeColor, Centered);
            }
            bool trailing = date.Month != month.Month;
            if (trailing && (date < month ? index > 0 : index < MonthCount - 1)) continue;
            bool selected = date >= _selectionStart && date <= _selectionEnd;
            bool outOfRange = date < _minDate.Date || date > _maxDate.Date;
            if (selected) g.FillRectangle(highlight, r);
            var color = selected && Focused ? SystemColors.HighlightText : trailing || outOfRange ? _trailingForeColor : ForeColor;
            TextRenderer.DrawText(g, date.Day.ToString(culture), dayState?.IsBold(date) == true ? bold : Font, r, color, Centered);
            if (_showTodayCircle && date == today)
            {
                using var pen = new Pen(Color.FromArgb(0, 102, 204));
                g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
            }
        }
    }

    private void DrawArrow(Graphics g, Rectangle r, bool left, bool enabled)
    {
        int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = Math.Max(3, r.Height / 4);
        var points = left
            ? new[] { new Point(cx + s / 2, cy - s), new Point(cx - s / 2 - 1, cy), new Point(cx + s / 2, cy + s) }
            : new[] { new Point(cx - s / 2, cy - s), new Point(cx + s / 2 + 1, cy), new Point(cx - s / 2, cy + s) };
        using var brush = new SolidBrush(enabled ? ForeColor : SystemColors.GrayText);
        g.FillPolygon(brush, points);
    }

    // --- input --------------------------------------------------------------------------------------------

    private void Scroll(int months)
    {
        int start = _displayMonth.Year * 12 + _displayMonth.Month;
        int min = _minDate.Year * 12 + _minDate.Month;
        int max = Math.Max(min, _maxDate.Year * 12 + _maxDate.Month + 1 - MonthCount);
        var next = _displayMonth.AddMonths(Math.Clamp(start + months, min, max) - start);
        if (next == _displayMonth) return;
        _displayMonth = next;
        Invalidate();
        OnDateChanged(new DateRangeEventArgs(_selectionStart, _selectionEnd));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (CanFocus) Focus();
        int step = _scrollChange == 0 ? MonthCount : _scrollChange;
        switch (Locate(e.Location, out _))
        {
            case HitArea.PrevMonthButton: Scroll(-step); return;
            case HitArea.NextMonthButton: Scroll(step); return;
            case HitArea.TodayLink: SelectByUser(TodayDate, extend: false); return;
        }
        if (DateAt(e.Location) is { } date) SelectByUser(date, extend: (ModifierKeys & Keys.Shift) != 0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        // Dragging extends the range from where the press began.
        if (e.Button == MouseButtons.Left && DateAt(e.Location) is { } date && date != _selectionEnd && date != _selectionStart)
            ExtendTo(date, raiseSelected: false);
    }

    private void SelectByUser(DateTime date, bool extend)
    {
        if (extend) ExtendTo(date, raiseSelected: true);
        else
        {
            SetSelection(date, date);
            _anchor = date;
            OnDateSelected(new DateRangeEventArgs(_selectionStart, _selectionEnd));
        }
    }

    private void ExtendTo(DateTime date, bool raiseSelected)
    {
        var start = _anchor <= date ? _anchor : date;
        var end = _anchor <= date ? date : _anchor;
        if ((end - start).Days >= _maxSelectionCount)
        {
            if (_anchor <= date) end = start.AddDays(_maxSelectionCount - 1);
            else start = end.AddDays(-(_maxSelectionCount - 1));
        }
        var anchor = _anchor;
        SetSelection(start, end);
        _anchor = anchor;
        if (raiseSelected) OnDateSelected(new DateRangeEventArgs(_selectionStart, _selectionEnd));
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        var focus = _anchor == _selectionStart ? _selectionEnd : _selectionStart;
        DateTime? to = e.KeyCode switch
        {
            Keys.Left => focus.AddDays(Mirrored ? 1 : -1),
            Keys.Right => focus.AddDays(Mirrored ? -1 : 1),
            Keys.Up => focus.AddDays(-7),
            Keys.Down => focus.AddDays(7),
            Keys.PageUp => focus.AddMonths(-1),
            Keys.PageDown => focus.AddMonths(1),
            Keys.Home => new DateTime(focus.Year, focus.Month, 1),
            Keys.End => new DateTime(focus.Year, focus.Month, 1).AddMonths(1).AddDays(-1),
            _ => null,
        };
        if (to is not { } date || date < _minDate.Date || date > _maxDate.Date) return;
        SelectByUser(date, extend: e.Shift);
        e.Handled = true;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    // --- events -------------------------------------------------------------------------------------------

    [Category("Action")]
    [Description("Occurs when the range of dates changes due to user selection, or through next/previous month navigation.")]
    public event DateRangeEventHandler? DateChanged;

    [Category("Action")]
    [Description("Occurs when the user selects a date or a range of dates.")]
    public event DateRangeEventHandler? DateSelected;

    protected virtual void OnDateChanged(DateRangeEventArgs drevent) => DateChanged?.Invoke(this, drevent);

    protected virtual void OnDateSelected(DateRangeEventArgs drevent) => DateSelected?.Invoke(this, drevent);

    public override string ToString() => base.ToString() + ", " + SelectionRange;
}
