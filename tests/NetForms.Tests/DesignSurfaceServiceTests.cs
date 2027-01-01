using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using System.Windows.Forms.Design.Behavior;
using Xunit;

namespace NetForms.Tests;

public sealed class DesignSurfaceServiceTests
{
    private static T Get<T>(IServiceProvider provider) => Assert.IsAssignableFrom<T>(provider.GetService(typeof(T)));

    [Fact]
    public void SurfaceManagesDocumentServicesSitesAndUnload()
    {
        var platform = TestPlatform.Install();
        int windows = platform.Windows.Count;
        using var manager = new DesignSurfaceManager();
        var events = Get<IDesignerEventService>(manager);
        using var surface = manager.CreateDesignSurface();
        Assert.Throws<InvalidOperationException>(() => surface.View);
        var host = Get<IDesignerHost>(surface);
        Assert.Same(host, surface.ComponentContainer);
        Assert.Same(host, events.Designers[0]);
        Assert.Same(surface, Assert.Single(manager.DesignSurfaces.Cast<DesignSurface>()));
        var selection = Get<ISelectionService>(surface);
        var log = new List<string>();
        surface.Loading += (_, _) => log.Add("loading:" + host.Loading);
        surface.Loaded += (_, e) => log.Add("loaded:" + e.HasSucceeded);
        host.LoadComplete += (_, _) => log.Add("complete:" + host.Loading);
        selection.SelectionChanged += (_, _) => log.Add("selection:" + selection.SelectionCount);
        surface.BeginLoad(typeof(Form));
        Assert.Equal(["loading:True", "loaded:True", "complete:False", "selection:1"], log);
        Assert.True(surface.IsLoaded);
        Assert.Empty(surface.LoadErrors);
        var root = Assert.IsType<Form>(host.RootComponent);
        Assert.Same(root, selection.PrimarySelection);
        Assert.Same(surface.View, surface.View);
        Assert.NotSame(root, surface.View);
        Assert.Throws<InvalidOperationException>(() => surface.BeginLoad(typeof(Form)));
        Assert.Throws<InvalidOperationException>(() => host.DestroyComponent(root));
        manager.ActiveDesignSurface = surface;
        Assert.Same(host, events.ActiveDesigner);

        var changes = Get<IComponentChangeService>(surface);
        changes.ComponentRename += (_, e) => log.Add(e.OldName + "/" + e.NewName);
        var button = (Button)host.CreateComponent(typeof(Button), "myButton");
        root.Controls.Add(button);
        Assert.True(button.Site!.DesignMode);
        Assert.Same(host, Get<IDesignerHost>(button.Site));
        Assert.Equal("myButton", button.Name);
        var service = Get<IReferenceService>(surface);
        Assert.Same(button, service.GetReference("MYBUTTON"));
        Assert.Same(button, service.GetComponent(button.DataBindings));
        Assert.Equal("myButton.DataBindings", service.GetName(button.DataBindings));
        TypeDescriptor.GetProperties(button)["Name"]!.SetValue(button, "okButton");
        Assert.Equal("myButton/okButton", log[^1]);
        Assert.Equal("okButton", button.Site.Name);
        Assert.Throws<InvalidOperationException>(() => host.CreateComponent(typeof(Button), "okButton"));
        var services = (IServiceContainer)button.Site;
        services.AddService(typeof(Random), new Random(0));
        Assert.NotNull(Get<Random>(button.Site));
        Assert.Null(surface.GetService(typeof(Random)));

        surface.Dispose();
        Assert.True(button.IsDisposed);
        Assert.True(root.IsDisposed);
        Assert.Empty(manager.DesignSurfaces);
        Assert.Null(events.ActiveDesigner);
        Assert.Equal(windows, platform.Windows.Count);
    }

    [Fact]
    public void TransactionsDeferSelectionEventsUntilTheOutermostCommit()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Get<IDesignerHost>(surface);
        var selection = Get<ISelectionService>(surface);
        var log = new List<string>();
        host.TransactionOpened += (_, _) => log.Add(host.TransactionDescription);
        host.TransactionClosed += (_, e) => log.Add(e.TransactionCommitted + "/" + e.LastTransaction);
        selection.SelectionChanged += (_, _) => log.Add("selected " + selection.SelectionCount);
        using var outer = host.CreateTransaction("outer");
        var a = host.CreateComponent(typeof(Button));
        var b = host.CreateComponent(typeof(Label));
        selection.SetSelectedComponents(new[] { a });
        using var inner = host.CreateTransaction("inner");
        selection.SetSelectedComponents(new[] { b }, SelectionTypes.Add);
        Assert.Same(a, selection.PrimarySelection);
        selection.SetSelectedComponents(new[] { b }, SelectionTypes.Primary);
        Assert.Same(b, selection.PrimarySelection);
        inner.Cancel();
        Assert.True(host.InTransaction);
        outer.Commit();
        Assert.False(host.InTransaction);
        Assert.Equal(["outer", "inner", "False/False", "True/True", "selected 2"], log);
        host.DestroyComponent(b);
        Assert.Same(a, selection.PrimarySelection);
        Assert.Equal("selected 1", log[^1]);
    }

    [Fact]
    public void LoadErrorsAreReportedWithoutReturningALeftoverView()
    {
        TestPlatform.Install();
        using var failed = new DesignSurface(typeof(string));
        Assert.False(failed.IsLoaded);
        Assert.Single(failed.LoadErrors);
        Assert.Empty(failed.ComponentContainer.Components);
        Assert.Throws<InvalidOperationException>(() => failed.View);
    }

    private sealed class Commands(IComponent component) : DesignerActionList(component)
    {
        internal int Calls;
        [DisplayName("Edit title"), Description("Caption"), Category("Text")]
        public string Title { get; set; } = "";
        public void Run() => Calls++;
        public void Ignore(int value) => Calls += value;
    }

    [Fact]
    public void ActionServiceCombinesDesignerAndServiceActionsAndReleasesRemovedComponents()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Get<IDesignerHost>(surface);
        var button = host.CreateComponent(typeof(Button));
        var actions = new Commands(button);
        var items = actions.GetSortedActionItems();
        Assert.Equal(2, items.Count);
        var title = Assert.IsType<DesignerActionPropertyItem>(items[0]);
        Assert.Equal(("Title", "Edit title", "Text", "Caption"), (title.MemberName, title.DisplayName, title.Category, title.Description));
        Assert.IsType<DesignerActionMethodItem>(items[1]).Invoke();
        Assert.Equal(1, actions.Calls);
        var designer = Assert.IsAssignableFrom<ControlDesigner>(host.GetDesigner(button));
        var set = Get<DesignerCommandSet>(button.Site!);
        Assert.Same(designer.ActionLists, set.ActionLists);
        designer.ActionLists.Add(actions);
        using var service = new DesignerActionService(surface);
        var registered = new Commands(button);
        service.Add(button, registered);
        Assert.Equal(2, service.GetComponentActions(button).Count);
        Assert.Same(registered, service.GetComponentActions(button, ComponentActionsType.Service)[0]);
        host.DestroyComponent(button);
        Assert.False(service.Contains(button));
    }

    [Fact]
    public void ToolboxAndDesignerUseDesignTimePropertiesAndCanPaintTheFrame()
    {
        var platform = TestPlatform.Install();
        int windows = platform.Windows.Count;
        using var surface = new DesignSurface(typeof(Form));
        var host = Get<IDesignerHost>(surface);
        var root = (Form)host.RootComponent;
        var tools = Assert.IsAssignableFrom<IToolboxUser>(host.GetDesigner(root));
        var panelTool = new ToolboxItem(typeof(Panel));
        Assert.True(tools.GetToolSupported(panelTool));
        Assert.False(tools.GetToolSupported(new ToolboxItem(typeof(Form))));
        tools.ToolPicked(panelTool);
        var panel = Assert.IsType<Panel>(Assert.Single(root.Controls.Cast<Control>()));
        panel.Location = new Point(35, 44);
        var tool = new ToolboxItem(typeof(Button));
        var created = new List<string>();
        tool.ComponentsCreating += (_, e) => { Assert.Same(host, e.DesignerHost); created.Add("before"); };
        tool.ComponentsCreated += (_, e) => created.Add(Assert.Single(e.Components).GetType().Name);
        tool.Lock();
        Assert.Throws<InvalidOperationException>(() => tool.Properties["DisplayName"] = "New name");
        tools.ToolPicked(tool);
        Assert.Equal(["before", "Button"], created);
        var button = Assert.IsType<Button>(Assert.Single(panel.Controls.Cast<Control>()));
        button.Location = new Point(10, 15);
        var designer = Assert.IsAssignableFrom<ControlDesigner>(host.GetDesigner(button));
        var parent = Assert.IsAssignableFrom<ParentControlDesigner>(host.GetDesigner(panel));
        Assert.Same(parent, ((ITreeDesigner)designer).Parent);
        Assert.Same(button, Assert.Single(parent.AssociatedComponents.Cast<Control>()));
        var props = TypeDescriptor.GetProperties(button);
        props["Visible"]!.SetValue(button, false);
        props["Enabled"]!.SetValue(button, false);
        Assert.Equal(false, props["Visible"]!.GetValue(button));
        Assert.True(button.Visible);
        Assert.True(button.Enabled);
        var service = Get<BehaviorService>(surface);
        Assert.Equal(new Point(60, 74), service.ControlToAdornerWindow(button));
        Assert.Equal(12, designer.GetGlyphs(GlyphSelectionType.SelectedPrimary).Count);
        button.Dock = DockStyle.Top;
        Assert.Equal(SelectionRules.BottomSizeable | SelectionRules.Visible, designer.SelectionRules);
        button.Dock = DockStyle.None;
        props["Locked"]!.SetValue(button, true);
        Assert.Equal(SelectionRules.Locked | SelectionRules.Visible, designer.SelectionRules);
        var frame = Assert.IsAssignableFrom<Control>(surface.View);
        using var image = new Bitmap(frame.Width, frame.Height);
        frame.DrawToBitmap(image, frame.ClientRectangle);
        Assert.NotEqual(image.GetPixel(2, 2).ToArgb(), image.GetPixel(17, 17).ToArgb());
        Assert.Equal(windows, platform.Windows.Count);
    }

    [Fact]
    public void DesignFrameMovesResizesAndCancelsWithoutInvokingTheButton()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Get<IDesignerHost>(surface);
        var service = Get<BehaviorService>(surface);
        var selection = Get<ISelectionService>(surface);
        var frame = (Control)surface.View;
        var button = (Button)host.CreateComponent(typeof(Button), "go");
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        button.Bounds = new Rectangle(31, 32, 71, 23);
        ((Form)host.RootComponent).Controls.Add(button);
        void Drag(int x, int y, int dx, int dy, bool cancel)
        {
            frame.RaiseMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
            frame.RaiseMouseMove(new MouseEventArgs(MouseButtons.Left, 0, x + dx, y + dy, 0));
            if (cancel) frame.RaiseKeyDown(Keys.Escape);
            frame.RaiseMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x + dx, y + dy, 0));
        }
        Drag(50, 55, 17, 24, false);
        Assert.Same(button, selection.PrimarySelection);
        Assert.Equal(new Rectangle(48, 56, 71, 23), button.Bounds);
        var rect = service.ControlRectInAdornerWindow(button);
        Drag(rect.Right + 4, rect.Bottom + 4, 10, 8, false);
        Assert.Equal(new Rectangle(48, 56, 81, 31), button.Bounds);
        Drag(70, 80, 15, 15, true);
        Assert.Equal(new Rectangle(48, 56, 81, 31), button.Bounds);
        Assert.False(host.InTransaction);
        Assert.Equal(0, clicks);
    }

    private sealed class Input(BehaviorService service, bool chain) : Behavior(chain, service)
    {
        internal int Down;
        public override bool OnMouseDown(Glyph? g, MouseButtons button, Point mouseLoc)
        {
            Down++;
            return base.OnMouseDown(g, button, mouseLoc);
        }
    }

    [Fact]
    public void AdornerStackChainsInputAndMarginGuidesRespectTheSide()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var service = Get<BehaviorService>(surface);
        var first = new Input(service, false);
        var second = new Input(service, true);
        service.PushBehavior(first);
        service.PushBehavior(second);
        service.CurrentBehavior!.OnMouseDown(null, MouseButtons.Left, Point.Empty);
        Assert.Equal((1, 1), (first.Down, second.Down));
        Assert.Same(first, service.PopBehavior(first));
        Assert.Null(service.GetNextBehavior(second));
        Assert.Same(second, service.PopBehavior(second));
        var line = new SnapLine(SnapLineType.Vertical, 12, "Margin.Left");
        Assert.False(SnapLine.ShouldSnap(line, line));
        Assert.True(SnapLine.ShouldSnap(line, new SnapLine(SnapLineType.Vertical, 20, "Margin.Right")));
        Assert.True(SnapLine.ShouldSnap(line, new SnapLine(SnapLineType.Vertical, 20, "Padding.Left")));
        Assert.False(SnapLine.ShouldSnap(line, new SnapLine(SnapLineType.Vertical, 20, "Padding.Right")));
        var options = new WindowsFormsDesignerOptionService();
        var serviceOptions = (IDesignerOptionService)options;
        serviceOptions.SetOptionValue("DesignerOptions", "GridSize", new Size(-3, 300));
        Assert.Equal(new Size(2, 200), options.CompatibilityOptions.GridSize);
    }
}
