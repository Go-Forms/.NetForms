using System.Text.Json;
using System.Text.Json.Nodes;
using NetForms.Design;
using NetForms.Design.Serialization;
using Xunit;
using static NetForms.Tests.DesignerCodeReaderTests;

namespace NetForms.Tests;

/// <summary>
/// Ф5.3: the designer host. The gate: protocol scenarios without any UI - open a sample, edit it the
/// way the canvas would, save, read the file back and find exactly what was done.
/// </summary>
public sealed class DesignerHostTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "netforms-host-" + Guid.NewGuid().ToString("N"));

    public DesignerHostTests()
    {
        TestPlatform.Install();
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    /// <summary>A copy of a sample's form files in a temp folder; returns the designer file's path.</summary>
    private string CopySample(string designerFile)
    {
        var source = Sample(designerFile);
        var target = Path.Combine(_dir, Path.GetFileName(source));
        File.Copy(source, target);
        var companion = DesignerCodeReader.CompanionPath(source);
        if (companion != null && File.Exists(companion)) File.Copy(companion, DesignerCodeReader.CompanionPath(target)!);
        var resx = ResxResources.ResxPathOf(source);
        if (resx != null && File.Exists(resx)) File.Copy(resx, ResxResources.ResxPathOf(target)!);
        return target;
    }

    private static DesignerOp Op(string op, string? id = null) => new() { Op = op, Id = id };

    private static void LayOut(Control control)
    {
        control.PerformLayout();
        foreach (Control child in control.Controls) LayOut(child);
    }

    // --- the gate --------------------------------------------------------------------------------

    [Fact]
    public void InlineChildrenAreSelectableBeforeFirstSaveAndKeepTheirIdsOnUndo()
    {
        var path = CopySample("Gallery/GalleryForm.Designer.cs");
        string source = File.ReadAllText(path);
        using var surface = DesignSurface.Open(path);
        var initial = surface.Render();
        var first = initial.Items.Single(i => i.Id == "button2");
        Assert.Equal("flowLayoutPanel1", first.Parent);
        Assert.Contains(initial.Items, i => i.Parent == "tableLayoutPanel1" && i.Type.EndsWith(".TextBox"));
        Assert.Equal(source, File.ReadAllText(path));
        Assert.False(surface.IsDirty);
        var ids = initial.Items.Select(i => i.Id).Order().ToArray();
        surface.Apply([new DesignerOp { Op = "setProp", Id = first.Id, Prop = "Text", Value = "Edited" }]);
        Assert.Equal(ids, surface.Render().Items.Select(i => i.Id).Order());
        Assert.Contains("button2.Text = \"Edited\";", surface.Source);
        surface.Undo();
        Assert.Equal(source, surface.Source);
        Assert.Equal(ids, surface.Render().Items.Select(i => i.Id).Order());
        surface.Redo();
        surface.Save();
        using var reopened = DesignSurface.Open(path);
        Assert.Equal(ids, reopened.Render().Items.Select(i => i.Id).Order());
        Assert.Equal("Edited", reopened.GetProperties(first.Id).Single(p => p.Name == "Text" && p.Editor != "binding").Value);
    }

    [Fact]
    public void MovingAControlInGallerySavesAndReadsBackTheSameModel()
    {
        var path = CopySample("Gallery/GalleryForm.Designer.cs");
        using (var surface = DesignSurface.Open(path))
        {
            surface.AutoSave = true;
            surface.Apply(new[] { new DesignerOp { Op = "setBounds", Id = "button1", X = 220, Y = 160 } });
            Assert.False(surface.IsDirty);
        }

        var model = new DesignerCodeReader().ReadFile(path);
        Assert.Equal(new Point(220, 160), ((Control)model.Find("button1")!.Instance).Location);
        // Everything else is what the file said before (the first save names Gallery's inline objects).
        var original = new DesignerCodeReader().ReadFile(Sample("Gallery/GalleryForm.Designer.cs"));
        // Both laid out: the file's tab page bounds are what VS computed with Segoe UI, and a machine
        // without it (Linux) lays the pages out a little differently - on both sides alike.
        LayOut((Control)original.Root.Instance);
        LayOut((Control)model.Root.Instance);
        foreach (var c in original.Components.Where(c => c.Name != null && c.Instance is Control && c.Name != "button1"))
            Assert.Equal(((Control)c.Instance).Bounds, ((Control)model.Find(c.Name!)!.Instance).Bounds);
    }

    [Theory]
    [MemberData(nameof(SampleForms), MemberType = typeof(DesignerCodeReaderTests))]
    public void EverySampleOpensAndRenders(string designerFile, Type formType)
    {
        _ = formType;
        using var surface = DesignSurface.Open(CopySample(designerFile));
        var view = surface.Render();
        Assert.Equal(surface.Model.ClassName, view.ClassName);
        Assert.True(view.Width > 0 && view.Height > 0);
        Assert.NotEmpty(Convert.FromBase64String(view.Png));
        // Every named control of the form is on the canvas, with its id.
        // (Inline objects of a hand-written file have no name, hence no id, until the first save.)
        // Drop-downs and forms (a PrintPreviewDialog) are in the component tray instead, as in VS.
        foreach (var c in surface.Model.Components.Where(c => c.Name != null && c.Instance is Control and not ToolStripDropDown and not Form))
            Assert.Contains(view.Items, i => i.Id == c.Name);
        foreach (var c in surface.Model.Components.Where(c => c.Name != null && c.Instance is Form))
            Assert.Contains(view.Tray, i => i.Id == c.Name);
    }

    // --- editing ---------------------------------------------------------------------------------

    [Fact]
    public void AddedControlsGetTheDefaultsOfTheVisualStudioDesigner()
    {
        using var surface = DesignSurface.Open(CopySample("HelloForms/MainForm.Designer.cs"));
        surface.Apply(new[]
        {
            new DesignerOp { Op = "add", Type = "System.Windows.Forms.CheckBox", X = 12, Y = 40 },
            new DesignerOp { Op = "add", Type = "TabControl", X = 12, Y = 70, W = 200, H = 60 },
            new DesignerOp { Op = "add", Type = "Timer" },
        });
        var model = surface.Model;
        var check = (CheckBox)model.Find("checkBox1")!.Instance;
        Assert.Equal("checkBox1", check.Text);
        Assert.True(check.AutoSize);
        Assert.True(check.UseVisualStyleBackColor);
        Assert.Equal(2, check.TabIndex);
        // On top of the z-order, as a control dropped in VS is.
        Assert.Same(model.Find("tabControl1")!.Instance, ((Form)model.Root.Instance).Controls[0]);

        var tabs = (TabControl)model.Find("tabControl1")!.Instance;
        Assert.Equal(new[] { "tabPage1", "tabPage2" }, tabs.TabPages.Cast<TabPage>().Select(p => p.Text));
        Assert.True(tabs.TabPages[0].UseVisualStyleBackColor);

        Assert.Contains(surface.Render().Tray, t => t.Id == "timer1");
        Assert.Contains("timer1 = new System.Windows.Forms.Timer(components);", surface.Source);
        Assert.Contains("components = new System.ComponentModel.Container();", surface.Source);
    }

    [Fact]
    public void AnAddedErrorProviderIsWrittenAsVisualStudioWritesIt()
    {
        using var surface = DesignSurface.Open(CopySample("HelloForms/MainForm.Designer.cs"));
        surface.Apply(new[] { new DesignerOp { Op = "add", Type = "ErrorProvider" } });
        Assert.Contains(surface.Render().Tray, t => t.Id == "errorProvider1");
        Assert.Contains("errorProvider1 = new ErrorProvider(components);", surface.Source);
        Assert.Contains("((System.ComponentModel.ISupportInitialize)errorProvider1).BeginInit();", surface.Source);
        Assert.Contains("errorProvider1.ContainerControl = this;", surface.Source);
        Assert.Contains("((System.ComponentModel.ISupportInitialize)errorProvider1).EndInit();", surface.Source);
        // The file is re-read after every edit (decision 80): the reference to the form survives it.
        var provider = (ErrorProvider)surface.Model.Find("errorProvider1")!.Instance;
        Assert.Same(surface.Model.Root.Instance, provider.ContainerControl);
    }

    [Fact]
    public void AnAddedPrintPreviewDialogGoesToTheComponentTray()
    {
        // A PrintPreviewDialog is a top-level form: it cannot go into the form's Controls, it is a tray component, as in VS.
        using var surface = DesignSurface.Open(CopySample("HelloForms/MainForm.Designer.cs"));
        surface.Apply(new[] { new DesignerOp { Op = "add", Type = "System.Windows.Forms.PrintPreviewDialog" } });
        var dialog = (PrintPreviewDialog)surface.Model.Find("printPreviewDialog1")!.Instance;
        Assert.Null(dialog.Parent);
        Assert.False(dialog.Visible);
        Assert.False(dialog.IsHandleCreated);
        Assert.DoesNotContain(dialog, Application.OpenForms.Cast<Form>());
        Assert.Contains(surface.Render().Tray, t => t.Id == "printPreviewDialog1");
        Assert.Contains("printPreviewDialog1 = new PrintPreviewDialog();", surface.Source);
        Assert.Contains("printPreviewDialog1.Name = \"printPreviewDialog1\";", surface.Source);
        Assert.DoesNotContain("Controls.Add(printPreviewDialog1)", surface.Source);

        // Duplicated (and so pasted), the copy goes to the tray too.
        surface.Apply(new[] { new DesignerOp { Op = "duplicate", Ids = new[] { "printPreviewDialog1" } } });
        Assert.True(dialog.IsDisposed);
        var duplicate = (PrintPreviewDialog)surface.Model.Find("printPreviewDialog2")!.Instance;
        Assert.Null(duplicate.Parent);
        Assert.False(duplicate.Visible);
        Assert.Contains(surface.Render().Tray, t => t.Id == "printPreviewDialog2");
        surface.Dispose();
        Assert.True(duplicate.IsDisposed);
    }

    [Fact]
    public void RemovingAControlTakesItsChildrenAndReferencesWithIt()
    {
        using var surface = DesignSurface.Open(CopySample("Strips/MainForm.Designer.cs"));
        surface.Apply(new[] { Op("remove", "menuStrip1"), Op("remove", "contextMenuStrip1") });
        var model = surface.Model;
        Assert.Null(model.Find("menuStrip1"));
        Assert.Null(model.Find("fileMenu"));      // an item of the menu
        Assert.Null(model.Find("recentAMenuItem")); // an item of an item
        Assert.Null(((Form)model.Root.Instance).MainMenuStrip);
        Assert.Null(((TextBox)model.Find("editor")!.Instance).ContextMenuStrip);
        Assert.DoesNotContain("menuStrip1", surface.Source);
        Assert.DoesNotContain("contextMenuStrip1", surface.Source);
    }

    [Fact]
    public void UndoAndRedoRestoreBothFiles()
    {
        var path = CopySample("HelloForms/MainForm.Designer.cs");
        var designer = File.ReadAllText(path);
        var code = File.ReadAllText(DesignerCodeReader.CompanionPath(path)!);
        using var surface = DesignSurface.Open(path);
        surface.AutoSave = true;
        surface.Apply(new[] { new DesignerOp { Op = "setEvent", Id = "label1", Event = "Click", Handler = "label1_Click" } });
        Assert.Contains("private void label1_Click(object sender, EventArgs e)", File.ReadAllText(DesignerCodeReader.CompanionPath(path)!));
        Assert.Contains("label1.Click += label1_Click;", File.ReadAllText(path));

        Assert.True(surface.Undo());
        Assert.Equal(designer, File.ReadAllText(path));
        Assert.Equal(code, File.ReadAllText(DesignerCodeReader.CompanionPath(path)!));
        Assert.False(surface.CanUndo);

        Assert.True(surface.Redo());
        Assert.Contains("label1.Click += label1_Click;", File.ReadAllText(path));
    }

    [Fact]
    public void AFailingBatchChangesNothing()
    {
        using var surface = DesignSurface.Open(CopySample("HelloForms/MainForm.Designer.cs"));
        var before = surface.Source;
        var ex = Assert.Throws<DesignerEditException>(() => surface.Apply(new[]
        {
            new DesignerOp { Op = "setProp", Id = "button1", Prop = "Text", Value = "Changed" },
            new DesignerOp { Op = "setProp", Id = "button1", Prop = "TabIndex", Value = "not a number" },
        }));
        Assert.Contains("TabIndex", ex.Message);
        Assert.Equal(before, surface.Source);
        Assert.Equal("Click me", ((Button)surface.Model.Find("button1")!.Instance).Text);
        Assert.False(surface.CanUndo);
    }

    [Fact]
    public void HiddenAndDisabledControlsStayOnTheCanvas()
    {
        using var surface = DesignSurface.Open(CopySample("HelloForms/MainForm.Designer.cs"));
        surface.Apply(new[]
        {
            new DesignerOp { Op = "setProp", Id = "button1", Prop = "Visible", Value = "False" },
            new DesignerOp { Op = "setProp", Id = "label1", Prop = "Enabled", Value = "false" },
        });
        // Written to the file...
        Assert.Contains("button1.Visible = false;", surface.Source);
        Assert.Contains("label1.Enabled = false;", surface.Source);
        // ...but the design-time objects stay visible and enabled, and the grid shows the written value.
        var button = (Button)surface.Model.Find("button1")!.Instance;
        Assert.True(button.VisibleOwn);
        Assert.True(surface.Render().Items.Single(i => i.Id == "button1").Visible);
        var row = surface.GetProperties("button1").Single(r => r.Name == "Visible");
        Assert.Equal("False", row.Value);
        Assert.True(row.Modified);

        surface.Apply(new[] { new DesignerOp { Op = "setProp", Id = "button1", Prop = "Visible", Value = "True" } });
        Assert.DoesNotContain("button1.Visible", surface.Source);
    }

    [Fact]
    public void ReparentingMovesAControlIntoAContainer()
    {
        using var surface = DesignSurface.Open(CopySample("Gallery/GalleryForm.Designer.cs"));
        surface.Apply(new[] { new DesignerOp { Op = "setParent", Id = "button1", Parent = "panel1", X = 10, Y = 10 } });
        var button = (Button)surface.Model.Find("button1")!.Instance;
        Assert.Same(surface.Model.Find("panel1")!.Instance, button.Parent);
        Assert.Contains("panel1.Controls.Add(button1);", surface.Source);
        Assert.DoesNotContain("tabPage1.Controls.Add(button1);", surface.Source);

        var ex = Assert.Throws<DesignerEditException>(() => surface.Apply(new[] { new DesignerOp { Op = "setParent", Id = "panel1", Parent = "button1" } }));
        Assert.NotNull(ex);
    }

    [Fact]
    public void NestedPanelsAreAddressableAndCanTakeControls()
    {
        using var surface = DesignSurface.Open(CopySample("Gallery/GalleryForm.Designer.cs"));
        var view = surface.Render();
        var panel = view.Items.Single(i => i.Id == "splitContainer1.Panel2");
        Assert.Equal("nested", panel.Kind);
        Assert.True(panel.Container);
        Assert.False(panel.Movable);

        surface.Apply(new[] { new DesignerOp { Op = "add", Type = "Label", Parent = "splitContainer1.Panel2", X = 5, Y = 5 } });
        Assert.Contains("splitContainer1.Panel2.Controls.Add(label", surface.Source);
    }

    [Fact]
    public void PropertyGridAndEventsDescribeTheComponent()
    {
        using var surface = DesignSurface.Open(CopySample("HelloForms/MainForm.Designer.cs"));
        var rows = surface.GetProperties("button1");
        Assert.Equal("button1", rows.Single(r => r.Name == "Name").Value);
        var anchor = rows.Single(r => r.Name == "Anchor");
        Assert.Equal("flags", anchor.Editor);
        Assert.True(anchor.Modified);
        Assert.Contains("Bottom", anchor.Options!);
        Assert.Equal("bool", rows.Single(r => r.Name == "UseVisualStyleBackColor").Editor);
        Assert.Equal("color", rows.Single(r => r.Name == "BackColor").Editor);
        Assert.False(rows.Single(r => r.Name == "BackColor").Modified);
        Assert.True(rows.Select(r => r.Category).Distinct().Count() >= 5);

        var events = surface.GetEvents("button1");
        Assert.Equal("button1_Click", events.Single(e => e.Name == "Click").Handler);
        Assert.Equal("object sender, MouseEventArgs e", events.Single(e => e.Name == "MouseDown").Parameters);
        Assert.Equal("MainForm_Load", surface.GetEvents("").Single(e => e.Name == "Load").DefaultHandler);
    }

    [Fact]
    public void RenamingThroughTheGridRenamesTheField()
    {
        using var surface = DesignSurface.Open(CopySample("HelloForms/MainForm.Designer.cs"));
        surface.Apply(new[] { new DesignerOp { Op = "setProp", Id = "label1", Prop = "Name", Value = "greeting" } });
        Assert.Contains("private Label greeting;", surface.Source);
        Assert.Throws<DesignerEditException>(() => surface.Apply(new[] { new DesignerOp { Op = "rename", Id = "greeting", Value = "button1" } }));
    }

    [Fact]
    public void RenamingTakesTheCodeAndTheHandlersAlong()
    {
        TestPlatform.Install();
        var path = CopySample("HelloForms/MainForm.Designer.cs");
        var codePath = DesignerCodeReader.CompanionPath(path)!;
        // Besides the real references: a local, a string and a comment that only share the name.
        File.WriteAllText(codePath, File.ReadAllText(codePath).Replace("""
                    private void button1_Click(object sender, EventArgs e)
            """, """
                    private void Other()
                    {
                        var label1 = "label1"; // label1
                        Console.WriteLine(label1);
                        button1_Click(this, EventArgs.Empty);
                    }

                    private void button1_Click(object sender, EventArgs e)
            """));
        using var surface = DesignSurface.Open(path);
        surface.AutoSave = true;
        surface.Apply(new[]
        {
            new DesignerOp { Op = "rename", Id = "button1", Value = "okButton" },
            new DesignerOp { Op = "rename", Id = "label1", Value = "greeting" },
        });

        var code = File.ReadAllText(codePath);
        Assert.Contains("private void okButton_Click(object sender, EventArgs e)", code);
        Assert.Contains("okButton_Click(this, EventArgs.Empty);", code);
        Assert.Contains("greeting.Text = $\"Hello from NetForms!", code);
        Assert.Contains("var label1 = \"label1\"; // label1", code);
        Assert.Contains("Console.WriteLine(label1);", code);
        Assert.DoesNotContain("button1", code);
        Assert.Contains("okButton.Click += okButton_Click;", surface.Source);
        DesignerCodeWriterTests.Compile(Path.GetDirectoryName(path)!, path, surface.Source);

        // One step: undo puts both files back.
        surface.Undo();
        Assert.Contains("private void button1_Click(object sender, EventArgs e)", File.ReadAllText(codePath));
        Assert.Contains("button1.Click += button1_Click;", surface.Source);
    }

    [Fact]
    public void AHandlerNotNamedAfterTheComponentKeepsItsName()
    {
        var renamed = CodeRenamer.Rename("""
            partial class F : Form
            {
                void Save(object sender, EventArgs e) { button1.Text = "x"; }
            }
            """, """
            partial class F
            {
                private Button button1;
                void InitializeComponent() { button1 = new Button(); button1.Click += Save; }
            }
            """, "F", new Dictionary<string, string> { ["button1"] = "saveButton" });
        Assert.Contains("void Save(object sender, EventArgs e) { saveButton.Text = \"x\"; }", renamed);
    }

    [Fact]
    public void TreeNodesAndListViewItemsAreEditedAsTextAndWrittenTheWayVisualStudioWritesThem()
    {
        var path = CopySample("Gallery/CollectionsForm.Designer.cs");
        using var surface = DesignSurface.Open(path);
        var nodesRow = surface.GetProperties("treeView1").Single(r => r.Name == "Nodes");
        Assert.Equal("tree", nodesRow.ItemsFormat);
        Assert.Equal(new[] { "Root", "  Child", "Second" }, nodesRow.Items);
        var itemsRow = surface.GetProperties("listView1").Single(r => r.Name == "Items");
        Assert.Equal(new[] { "Apple", "Pear | green", "Plum | red", "Kiwi | x", "Fig" }, itemsRow.Items);

        surface.Apply(new[]
        {
            new DesignerOp { Op = "setItems", Id = "treeView1", Prop = "Nodes", Values = new[] { "Root", "  Child", "  Other", "    Leaf", "Second" } },
            new DesignerOp { Op = "setItems", Id = "listView1", Prop = "Items", Values = new[] { "Apple", "Pear | green", "Plum | red", "Kiwi | x", "Fig", "Cherry | blue | small" } },
        });

        // The untouched nodes and items keep what they had (the group); new ones are VS-shaped locals.
        var tree = (TreeView)surface.Model.Find("treeView1")!.Instance;
        Assert.Equal("Leaf", tree.Nodes[0].Nodes[1].Nodes[0].Text);
        var list = (ListView)surface.Model.Find("listView1")!.Instance;
        Assert.NotNull(list.Items[0].Group);
        Assert.Contains("TreeNode treeNode1 = new TreeNode(\"Child\");", surface.Source);
        Assert.Contains("TreeNode treeNode3 = new TreeNode(\"Other\", new TreeNode[] { treeNode2 });", surface.Source);
        Assert.Contains("TreeNode treeNode4 = new TreeNode(\"Root\", new TreeNode[] { treeNode1, treeNode3 });", surface.Source);
        Assert.Contains("ListViewItem listViewItem6 = new ListViewItem(new string[] { \"Cherry\", \"blue\", \"small\" }, -1);", surface.Source);
        Assert.Contains("new ListViewItem.ListViewSubItem(null, \"red\", Color.Red, SystemColors.Window, new Font(\"Segoe UI\", 9F))", surface.Source);
        Assert.Contains("treeNode2.Name = \"Leaf\";", surface.Source);

        // And the file reads back into the same tree.
        var reread = new DesignerCodeReader().Read(surface.Source, new[] { surface.CompanionSource! }, path);
        var again = (TreeView)reread.Find("treeView1")!.Instance;
        Assert.Equal(new[] { "Root", "Second" }, again.Nodes.Cast<TreeNode>().Select(n => n.Text));
        Assert.Equal(new[] { "Child", "Other" }, again.Nodes[0].Nodes.Cast<TreeNode>().Select(n => n.Text));
        Assert.Throws<DesignerEditException>(() => surface.Apply(new[]
        {
            new DesignerOp { Op = "setItems", Id = "treeView1", Prop = "Nodes", Values = new[] { "Root", "      TooDeep" } },
        }));
    }

    [Fact]
    public void TabPagesAreEditedByTheirCaptionsAndKeepTheirControls()
    {
        var path = CopySample("Gallery/GalleryForm.Designer.cs");
        using var surface = DesignSurface.Open(path);
        var row = surface.GetProperties("tabControl1").Single(r => r.Name == "TabPages");
        Assert.Equal("components", row.ItemsFormat);
        // The captions, not "TabPage: {Controls}".
        Assert.Equal(new[] { "Controls", "Layout", "Panels" }, row.Items);
        Assert.Equal(new[] { "tabPage1", "tabPage2", "tabPage3" }, row.ItemIds);

        surface.Apply(new[]
        {
            // Rename the first, move the third before the second, drop the second, add one.
            new DesignerOp { Op = "setItems", Id = "tabControl1", Prop = "TabPages",
                Values = new[] { "Номенклатура", "Panels", "Приход" }, Ids = new[] { "tabPage1", "tabPage3", "" } },
        });

        var tabs = (TabControl)surface.Model.Find("tabControl1")!.Instance;
        Assert.Equal(new[] { "Номенклатура", "Panels", "Приход" }, tabs.TabPages.Cast<TabPage>().Select(p => p.Text));
        Assert.Same(surface.Model.Find("tabPage1")!.Instance, tabs.TabPages[0]);
        Assert.Contains(tabs.TabPages[0].Controls.Cast<Control>(), c => c.Name == "button1");
        // The dropped page takes its controls along; its name is free again, and the new page gets it, as in VS.
        Assert.Null(surface.Model.Find("splitContainer1"));
        var added = tabs.TabPages[2];
        Assert.Equal("tabPage2", added.Name);
        Assert.True(added.UseVisualStyleBackColor);
        Assert.Equal(new[] { 0, 1, 2 }, tabs.TabPages.Cast<TabPage>().Select(p => p.TabIndex));
        Assert.Contains("tabControl1.Controls.Add(tabPage2);", surface.Source);
        Assert.Contains("tabPage1.Text = \"Номенклатура\";", surface.Source);
        Assert.Contains("tabPage2.Text = \"Приход\";", surface.Source);
        Assert.DoesNotContain("splitContainer1", surface.Source);

        var reread = new DesignerCodeReader().Read(surface.Source, new[] { surface.CompanionSource! }, path);
        var again = (TabControl)reread.Find("tabControl1")!.Instance;
        Assert.Equal(new[] { "Номенклатура", "Panels", "Приход" }, again.TabPages.Cast<TabPage>().Select(p => p.Text));

        // A plain list of captions keeps the pages that read the same.
        surface.Apply(new[] { new DesignerOp { Op = "setItems", Id = "tabControl1", Prop = "TabPages", Values = new[] { "Приход", "Номенклатура" } } });
        tabs = (TabControl)surface.Model.Find("tabControl1")!.Instance;
        Assert.Equal(new[] { "tabPage2", "tabPage1" }, tabs.TabPages.Cast<TabPage>().Select(p => p.Name));
        Assert.Null(surface.Model.Find("tabPage3"));
    }

    [Fact]
    public void MenuItemsAreEditedByTheirCaptions()
    {
        using var surface = DesignSurface.Open(CopySample("Strips/MainForm.Designer.cs"));
        var row = surface.GetProperties("menuStrip1").Single(r => r.Name == "Items");
        Assert.Equal(new[] { "&File", "&Edit", "&View" }, row.Items);
        var file = surface.GetProperties("fileMenu").Single(r => r.Name == "DropDownItems");
        Assert.Contains("-", file.Items!);

        surface.Apply(new[]
        {
            new DesignerOp { Op = "setItems", Id = "menuStrip1", Prop = "Items",
                Values = new[] { "&File", "&Edit", "&View", "&Help" }, Ids = new[] { "fileMenu", "editMenu", "viewMenu", "" } },
            new DesignerOp { Op = "setItems", Id = "fileMenu", Prop = "DropDownItems",
                Values = file.Items!.Append("-").Append("Save").ToArray(), Ids = file.ItemIds!.Append("").Append("").ToArray() },
        });

        var menu = (MenuStrip)surface.Model.Find("menuStrip1")!.Instance;
        var help = Assert.IsType<ToolStripMenuItem>(menu.Items[3]);
        Assert.Equal("&Help", help.Text);
        Assert.NotNull(surface.Model.FindByInstance(help)?.Name);
        var fileMenu = (ToolStripMenuItem)surface.Model.Find("fileMenu")!.Instance;
        Assert.IsType<ToolStripSeparator>(fileMenu.DropDownItems[^2]);
        Assert.Equal("Save", fileMenu.DropDownItems[^1].Text);
        Assert.Contains("\"&Help\"", surface.Source);
        // Strings never go into the collection itself (the error it used to be: String cannot be cast to ToolStripItem).
        Assert.All(menu.Items.Cast<object>(), i => Assert.IsAssignableFrom<ToolStripItem>(i));
    }

    [Fact]
    public void TheCanvasKnowsTheTabHeadersAndATabCanBeBroughtToTheFront()
    {
        using var surface = DesignSurface.Open(CopySample("Gallery/GalleryForm.Designer.cs"));
        var view = surface.Render();
        var tabs = view.Items.Single(i => i.Id == "tabControl1");
        Assert.Equal(3, tabs.Tabs!.Count);
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.All(tabs.Tabs, r => Assert.True(r[2] > 0 && r[3] > 0 && r[1] >= tabs.Y));
        Assert.False(view.Items.Single(i => i.Id == "tabPage2").Visible);

        surface.Apply(new[] { new DesignerOp { Op = "setProp", Id = "tabControl1", Prop = "SelectedIndex", Value = "1" } });
        view = surface.Render();
        Assert.Equal(1, view.Items.Single(i => i.Id == "tabControl1").SelectedIndex);
        Assert.True(view.Items.Single(i => i.Id == "tabPage2").Visible);
        Assert.False(view.Items.Single(i => i.Id == "tabPage1").Visible);
        Assert.Contains("tabControl1.SelectedIndex = 1;", surface.Source);
    }

    [Fact]
    public void CopiedControlsArePastedWithTheirChildrenPropertiesAndHandlers()
    {
        var path = CopySample("Gallery/GalleryForm.Designer.cs");
        using var surface = DesignSurface.Open(path);
        // The inline buttons in the flow, table and scroll panel already occupy names.
        string copyName = surface.Model.CreateUniqueName(typeof(Button));
        Assert.NotEqual("button2", copyName);
        var text = surface.Copy(new[] { "groupBox1", "button1", "checkBox1" });
        Assert.True(DesignSurface.IsClipboardText(text));

        // Pasted on the second page: the group box with its four controls, and the button - both bound as before.
        surface.Apply(new[]
        {
            new DesignerOp { Op = "setProp", Id = "tabControl1", Prop = "SelectedIndex", Value = "2" },
            new DesignerOp { Op = "paste", Value = text, Parent = "tabControl1" },
        });
        var model = surface.Model;
        var original = (GroupBox)model.Find("groupBox1")!.Instance;
        var group = (GroupBox)model.Find("groupBox2")!.Instance;
        Assert.Equal("tabPage3", group.Parent!.Name);
        Assert.Equal(original.Text, group.Text);
        // Where it came from, moved down and right past whatever lies exactly there on the new page.
        Assert.Equal(group.Location.X - original.Location.X, group.Location.Y - original.Location.Y);
        Assert.Equal(0, (group.Location.X - original.Location.X) % 8);
        Assert.DoesNotContain(group.Parent.Controls.Cast<Control>(), c => c != group && c.Location == group.Location);
        Assert.Equal(original.Controls.Cast<Control>().Select(c => c.Text), group.Controls.Cast<Control>().Select(c => c.Text));
        Assert.Equal(original.Controls.Cast<Control>().Select(c => c.GetType()), group.Controls.Cast<Control>().Select(c => c.GetType()));
        Assert.Equal("One", ((Button)model.Find("button2")!.Instance).Text);
        var button = (Button)model.Find(copyName)!.Instance;
        Assert.Equal(((Button)model.Find("button1")!.Instance).Text, button.Text);
        Assert.Same(group.Parent, button.Parent);
        Assert.Contains($"{copyName}.Click += button1_Click;", surface.Source);
        // checkBox1 went along with its group box, not twice.
        Assert.Equal(4, group.Controls.Count);
        Assert.Equal(new[] { "groupBox2", copyName }, surface.Render().Select);

        var reread = new DesignerCodeReader().Read(surface.Source, new[] { surface.CompanionSource! }, path);
        Assert.Equal(4, ((GroupBox)reread.Find("groupBox2")!.Instance).Controls.Count);
        Assert.Equal(button.Text, ((Button)reread.Find(copyName)!.Instance).Text);
    }

    [Fact]
    public void DuplicateLandsBesideTheOriginal()
    {
        using var surface = DesignSurface.Open(CopySample("HelloForms/MainForm.Designer.cs"));
        var before = ((Control)surface.Model.Find("button1")!.Instance).Location;
        surface.Apply(new[] { new DesignerOp { Op = "duplicate", Ids = new[] { "button1" } } });
        var copy = (Button)surface.Model.Find("button2")!.Instance;
        Assert.Equal(new Point(before.X + 8, before.Y + 8), copy.Location);
        Assert.Same(surface.Model.Find("button1")!.Instance is Control b ? b.Parent : null, copy.Parent);
        Assert.Contains("button2.Click += button1_Click;", surface.Source);
        Assert.True(surface.Undo());
        Assert.Null(surface.Model.Find("button2"));
    }

    [Fact]
    public void PastedIntoAnotherFormTheControlsKeepTheirNamesButNotTheHandlers()
    {
        using var gallery = DesignSurface.Open(CopySample("Gallery/GalleryForm.Designer.cs"));
        var text = gallery.Copy(new[] { "button1", "splitContainer1", "tableLayoutPanel1" });
        using var hello = DesignSurface.Open(CopySample("HelloForms/MainForm.Designer.cs"));
        hello.Apply(new[] { new DesignerOp { Op = "paste", Value = text } });

        // button1 is taken in MainForm: the copy is button2, with no handler (button1_Click is not MainForm's to bind).
        Assert.DoesNotContain("button2.Click", hello.Source);
        // splitContainer1 is free: kept, with what its panels hold.
        var split = (SplitContainer)hello.Model.Find("splitContainer1")!.Instance;
        var originalSplit = (SplitContainer)gallery.Model.Find("splitContainer1")!.Instance;
        Assert.Equal(originalSplit.Panel1.Controls.Count, split.Panel1.Controls.Count);
        Assert.Equal(originalSplit.Panel2.Controls.Count, split.Panel2.Controls.Count);
        // The table keeps its column styles and every control's cell.
        var table = (TableLayoutPanel)hello.Model.Find("tableLayoutPanel1")!.Instance;
        var originalTable = (TableLayoutPanel)gallery.Model.Find("tableLayoutPanel1")!.Instance;
        Assert.Equal(originalTable.ColumnStyles.Cast<ColumnStyle>().Select(c => (c.SizeType, c.Width)), table.ColumnStyles.Cast<ColumnStyle>().Select(c => (c.SizeType, c.Width)));
        Assert.Equal(originalTable.Controls.Cast<Control>().Select(c => originalTable.GetCellPosition(c)), table.Controls.Cast<Control>().Select(c => table.GetCellPosition(c)));
        Assert.Contains("tableLayoutPanel1.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60F));", hello.Source);
    }

    [Fact]
    public void MenuItemsArePastedIntoAMenu()
    {
        using var surface = DesignSurface.Open(CopySample("Strips/MainForm.Designer.cs"));
        var text = surface.Copy(new[] { "fileMenu" });
        surface.Apply(new[] { new DesignerOp { Op = "paste", Value = text, Parent = "menuStrip1" } });
        var menu = (MenuStrip)surface.Model.Find("menuStrip1")!.Instance;
        var copy = Assert.IsType<ToolStripMenuItem>(menu.Items[^1]);
        var file = (ToolStripMenuItem)surface.Model.Find("fileMenu")!.Instance;
        Assert.Equal(file.Text, copy.Text);
        Assert.Equal(file.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text), copy.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text));
        Assert.Throws<DesignerEditException>(() => surface.Apply(new[] { new DesignerOp { Op = "paste", Value = text, Parent = "" } }));
        Assert.Throws<DesignerEditException>(() => surface.Apply(new[] { new DesignerOp { Op = "paste", Value = "hello" } }));
    }

    [Fact]
    public void DesignedComponentsAreInDesignModeAndBehaveAsCreated()
    {
        // A VS design surface sites its components and gives them handles: flipping a TrackBar's
        // Orientation there swaps its size, as it does on a shown form (and not in a bare initializer).
        using var surface = DesignSurface.Open(CopySample("Gallery/GalleryForm.Designer.cs"));
        var bar = surface.Model.Components.Select(c => c.Instance).OfType<TrackBar>().First();
        Assert.True(bar.Site?.DesignMode);
        var name = surface.Model.FindByInstance(bar)!.Name!;
        var size = bar.Size;
        surface.Apply(new[] { new DesignerOp { Op = "setProp", Id = name, Prop = "Orientation", Value = "Vertical" } });
        Assert.Equal(new Size(size.Height, size.Width), ((TrackBar)surface.Model.Find(name)!.Instance).Size);
    }

    // --- the protocol ----------------------------------------------------------------------------

    [Fact]
    public void TheProtocolAnswersOneLinePerRequest()
    {
        var path = CopySample("HelloForms/MainForm.Designer.cs");
        using var protocol = new DesignerProtocol();
        JsonObject Call(object request)
        {
            var line = protocol.Handle(JsonSerializer.Serialize(request));
            Assert.DoesNotContain('\n', line);
            return JsonNode.Parse(line)!.AsObject();
        }

        Assert.Equal(DesignerProtocol.Version, (int)Call(new { id = 1, method = "hello" })["result"]!["protocol"]!);
        var noForm = Call(new { id = 2, method = "render" });
        Assert.Equal("edit", (string?)noForm["error"]!["kind"]);

        var opened = Call(new { id = 3, method = "open", @params = new { path, autoSave = false } });
        Assert.Equal(3, (int)opened["id"]!);
        Assert.Equal("MainForm", (string?)opened["result"]!["className"]);

        var applied = Call(new { id = 4, method = "apply", @params = new { ops = new object[] { new { op = "setBounds", id = "button1", x = 5, y = 6 } } } });
        var item = applied["result"]!["items"]!.AsArray().First(i => (string?)i!["id"] == "button1")!;
        Assert.Equal(5, (int)item["x"]!);
        Assert.True((bool)applied["result"]!["canUndo"]!);
        Assert.DoesNotContain("new Point(5, 6)", File.ReadAllText(path)); // autoSave off
        Call(new { id = 5, method = "save" });
        Assert.Contains("button1.Location = new Point(5, 6);", File.ReadAllText(path));

        var refused = Call(new { id = 6, method = "apply", @params = new { ops = new object[] { new { op = "remove", id = "nothing" } } } });
        Assert.Equal("edit", (string?)refused["error"]!["kind"]);

        var broken = Path.Combine(_dir, "Broken.Designer.cs");
        File.WriteAllText(broken, "partial class Broken : System.Windows.Forms.Form { void InitializeComponent() { for (;;) {} } }");
        var code = Call(new { id = 7, method = "open", @params = new { path = broken } });
        Assert.Equal("code", (string?)code["error"]!["kind"]);
        Assert.Equal(1, (int)code["error"]!["line"]!);

        Call(new { id = 8, method = "close" });
        Assert.True(protocol.Closed);
    }
}
