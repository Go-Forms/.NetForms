using System.ComponentModel;
using Xunit;

namespace NetForms.Tests;

public sealed class PreferredSizeTests
{
    public PreferredSizeTests() => TestPlatform.Install();

    [Fact]
    public void UnlimitedEditWidthAndExplicitWrapUseTheSameFontAndBuffer()
    {
        foreach (TextBoxBase edit in new TextBoxBase[] { new TextBox(), new RichTextBox() })
        using (edit)
        {
            edit.Multiline = true;
            edit.Text = "Hello, world";
            Size full = edit.GetPreferredSize(new Size(4096, 4096));
            Assert.Equal(full, edit.PreferredSize);
            Assert.Equal(full, edit.GetPreferredSize(new Size(0, 40)));
            Assert.True(edit.GetPreferredSize(new Size(52, 0)).Height > full.Height);
            edit.WordWrap = false;
            if (edit is RichTextBox) full.Height += SystemInformation.HorizontalScrollBarHeight;
            Assert.Equal(full, edit.GetPreferredSize(new Size(52, 0)));
            edit.Padding = new Padding(3, 5, 7, 9);
            Assert.Equal(full + new Size(10, 14), edit.PreferredSize);
            edit.MinimumSize = new Size(500, 300);
            Assert.Equal(edit.MinimumSize, edit.PreferredSize);
        }
    }

    [Fact]
    public void ChangingAMaskMigratesOnlyAssignedPositionsOrRejectsTheTransfer()
    {
        using var field = new MaskedTextBox("00-00") { Text = "1 - 4" };
        field.Select(1, 1);
        field.Mask = "0000";
        Assert.Equal("14", field.Text);
        Assert.Equal((1, 1), (field.SelectionStart, field.SelectionLength));
        var events = new List<string>();
        field.MaskInputRejected += (_, e) => events.Add($"{e.Position} {e.RejectionHint}");
        field.MaskChanged += (_, _) => events.Add("mask");
        field.TextChanged += (_, _) => events.Add("text");
        field.Mask = "LL00";
        Assert.Equal(new[] { "0 LetterExpected", "mask", "text" }, events);
        Assert.Equal("____", field.MaskedTextProvider!.ToDisplayString());
        Assert.Equal(string.Empty, field.Text);
    }

    [Fact]
    public void UndockingRecoversExplicitChangesAlongEachAxis()
    {
        using var group = new GroupBox();
        Assert.Equal(new Size(6, 5), group.PreferredSize);
        var child = new Control { Bounds = new Rectangle(50, 42, 70, 30) };
        group.Controls.Add(child);
        Assert.Equal(new Size(126, 77), group.PreferredSize);
        child.Dock = DockStyle.Bottom;
        Assert.Equal(new Size(6, 36 + group.Font.Height), group.PreferredSize);
        child.Dock = DockStyle.Left;
        Assert.Equal(70, child.Width);
        child.Dock = DockStyle.Bottom;
        child.Top = 47;
        child.Width = 90;
        child.Height = 40;
        child.Dock = DockStyle.None;
        Assert.Equal(new Rectangle(50, 47, 90, 40), child.Bounds);
        child.Dock = DockStyle.Fill;
        child.Anchor = AnchorStyles.Bottom;
        Assert.Equal(new Rectangle(50, 47, 90, 40), child.Bounds);
        Assert.Equal(DockStyle.None, child.Dock);
    }

    [Fact]
    public void FixedHeightEditsKeepWidthConstraintsAndRestoreTheirSimpleList()
    {
        using var combo = new ComboBox();
        using var number = new NumericUpDown();
        using var domain = new DomainUpDown();
        foreach (Control edit in new Control[] { combo, number, domain })
        {
            edit.MinimumSize = new Size(150, 100);
            Assert.Equal(new Size(150, 0), edit.MinimumSize);
            Assert.Equal(150, edit.Width);
            Assert.True(edit.Height < 100);
            edit.MaximumSize = new Size(250, 400);
            Assert.Equal(new Size(250, 0), edit.MaximumSize);
        }
        combo.CreateControl();
        combo.DropDownStyle = ComboBoxStyle.Simple;
        Assert.Equal(150, combo.Height);
        combo.Height = 81;
        combo.DropDownStyle = ComboBoxStyle.DropDown;
        Assert.Equal(combo.PreferredHeight, combo.Height);
        combo.DropDownStyle = ComboBoxStyle.Simple;
        Assert.Equal(81, combo.Height);
    }

    [Fact]
    public void MonthGridReservesOneFooterAndSeparatesMonths()
    {
        using var calendar = new MonthCalendar();
        Assert.Equal(new Size(178, 155), calendar.Size);
        Assert.Equal(new Size(176, 153), calendar.SingleMonthSize);
        calendar.SetCalendarDimensions(2, 2);
        Assert.Equal(360, calendar.Width);
        Assert.False(calendar.IsHandleCreated);
        calendar.HitTest(Point.Empty);
        Assert.True(calendar.IsHandleCreated);
        Assert.Equal(2 * calendar.SingleMonthSize.Width + 8, calendar.Width);
        Assert.True(calendar.Height < 2 * calendar.SingleMonthSize.Height);
        int width = calendar.Width;
        calendar.ShowWeekNumbers = true;
        Assert.True(calendar.Width > width);
        Assert.Equal(new Size(2, 2), calendar.CalendarDimensions);
    }

    [Fact]
    public void DropDownStartsAtTheDefaultBoundsUntilLayoutIsRequested()
    {
        using var menu = new ContextMenuStrip();
        var size = TypeDescriptor.GetProperties(menu)["Size"]!;
        Assert.Equal(new Size(100, 25), menu.Size);
        Assert.False(size.ShouldSerializeValue(menu));
        _ = menu.OverflowButton;
        Assert.Equal(menu.PreferredSize, menu.Size);
        Assert.True(size.ShouldSerializeValue(menu));
    }

    [Fact]
    public void FillRoundingConservesPixelsAndRespectsMinimumWidths()
    {
        using var grid = new DataGridView { ColumnCount = 3, RowCount = 3 };
        grid.CreateControl();
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.PerformLayout();
        Assert.Equal(new[] { 66, 65, 66 }, grid.Columns.Cast<DataGridViewColumn>().Select(c => c.Width));
        grid.Columns[1].MinimumWidth = 115;
        grid.PerformLayout();
        Assert.Equal(new[] { 41, 115, 41 }, grid.Columns.Cast<DataGridViewColumn>().Select(c => c.Width));
        grid.Width = 100;
        grid.PerformLayout();
        Assert.Equal(new[] { 5, 115, 5 }, grid.Columns.Cast<DataGridViewColumn>().Select(c => c.Width));
    }
}
