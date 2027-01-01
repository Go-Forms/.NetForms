using NetForms.Design;
using Xunit;

namespace NetForms.Tests;

public sealed class DesignerClassicTests
{
    private const string Source = """
        using System.Windows.Forms;
        namespace Legacy
        {
            partial class Window : Form
            {
                private void InitializeComponent()
                {
                    tools = new ToolBar();
                    refresh = new ToolBarButton();
                    status = new StatusBar();
                    ready = new StatusBarPanel();
                    classicGrid = new DataGrid();
                    context = new ContextMenu();
                    menu = new MainMenu();
                    file = new MenuItem();
                    ((System.ComponentModel.ISupportInitialize)classicGrid).BeginInit();
                    ((System.ComponentModel.ISupportInitialize)ready).BeginInit();
                    SuspendLayout();
                    file.Text = "File";
                    menu.MenuItems.AddRange(new MenuItem[] { file });
                    tools.Buttons.AddRange(new ToolBarButton[] { refresh });
                    refresh.Text = "Refresh";
                    ready.Text = "Ready";
                    status.Panels.AddRange(new StatusBarPanel[] { ready });
                    status.ShowPanels = true;
                    classicGrid.ContextMenu = context;
                    classicGrid.Dock = DockStyle.Fill;
                    ClientSize = new System.Drawing.Size(440, 310);
                    Controls.Add(classicGrid);
                    Controls.Add(tools);
                    Controls.Add(status);
                    Menu = menu;
                    ((System.ComponentModel.ISupportInitialize)classicGrid).EndInit();
                    ((System.ComponentModel.ISupportInitialize)ready).EndInit();
                    ResumeLayout(false);
                }

                private ToolBar tools;
                private ToolBarButton refresh;
                private StatusBar status;
                private StatusBarPanel ready;
                private DataGrid classicGrid;
                private ContextMenu context;
                private MainMenu menu;
                private MenuItem file;
            }
        }
        """;

    public DesignerClassicTests() => TestPlatform.Install();

    [Fact]
    public void ButtonsAndPanelsAreSelectableReorderableAndCopiedWithTheirOwner()
    {
        using var form = DesignSurface.Load(Source);
        var view = form.Render();
        Assert.Contains(view.Items, item => item.Id == "ready" && item.Parent == "status" && item.Kind == "item");
        Assert.Contains(view.Items, item => item.Id == "refresh" && item.Parent == "tools" && item.Kind == "item");
        Assert.DoesNotContain(view.Tray, item => item.Id == "ready" || item.Id == "refresh");
        var buttons = form.GetProperties("tools").Single(p => p.Name == "Buttons");
        Assert.Equal("components", buttons.ItemsFormat);
        Assert.Equal("refresh", Assert.Single(buttons.ItemIds!));
        Assert.Contains(form.GetProperties("ready"), p => p.Name == "AutoSize");
        Assert.Contains(form.GetProperties("refresh"), p => p.Name == "Style");
        form.Apply([
            new() { Op = "setItems", Id = "tools", Prop = "Buttons", Values = ["Save", "Reload"], Ids = ["", "refresh"] },
            new() { Op = "setProp", Id = "refresh", Prop = "Style", Value = "ToggleButton" },
            new() { Op = "setItems", Id = "status", Prop = "Panels", Values = ["Connected", "Saved"], Ids = ["ready", ""] },
            new() { Op = "setProp", Id = "ready", Prop = "AutoSize", Value = "Spring" }
        ]);
        using var again = DesignSurface.Load(form.Source);
        var tools = (ToolBar)again.Model.Find("tools")!.Instance;
        Assert.Equal(new[] { "Save", "Reload" }, tools.Buttons.Select(b => b.Text));
        Assert.Same(again.Model.Find("refresh")!.Instance, tools.Buttons[1]);
        Assert.Equal(ToolBarButtonStyle.ToggleButton, tools.Buttons[1].Style);
        var status = (StatusBar)again.Model.Find("status")!.Instance;
        Assert.Equal(StatusBarPanelAutoSize.Spring, status.Panels[0].AutoSize);
        Assert.Equal("Saved", status.Panels[1].Text);
        again.Apply([new() { Op = "duplicate", Ids = ["tools"] }]);
        tools = (ToolBar)again.Model.Find("tools")!.Instance;
        var clone = again.Model.Components.Select(c => c.Instance).OfType<ToolBar>().Single(t => t != tools);
        Assert.Equal(new[] { "Save", "Reload" }, clone.Buttons.Select(b => b.Text));
        Assert.NotSame(tools.Buttons[0], clone.Buttons[0]);
        again.Apply([new() { Op = "remove", Id = "tools" }]);
        Assert.Null(again.Model.Find("refresh"));
        Assert.True(again.Undo());
        Assert.NotNull(again.Model.Find("refresh"));
    }

    [Fact]
    public void GridStylesRetainTheirColumnTypesBindingsAndOrderAfterReload()
    {
        using var surface = DesignSurface.Load(Source);
        Assert.Equal("components", surface.GetProperties("classicGrid").Single(p => p.Name == "TableStyles").ItemsFormat);
        surface.Apply([new() { Op = "setItems", Id = "classicGrid", Prop = "TableStyles", Values = ["Customers"], Ids = [""] }]);
        string table = surface.Model.Components.Single(c => c.Instance is DataGridTableStyle).Name!;
        var columns = surface.GetProperties(table).Single(p => p.Name == "GridColumnStyles");
        Assert.Equal(new[] { "DataGridTextBoxColumn", "DataGridBoolColumn" }, columns.NewTypes);
        surface.Apply([new() { Op = "setItems", Id = table, Prop = "GridColumnStyles",
            Ids = ["+DataGridTextBoxColumn", "+DataGridBoolColumn"], Values = ["Customer", "Enabled"] }]);
        var ids = surface.GetProperties(table).Single(p => p.Name == "GridColumnStyles").ItemIds!;
        surface.Apply([
            new() { Op = "setProp", Id = ids[0], Prop = "MappingName", Value = "Name" },
            new() { Op = "setProp", Id = ids[1], Prop = "MappingName", Value = "Active" },
            new() { Op = "setItems", Id = table, Prop = "GridColumnStyles", Values = ["Enabled", "Name"], Ids = [ids[1], ids[0]] }
        ]);
        using var opened = DesignSurface.Load(surface.Source);
        var grid = (DataGrid)opened.Model.Find("classicGrid")!.Instance;
        var style = Assert.IsType<DataGridTableStyle>(grid.TableStyles["Customers"]);
        Assert.Same(style, opened.Model.Find(table)!.Instance);
        Assert.IsType<DataGridBoolColumn>(style.GridColumnStyles[0]);
        Assert.Equal("Active", style.GridColumnStyles[0].MappingName);
        Assert.Equal("Name", style.GridColumnStyles[1].HeaderText);
        opened.Apply([new() { Op = "setItems", Id = "classicGrid", Prop = "TableStyles", Values = [], Ids = [] }]);
        Assert.All(ids, name => Assert.Null(opened.Model.Find(name)));
        Assert.DoesNotContain("GridColumnStyles.Add", opened.Source);
        Assert.DoesNotContain("Customers", opened.Source);
    }

    [Fact]
    public void EditingMenuItemsKeepsBothClassicMenuReferences()
    {
        using var surface = DesignSurface.Load(Source);
        Assert.Equal("components", surface.GetProperties("file").Single(p => p.Name == "MenuItems").ItemsFormat);
        surface.Apply([
            new() { Op = "setItems", Id = "file", Prop = "MenuItems", Values = ["Open", "-", "Close"], Ids = ["", "", ""] },
            new() { Op = "setItems", Id = "context", Prop = "MenuItems", Values = ["Paste"], Ids = [""] }
        ]);
        using var opened = DesignSurface.Load(surface.Source);
        var root = (Form)opened.Model.Root.Instance;
        Assert.Same(opened.Model.Find("menu")!.Instance, root.Menu);
        var grid = (DataGrid)opened.Model.Find("classicGrid")!.Instance;
        Assert.Same(opened.Model.Find("context")!.Instance, grid.ContextMenu);
        Assert.Equal("Paste", grid.ContextMenu!.MenuItems[0].Text);
        var file = root.Menu!.MenuItems[0];
        Assert.Equal(new[] { "Open", "-", "Close" }, file.MenuItems.Cast<MenuItem>().Select(m => m.Text));
        opened.Apply([new() { Op = "remove", Id = "menu" }]);
        Assert.Null(opened.Model.Find("file"));
        Assert.DoesNotContain("Menu = menu", opened.Source);
        Assert.NotNull(opened.Model.Find("context"));
    }
}
