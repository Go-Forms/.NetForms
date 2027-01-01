using System.ComponentModel;
using System.ComponentModel.Design;
using System.Windows.Forms.ComponentModel.Com2Interop;
using System.Windows.Forms.PropertyGridInternal;
using Xunit;

namespace NetForms.Tests;

public class PropertyGridBrowserTests
{
    [DefaultProperty(nameof(Count))]
    private sealed class Model(int limit)
    {
        public int Count
        {
            get;
            set
            {
                WhenSet?.Invoke();
                if (value > limit) throw new ArgumentOutOfRangeException(nameof(value));
                field = value;
            }
        }

        [Browsable(false)] public int InternalId { get; set; }
        public Action? WhenSet;
    }

    private sealed class Grid : PropertyGrid
    {
        public void Rename(ComponentRenameEventArgs e) => OnComComponentNameChanged(e);
    }

    [Fact]
    public void HostCanValidatePendingTextBeforeClosingAndRetryRejectedValues()
    {
        TestPlatform.Install();
        using var form = new Form();
        var first = new Model(99);
        var second = new Model(10);
        var grid = new PropertyGrid { Dock = DockStyle.Fill, SelectedObjects = [first, second] };
        form.Controls.Add(grid);
        form.Show();
        var host = (IComPropertyBrowser)grid;
        var states = new List<bool>();
        first.WhenSet = second.WhenSet = () => states.Add(host.InPropertySet);
        grid.PropertyValueChanged += (_, _) => states.Add(host.InPropertySet);
        host.HandleF4();
        var text = Assert.Single(grid.Controls.OfType<TextBox>());
        text.Text = "bad";
        Assert.False(host.EnsurePendingChangesCommitted());
        Assert.False(text.IsDisposed);
        Assert.Equal("bad", text.Text);
        Assert.Empty(states);
        text.Text = "22";
        Assert.False(host.EnsurePendingChangesCommitted());
        Assert.Equal((22, 0), (first.Count, second.Count));
        Assert.False(host.InPropertySet);
        Assert.Equal(new[] { true, true, false }, states);
        text.Text = "7";
        Assert.True(host.EnsurePendingChangesCommitted());
        Assert.Equal((7, 7), (first.Count, second.Count));
        Assert.True(text.IsDisposed);
        Assert.True(host.EnsurePendingChangesCommitted());
        Assert.Equal(new[] { true, true, false, true, true, false }, states);
    }

    [Fact]
    public void RootEntryCanRefilterWithoutChangingTheGridDefaultsOrANewSelection()
    {
        TestPlatform.Install();
        using var grid = new PropertyGrid { SelectedObject = new Model(5) };
        var root = grid.RootGridItem!;
        var entry = Assert.IsAssignableFrom<IRootGridEntry>(root);
        Assert.Same(grid.BrowsableAttributes, entry.BrowsableAttributes);
        Assert.Equal(GridItemType.Category, Assert.Single(root.GridItems).GridItemType);
        entry.ShowCategories(false);
        Assert.Equal("Count", Assert.Single(root.GridItems).Label);
        entry.BrowsableAttributes = new AttributeCollection(BrowsableAttribute.No);
        Assert.Equal("InternalId", Assert.Single(root.GridItems).Label);
        Assert.Same(grid.SelectedGridItem, root.GridItems[0]);
        Assert.Equal(PropertySort.CategorizedAlphabetical, grid.PropertySort);
        Assert.Equal(BrowsableAttribute.Yes, grid.BrowsableAttributes[typeof(BrowsableAttribute)]);
        entry.ResetBrowsableAttributes();
        Assert.Equal("Count", Assert.Single(root.GridItems).Label);
        grid.SelectedObject = new Model(10);
        entry.BrowsableAttributes = new AttributeCollection(BrowsableAttribute.No);
        Assert.Equal("Count", grid.SelectedGridItem!.Label);
        Assert.Equal(GridItemType.Category, Assert.Single(grid.RootGridItem!.GridItems).GridItemType);
    }

    [Fact]
    public void HostReceivesRenameAndCanReturnToDefaultSettingsWithoutARegistryKey()
    {
        TestPlatform.Install();
        var model = new Model(4);
        using var grid = new Grid { SelectedObject = model, PropertySort = PropertySort.NoSort, HelpVisible = false };
        var browser = (IComPropertyBrowser)grid;
        var args = new ComponentRenameEventArgs(model, "a", "b");
        ComponentRenameEventArgs? received = null;
        browser.ComComponentNameChanged += (_, e) => received = e;
        grid.Rename(args);
        Assert.Same(args, received);
        browser.SaveState(null);
        browser.LoadState(null);
        Assert.True(grid.HelpVisible);
        Assert.False(grid.CommandsVisibleIfAvailable);
        Assert.Equal(PropertySort.CategorizedAlphabetical, grid.PropertySort);
        Assert.Equal(new CommandID(new Guid("5a51cf82-7619-4a5d-b054-47f438425aa7"), 12288), PropertyGridCommands.Reset);
        Assert.Equal(12304, PropertyGridCommands.Commands.ID);
    }
}
