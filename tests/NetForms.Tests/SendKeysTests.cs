using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public class SendKeysTests
{
    [Fact]
    public void SuppressionSetsHandledAndUnrecognizedCodesKeepTheirRawValue()
    {
        var args = new KeyEventArgs(Keys.Control | (Keys)666);
        Assert.Equal(Keys.None, args.KeyCode);
        Assert.Equal(666, args.KeyValue);
        Assert.True(args.Control);
        args.SuppressKeyPress = true;
        Assert.True(args.Handled);
        args.Handled = false;
        Assert.True(args.SuppressKeyPress);
        args.Handled = true;
        args.SuppressKeyPress = false;
        Assert.False(args.Handled);
    }

    private sealed class Filter : IMessageFilter
    {
        public bool PreFilterMessage(ref Message m) => m.Msg == Message.WM_CHAR && m.WParam == 'q';
    }

    private static TextBox Show(Form form)
    {
        var platform = TestPlatform.Install();
        var box = new TextBox { TabIndex = 0 };
        form.Controls.Add(box);
        form.Show();
        platform.Windows.Last().Host.Activated();
        box.Focus();
        return box;
    }

    [Fact]
    public void RepeatedKeysGroupedShiftArrowsUnicodeAndLiteralBracesUseNormalEditing()
    {
        TestPlatform.Install();
        using var form = new Form();
        var box = Show(form);
        SendKeys.SendWait("a+(bc)D{! 2}{LEFT 2}{BS} мёд😊{END}{{}{}}{+}{^}{%}{~}{(}{)}");
        Assert.Equal("aBC мёд😊!!{}+^%~()", box.Text);
        SendKeys.SendWait("^a{DEL}123{HOME}+{RIGHT 2}");
        Assert.Equal("12", box.SelectedText);
        SendKeys.SendWait("{a 3}");
        Assert.Equal("aaa3", box.Text);
        Assert.Equal(Keys.None, Control.ModifierKeys);
    }

    [Fact]
    public void TabChangesTheRecipientAndEnterInvokesTheDefaultButtonOnce()
    {
        TestPlatform.Install();
        using var form = new Form();
        var name = Show(form);
        var city = new TextBox { Top = 30, TabIndex = 1 };
        int clicks = 0;
        var accept = new Button { Top = 60, TabIndex = 2 };
        accept.Click += (_, _) => clicks++;
        form.AcceptButton = accept;
        form.Controls.AddRange([city, accept]);
        SendKeys.SendWait("Аня{TAB}Казань~+{TAB}{END}!");
        Assert.Equal("Аня!", name.Text);
        Assert.Equal("Казань", city.Text);
        Assert.True(name.Focused);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void ShortcutsAndMessageFiltersUseTheSameRouteAsPhysicalKeys()
    {
        TestPlatform.Install();
        using var form = new Form();
        var box = Show(form);
        using var menu = new MenuStrip();
        var save = new ToolStripMenuItem("Save") { ShortcutKeys = Keys.Control | Keys.Shift | Keys.S };
        int saves = 0;
        save.Click += (_, _) => saves++;
        menu.Items.Add(save);
        form.Controls.Add(menu);
        form.MainMenuStrip = menu;
        var held = new List<Keys>();
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F2) held.Add(Control.ModifierKeys);
            if (e.KeyCode == Keys.Z) e.SuppressKeyPress = true;
        };
        var filter = new Filter();
        Application.AddMessageFilter(filter);
        try { SendKeys.SendWait("^+s^({F2 2}+{F2})qzok"); }
        finally { Application.RemoveMessageFilter(filter); }
        Assert.Equal(1, saves);
        Assert.Equal(new[] { Keys.Control, Keys.Control, Keys.Shift | Keys.Control }, held);
        Assert.Equal("ok", box.Text);
        Assert.Equal(Keys.None, Control.ModifierKeys);
    }

    [Fact]
    public void InvalidSequencesAreRejectedBeforeAnyInputOrModifiersAreDelivered()
    {
        TestPlatform.Install();
        using var form = new Form();
        var box = Show(form);
        int presses = 0;
        box.KeyDown += (_, _) => presses++;
        foreach (var sequence in new[] { "a^^b", "a(", "a)", "((((a))))", "{SPACE}", "{LEFT -1}",
                     "{LEFT 2 }", "{F17}", "ab{", "}", "{}", "{+x}", "^(^a)" })
        {
            Assert.Throws<ArgumentException>(() => SendKeys.SendWait(sequence));
        }
        Assert.Throws<OverflowException>(() => SendKeys.SendWait("{F2 999999999999}"));
        Assert.Throws<InvalidOperationException>(() => SendKeys.Send("activate"));
        SendKeys.SendWait("{F1 0}");
        SendKeys.Send("");
        SendKeys.Flush();
        Assert.Equal(0, presses);
        Assert.Equal("", box.Text);
        Assert.Equal(Keys.None, Control.ModifierKeys);
    }

    [Fact]
    public void SendSupportsTheExternalHostLoopAndStopsWhenTheFormCloses()
    {
        var platform = TestPlatform.Install();
        using var form = new Form();
        var box = new TextBox();
        form.Controls.Add(box);
        using var session = Application.Start(form);
        platform.Windows.Last().Host.Activated();
        box.Focus();
        SendKeys.Send("Text");
        SendKeys.Flush();
        Assert.Equal("Text", box.Text);
        box.KeyDown += (_, e) => { if (e.KeyCode == Keys.F3) form.Close(); };
        SendKeys.SendWait("+({F3}abc)");
        Assert.True(form.IsDisposed);
        Assert.Null(Form.ActiveForm);
        Assert.Equal(Keys.None, Control.ModifierKeys);
    }
}
