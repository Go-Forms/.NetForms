using System.ComponentModel;
using System.Windows.Input;
using Xunit;

namespace NetForms.Tests;

public sealed class ControlCompatibilityTests
{
    [Fact]
    public void CollectionsKeepTheSameOrderThroughLayoutAndComponentApis()
    {
        TestPlatform.Install();
        using var form = new Form();
        using var strip = new ToolStrip();
        var button = new Button();
        form.Controls.AddRange(strip, button);
        System.Windows.Forms.Layout.ArrangedElementCollection controls = form.Controls;
        System.Windows.Forms.Layout.ArrangedElementCollection items = strip.Items;
        var copy = Assert.IsType<Control.ControlCollection>(((ICloneable)controls).Clone());
        Assert.Same(form, copy.Owner);
        Assert.Equal(controls, copy);
        button.BringToFront();
        Assert.Same(button, controls.Cast<Control>().First());
        Assert.Same(strip, copy[0]);
        var item = strip.Items.Add("One");
        var destination = new object[2];
        items.CopyTo(destination, 1);
        Assert.Same(item, destination[1]);
        var args = new LayoutEventArgs(item, "Text");
        Assert.Same(item, args.AffectedComponent);
        Assert.Null(args.AffectedControl);
        Assert.Same(button, new LayoutEventArgs(button, "Size").AffectedControl);
        Assert.Empty(new FormCollection());
        Assert.Same(Application.OpenForms, Application.OpenForms);
    }

    [Fact]
    public void LinkLabelAsAButtonActivatesTheFirstEnabledLink()
    {
        TestPlatform.Install();
        using var label = new LinkLabel { Text = "Links" };
        label.Links.Add(0, 1).Enabled = false;
        var active = label.Links.Add(2, 1);
        IButtonControl button = label;
        button.DialogResult = DialogResult.OK;
        Assert.Equal(DialogResult.OK, button.DialogResult);
        Assert.Throws<InvalidEnumArgumentException>(() => button.DialogResult = (DialogResult)999);
        var clicks = new List<LinkLabelLinkClickedEventArgs>();
        label.LinkClicked += (_, e) => clicks.Add(e);
        button.PerformClick();
        label.Links.Clear();
        button.PerformClick();
        Assert.Same(active, Assert.Single(clicks).Link);
        Assert.Equal(MouseButtons.Left, clicks[0].Button);
    }

    [Fact]
    public void EnterOnAFocusedLinkActivatesItExactlyOnce()
    {
        var platform = TestPlatform.Install();
        using var form = new Form();
        var label = new LinkLabel { Text = "Go" };
        form.Controls.Add(label);
        form.Show();
        label.Focus();
        int clicks = 0;
        label.LinkClicked += (_, _) => clicks++;
        var host = platform.Windows.Last().Host;
        host.KeyDown((int)Keys.Return, NetForms.Platform.InputModifiers.None);
        host.KeyUp((int)Keys.Return, NetForms.Platform.InputModifiers.None);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void LinkAreaAndNamedLinksCountTextElementsAndClearingReallyDisablesTheLink()
    {
        TestPlatform.Install();
        using var label = new LinkLabel { Text = "a\U0001F603e\u0301z" };
        var links = label.Links;
        Assert.False(links.LinksAdded);
        Assert.Equal(4, Assert.Single(links).Length);
        label.LinkArea = new LinkArea(1, -1);
        Assert.Equal(new LinkArea(1, 3), label.LinkArea);
        label.Text += "!";
        Assert.Equal(4, links[0].Length);
        links.Clear();
        Assert.False(label.TabStop);
        Assert.True(label.LinkArea.IsEmpty);
        var last = links.Add(3, 1);
        last.Name = "Go";
        var first = links.Add(0, 1);
        Assert.True(label.TabStop);
        Assert.True(links.LinksAdded);
        Assert.Same(first, links[0]);
        Assert.Same(last, links["go"]);
        links.RemoveByKey("GO");
        Assert.False(links.ContainsKey("go"));
        Assert.Same(first, Assert.Single(links));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.LinkArea = new LinkArea(0, -2));
    }

    private sealed class TestCommand : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        internal bool Allowed { get; set; }
        internal int SubscriberCount => CanExecuteChanged?.GetInvocationList().Length ?? 0;
        internal List<string> Calls { get; } = new();
        public bool CanExecute(object? parameter) { Calls.Add($"can:{parameter}"); return Allowed; }
        public void Execute(object? parameter) => Calls.Add($"execute:{parameter}");
        internal void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    [Fact]
    public void ButtonCommandsFollowWinFormsEventOrderAndReleaseSubscriptions()
    {
        TestPlatform.Install();
        var command = new TestCommand();
        using var button = new Button();
        button.Click += (_, _) => command.Calls.Add("click");
        button.CommandChanged += (_, _) => command.Calls.Add("command");
        button.CommandParameterChanged += (_, _) => command.Calls.Add("parameter");
        button.CommandCanExecuteChanged += (_, _) => command.Calls.Add("changed");
        button.Command = command;
        button.CommandParameter = 42;
        button.PerformClick();
        Assert.False(button.Enabled);
        command.Allowed = true;
        command.Refresh();
        button.PerformClick();
        Assert.Equal(new[] { "command", "can:", "parameter", "changed", "can:42", "click", "execute:42" }, command.Calls);
        button.Command = null;
        Assert.Equal(0, command.SubscriberCount);
        button.Enabled = false;
        button.Command = command;
        Assert.True(button.Enabled);
        button.Command = null;
        Assert.False(button.Enabled);
        button.Command = command;
        button.Dispose();
        Assert.Equal(0, command.SubscriberCount);
    }

    [Fact]
    public void DataContextAndDirectionPropagateThroughNestedControls()
    {
        using var panel = new Panel { RightToLeft = RightToLeft.Yes, DataContext = "initial" };
        using var child = new Panel();
        using var leaf = new TextBox();
        child.Controls.Add(leaf);
        panel.Controls.Add(child);
        Assert.Equal("initial", leaf.DataContext);
        Assert.Equal(RightToLeft.Yes, leaf.RightToLeft);
        int changes = 0;
        leaf.DataContextChanged += (_, _) => changes++;
        panel.DataContext = "changed";
        Assert.Equal("changed", leaf.DataContext);
        child.DataContext = "own";
        panel.DataContext = "again";
        Assert.Equal("own", leaf.DataContext);
        Assert.Equal(3, changes);
        child.DataContext = null;
        Assert.Equal("again", leaf.DataContext);
        var descriptor = TypeDescriptor.GetProperties(child)[nameof(Control.RightToLeft)]!;
        Assert.False(descriptor.ShouldSerializeValue(child));
        child.RightToLeft = RightToLeft.No;
        Assert.True(descriptor.ShouldSerializeValue(child));
        Assert.Equal(RightToLeft.No, leaf.RightToLeft);
        child.ResetRightToLeft();
        Assert.Equal(RightToLeft.Yes, leaf.RightToLeft);
        panel.Controls.Remove(child);
        Assert.Equal(RightToLeft.No, leaf.RightToLeft);
        Assert.Null(leaf.DataContext);
    }

    [Fact]
    public void StandardInterfacesDispatchToTheControl()
    {
        TestPlatform.Install();
        using var c = new Control();
        c.CreateControl();
        ISynchronizeInvoke sync = c;
        var asyncResult = sync.BeginInvoke(new Func<int, int>(a => a + 1), new object[] { 41 });
        Assert.Equal(42, sync.EndInvoke(asyncResult));
        var events = new List<string>();
        c.DragEnter += (_, _) => events.Add("enter");
        c.DragOver += (_, _) => events.Add("over");
        c.DragDrop += (_, _) => events.Add("drop");
        c.DragLeave += (_, _) => events.Add("leave");
        IDropTarget target = c;
        var e = new DragEventArgs(null, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.None);
        target.OnDragEnter(e);
        target.OnDragOver(e);
        target.OnDragDrop(e);
        target.OnDragLeave(EventArgs.Empty);
        Assert.Equal(new[] { "enter", "over", "drop", "leave" }, events);
    }

    [Fact]
    public void LabelDrawsListAndDirectImagesAndMirrorsTheirAlignment()
    {
        TestPlatform.Install();
        using var red = new Bitmap(12, 12);
        using (var g = Graphics.FromImage(red)) g.Clear(Color.Red);
        using var list = new ImageList();
        list.Images.Add("red", red);
        using var label = new Label { Size = new Size(64, 40), Image = red };
        using var surface = new Bitmap(64, 40);
        label.DrawToBitmap(surface, label.ClientRectangle);
        Assert.Equal(Color.Red.ToArgb(), surface.GetPixel(26, 14).ToArgb());
        Assert.NotEqual(Color.Red.ToArgb(), surface.GetPixel(25, 14).ToArgb());
        label.ImageList = list;
        Assert.Null(label.Image);
        label.ImageIndex = 5;
        Assert.Equal(0, label.ImageIndex);
        label.ImageKey = "red";
        Assert.Equal(-1, label.ImageIndex);
        label.ImageAlign = ContentAlignment.BottomRight;
        label.Padding = new Padding(3);
        label.RightToLeft = RightToLeft.Yes;
        label.DrawToBitmap(surface, label.ClientRectangle);
        Assert.Equal(Color.Red.ToArgb(), surface.GetPixel(5, 21).ToArgb());
        label.Image = red;
        Assert.Null(label.ImageList);
        Assert.Equal("", label.ImageKey);
        Assert.Throws<ArgumentOutOfRangeException>(() => label.ImageIndex = -2);
    }

    [Fact]
    public void TrackBarAllowsDesignerPropertyOrderAndClampsOnlyAtEndInit()
    {
        using var track = new TrackBar();
        var values = new List<int>();
        track.ValueChanged += (_, _) => values.Add(track.Value);
        track.BeginInit();
        track.Value = 45;
        track.Maximum = 50;
        track.EndInit();
        Assert.Equal(45, track.Value);
        track.BeginInit();
        track.Value = -5;
        track.EndInit();
        Assert.Equal(new[] { 45, -5, 0 }, values);
        Assert.Throws<ArgumentOutOfRangeException>(() => track.Value = 51);
    }

    [Fact]
    public void TabSelectionStartsOnCreationAndImageListAffectsHeaderLayout()
    {
        TestPlatform.Install();
        using var tabs = new TabControl { Width = 400 };
        tabs.TabPages.Add("first", "First", "red");
        tabs.TabPages.Add("second", "Second");
        Assert.Equal(-1, tabs.SelectedIndex);
        Assert.Null(tabs.SelectedTab);
        tabs.CreateControl();
        Assert.Same(tabs.TabPages[0], tabs.SelectedTab);
        tabs.SelectTab("second");
        Assert.Equal(1, tabs.SelectedIndex);
        tabs.DeselectTab(tabs.TabPages[1]);
        Assert.Equal(0, tabs.SelectedIndex);
        var plain = tabs.GetTabRect(0);
        using var image = new Bitmap(16, 16);
        using (var list = new ImageList())
        {
            list.Images.Add("red", image);
            tabs.ImageList = list;
            Assert.True(tabs.GetTabRect(0).Width > plain.Width);
            tabs.RightToLeft = RightToLeft.Yes;
            tabs.RightToLeftLayout = true;
            Assert.True(tabs.GetTabRect(0).X > tabs.GetTabRect(1).X);
        }
        Assert.Null(tabs.ImageList);
        Assert.Equal(plain.Width, tabs.GetTabRect(0).Width);
    }

    [Fact]
    public void ManualScrollBarsRetainRangeAndDoNotMoveChildren()
    {
        TestPlatform.Install();
        using var panel = new Panel { Size = new Size(200, 150) };
        var child = new Button { Location = new Point(10, 15) };
        panel.Controls.Add(child);
        panel.CreateControl();
        var bar = panel.VerticalScroll;
        bar.Minimum = 4;
        bar.Maximum = 222;
        bar.Value = 100;
        bar.Visible = true;
        Assert.True(panel.DisplayRectangle.Width < panel.ClientSize.Width);
        int changes = 0;
        panel.Scroll += (_, e) =>
        {
            changes++;
            Assert.Equal(100, e.OldValue);
            Assert.Equal(106, e.NewValue);
            Assert.Equal(ScrollOrientation.VerticalScroll, e.ScrollOrientation);
            e.NewValue = 105;
        };
        panel.ScrollByUser(106, ScrollEventType.ThumbTrack, true);
        Assert.Equal(105, bar.Value);
        Assert.Equal(1, changes);
        Assert.Equal(Point.Empty, panel.AutoScrollPosition);
        Assert.Equal(new Point(10, 15), child.Location);
        bar.Maximum = 6;
        bar.SmallChange = 5;
        Assert.Equal(6, bar.Value);
        Assert.Equal(3, bar.LargeChange);
        Assert.Equal(3, bar.SmallChange);
        Assert.Throws<ArgumentOutOfRangeException>(() => bar.Value = 7);
        Assert.Throws<ArgumentOutOfRangeException>(() => bar.Minimum = -1);
        bar.Visible = false;
        Assert.Equal(panel.ClientRectangle, panel.DisplayRectangle);
    }

    [Fact]
    public void ReverseSelectionIsNormalizedWhenTheTextBoxIsCreated()
    {
        TestPlatform.Install();
        using var text = new TextBox { Text = "abcdef" };
        text.Select(5, -3);
        Assert.Equal((5, -3), (text.SelectionStart, text.SelectionLength));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.SelectedText);
        text.CreateControl();
        Assert.Equal((2, 3), (text.SelectionStart, text.SelectionLength));
        Assert.Equal("cde", text.SelectedText);
    }

    [Fact]
    public void RepeatedCheckRaisesBothNodeEventsAndHiddenSplitterPanelStaysHidden()
    {
        TestPlatform.Install();
        using var tree = new TreeView();
        var node = tree.Nodes.Add("test");
        var events = new List<string>();
        tree.BeforeCheck += (_, _) => events.Add("before");
        tree.AfterCheck += (_, _) => events.Add("after");
        node.Checked = true;
        node.Checked = true;
        Assert.Equal(new[] { "before", "after", "before", "after" }, events);
        using var split = new SplitContainer();
        split.Panel1.Visible = false;
        split.Width += 50;
        Assert.False(split.Panel1.Visible);
        split.Panel1.MinimumSize = new Size(21, 25);
        Assert.Equal(new Size(21, 25), split.Panel1.MinimumSize);
        using var menu = new ToolStripDropDownMenu { LayoutStyle = ToolStripLayoutStyle.Table };
        Assert.Equal(ToolStripLayoutStyle.Table, menu.LayoutStyle);
    }

    [Fact]
    public void TrackBarCanPaintBothExtremesOfAnIntegerRange()
    {
        TestPlatform.Install();
        using var track = new TrackBar { Minimum = int.MinValue, Maximum = int.MaxValue };
        using var bitmap = new Bitmap(track.Width, track.Height);
        track.Value = int.MinValue;
        track.DrawToBitmap(bitmap, track.ClientRectangle);
        track.Value = int.MaxValue;
        track.DrawToBitmap(bitmap, track.ClientRectangle);
        Assert.Equal(int.MaxValue, track.Value);
    }

    [Fact]
    public void BoundsAndEnumValidationMatchWinForms()
    {
        using var c = new CheckBox();
        c.Margin = new Padding(-2, 1, -3, 5);
        c.Padding = new Padding(-1);
        Assert.Equal(new Padding(0, 1, 0, 5), c.Margin);
        Assert.Equal(Padding.Empty, c.Padding);
        Assert.Throws<InvalidEnumArgumentException>(() => c.Dock = (DockStyle)99);
        Assert.Throws<InvalidEnumArgumentException>(() => c.CheckState = (CheckState)7);
        Assert.Throws<InvalidEnumArgumentException>(() => c.RightToLeft = (RightToLeft)3);
        Assert.Equal(32, (int)AutoCompleteSource.FileSystemDirectories);
        Assert.Equal(512, (int)ListViewHitTestLocations.StateImage);
        Assert.Equal(2048, (int)TreeViewHitTestLocations.LeftOfClientArea);
        Assert.Equal(0, (int)ToolStripGripDisplayStyle.Horizontal);
    }
}
