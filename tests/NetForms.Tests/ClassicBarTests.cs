using System.Collections;
using System.ComponentModel;
using NetForms.Design.Serialization;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public class ClassicBarTests
{
    [Fact]
    public void SpringPanelsShareSpaceRespectMinimumsAndSupportOwnerDrawing()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(420, 120) };
        var bar = new StatusBar { ShowPanels = true, SizingGrip = false };
        var fixedPanel = new StatusBarPanel { Name = "first", Width = 70 };
        var spring = new StatusBarPanel { AutoSize = StatusBarPanelAutoSize.Spring, MinWidth = 210 };
        var custom = new StatusBarPanel { AutoSize = StatusBarPanelAutoSize.Spring, Style = StatusBarPanelStyle.OwnerDraw };
        bar.Panels.AddRange([fixedPanel, spring, custom]);
        form.Controls.Add(bar);
        var drawings = new List<(StatusBarPanel, int)>();
        bar.DrawItem += (_, e) =>
        {
            drawings.Add((e.Panel, e.Index));
            e.Graphics.FillRectangle(Brushes.Red, e.Bounds);
        };
        form.Show();
        var window = platform.Windows.Last();
        Assert.Equal(DockStyle.Bottom, bar.Dock);
        Assert.Equal(form.ClientSize.Height, bar.Bottom);
        Assert.Equal((70, 210, 140), (fixedPanel.Width, spring.Width, custom.Width));
        using var bitmap = window.Paint();
        Assert.Equal((custom, 2), Assert.Single(drawings));
        Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(300, bar.Top + 8).ToArgb());
        var clicks = new List<StatusBarPanelClickEventArgs>();
        bar.PanelClick += (_, e) => clicks.Add(e);
        window.Click(new Point(295, bar.Top + 10));
        Assert.Same(custom, Assert.Single(clicks).StatusBarPanel);
        Assert.Equal((295, 10), (clicks[0].X, clicks[0].Y));
        form.ClientSize = new Size(570, 170);
        Assert.Equal((250, 250), (spring.Width, custom.Width));
        bar.RightToLeft = RightToLeft.Yes;
        window.Click(new Point(540, bar.Top + 10));
        Assert.Same(fixedPanel, clicks[1].StatusBarPanel);
        bar.ShowPanels = false;
        bar.Text = "Complete";
        window.Click(new Point(540, bar.Top + 10));
        Assert.Equal(2, clicks.Count);
    }

    [Fact]
    public void ContentsWidthsTrackTextAndPanelsHaveOneOwner()
    {
        TestPlatform.Install();
        using var bar = new StatusBar { ShowPanels = true, Width = 440 };
        var init = new StatusBarPanel();
        init.BeginInit();
        init.MinWidth = 31;
        init.Width = 4;
        init.EndInit();
        Assert.Equal(31, init.Width);
        Assert.Throws<ArgumentOutOfRangeException>(() => init.Width = 30);
        Assert.Throws<InvalidEnumArgumentException>(() => init.BorderStyle = 0);
        bar.Panels.Add(init);
        var dynamic = bar.Panels.Add("Status");
        dynamic.AutoSize = StatusBarPanelAutoSize.Contents;
        int original = dynamic.Width;
        dynamic.Text = "Request completed successfully";
        Assert.True(dynamic.Width > original);
        var fresh = new StatusBarPanel { Name = "progress" };
        Assert.Throws<ArgumentException>(() => bar.Panels.AddRange([fresh, init]));
        Assert.Null(fresh.Parent);
        ((IList)bar.Panels)[0] = fresh;
        Assert.Null(init.Parent);
        Assert.Same(fresh, bar.Panels["PROGRESS"]);
        Assert.Same(bar, fresh.Parent);
        fresh.Dispose();
        Assert.Null(fresh.Parent);
        Assert.Same(dynamic, Assert.Single(bar.Panels));
        bool disposed = false;
        dynamic.Disposed += (_, _) => disposed = true;
        bar.Dispose();
        Assert.True(disposed);
        init.Dispose();
    }

    [Fact]
    public void ToolbarWrapsAndTracksToggleDropdownAndImageListLifetime()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(125, 190) };
        using var imageList = new ImageList { ImageSize = new Size(12, 12) };
        using var icon = new Bitmap(12, 12);
        using (var graphics = Graphics.FromImage(icon)) graphics.Clear(Color.Red);
        imageList.Images.Add("pin", icon);
        var bar = new ToolBar
        {
            ButtonSize = new Size(50, 26), DropDownArrows = true, ImageList = imageList, Appearance = ToolBarAppearance.Flat
        };
        var toggle = new ToolBarButton { Name = "pin", Style = ToolBarButtonStyle.ToggleButton, ImageKey = "pin" };
        var separator = new ToolBarButton { Style = ToolBarButtonStyle.Separator };
        var menu = new ToolBarButton("More") { Style = ToolBarButtonStyle.DropDownButton };
        var last = new ToolBarButton("Last");
        bar.Buttons.AddRange([toggle, separator, menu, last]);
        form.Controls.Add(bar);
        var clicks = new List<(ToolBarButton, bool)>();
        var drops = new List<ToolBarButton>();
        bar.ButtonClick += (_, e) => clicks.Add((e.Button, e.Button.Pushed));
        bar.ButtonDropDown += (_, e) => drops.Add(e.Button);
        form.Show();
        var window = platform.Windows.Last();
        Assert.Same(toggle, bar.Buttons["PIN"]);
        Assert.Equal(63, menu.Rectangle.Width);
        Assert.True(last.Rectangle.Top > toggle.Rectangle.Top);
        Assert.Equal(last.Rectangle.Bottom + 2, bar.Height);
        int height = bar.Height;
        Point Center(ToolBarButton button) => new(button.Rectangle.X + button.Rectangle.Width / 2,
            button.Rectangle.Y + button.Rectangle.Height / 2);
        Point point = Center(toggle);
        using var painted = window.Paint();
        Assert.Equal(Color.Red.ToArgb(), painted.GetPixel(point.X, point.Y).ToArgb());
        window.Click(point);
        window.Click(Center(separator));
        window.Click(Center(menu));
        window.Click(new Point(menu.Rectangle.Right - 4, menu.Rectangle.Top + 6));
        window.Click(point);
        toggle.Enabled = false;
        window.Click(point);
        Assert.Equal(new[] { (toggle, true), (menu, false), (toggle, false) }, clicks);
        Assert.Same(menu, Assert.Single(drops));
        form.ClientSize = new Size(310, 190);
        Assert.True(bar.Height < height);
        Assert.Equal(toggle.Rectangle.Y, last.Rectangle.Y);
        bar.RightToLeft = RightToLeft.Yes;
        Assert.True(toggle.Rectangle.Left > last.Rectangle.Left);
        separator.Visible = false;
        Assert.Equal(Rectangle.Empty, separator.Rectangle);
        imageList.Dispose();
        Assert.Null(bar.ImageList);
        Assert.Equal(Size.Empty, bar.ImageSize);
    }

    [Fact]
    public void ToolbarKeyboardNavigationSkipsDisabledButtonsAndOpensTheCurrentMenu()
    {
        var platform = TestPlatform.Install();
        using var form = new Form();
        using var context = new ContextMenu([new MenuItem("Go")]);
        var bar = new ToolBar { TabStop = true, DropDownArrows = true };
        var first = new ToolBarButton("First");
        var last = new ToolBarButton("Last") { Style = ToolBarButtonStyle.DropDownButton };
        bar.Buttons.AddRange([first, new ToolBarButton("disabled") { Enabled = false }, last]);
        form.Controls.Add(bar);
        var actions = new List<string>();
        bar.ButtonDropDown += (_, e) =>
        {
            actions.Add(e.Button.Text);
            e.Button.DropDownMenu = context;
        };
        context.Popup += (_, _) => actions.Add("menu");
        form.Show();
        var host = platform.Windows.Last().Host;
        host.Activated();
        bar.Focus();
        host.KeyDown((int)Keys.Right, InputModifiers.None);
        host.KeyDown((int)Keys.F4, InputModifiers.None);
        Assert.Equal(new[] { "Last", "menu" }, actions);
        Assert.Same(bar, context.SourceControl);
        Assert.Throws<ArgumentException>(() => last.DropDownMenu = new MainMenu());
    }

    [Fact]
    public void DesignerRoundTripPreservesBarItemFieldsAndReferences()
    {
        TestPlatform.Install();
        const string source = """
            namespace Legacy
            {
                partial class Demo : Form
                {
                    private void InitializeComponent()
                    {
                        tools = new ToolBar();
                        toggle = new ToolBarButton();
                        status = new StatusBar();
                        panel = new StatusBarPanel();
                        ((System.ComponentModel.ISupportInitialize)panel).BeginInit();
                        SuspendLayout();
                        toggle.Text = "Bold";
                        toggle.Style = ToolBarButtonStyle.ToggleButton;
                        tools.Buttons.AddRange(new ToolBarButton[] { toggle });
                        panel.Text = "Ready";
                        panel.AutoSize = StatusBarPanelAutoSize.Spring;
                        status.Panels.AddRange(new StatusBarPanel[] { panel });
                        status.ShowPanels = true;
                        Controls.Add(tools);
                        Controls.Add(status);
                        ((System.ComponentModel.ISupportInitialize)panel).EndInit();
                        ResumeLayout(false);
                    }

                    private ToolBar tools;
                    private ToolBarButton toggle;
                    private StatusBar status;
                    private StatusBarPanel panel;
                }
            }
            """;
        var first = new DesignerCodeReader().Read(source);
        using var original = Assert.IsType<Form>(first.Root.Instance);
        var tool = Assert.Single(original.Controls.OfType<ToolBar>());
        var button = Assert.Single(tool.Buttons);
        button.Text = "Полужирный";
        var written = new DesignerCodeWriter().Write(first, source);
        var second = new DesignerCodeReader().Read(written);
        using var copy = Assert.IsType<Form>(second.Root.Instance);
        var toolbar = Assert.Single(copy.Controls.OfType<ToolBar>());
        var status = Assert.Single(copy.Controls.OfType<StatusBar>());
        Assert.Equal("Полужирный", Assert.Single(toolbar.Buttons).Text);
        Assert.Equal(ToolBarButtonStyle.ToggleButton, toolbar.Buttons[0].Style);
        Assert.Same(toolbar.Buttons[0], second.Components.Single(c => c.Name == "toggle").Instance);
        Assert.True(status.ShowPanels);
        Assert.Equal("Ready", Assert.Single(status.Panels).Text);
        Assert.Equal(StatusBarPanelAutoSize.Spring, status.Panels[0].AutoSize);
        Assert.Same(status.Panels[0], second.Components.Single(c => c.Name == "panel").Instance);
    }
}
