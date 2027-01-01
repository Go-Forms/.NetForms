using NetForms.Platform;
using System.Windows.Input;
using Xunit;

namespace NetForms.Tests;

public class ToolStripCompatibilityTests
{
    private sealed class CustomStrip : ToolStrip
    {
        public ToolStripItemCollection Display => DisplayedItems;
        protected internal override ToolStripItemCollection DisplayedItems => base.DisplayedItems;
    }

    [Fact]
    public void DisplayedCollectionIsLiveAndDoesNotTakeOwnership()
    {
        TestPlatform.Install();
        using var strip = new CustomStrip { Size = new Size(500, 25) };
        var displayed = strip.Display;
        var grip = Assert.Single(displayed);
        Assert.Same(grip, strip.GetItemAt(3, 5));
        Assert.False(grip.CanSelect);
        Assert.Same(strip, grip.GetCurrentParent());
        Assert.Null(grip.Owner);
        Assert.False(displayed.IsReadOnly);
        strip.CreateControl();
        var a = strip.Items.Add("A");
        var b = strip.Items.Add("B");
        b.Alignment = ToolStripItemAlignment.Right;
        var c = strip.Items.Add("C");
        c.Alignment = ToolStripItemAlignment.Right;
        var x = new ToolStripButton("X") { Overflow = ToolStripItemOverflow.Always };
        strip.Items.Add(x);
        var d = strip.Items.Add("D");
        var button = strip.OverflowButton;
        Assert.Same(displayed, strip.Display);
        Assert.Equal(new[] { grip, a, d, c, b, button }, displayed.ToArray());
        Assert.Equal(strip.Width, button.Bounds.Right);
        Assert.Same(strip, button.GetCurrentParent());
        Assert.Null(button.Owner);
        Assert.True(button.Available);
        Assert.Equal(ToolStripItemPlacement.Main, button.Placement);
        Assert.Same(strip, x.Owner);
        Assert.Same(button.DropDown, x.GetCurrentParent());
        Assert.False(x.Visible);
        b.Available = false;
        Assert.DoesNotContain(b, displayed);
        var copy = new ToolStripItemCollection(strip, new[] { a });
        using var extra = copy.Add("extra");
        copy.Remove(a);
        Assert.Null(extra.Owner);
        Assert.Same(strip, a.Owner);
        Assert.Equal(5, strip.Items.Count);
        Assert.Throws<ArgumentNullException>(() => new ToolStripItemCollection(null!, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => copy.Insert(4, a));
        strip.Items.Remove(x);
        x.Dispose();
        Assert.False(button.Available);
        Assert.Equal(ToolStripItemPlacement.None, button.Placement);
        Assert.DoesNotContain(button, displayed);
        strip.GripStyle = ToolStripGripStyle.Hidden;
        Assert.DoesNotContain(grip, displayed);
        strip.GripStyle = ToolStripGripStyle.Visible;
        Assert.Same(grip, displayed[0]);
    }

    [Fact]
    public void ArrowNavigationFollowsDisplayOrderAndSkipsDisabledButtons()
    {
        TestPlatform.Install();
        using var strip = new CustomStrip { Size = new Size(500, 100), AutoSize = false };
        strip.CreateControl();
        var a = strip.Items.Add("A");
        var b = strip.Items.Add("B");
        var c = strip.Items.Add("C");
        var d = strip.Items.Add("D");
        b.Enabled = false;
        Assert.Same(c, strip.GetNextItem(a, ArrowDirection.Right));
        Assert.Same(a, strip.GetNextItem(c, ArrowDirection.Left));
        Assert.Same(d, strip.GetNextItem(null, ArrowDirection.Left));
        Assert.Same(a, strip.GetNextItem(d, ArrowDirection.Right));
        Assert.Throws<System.ComponentModel.InvalidEnumArgumentException>(() => strip.GetNextItem(a, (ArrowDirection)77));
        b.Enabled = true;
        strip.LayoutStyle = ToolStripLayoutStyle.Flow;
        strip.Width = 2 * a.Width + strip.Padding.Horizontal;
        Assert.Equal(new[] { a, b, c, d }, strip.Display.ToArray());
        Assert.Same(c, strip.GetNextItem(a, ArrowDirection.Down));
        Assert.Same(d, strip.GetNextItem(b, ArrowDirection.Down));
        Assert.Same(a, strip.GetNextItem(c, ArrowDirection.Up));
        Assert.Same(d, strip.GetNextItem(a, ArrowDirection.Up));
        strip.RightToLeft = RightToLeft.Yes;
        Assert.True(a.Bounds.Left > b.Bounds.Left);
        Assert.Same(b, strip.GetNextItem(d, ArrowDirection.Up));
    }

    [Fact]
    public void DockedStripsReserveTheGripAndMirrorItemsAndMenus()
    {
        TestPlatform.Install();
        using var strip = new ToolStrip { AutoSize = false, Size = new Size(220, 100) };
        var first = new ToolStripDropDownButton("A");
        var last = new ToolStripButton("B") { Alignment = ToolStripItemAlignment.Right };
        strip.Items.AddRange(first, last);
        strip.PerformLayout();
        Assert.Equal(new Rectangle(9, 0, 210, 100), strip.DisplayRectangle);
        Assert.Equal(new Rectangle(2, 0, 5, 100), strip.GripRectangle);
        Assert.Equal(9, first.Bounds.Left);
        Assert.Equal(219, last.Bounds.Right);
        Assert.Equal(ToolStripDropDownDirection.BelowRight, first.DropDownDirection);
        strip.RightToLeft = RightToLeft.Yes;
        Assert.Equal(new Rectangle(0, 0, 210, 100), strip.DisplayRectangle);
        Assert.Equal(new Rectangle(213, 0, 5, 100), strip.GripRectangle);
        Assert.Equal(210, first.Bounds.Right);
        Assert.Equal(0, last.Bounds.Left);
        Assert.Equal(ToolStripDropDownDirection.BelowLeft, first.DropDownDirection);
        strip.Dock = DockStyle.Bottom;
        Assert.Equal(ToolStripDropDownDirection.AboveLeft, first.DropDownDirection);
        strip.RightToLeft = RightToLeft.No;
        strip.Dock = DockStyle.Right;
        Assert.Equal(ToolStripDropDownDirection.Left, first.DropDownDirection);
        Assert.Equal(new Rectangle(0, 9, 219, 91), strip.DisplayRectangle);
        strip.DefaultDropDownDirection = ToolStripDropDownDirection.AboveRight;
        Assert.Equal(ToolStripDropDownDirection.AboveRight, first.DropDownDirection);
        first.DropDownDirection = ToolStripDropDownDirection.BelowRight;
        Assert.Equal(ToolStripDropDownDirection.BelowRight, first.DropDownDirection);
    }

    [Fact]
    public void MenuRowsShareWidthAndTheCheckColumnParticipatesInHitTesting()
    {
        TestPlatform.Install();
        using var menu = new ContextMenuStrip();
        var a = new ToolStripMenuItem("New") { ShortcutKeyDisplayString = "Ctrl+N" };
        var b = new ToolStripMenuItem("An option");
        var separator = new ToolStripSeparator();
        menu.Items.AddRange(a, separator, b);
        menu.PerformLayout();
        int width = Math.Max(TextRenderer.MeasureText(a.Text, a.Font).Width + TextRenderer.MeasureText("Ctrl+N", a.Font).Width,
            TextRenderer.MeasureText(b.Text, b.Font).Width) + 67;
        Assert.Equal(width + 1, menu.PreferredSize.Width);
        Assert.Equal(width, a.Bounds.Width);
        Assert.Equal(a.Size, b.GetPreferredSize(Size.Empty));
        Assert.Equal(new Rectangle(2, a.Bounds.Bottom, width - 3, 6), separator.Bounds);
        Assert.Same(a, menu.GetItemAt(5, a.Bounds.Top + 1));
        var (_, text, keys, _) = a.LayoutMenuItem();
        Assert.True(text.Right < keys.Left);
        menu.RightToLeft = RightToLeft.Yes;
        var (_, mirroredText, mirroredKeys, _) = a.LayoutMenuItem();
        Assert.Equal(width - text.Left, mirroredText.Right);
        Assert.True(mirroredKeys.Right < mirroredText.Left);
        menu.ShowCheckMargin = true;
        menu.PerformLayout();
        Assert.Equal(width + 22, a.Width);
        menu.ShowImageMargin = menu.ShowCheckMargin = false;
        menu.PerformLayout();
        Assert.Equal(width - 25, a.Width);
    }

    private static Form Show(ToolStrip strip)
    {
        var form = new Form { ClientSize = new Size(420, 180) };
        form.Controls.Add(strip);
        form.Show();
        return form;
    }

    private sealed class Command : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool Subscribed => CanExecuteChanged != null;
        public bool Allowed { get; set; }
        public List<object?> Calls { get; } = new();
        public bool CanExecute(object? parameter) => Allowed && parameter is string;
        public void Execute(object? parameter) => Calls.Add(parameter);
        public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    [Fact]
    public void CommandRestoresEnabledAndUnsubscribesWhenTheItemIsDisposed()
    {
        var command = new Command();
        using var button = new ToolStripButton { Enabled = false, CommandParameter = "file", Command = command };
        Assert.True(command.Subscribed);
        Assert.False(button.Enabled);
        button.PerformClick();
        Assert.Empty(command.Calls);
        command.Allowed = true;
        command.Refresh();
        Assert.True(button.Enabled);
        button.PerformClick();
        Assert.Equal("file", Assert.Single(command.Calls));
        button.Command = null;
        Assert.False(button.Enabled);
        Assert.False(command.Subscribed);
        button.Command = command;
        button.Dispose();
        Assert.False(command.Subscribed);
    }

    [Fact]
    public void HostedTextBoxForwardsChangesKeyboardAndValidationWithTheItemAsSender()
    {
        var platform = TestPlatform.Install();
        var strip = new ToolStrip();
        var edit = new ToolStripTextBox();
        strip.Items.Add(edit);
        using var form = Show(strip);
        var host = platform.Windows.Last().Host;
        var seen = new List<string>();
        edit.TextChanged += (sender, _) => { Assert.Same(edit, sender); seen.Add("text"); };
        edit.ReadOnlyChanged += (sender, _) => { Assert.Same(edit, sender); seen.Add("mode"); };
        edit.KeyDown += (sender, e) => { Assert.Same(edit, sender); seen.Add(e.KeyCode.ToString()); };
        edit.Validating += (sender, e) => { Assert.Same(edit, sender); seen.Add("validation"); e.Cancel = true; };
        Assert.True(edit.Control.TabStop);
        edit.Focus();
        Assert.True(edit.Focused);
        edit.TextBox.Text = "sample";
        edit.Select(1, 3);
        Assert.Equal("amp", edit.SelectedText);
        edit.ReadOnly = true;
        host.KeyDown((int)Keys.F2, InputModifiers.None);
        host.KeyUp((int)Keys.F2, InputModifiers.None);
        Assert.False(form.Validate());
        Assert.Equal(new[] { "text", "mode", "F2", "validation" }, seen);
        var control = edit.TextBox;
        edit.Dispose();
        Assert.True(control.IsDisposed);
        Assert.Empty(strip.Items);
        Assert.Empty(strip.Controls);
        control.ReadOnly = false;
        Assert.Equal(4, seen.Count);
    }

    [Fact]
    public void HostedControlsKeepTheirWidthWhenMovingToAndFromOverflow()
    {
        TestPlatform.Install();
        var strip = new ToolStrip { AutoSize = false, Dock = DockStyle.None, Size = new Size(340, 45) };
        using var form = Show(strip);
        var combo = new ToolStripComboBox { ControlAlign = ContentAlignment.BottomLeft };
        var edit = new ToolStripTextBox();
        strip.Items.AddRange(combo, edit);
        Assert.Equal(combo.Bounds.Bottom, combo.ComboBox.Bottom);
        edit.TextBox.Width = 91;
        Assert.Equal(91, edit.Width);
        for (int i = 0; i < 2; i++)
        {
            strip.Width = 80;
            strip.PerformLayout();
            Assert.True(combo.IsOnOverflow);
            Assert.Same(strip, combo.Owner);
            Assert.Same(strip.OverflowButton.DropDown, combo.GetCurrentParent());
            Assert.Same(combo.GetCurrentParent(), combo.Control.Parent);
            strip.Width = 340;
            strip.PerformLayout();
            Assert.False(combo.IsOnOverflow);
            Assert.Same(strip, combo.Control.Parent);
            Assert.Equal(121, combo.ComboBox.Width);
            Assert.Equal(91, edit.TextBox.Width);
        }
    }

    [Fact]
    public void ComboAndProgressBarUseTheHostedControlForValuesAndEvents()
    {
        TestPlatform.Install();
        using var combo = new ToolStripComboBox { Sorted = true };
        Assert.Equal(FlatStyle.Popup, combo.FlatStyle);
        combo.BeginUpdate();
        combo.Items.AddRange("two", "one");
        combo.EndUpdate();
        Assert.Equal(0, combo.FindString("on"));
        Assert.Equal(1, combo.FindStringExact("two"));
        object? source = null;
        combo.SelectedIndexChanged += (sender, _) => source = sender;
        combo.ComboBox.SelectedIndex = 0;
        Assert.Same(combo, source);
        Assert.Equal("one", combo.SelectedItem);
        using var progress = new ToolStripProgressBar { MarqueeAnimationSpeed = 55 };
        progress.RightToLeftLayoutChanged += (sender, _) => source = sender;
        progress.ProgressBar.RightToLeftLayout = true;
        Assert.Same(progress, source);
        Assert.True(progress.RightToLeftLayout);
        Assert.Equal(55, progress.ProgressBar.MarqueeAnimationSpeed);
        using var child = new TextBox();
        Assert.Throws<NotSupportedException>(() => new ToolStripTextBox(child));
        Assert.False(child.IsDisposed);
    }

    [Fact]
    public void FlowBreakAndTextRotationAffectLayout()
    {
        TestPlatform.Install();
        using var strip = new ToolStrip
        {
            AutoSize = false, Size = new Size(300, 180), GripStyle = ToolStripGripStyle.Hidden,
            LayoutStyle = ToolStripLayoutStyle.Flow,
        };
        var a = new ToolStripButton("Long text");
        var b = new ToolStripButton("Next");
        strip.Items.AddRange(a, b);
        var settings = Assert.IsType<FlowLayoutSettings>(strip.LayoutSettings);
        var horizontal = a.GetPreferredSize(Size.Empty);
        a.TextDirection = ToolStripTextDirection.Vertical90;
        var vertical = a.GetPreferredSize(Size.Empty);
        Assert.True(vertical.Height > horizontal.Height);
        Assert.True(vertical.Width < horizontal.Width);
        settings.SetFlowBreak(a, true);
        strip.PerformLayout();
        Assert.True(b.Bounds.Top >= a.Bounds.Bottom);
        settings.SetFlowBreak(a, false);
        strip.PerformLayout();
        Assert.True(b.Bounds.Left >= a.Bounds.Right);
    }

    [Fact]
    public void MovingBetweenDropTargetsOnOneStripRaisesLeaveThenEnter()
    {
        var platform = TestPlatform.Install();
        var strip = new ToolStrip();
        var first = new ToolStripButton("First") { AllowDrop = true };
        var next = new ToolStripButton("Next") { AllowDrop = true };
        strip.Items.AddRange(first, next);
        using var form = Show(strip);
        var host = platform.Windows.Last().Host;
        var data = new PlatformDragData { Text = "test" };
        var events = new List<string>();
        first.DragEnter += (_, e) => { events.Add("first"); e.Effect = DragDropEffects.Copy; };
        first.DragLeave += (_, _) => events.Add("leave");
        next.DragEnter += (_, e) => { events.Add("next"); e.Effect = DragDropEffects.Copy; };
        next.DragOver += (_, e) => e.Effect = DragDropEffects.Copy;
        next.DragDrop += (_, e) => events.Add((string)e.Data!.GetData(DataFormats.Text)!);
        Point At(ToolStripButton b) => new(b.Bounds.Left + 2, b.Bounds.Top + 2);
        Assert.Equal(PlatformDragEffects.Copy, host.DragEnter(At(first), data, PlatformDragEffects.Copy, InputModifiers.None));
        Assert.Equal(PlatformDragEffects.Copy, host.DragOver(At(next), data, PlatformDragEffects.Copy, InputModifiers.None));
        Assert.Equal(PlatformDragEffects.Copy, host.Drop(At(next), data, PlatformDragEffects.Copy, InputModifiers.None));
        Assert.Equal(new[] { "first", "leave", "next", "test" }, events);
    }

    [Fact]
    public void AccessibleMenuChildrenAndKeyboardTrackOneActivationAcrossTwoMenus()
    {
        var platform = TestPlatform.Install();
        var menu = new MenuStrip();
        var file = new ToolStripMenuItem("&File");
        var edit = new ToolStripMenuItem("&Edit");
        Assert.False(file.HasDropDown);
        var open = new ToolStripMenuItem("&Open");
        file.DropDownItems.Add(open);
        edit.DropDownItems.Add("Copy");
        menu.Items.AddRange(file, edit);
        using var form = Show(menu);
        var host = platform.Windows.Last().Host;
        int activate = 0, deactivate = 0;
        menu.MenuActivate += (_, _) => activate++;
        menu.MenuDeactivate += (_, _) => deactivate++;
        Assert.True(file.HasDropDown);
        var accessible = menu.AccessibilityObject.GetChild(0)!;
        Assert.Same(file.AccessibilityObject, accessible);
        Assert.Equal("File", accessible.Name);
        Assert.Equal("Alt+f", accessible.KeyboardShortcut);
        Assert.Equal(AccessibleRole.MenuItem, accessible.Role);
        Assert.Same(accessible, open.AccessibilityObject.Parent);
        open.QueryAccessibilityHelp += (_, e) => { e.HelpString = "Open a file"; e.HelpKeyword = "17"; };
        Assert.Equal(17, open.AccessibilityObject.GetHelpTopic(out _));
        Assert.Equal("Open a file", open.AccessibilityObject.Help);
        accessible.DoDefaultAction();
        Assert.Same(open.AccessibilityObject, accessible.GetChild(0));
        Assert.True(accessible.State.HasFlag(AccessibleStates.Expanded));
        host.KeyDown((int)Keys.Right, InputModifiers.None);
        Assert.True(edit.DropDownVisible);
        Assert.False(file.DropDownVisible);
        Assert.Equal(0, deactivate);
        host.KeyDown((int)Keys.Escape, InputModifiers.None);
        Assert.Equal(1, activate);
        Assert.Equal(1, deactivate);
    }

    [Fact]
    public void SplitButtonMirrorsItsArrowAndInvokesTheDefaultItemBetweenClickEvents()
    {
        TestPlatform.Install();
        using var action = new ToolStripMenuItem("Default");
        using var split = new ToolStripSplitButton
        {
            AutoSize = false, Size = new Size(111, 24), DefaultItem = action, RightToLeft = RightToLeft.Yes,
        };
        Assert.Equal(new Rectangle(0, 0, 11, 24), split.DropDownButtonBounds);
        Assert.Equal(new Rectangle(11, 0, 1, 24), split.SplitterBounds);
        Assert.Equal(new Rectangle(12, 0, 99, 24), split.ButtonBounds);
        var calls = new List<string>();
        split.Click += (_, _) => calls.Add("click");
        split.ButtonClick += (_, _) => calls.Add("button");
        split.ButtonDoubleClick += (_, _) => calls.Add("double");
        action.Click += (_, _) => calls.Add("default");
        split.PerformButtonClick();
        split.OnButtonDoubleClick(EventArgs.Empty);
        Assert.Equal(new[] { "click", "default", "button", "double" }, calls);
    }
}
