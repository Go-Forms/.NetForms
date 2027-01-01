using Xunit;

namespace NetForms.Tests;

public class ToolStripManagerCompatibilityTests
{
    [Fact]
    public void MergeHonorsMatchOnlyReplaceAndRemoveAndCanUndoAllNestedMoves()
    {
        TestPlatform.Install();
        using var target = new MenuStrip();
        using var source = new MenuStrip();
        var original = new ToolStripMenuItem("&File");
        var save = new ToolStripMenuItem("Save");
        var close = new ToolStripMenuItem("Close");
        original.DropDownItems.AddRange(save, close);
        target.Items.Add(original);

        var file = new ToolStripMenuItem("&file") { MergeAction = MergeAction.MatchOnly };
        var replace = new ToolStripMenuItem("SAVE") { MergeAction = MergeAction.Replace, MergeIndex = 1 };
        var remove = new ToolStripMenuItem("Close") { MergeAction = MergeAction.Remove };
        var insert = new ToolStripMenuItem("Open") { MergeAction = MergeAction.Insert, MergeIndex = 0 };
        file.DropDownItems.AddRange(replace, remove, insert);
        source.Items.Add(file);
        Assert.True(ToolStripManager.Merge(source, target));
        Assert.Same(original, Assert.Single(target.Items));
        Assert.Equal(new ToolStripItem[] { insert, replace }, original.DropDownItems);
        Assert.Same(remove, Assert.Single(file.DropDownItems));
        Assert.Null(close.Owner);
        Assert.True(ToolStripManager.RevertMerge(target, source));
        Assert.Equal(new ToolStripItem[] { save, close }, original.DropDownItems);
        Assert.Equal(new ToolStripItem[] { replace, remove, insert }, file.DropDownItems);
        Assert.False(ToolStripManager.RevertMerge(target));
    }

    [Fact]
    public void RevertingOneSourceKeepsSubsequentMergesAndUnrelatedItems()
    {
        TestPlatform.Install();
        using var target = new ToolStrip { Name = "merge-target" };
        using var first = new ToolStrip();
        using var second = new ToolStrip();
        var original = target.Items.Add("Original");
        var one = first.Items.Add("One");
        var two = second.Items.Add("Two");
        first.AllowMerge = false;
        Assert.False(ToolStripManager.Merge(first, target));
        first.AllowMerge = true;
        Assert.True(ToolStripManager.Merge(first, target.Name));
        Assert.True(ToolStripManager.Merge(second, target));
        Assert.True(ToolStripManager.RevertMerge(target, first));
        Assert.Equal(new[] { original, two }, target.Items);
        Assert.Same(one, Assert.Single(first.Items));
        Assert.True(ToolStripManager.RevertMerge(target.Name));
        Assert.Same(two, Assert.Single(second.Items));
        Assert.Same(original, Assert.Single(target.Items));
    }

    [Fact]
    public void NamedStripsRestoreVisibilityOrderAndHostedItemsWithoutReplacingObjects()
    {
        TestPlatform.Install();
        using var form = new Form();
        var a = new ToolStrip { Name = "edit", Dock = DockStyle.None, Location = new Point(15, 21), Width = 380 };
        var b = new ToolStrip { Name = "find", Visible = false };
        var edit = new ToolStripTextBox("query");
        var button = new ToolStripButton("find") { Name = "findButton" };
        var separator = new ToolStripSeparator();
        a.Items.AddRange(button, separator, edit);
        form.Controls.AddRange(a, b);
        var key = "test/" + Guid.NewGuid().ToString("N");
        try
        {
            ToolStripManager.SaveSettings(form, key);
            b.Items.Add(edit);
            a.Items.Add(button);
            a.Location = Point.Empty;
            b.Visible = true;
            ToolStripManager.LoadSettings(form, key);
            Assert.Equal(new ToolStripItem[] { button, separator, edit }, a.Items);
            Assert.Same(a, edit.Owner);
            Assert.Equal(new Point(15, 21), a.Location);
            Assert.False(b.VisibleOwn);
            Assert.Empty(b.Items);
        }
        finally { File.Delete(ToolStripManager.SettingsFile(key)); }
    }

    private sealed class Renderer : ToolStripRenderer
    {
        public List<string> Calls { get; } = new();
        protected internal override void Initialize(ToolStrip toolStrip) => Calls.Add("strip");
        protected internal override void InitializeItem(ToolStripItem item) => Calls.Add(item.Text);
        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e) => Calls.Add("override");
    }

    [Fact]
    public void CustomRendererInitializesExistingAndNewItemsThenRaisesEventsAfterPainting()
    {
        TestPlatform.Install();
        var renderer = new Renderer();
        using var strip = new ToolStrip();
        var button = strip.Items.Add("one");
        strip.Renderer = renderer;
        strip.Items.Add("two");
        renderer.RenderButtonBackground += (_, e) => { Assert.Same(button, e.Item); renderer.Calls.Add("event"); };
        using var bitmap = new Bitmap(40, 30);
        using var graphics = Graphics.FromImage(bitmap);
        renderer.DrawButtonBackground(new ToolStripItemRenderEventArgs(graphics, button));
        Assert.Equal(new[] { "strip", "one", "two", "override", "event" }, renderer.Calls);
    }

    [Fact]
    public void TextSpansAndDataFormatFieldsMatchTheirStringCounterparts()
    {
        TestPlatform.Install();
        var font = Control.DefaultFont;
        var phrase = "prefixNameSuffix".AsSpan(6, 4);
        Assert.Equal(TextRenderer.MeasureText("Name", font), TextRenderer.MeasureText(phrase, font));
        using var first = new Bitmap(80, 40);
        using var second = new Bitmap(80, 40);
        using (var g = Graphics.FromImage(first)) TextRenderer.DrawText(g, phrase, font, Point.Empty, Color.Black);
        using (var g = Graphics.FromImage(second)) TextRenderer.DrawText(g, "Name", font, Point.Empty, Color.Black);
        for (int y = 0; y < first.Height; y++)
            for (int x = 0; x < first.Width; x++)
                Assert.Equal(first.GetPixel(x, y), second.GetPixel(x, y));
        Assert.Equal("PersistentObject", DataFormats.Serializable);
        Assert.True(typeof(DataFormats).GetField(nameof(DataFormats.Text))!.IsInitOnly);
    }
}
