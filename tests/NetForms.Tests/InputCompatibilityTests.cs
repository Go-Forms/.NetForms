using System.ComponentModel;
using Xunit;

namespace NetForms.Tests;

public sealed class InputCompatibilityTests
{
    public InputCompatibilityTests() => TestPlatform.Install();

    private sealed class Calendar : MonthCalendar
    {
        public Point Find(HitArea area, DateTime? day = null)
        {
            for (int y = 0; y < Height; y += 6)
                for (int x = 0; x < Width; x += 6)
                {
                    var hit = HitTest(x, y);
                    if (hit.HitArea == area && (!day.HasValue || day == hit.Time)) return hit.Point;
                }
            throw new InvalidOperationException($"Missing {area} {day}");
        }
    }

    // Go through the window host so each press supplies its own modifiers and location.
    private static Form ShowCalendar(Calendar calendar, out TestWindow window)
    {
        var platform = TestPlatform.Install();
        var form = new Form { ClientSize = calendar.Size };
        form.Controls.Add(calendar);
        form.Show();
        window = platform.Windows.Last();
        return form;
    }

    [Fact]
    public void CalendarHitTestingAndSelectionShareTheMultiMonthLayout()
    {
        using var calendar = new Calendar { FirstDayOfWeek = Day.Monday, ShowWeekNumbers = true };
        calendar.SetDate(new DateTime(2024, 2, 15));
        calendar.SetCalendarDimensions(2, 2);
        Assert.Equal(new DateTime(2024, 2, 1), calendar.GetDisplayRange(true).Start);
        Assert.Equal(new DateTime(2024, 5, 31), calendar.GetDisplayRange(true).End);
        Assert.Equal(new DateTime(2024, 1, 29), calendar.GetDisplayRange(false).Start);
        Assert.Equal(new DateTime(2024, 6, 9), calendar.GetDisplayRange(false).End);
        var week = calendar.Find(MonthCalendar.HitArea.WeekNumbers);
        Assert.Equal(new DateTime(2024, 1, 29), calendar.HitTest(week).Time);
        Assert.Equal(MonthCalendar.HitArea.Nowhere, calendar.HitTest(-1, 8).HitArea);
        var day = new DateTime(2024, 5, 9);
        var cell = calendar.Find(MonthCalendar.HitArea.Date, day);
        Assert.True(cell.X > calendar.Width / 2 && cell.Y > calendar.Height / 2);
        using var form = ShowCalendar(calendar, out var window);
        window.Click(cell);
        Assert.Equal(day, calendar.SelectionStart);
        Assert.Equal(new DateTime(2024, 2, 1), calendar.GetDisplayRange(true).Start);
        window.Click(calendar.Find(MonthCalendar.HitArea.NextMonthButton));
        Assert.Equal(new DateTime(2024, 6, 1), calendar.GetDisplayRange(true).Start);
        calendar.ScrollChange = 1;
        window.Click(calendar.Find(MonthCalendar.HitArea.PrevMonthButton));
        Assert.Equal(new DateTime(2024, 5, 1), calendar.GetDisplayRange(true).Start);
    }

    [Fact]
    public void CalendarMirrorsTheDaysAndLimitsDimensionsWithoutOverflow()
    {
        using var calendar = new Calendar();
        calendar.SetDate(new DateTime(2024, 2, 15));
        calendar.CalendarDimensions = new Size(2, 1);
        var day = new DateTime(2024, 2, 29);
        var cell = calendar.Find(MonthCalendar.HitArea.Date, day);
        int changes = 0;
        calendar.RightToLeftLayoutChanged += (_, _) => changes++;
        calendar.RightToLeft = RightToLeft.Yes;
        calendar.RightToLeftLayout = true;
        calendar.RightToLeftLayout = true;
        Assert.Equal(1, changes);
        var mirrored = new Point(calendar.Width - 1 - cell.X, cell.Y);
        Assert.Equal(day, calendar.HitTest(mirrored).Time);
        using var form = ShowCalendar(calendar, out var window);
        window.Click(mirrored);
        Assert.Equal(day, calendar.SelectionStart);
        using var bitmap = new Bitmap(calendar.Width, calendar.Height);
        calendar.DrawToBitmap(bitmap, calendar.ClientRectangle);
        Assert.NotEqual(0, bitmap.GetPixel(mirrored.X, mirrored.Y).A);
        calendar.SetCalendarDimensions(int.MaxValue, int.MaxValue);
        Assert.Equal(new Size(4, 3), calendar.CalendarDimensions);
        Assert.Throws<ArgumentOutOfRangeException>("x", () => calendar.SetCalendarDimensions(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("y", () => calendar.SetCalendarDimensions(1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.ScrollChange = 20001);
    }

    private sealed class SpinBox : NumericUpDown
    {
        public void Press(Keys key) => OnTextBoxKeyDown(this, new KeyEventArgs(key));
        public void Release(Keys key) => OnKeyUp(new KeyEventArgs(key));
        public void Parse(string text)
        {
            TextBoxControl.Text = text;
            ParseEditText();
        }
    }

    [Fact]
    public void AccelerationsAreSortedStablyAndAnInvalidRangeAddsNothing()
    {
        var entries = new NumericUpDownAccelerationCollection();
        entries.AddRange(new(2, 10), new(1, 2), new(2, 15), new(4, 20));
        Assert.Equal(new decimal[] { 2, 10, 15, 20 }, entries.Select(e => e.Increment));
        Assert.Throws<ArgumentNullException>(() => entries.AddRange(new(1, 5), null!));
        Assert.Equal(4, entries.Count);
        Assert.Throws<ArgumentOutOfRangeException>("seconds", () => new NumericUpDownAcceleration(-1, 0m));
        Assert.Throws<ArgumentOutOfRangeException>("increment", () => new NumericUpDownAcceleration(0, -1m));
    }

    [Fact]
    public void NumericSpinUsesAccelerationsOnlyWhileHeld()
    {
        using var number = new SpinBox { ReadOnly = true };
        number.Accelerations.Add(new(0, 7m));
        number.UpButton();
        Assert.Equal(1m, number.Value);
        number.Press(Keys.Up);
        number.Press(Keys.Up);
        Assert.Equal(15m, number.Value);
        Assert.Equal(7m, number.Increment);
        number.Release(Keys.Up);
        Assert.Equal(1m, number.Increment);
        number.DownButton();
        Assert.Equal(14m, number.Value);
        number.Parse("123");
        Assert.Equal(100m, number.Value);
        number.Parse("bad");
        Assert.Equal("bad", number.Text);
        Assert.Equal(100m, number.Value);
        number.Maximum = decimal.MaxValue;
        number.Value = decimal.MaxValue;
        number.UpButton();
        Assert.Equal(decimal.MaxValue, number.Value);
        number.Minimum = decimal.MinValue;
        number.Value = decimal.MinValue;
        number.DownButton();
        Assert.Equal(decimal.MinValue, number.Value);
        number.AutoScroll = true;
        Assert.False(number.AutoScroll);
    }

    [Fact]
    public void ProgressIsMirroredInRightToLeftLayout()
    {
        using var bar = new ProgressBar { RightToLeft = RightToLeft.Yes, Value = 25 };
        using var surface = new Bitmap(bar.Width, bar.Height);
        bar.DrawToBitmap(surface, bar.ClientRectangle);
        var filled = surface.GetPixel(10, 8);
        var empty = surface.GetPixel(89, 8);
        Assert.NotEqual(filled, empty);
        int changes = 0;
        bar.RightToLeftLayoutChanged += (_, _) => changes++;
        bar.RightToLeftLayout = true;
        bar.RightToLeftLayout = true;
        Assert.Equal(1, changes);
        bar.DrawToBitmap(surface, bar.ClientRectangle);
        Assert.Equal(filled, surface.GetPixel(89, 8));
        Assert.Equal(empty, surface.GetPixel(10, 8));
        bar.Style = ProgressBarStyle.Marquee;
        Assert.Throws<InvalidOperationException>(bar.PerformStep);
        Assert.Throws<InvalidEnumArgumentException>(() => bar.Style = (ProgressBarStyle)4);
        Assert.Throws<ArgumentOutOfRangeException>(() => bar.MarqueeAnimationSpeed = -1);
    }
}
