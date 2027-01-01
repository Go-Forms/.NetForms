using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using System.Windows.Forms.Design.Behavior;
using Xunit;

namespace NetForms.Tests;

public sealed class DesignUndoTests
{
    private static IDesignerHost Host(DesignSurface surface) => (IDesignerHost)surface.GetService(typeof(IDesignerHost))!;

    [Fact]
    public void StoreTakesSnapshotOnCloseAndRestoresMemberWithoutChangingTheRest()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Host(surface);
        var button = (Button)host.CreateComponent(typeof(Button), "submit");
        button.Text = "First";
        button.Location = new Point(32, 19);
        var service = new CodeDomComponentSerializationService(surface);
        using var store = service.CreateStore();
        service.Serialize(store, button);
        service.Serialize(store, button);
        using var member = service.CreateStore();
        service.SerializeMemberAbsolute(member, button, TypeDescriptor.GetProperties(button)["Text"]!);
        button.Text = "Second";
        store.Close();
        member.Close();
        Assert.Throws<InvalidOperationException>(() => service.Serialize(store, button));
        Assert.Throws<PlatformNotSupportedException>(() => store.Save(new MemoryStream()));
        Assert.Throws<PlatformNotSupportedException>(() => service.LoadStore(new MemoryStream()));
        button.Text = "Changed";
        button.Location = Point.Empty;
        button.BackColor = Color.Red;
        Assert.Empty(service.Deserialize(member));
        service.DeserializeTo(member, host.Container);
        Assert.Equal("Second", button.Text);
        Assert.Equal(Point.Empty, button.Location);
        Assert.Equal(Color.Red, button.BackColor);
        using var container = new Container();
        Button copy = Assert.IsType<Button>(Assert.Single(service.Deserialize(store, container)));
        Assert.NotSame(button, copy);
        Assert.Same(container.Components["submit"], copy);
        Assert.Equal("Second", copy.Text);
        Assert.Equal(new Point(32, 19), copy.Location);
        service.DeserializeTo(store, host.Container, true, false);
        Assert.Equal(Color.Red, button.BackColor);
        Assert.Equal(copy.Location, button.Location);
        service.DeserializeTo(store, host.Container, true, true);
        Assert.False(TypeDescriptor.GetProperties(button)["BackColor"]!.ShouldSerializeValue(button));
        Assert.Empty(store.Errors);
        Assert.Empty(member.Errors);
    }

    [Fact]
    public void CopiesFirstReserveAllObjectsAndKeepCrossReferencesAndCollections()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Host(surface);
        var panel = (Panel)host.CreateComponent(typeof(Panel), "panel");
        var combo = (ComboBox)host.CreateComponent(typeof(ComboBox), "options");
        combo.Items.AddRange("red", "green", "blue");
        var action = (Button)host.CreateComponent(typeof(Button), "submit");
        action.Text = "Continue";
        var list = (ImageList)host.CreateComponent(typeof(ImageList), "icons");
        using var image = new Bitmap(16, 16);
        image.SetPixel(4, 3, Color.Red);
        list.Images.Add("red", image);
        action.ImageList = list;
        action.ImageKey = "red";
        panel.Controls.AddRange(action, combo);
        var service = new CodeDomComponentSerializationService(surface);
        using var store = service.CreateStore();
        foreach (object value in new object[] { panel, action, list, combo }) service.Serialize(store, value);
        store.Close();
        Assert.Empty(store.Errors);
        list.Images.Clear();
        combo.Items.Clear();
        for (int i = 0; i < 2; i++)
        {
            using var destination = new Container();
            var objects = service.Deserialize(store, destination);
            Assert.Empty(store.Errors);
            Assert.Equal(4, objects.Count);
            var parent = Assert.IsType<Panel>(destination.Components["panel"]);
            var button = Assert.IsType<Button>(parent.Controls["submit"]);
            var options = Assert.IsType<ComboBox>(parent.Controls["options"]);
            Assert.Same(button.ImageList, destination.Components["icons"]);
            Assert.Equal("red", button.ImageKey);
            Assert.Equal(Color.Red.ToArgb(), ((Bitmap)button.ImageList!.Images[0]).GetPixel(4, 3).ToArgb());
            Assert.Equal(["red", "green", "blue"], options.Items.Cast<string>());
        }
    }

    [Fact]
    public void UndoFollowsNestedTransactionsReversesRenameAndDropsCancelledChanges()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Host(surface);
        var root = (Form)host.RootComponent!;
        var button = (Button)host.CreateComponent(typeof(Button), "submit");
        root.Controls.Add(button);
        button.Text = "Save";
        var text = TypeDescriptor.GetProperties(button)["Text"]!;
        Assert.Throws<InvalidOperationException>(() => new History(surface));
        host.AddService(typeof(ComponentSerializationService), new CodeDomComponentSerializationService(surface));
        using var history = new History(surface);
        var notifications = new List<bool>();
        history.Undoing += (_, _) => notifications.Add(history.UndoInProgress);
        history.Undone += (_, _) => notifications.Add(history.UndoInProgress);
        using (var outer = host.CreateTransaction("Edit button"))
        {
            text.SetValue(button, "First");
            using (var nested = host.CreateTransaction("Cancel"))
            {
                text.SetValue(button, "Ignored");
                nested.Cancel();
            }
            Assert.Equal("First", button.Text);
            button.Site!.Name = "apply";
            using (var nested = host.CreateTransaction("Commit"))
            {
                text.SetValue(button, "Apply");
                nested.Commit();
            }
            outer.Commit();
        }
        Assert.Equal("Edit button", Assert.Single(history.Names));
        history.ReverseLast();
        Assert.Same(button, host.Container.Components["submit"]);
        Assert.Equal("Save", button.Text);
        history.ReverseLast();
        Assert.Same(button, host.Container.Components["apply"]);
        Assert.Equal("Apply", button.Text);
        Assert.Equal([true, false, true, false, true, false], notifications);
        history.Enabled = false;
        text.SetValue(button, "Not recorded");
        Assert.Single(history.Names);
        history.Enabled = true;
        using (var empty = host.CreateTransaction("empty")) empty.Commit();
        Assert.Single(history.Names);
    }

    [Fact]
    public void DeleteAndCreateRestoreParentOrderSelectionAndPropertyDefaults()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Host(surface);
        var form = (Form)host.RootComponent!;
        var panel = (Panel)host.CreateComponent(typeof(Panel), "panel");
        form.Controls.Add(panel);
        var button = (Button)host.CreateComponent(typeof(Button), "go");
        var sibling = (CheckBox)host.CreateComponent(typeof(CheckBox), "remember");
        button.Text = "Go";
        panel.Controls.AddRange(button, sibling);
        var selection = (ISelectionService)surface.GetService(typeof(ISelectionService))!;
        selection.SetSelectedComponents(new[] { button });
        host.AddService(typeof(ComponentSerializationService), new CodeDomComponentSerializationService(surface));
        using var history = new History(surface);
        TypeDescriptor.GetProperties(button)["BackColor"]!.SetValue(button, Color.Red);
        history.ReverseLast();
        panel.BackColor = Color.Green;
        Assert.Equal(Color.Green, button.BackColor);
        using (var t = host.CreateTransaction("Remove"))
        {
            host.DestroyComponent(button);
            t.Commit();
        }
        Assert.True(button.IsDisposed);
        Assert.Same(sibling, panel.Controls[0]);
        history.ReverseLast();
        var copy = Assert.IsType<Button>(panel.Controls[0]);
        Assert.Same(copy, host.Container.Components["go"]);
        Assert.Same(copy, selection.PrimarySelection);
        Assert.Equal("Go", copy.Text);
        Assert.False(copy.IsDisposed);
        history.ReverseLast();
        Assert.Null(host.Container.Components["go"]);
        Assert.True(copy.IsDisposed);
        using (var t = host.CreateTransaction("Add"))
        {
            var next = (Label)host.CreateComponent(typeof(Label), "status");
            next.Text = "Ready";
            panel.Controls.Add(next);
            t.Commit();
        }
        history.ReverseLast();
        Assert.Null(panel.Controls["status"]);
        history.ReverseLast();
        Assert.Equal("Ready", panel.Controls["status"]!.Text);
    }

    private sealed class History(IServiceProvider provider) : UndoEngine(provider)
    {
        private readonly List<UndoUnit> _units = new();
        public IEnumerable<string> Names => _units.Select(u => u.Name);
        protected override void AddUndoUnit(UndoUnit unit) => _units.Add(unit);
        internal void ReverseLast() => _units[^1].Undo();
    }
}
