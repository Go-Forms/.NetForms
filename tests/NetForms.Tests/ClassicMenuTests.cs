using System.ComponentModel;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public sealed class ClassicMenuTests
{
    [Fact]
    public void MovingCloningAndRemovingItemsMaintainsParentLinksAndShortcutLookup()
    {
        TestPlatform.Install();
        int clicks = 0;
        using var root = new MainMenu();
        var file = root.MenuItems.Add("&File");
        var edit = root.MenuItems.Add("E&dit");
        var command = new MenuItem("E&&xit &Now", (_, _) => clicks++, Shortcut.CtrlShiftN) { Name = "close" };
        file.MenuItems.Add(command);
        Assert.Equal('N', command.Mnemonic);
        Assert.Equal((int)(Keys.Control | Keys.Shift | Keys.N), (int)command.Shortcut);
        Assert.Same(root, command.GetMainMenu());
        Assert.Same(command, root.FindMenuItem(Menu.FindShortcut, (IntPtr)(int)Shortcut.CtrlShiftN));
        Assert.Same(command, Assert.Single(root.MenuItems.Find("CLOSE", true)));
        Assert.Throws<ArgumentException>(() => command.MenuItems.Add(file));
        edit.MenuItems.Add(command);
        edit.Index = 0;
        Assert.Empty(file.MenuItems);
        Assert.Same(edit, root.MenuItems[0]);
        Assert.Same(command, edit.MenuItems["CLOSE"]);
        Assert.Same(edit, command.Parent);
        using var copy = root.CloneMenu();
        var cloned = copy.MenuItems[0].MenuItems[0];
        Assert.NotSame(command, cloned);
        cloned.PerformClick();
        Assert.Equal(1, clicks);
        edit.MenuItems.RemoveByKey("Close");
        Assert.Null(command.Parent);
        Assert.Same(copy, cloned.GetMainMenu());
        Assert.Throws<InvalidEnumArgumentException>(() => command.Shortcut = (Shortcut)(-1));
        command.Dispose();
    }

    [Fact]
    public void MenuStripReflectsModelChangesAndDispatchesKeyboardAndPopupEvents()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(380, 250) };
        using var main = new MainMenu();
        int clicks = 0, popups = 0;
        var file = main.MenuItems.Add("&File");
        var save = new MenuItem("Save", (_, _) => clicks++, Shortcut.CtrlS);
        file.MenuItems.Add(save);
        file.Popup += (_, _) => { popups++; save.Text = "Save now"; };
        var order = new List<string>();
        form.MenuStart += (_, _) => order.Add("start");
        main.Collapse += (_, _) => order.Add("collapse");
        form.MenuComplete += (_, _) => order.Add("complete");
        form.Menu = main;
        form.Show();
        var host = platform.Windows.Last().Host;
        Assert.Same(form, main.GetForm());
        var item = Assert.IsAssignableFrom<ToolStripMenuItem>(form.MainMenuStrip!.Items[0]);
        Assert.True(host.KeyDown((int)Keys.S, InputModifiers.Control));
        host.KeyUp((int)Keys.S, InputModifiers.None);
        Assert.Equal(1, clicks);
        file.Enabled = false;
        host.KeyDown((int)Keys.S, InputModifiers.Control);
        host.KeyUp((int)Keys.S, InputModifiers.None);
        Assert.Equal(1, clicks);
        file.Enabled = true;
        Assert.True(host.KeyDown((int)Keys.F, InputModifiers.Alt));
        host.KeyUp((int)Keys.F, InputModifiers.None);
        Assert.Equal(1, popups);
        Assert.True(item.DropDownVisible);
        Assert.Equal("Save now", item.DropDownItems[0].Text);
        host.KeyDown((int)Keys.Escape, InputModifiers.None);
        Assert.False(item.DropDownVisible);
        Assert.Equal(new[] { "start", "collapse", "complete" }, order);
        form.Menu = null;
        Assert.Null(main.GetForm());
        Assert.Null(form.MainMenuStrip);
        Assert.Empty(form.Controls.OfType<MenuStrip>());
    }

    [Fact]
    public void ContextPopupUsesOriginalSourceSupportsOwnerDrawAndDetachesWhenDisposed()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(380, 240) };
        var panel = new Panel { Dock = DockStyle.Fill };
        var source = new Button { Bounds = new Rectangle(10, 10, 80, 30) };
        panel.Controls.Add(source);
        form.Controls.Add(panel);
        using var context = new ContextMenu();
        int changes = 0, clicked = 0, popup = 0, collapsed = 0, drawn = 0;
        panel.ContextMenuChanged += (_, _) => changes++;
        var command = new MenuItem("Pick", (_, _) => clicked++, Shortcut.CtrlP) { OwnerDraw = true };
        command.MeasureItem += (_, e) => { e.ItemWidth = 120; e.ItemHeight = 32; };
        command.DrawItem += (_, e) => { e.DrawBackground(); drawn++; };
        context.MenuItems.Add(command);
        context.Popup += (_, _) => popup++;
        context.Collapse += (_, _) => collapsed++;
        panel.ContextMenu = context;
        form.Show();
        var host = platform.Windows.Last().Host;
        var p = new Point(26, 22);
        host.MouseDown(MouseButton.Right, p, 1, InputModifiers.None);
        host.MouseUp(MouseButton.Right, p, InputModifiers.None);
        Assert.Equal(1, popup);
        Assert.Same(source, context.SourceControl);
        var open = Assert.IsType<ContextMenuStrip>(ToolStripManager.ActiveDropDown);
        using var image = platform.Windows.Last().Paint();
        Assert.True(drawn > 0);
        open.Close();
        Assert.Equal(1, collapsed);
        source.Focus();
        Assert.True(host.KeyDown((int)Keys.P, InputModifiers.Control));
        host.KeyUp((int)Keys.P, InputModifiers.None);
        Assert.Equal(1, clicked);
        context.Dispose();
        Assert.Null(panel.ContextMenu);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void MdiMergeCombinesSubmenusAndRestoresTheParentMenuWhenClosing()
    {
        TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(680, 460), IsMdiContainer = true };
        using var main = new MainMenu();
        var file = main.MenuItems.Add("&File");
        file.MergeType = MenuMerge.MergeItems;
        file.MenuItems.Add("Open");
        form.Menu = main;
        form.Show();
        using var childMenu = new MainMenu();
        var childFile = childMenu.MenuItems.Add("&File");
        childFile.MergeType = MenuMerge.MergeItems;
        childFile.MenuItems.Add("Close").MergeOrder = 5;
        using var child = new Form { MdiParent = form, Menu = childMenu };
        child.Show();
        Assert.Equal(2, child.MergedMenu!.MenuItems[0].MenuItems.Count);
        Assert.Single(file.MenuItems);
        Assert.Equal(2, ((ToolStripMenuItem)form.MainMenuStrip!.Items[0]).DropDownItems.Count);
        child.Close();
        Assert.Null(form.MergedMenu);
        Assert.Single(((ToolStripMenuItem)form.MainMenuStrip!.Items[0]).DropDownItems);
    }

    private sealed class KeyTarget : Control
    {
        public int Preprocessed { get; private set; }
        public override bool PreProcessMessage(ref Message msg)
        {
            Preprocessed++;
            return base.PreProcessMessage(ref msg);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
            keyData == Keys.F7 || base.ProcessCmdKey(ref msg, keyData);

        protected override bool IsInputKey(Keys keyData) => keyData == Keys.F8;
    }

    [Fact]
    public void CommandAndInputOverridesParticipateInBothMessageAndHostPaths()
    {
        var platform = TestPlatform.Install();
        using var form = new Form();
        var control = new KeyTarget { TabStop = true, Size = new Size(100, 25) };
        form.Controls.Add(control);
        form.Show();
        control.Focus();
        var host = platform.Windows.Last().Host;
        Assert.True(host.KeyDown((int)Keys.F7, InputModifiers.None));
        Assert.Equal(1, control.Preprocessed);
        var msg = Message.Create(IntPtr.Zero, Message.WM_KEYDOWN, (IntPtr)Keys.F8, IntPtr.Zero);
        Assert.Equal(PreProcessControlState.MessageNeeded, control.PreProcessControlMessage(ref msg));
        msg.WParam = (IntPtr)Keys.F7;
        Assert.Equal(PreProcessControlState.MessageProcessed, control.PreProcessControlMessage(ref msg));
        msg.WParam = (IntPtr)Keys.F6;
        Assert.Equal(PreProcessControlState.MessageNotNeeded, control.PreProcessControlMessage(ref msg));
    }
}
