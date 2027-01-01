using PortableSample;
using Xunit;

namespace NetForms.Tests;

public sealed class PortableSampleTests
{
    [Fact]
    public void ResizingAnAutoScrollPanelDoesNotCountStretchingChildrenTwice()
    {
        TestPlatform.Install();
        using var panel = new Panel { Size = new Size(360, 540), AutoScrollMinSize = new Size(288, 320) };
        var fill = new Control
        {
            Bounds = new Rectangle(14, 14, 332, 512),
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom
        };
        panel.Controls.Add(fill);
        panel.Controls.Add(new Control { Bounds = fill.Bounds, Anchor = AnchorStyles.None });
        panel.CreateControl();
        panel.Size = new Size(320, 480);
        Assert.False(panel.HorizontalScroll.Visible);
        Assert.False(panel.VerticalScroll.Visible);
        Assert.Equal(new Rectangle(14, 14, 292, 452), fill.Bounds);
        panel.Size = new Size(640, 240);
        Assert.True(panel.VerticalScroll.Visible);
        Assert.Equal(new Size(panel.DisplayRectangle.Width - 28, 292), fill.Size);
    }

    [Fact]
    public void RotationKeepsListAndActionsVisibleAndSeparate()
    {
        TestPlatform.Install();
        using var form = new MainForm();
        form.Show();
        foreach (var size in new Size[] { new(320, 480), new(640, 360), new(568, 320), new(360, 640), new(1280, 720) })
        {
            form.ClientSize = size;
            var controls = form.Controls.Cast<Control>().Where(c => c.Visible).ToArray();
            Assert.True(controls.OfType<ListBox>().Single().Height >= 36);
            foreach (var first in controls)
            {
                Assert.True(form.ClientRectangle.Contains(first.Bounds), $"{size}: {first.Text} {first.Bounds}");
                foreach (var other in controls.Where(c => c != first))
                    Assert.False(first.Bounds.IntersectsWith(other.Bounds), $"{size}: {first.Text} {first.Bounds}, {other.Text} {other.Bounds}");
            }
        }
        form.ClientSize = new Size(360, 225);
        Assert.True(form.VerticalScroll.Visible);
        form.ClientSize = new Size(360, 640);
        Assert.False(form.VerticalScroll.Visible);
    }

    [Fact]
    public void SharedDesignerFormLoadsItsResxBindingAndTimerAndRestoresState()
    {
        var platform = TestPlatform.Install();
        var oldFont = Application.DefaultFont;
        try
        {
            DemoFonts.Initialize();
            using var form = new MainForm();
            form.Show();
            var picture = form.Controls.OfType<PictureBox>().Single();
            Assert.NotNull(picture.Image);
            Assert.True(picture.Image.Width > 0);
            var list = form.Controls.OfType<ListBox>().Single();
            Assert.Equal(2, list.Items.Count);
            form.Controls.OfType<Button>().Single(b => b.Text == "Нажать").PerformClick();
            Assert.Equal(3, list.Items.Count);
            Assert.Equal(1, form.CaptureState().Clicks);
            foreach (var timer in platform.Timers.ToArray()) timer.Fire();
            Assert.Equal(1, form.CaptureState().Ticks);
            var expected = new DemoState("Кириллица: ёж", true, 2, 7, 15);
            form.RestoreState(expected);
            Assert.Equal(expected, form.CaptureState());
            Assert.Equal(9, list.Items.Count);
            form.RestoreState(expected with { Clicks = 0 });
            Assert.Equal(2, list.Items.Count);
            form.Close();
            Assert.DoesNotContain(platform.Timers, t => t.IsRunning);
        }
        finally { Application.SetDefaultFont(oldFont); }
    }
}
