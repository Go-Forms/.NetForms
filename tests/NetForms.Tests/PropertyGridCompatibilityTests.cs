using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Windows.Forms.Design;
using System.Windows.Forms.PropertyGridInternal;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public class PropertyGridCompatibilityTests
{
    [DefaultProperty(nameof(Title))]
    private class Sample
    {
        public int Count { get; set; }
        public string Title { get; set; } = "Title";
        [Browsable(false)] public int InternalId { get; set; }
        [MergableProperty(false)] public int UniqueId { get; set; }
    }

    [PropertyTab(typeof(SpecialTab), PropertyTabScope.Component)]
    private sealed class TabbedSample : Sample { }

    public sealed class SpecialTab : PropertyTab
    {
        public bool Disposed { get; private set; }
        public override Bitmap Bitmap { get; } = new Bitmap(16, 16);
        public override string TabName => "Special";
        public override PropertyDescriptorCollection GetProperties(object component, Attribute[]? attributes)
        {
            var count = TypeDescriptor.GetProperties(component, attributes)[nameof(Sample.Count)];
            return new PropertyDescriptorCollection(count == null ? [] : [count]);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Bitmap.Dispose();
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private static ToolStrip Toolbar(PropertyGrid grid) => Assert.Single(grid.Controls.OfType<ToolStrip>());

    [Fact]
    public void SortButtonsChangeTheViewAndPreserveTheSelectedProperty()
    {
        TestPlatform.Install();
        using var grid = new PropertyGrid { Size = new Size(350, 260), SelectedObject = new Sample() };
        var toolbar = Toolbar(grid);
        Assert.IsType<PropertiesTab>(grid.SelectedTab);
        Assert.Equal("Title", grid.SelectedGridItem!.Label);
        Assert.Equal(25, toolbar.Height);
        Assert.True(Assert.IsType<ToolStripButton>(toolbar.Items[0]).Checked);
        var sorts = new List<PropertySort>();
        grid.PropertySortChanged += (_, _) => sorts.Add(grid.PropertySort);
        grid.PropertySort = PropertySort.Categorized;
        Assert.Empty(sorts);
        toolbar.Items[1].PerformClick();
        Assert.Equal("Title", grid.SelectedGridItem!.Label);
        Assert.Equal(new[] { "Count", "Title", "UniqueId" }, grid.RootGridItem!.GridItems.Select(p => p.Label));
        toolbar.Items[0].PerformClick();
        Assert.Equal(new[] { PropertySort.Alphabetical, PropertySort.CategorizedAlphabetical }, sorts);
        Assert.Throws<InvalidEnumArgumentException>(() => grid.PropertySort = (PropertySort)10);
        grid.LargeButtons = true;
        Assert.Equal(41, toolbar.Height);
        Assert.Equal(new Size(32, 32), toolbar.ImageScalingSize);
        grid.ToolbarVisible = false;
        Assert.False(toolbar.Visible);
    }

    [Fact]
    public void FilteringAndMultipleSelectionUseDescriptorsAndOwnTheSelectionArray()
    {
        TestPlatform.Install();
        var sample = new Sample();
        using var grid = new PropertyGrid { PropertySort = PropertySort.Alphabetical, SelectedObject = sample };
        grid.BrowsableAttributes = new AttributeCollection(BrowsableAttribute.No);
        Assert.Equal("InternalId", Assert.Single(grid.RootGridItem!.GridItems).Label);
        grid.BrowsableAttributes = null;
        var objects = new object[] { sample, new Sample() };
        grid.SelectedObjects = objects;
        objects[0] = new object();
        Assert.Same(sample, grid.SelectedObject);
        Assert.Equal(new[] { "Count", "Title" }, grid.RootGridItem!.GridItems.Select(p => p.Label));
        Assert.Throws<ArgumentException>(() => grid.SelectedObjects = [new Sample(), null]);
        Assert.Same(sample, grid.SelectedObject);
        grid.SelectedObject = null;
        Assert.Null(grid.SelectedGridItem);
        Assert.Null(grid.RootGridItem);
        Assert.Equal(new Point(8, 23), grid.ContextMenuDefaultLocation);
    }

    [Fact]
    public void ComponentTabsAreSelectedByClickAndDisposedWhenTheyAreNoLongerCommon()
    {
        TestPlatform.Install();
        var sample = new TabbedSample();
        using var grid = new PropertyGrid { SelectedObject = sample, PropertySort = PropertySort.Alphabetical };
        Assert.Equal(2, grid.PropertyTabs.Count);
        var special = Assert.IsType<SpecialTab>(grid.PropertyTabs[1]);
        Assert.Same(sample, Assert.Single(special.Components!));
        var changes = new List<PropertyTabChangedEventArgs>();
        grid.PropertyTabChanged += (_, e) => changes.Add(e);
        Toolbar(grid).Items.OfType<ToolStripButton>().Single(b => b.Text == special.TabName).PerformClick();
        Assert.Same(special, grid.SelectedTab);
        Assert.Equal("Count", Assert.Single(grid.RootGridItem!.GridItems).Label);
        grid.SelectedObjects = [sample, new Sample()];
        Assert.IsType<PropertiesTab>(grid.SelectedTab);
        Assert.Single(grid.PropertyTabs);
        Assert.Same(special, changes[0].NewTab);
        Assert.Same(special, changes[1].OldTab);
        Assert.True(special.Disposed);
        Assert.Throws<ArgumentException>(() => grid.RefreshTabs(PropertyTabScope.Static));
        grid.PropertyTabs.AddTabType(typeof(SpecialTab));
        grid.RefreshTabs(PropertyTabScope.Document);
        Assert.Equal(2, grid.PropertyTabs.Count);
        grid.PropertyTabs.RemoveTabType(typeof(SpecialTab));
        Assert.Single(grid.PropertyTabs);
    }

    [Editor(typeof(PageEditor), typeof(ComponentEditor))]
    private sealed class EditableSample : Sample { }

    public sealed class PageEditor : ComponentEditor
    {
        public override bool EditComponent(ITypeDescriptorContext? context, object component)
        {
            ((Sample)component).Title = "Edited";
            return true;
        }
    }

    [Fact]
    public void PropertyPagesUseTheComponentEditorForASingleSelection()
    {
        TestPlatform.Install();
        var target = new EditableSample();
        using var grid = new PropertyGrid { SelectedObject = target };
        var page = Toolbar(grid).Items.Cast<ToolStripItem>().Last();
        Assert.True(page.Enabled);
        page.PerformClick();
        Assert.Equal("Edited", target.Title);
        grid.SelectedObjects = [target, new EditableSample()];
        Assert.False(page.Enabled);
    }

    [DefaultEvent(nameof(Changed))]
    private sealed class ComponentSample : Component
    {
        public event EventHandler? Changed;
        public string HandlerName { get; set; } = "";
        public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
    }

    [Fact]
    public void EventTabAndCommandsUseTheSelectedComponentsDesignServices()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(350, 300) };
        using var component = new ComponentSample();
        var site = new Site(component);
        int clicks = 0;
        var verb = new DesignerVerb("Configure", (_, _) => clicks++);
        site.AddVerb(verb);
        var grid = new PropertyGrid { Dock = DockStyle.Fill, SelectedObject = component };
        form.Controls.Add(grid);
        form.Show();
        Assert.True(grid.CanShowCommands);
        Assert.True(grid.CommandsVisible);
        var link = Assert.Single(grid.Controls.OfType<LinkLabel>());
        Assert.Equal("Configure", link.Text);
        Assert.InRange(link.Top, Toolbar(grid).Bottom + 1, grid.Height - 1);
        verb.Enabled = false;
        Assert.False(link.Enabled);
        verb.Enabled = true;
        grid.CommandsVisibleIfAvailable = false;
        Assert.False(link.Visible);
        Assert.True(grid.CanShowCommands);
        grid.CommandsVisibleIfAvailable = true;
        var host = platform.Windows.Last().Host;
        Assert.True(link.Focus());
        host.KeyUp((int)Keys.Space, InputModifiers.None);
        Assert.Equal(1, clicks);

        var events = Assert.IsType<EventsTab>(grid.PropertyTabs[1]);
        Toolbar(grid).Items.OfType<ToolStripButton>().Single(b => b.Text == events.TabName).PerformClick();
        Assert.Same(events, grid.SelectedTab);
        Assert.Equal(nameof(ComponentSample.HandlerName), grid.SelectedGridItem!.Label);
        grid.SetValueOnTargets(grid.SelectedGridItem.PropertyDescriptor!, "OnChanged");
        Assert.Equal("OnChanged", component.HandlerName);
        grid.SelectedObject = null;
        Assert.Empty(grid.Controls.OfType<LinkLabel>());
        Assert.False(grid.CanShowCommands);
        Assert.IsType<PropertiesTab>(grid.SelectedTab);
        verb.Enabled = false;
    }

    private sealed class Dimensions
    {
        public Size Size { get; set; } = new Size(10, 20);
        public Padding Padding { get; set; } = new Padding(3, 5, 7, 9);
        public string[] Names { get; set; } = ["One", "Two"];
        public Point Fixed { get; } = new Point(50, 60);
    }

    [Fact]
    public void ChildEditsReconstructStructsAndUpdateArrayElementsWithoutChangingSiblings()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(360, 460) };
        var sample = new Dimensions();
        var grid = new PropertyGrid { Dock = DockStyle.Fill, SelectedObject = sample, PropertySort = PropertySort.Alphabetical };
        form.Controls.Add(grid);
        form.Show();
        var host = platform.Windows.Last().Host;
        var changes = new List<string>();
        grid.PropertyValueChanged += (_, e) => changes.Add(e.ChangedItem!.Label + ":" + e.OldValue);

        void Change(string property, string field, string text)
        {
            var parent = grid.RootGridItem!.GridItems[property]!;
            parent.Expanded = true;
            var child = parent.GridItems[field]!;
            Assert.True(child.Select());
            grid.Focus();
            host.KeyDown((int)Keys.Return, InputModifiers.None);
            Assert.Single(grid.Controls.OfType<TextBox>()).Text = text;
            host.KeyDown((int)Keys.Return, InputModifiers.None);
            Assert.Empty(grid.Controls.OfType<TextBox>());
            Assert.Equal(text, child.Value?.ToString());
        }

        Change("Size", "Width", "35");
        Change("Padding", "Left", "15");
        Change("Names", "[1]", "Updated");
        Assert.Equal(new Size(35, 20), sample.Size);
        Assert.Equal(new Padding(15, 5, 7, 9), sample.Padding);
        Assert.Equal(new[] { "One", "Updated" }, sample.Names);
        Assert.Equal(new[] { "Width:10", "Left:3", "[1]:Two" }, changes);
        var fixedPoint = grid.RootGridItem!.GridItems["Fixed"]!;
        fixedPoint.Expanded = true;
        fixedPoint.GridItems["X"]!.Select();
        grid.Focus();
        host.KeyDown((int)Keys.Return, InputModifiers.None);
        Assert.Empty(grid.Controls.OfType<TextBox>());
        var other = new Dimensions();
        grid.SelectedObjects = [sample, other];
        Assert.Null(grid.RootGridItem!.GridItems["Size"]!.Value);
    }

    private sealed class Site : ISite, IMenuCommandService, IEventBindingService
    {
        public Site(IComponent component) { Component = component; component.Site = this; }
        public IComponent Component { get; }
        public IContainer? Container => null;
        public bool DesignMode => true;
        public string? Name { get; set; }
        public object? GetService(Type serviceType) => serviceType.IsInstanceOfType(this) ? this : null;
        public DesignerVerbCollection Verbs { get; } = new();
        public void AddCommand(MenuCommand command) { }
        public void AddVerb(DesignerVerb verb) => Verbs.Add(verb);
        public MenuCommand? FindCommand(CommandID commandID) => null;
        public bool GlobalInvoke(CommandID commandID) => false;
        public void RemoveCommand(MenuCommand command) { }
        public void RemoveVerb(DesignerVerb verb) => Verbs.Remove(verb);
        public void ShowContextMenu(CommandID menuID, int x, int y) { }

        public string CreateUniqueMethodName(IComponent component, EventDescriptor e) => "On" + e.Name;
        public ICollection GetCompatibleMethods(EventDescriptor e) => Array.Empty<string>();
        public EventDescriptor? GetEvent(PropertyDescriptor property) => TypeDescriptor.GetEvents(Component)["Changed"];
        public PropertyDescriptorCollection GetEventProperties(EventDescriptorCollection events) =>
            new([GetEventProperty(events["Changed"]!)]);
        public PropertyDescriptor GetEventProperty(EventDescriptor e) => TypeDescriptor.GetProperties(Component)["HandlerName"]!;
        public bool ShowCode() => false;
        public bool ShowCode(int lineNumber) => false;
        public bool ShowCode(IComponent component, EventDescriptor e) => false;
    }
}
