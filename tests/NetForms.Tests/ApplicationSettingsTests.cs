using System.ComponentModel;
using System.Drawing.Text;
using Xunit;

namespace NetForms.Tests;

public sealed class ApplicationSettingsTests
{
    [Fact]
    public void TextRenderingDefaultsRespectExplicitOverridesAndLockDuringTheSession()
    {
        TestPlatform.Install();
        try
        {
            Application.SetCompatibleTextRenderingDefault(true);
            using var label = new Label();
            using var link = new LinkLabel();
            using var checks = new CheckedListBox();
            using var button = new Button();
            using var group = new GroupBox();
            using var grid = new PropertyGrid();
            Control[] controls = [label, link, checks, button, group, grid];
            foreach (var control in controls)
                Assert.Equal(true, TypeDescriptor.GetProperties(control)["UseCompatibleTextRendering"]!.GetValue(control));
            button.UseCompatibleTextRendering = true;
            Application.SetCompatibleTextRenderingDefault(false);
            Assert.True(button.UseCompatibleTextRendering);
            Assert.False(label.UseCompatibleTextRendering);
            Assert.False(group.UseCompatibleTextRendering);
            Assert.False(grid.UseCompatibleTextRendering);
            using var form = new Form();
            form.Show();
            Assert.Throws<InvalidOperationException>(() => Application.SetCompatibleTextRenderingDefault(true));
            Assert.Throws<InvalidOperationException>(() => Application.SetDefaultFont(Control.DefaultFont));
            Assert.Throws<InvalidEnumArgumentException>(() => Application.SetHighDpiMode((HighDpiMode)42));
        }
        finally { Application.SetCompatibleTextRenderingDefault(false); }
    }

    [Fact]
    public void CompatibleLabelsAndButtonsUseTheDrawStringMetricsAndMnemonic()
    {
        TestPlatform.Install();
        using var bitmap = new Bitmap(240, 70);
        using var graphics = Graphics.FromImage(bitmap);
        using var format = new StringFormat { HotkeyPrefix = HotkeyPrefix.Show };
        using var label = new Label { Font = Golden.Font, Text = "&Open", AutoSize = true };
        using var form = new Form();
        Assert.Equal(new Size(100, 23), label.Size);
        form.Controls.Add(label);
        using var button = new Button { Font = Golden.Font, Text = label.Text, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        using var check = new CheckBox { Font = Golden.Font, Text = label.Text };
        using var radio = new RadioButton { Font = Golden.Font, Text = label.Text };
        var gdi = label.PreferredSize;
        var measured = Size.Ceiling(graphics.MeasureString(label.Text, Golden.Font, 0, format));
        label.UseCompatibleTextRendering = button.UseCompatibleTextRendering =
            check.UseCompatibleTextRendering = radio.UseCompatibleTextRendering = true;
        Assert.Equal(measured + new Size(0, 3), label.Size);
        Assert.Equal(measured + new Size(10, 10), button.PreferredSize);
        Assert.Equal(measured + new Size(19, 4), check.PreferredSize);
        Assert.Equal(measured + new Size(18, 4), radio.PreferredSize);
        label.UseMnemonic = false;
        Assert.True(label.PreferredSize.Width > measured.Width);
        Assert.Equal(label.PreferredSize, label.Size);
        label.UseMnemonic = true;
        label.UseCompatibleTextRendering = false;
        Assert.Equal(gdi, label.Size);
        foreach (var control in new Control[] { label, button, check, radio })
            control.DrawToBitmap(bitmap, new Rectangle(0, 0, 200, 50));
    }

    [Fact]
    public void WaitCursorPropagatesToExistingChildrenAndRestoresTheirCursors()
    {
        var platform = TestPlatform.Install();
        using var form = new Form();
        using var panel = new Panel();
        using var button = new Button { Cursor = Cursors.Hand };
        form.Controls.Add(panel);
        panel.Controls.Add(button);
        int changes = 0;
        button.CursorChanged += (_, _) => changes++;
        try
        {
            Application.UseWaitCursor = true;
            Assert.False(form.UseWaitCursor);
            form.Show();
            var window = platform.Windows.Last();
            Assert.True(button.UseWaitCursor);
            Assert.Same(Cursors.WaitCursor, button.Cursor);
            Assert.Equal(Cursors.WaitCursor.Name, window.CursorName);
            button.UseWaitCursor = false;
            Assert.Same(Cursors.Hand, button.Cursor);
            Application.UseWaitCursor = false;
            Assert.False(panel.UseWaitCursor);
            panel.UseWaitCursor = true;
            Assert.True(button.UseWaitCursor);
            button.Cursor = Cursors.Cross;
            Assert.Same(Cursors.WaitCursor, button.Cursor);
            using var added = new Label();
            panel.Controls.Add(added);
            Assert.False(added.UseWaitCursor);
            Assert.Same(Cursors.WaitCursor, added.Cursor);
            panel.UseWaitCursor = false;
            Assert.Same(Cursors.Cross, button.Cursor);
            Assert.Equal(1, changes);
        }
        finally { Application.UseWaitCursor = false; }
    }
}
