using System.ComponentModel;
using System.Windows.Forms.Design;
using Xunit;

namespace NetForms.Tests;

public class ComponentIntegrationTests
{
    private sealed class AmbientSite(IComponent component, AmbientProperties ambient) : ISite
    {
        public int Queries { get; private set; }
        public string? Name { get; set; }
        public IComponent Component => component;
        public IContainer? Container => null;
        public bool DesignMode => true;
        public object? GetService(Type serviceType)
        {
            if (serviceType != typeof(AmbientProperties)) return null;
            Queries++;
            return ambient;
        }
    }

    [Fact]
    public void DesignSiteAppearanceIsInheritedAndDoesNotBecomeALocalProperty()
    {
        TestPlatform.Install();
        using var font = new Font("Arial", 14);
        var ambient = new AmbientProperties { Font = font, ForeColor = Color.Brown, BackColor = Color.BurlyWood, Cursor = Cursors.Hand };
        using var parent = new Panel { BackColor = Color.Beige, ForeColor = Color.Coral, Cursor = Cursors.SizeAll };
        using var control = new Control();
        var site = new AmbientSite(control, ambient);
        var events = new List<string>();
        control.FontChanged += (_, _) => events.Add("font");
        control.ForeColorChanged += (_, _) => events.Add("fore");
        control.BackColorChanged += (_, _) => events.Add("back");
        control.CursorChanged += (_, _) => events.Add("cursor");
        control.Site = site;
        Assert.Equal(["font", "fore", "back"], events);
        Assert.Same(font, control.Font);
        Assert.Same(Cursors.Hand, control.Cursor);
        Assert.Equal(Color.BurlyWood, control.BackColor);
        Assert.Equal(Color.Brown, control.ForeColor);
        ambient.BackColor = Color.Pink;
        Assert.Equal(Color.Pink, control.BackColor);
        Assert.Equal(1, site.Queries);
        foreach (var name in new[] { "BackColor", "ForeColor", "Font", "Cursor" })
            Assert.False(TypeDescriptor.GetProperties(control)[name]!.ShouldSerializeValue(control));

        events.Clear();
        control.Parent = parent;
        Assert.Equal(["font", "fore", "back"], events);
        Assert.Equal(Color.Beige, control.BackColor);
        Assert.Equal(parent.Font, control.Font);
        Assert.Same(Cursors.SizeAll, control.Cursor);
        control.ForeColor = Color.Red;
        events.Clear();
        control.Parent = null;
        Assert.Equal(["font", "back"], events);
        Assert.Equal(Color.Red, control.ForeColor);
        Assert.Equal(Color.Pink, control.BackColor);
        control.ResetForeColor();
        Assert.Equal(Color.Brown, control.ForeColor);
        control.Site = null;
        Assert.Equal(Control.DefaultBackColor, control.BackColor);
        Assert.Equal(Control.DefaultForeColor, control.ForeColor);

        using var entry = new TextBox();
        entry.Site = new AmbientSite(entry, ambient);
        Assert.Same(font, entry.Font);
        Assert.Equal(SystemColors.Window, entry.BackColor);
        Assert.Same(Cursors.IBeam, entry.Cursor);
    }

    [Fact]
    public void ButtonAccessibilityUsesTheClickPathIncludingThreeStateAndAutoCheck()
    {
        TestPlatform.Install();
        using var form = new Form();
        var cb = new CheckBox { Text = "&Enable && Run", ThreeState = true };
        var first = new RadioButton { Checked = true };
        var second = new RadioButton { Text = "&Mode" };
        var button = new Button { Text = "Go" };
        form.Controls.AddRange([cb, first, second, button]);
        var action = Assert.IsType<CheckBox.CheckBoxAccessibleObject>(cb.AccessibilityObject);
        action.DoDefaultAction();
        Assert.False(cb.Checked);
        Assert.Throws<ArgumentException>(() => new CheckBox.CheckBoxAccessibleObject(button));
        form.Show();
        Assert.Equal("Enable & Run", action.Name);
        Assert.Equal("Alt+e", action.KeyboardShortcut);
        cb.UseMnemonic = false;
        Assert.Equal("&Enable && Run", action.Name);
        Assert.Null(action.KeyboardShortcut);
        var clicked = new List<CheckState>();
        cb.Click += (_, _) => clicked.Add(cb.CheckState);
        action.DoDefaultAction();
        Assert.True(action.State.HasFlag(AccessibleStates.Checked));
        action.DoDefaultAction();
        Assert.True(action.State.HasFlag(AccessibleStates.Indeterminate));
        Assert.Equal("Uncheck", action.DefaultAction);
        action.DoDefaultAction();
        cb.AutoCheck = false;
        action.DoDefaultAction();
        Assert.Equal([CheckState.Checked, CheckState.Indeterminate, CheckState.Unchecked, CheckState.Unchecked], clicked);
        Assert.IsType<RadioButton.RadioButtonAccessibleObject>(second.AccessibilityObject).DoDefaultAction();
        Assert.False(first.Checked);
        Assert.True(second.Checked);
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        Assert.IsAssignableFrom<ButtonBase.ButtonBaseAccessibleObject>(button.AccessibilityObject).DoDefaultAction();
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void AccessibleDropDownsOpenAndCloseWithoutMouseInput()
    {
        TestPlatform.Install();
        using var form = new Form();
        var picker = new DateTimePicker { Value = new DateTime(2021, 3, 4), ShowCheckBox = true };
        var combo = new ComboBox { Top = 50, AccessibleName = "Region" };
        combo.Items.AddRange(["North", "South"]);
        form.Controls.AddRange([picker, combo]);
        form.Show();
        var child = new ComboBox.ChildAccessibleObject(combo, IntPtr.Zero);
        Assert.Equal("Region", child.Name);
        combo.AccessibleName = "Area";
        Assert.Equal("Area", child.Name);
        combo.AccessibilityObject.DoDefaultAction();
        Assert.True(combo.DroppedDown);
        Assert.True(combo.AccessibilityObject.State.HasFlag(AccessibleStates.Expanded));
        combo.AccessibilityObject.DoDefaultAction();
        Assert.False(combo.DroppedDown);
        var action = Assert.IsType<DateTimePicker.DateTimePickerAccessibleObject>(picker.AccessibilityObject);
        Assert.Equal(AccessibleRole.ComboBox, action.Role);
        Assert.Equal(picker.Text, action.Value);
        Assert.True(action.State.HasFlag(AccessibleStates.Checked));
        int opens = 0, closes = 0;
        picker.DropDown += (_, _) => opens++;
        picker.CloseUp += (_, _) => closes++;
        action.DoDefaultAction();
        Assert.Equal("Collapse", action.DefaultAction);
        action.DoDefaultAction();
        Assert.Equal("Expand", action.DefaultAction);
        Assert.Equal((1, 1), (opens, closes));
        picker.Checked = false;
        Assert.False(action.State.HasFlag(AccessibleStates.Checked));
    }

    public sealed class Provider : FeatureSupport
    {
        public static readonly object TestFeature = new();
        public override Version? GetVersionPresent(object feature) =>
            feature == TestFeature ? new Version(1, 2) : null;
    }

    [Fact]
    public void FeatureSupportUsesTheRequestedFieldAndMinimumVersion()
    {
        string type = typeof(Provider).AssemblyQualifiedName!;
        Assert.True(FeatureSupport.IsPresent(type, "TestFeature", new Version(1, 2)));
        Assert.False(FeatureSupport.IsPresent(type, "TestFeature", new Version(1, 3)));
        Assert.False(FeatureSupport.IsPresent(type, "testfeature"));
        Assert.False(FeatureSupport.IsPresent("Missing.Provider", "TestFeature"));
        Assert.True(OSFeature.Feature.IsPresent(OSFeature.LayeredWindows));
        Assert.Equal(new Version(0, 0, 0, 0), OSFeature.Feature.GetVersionPresent(OSFeature.Themes));
        Assert.Null(OSFeature.Feature.GetVersionPresent("Themes"));
        Assert.True(OSFeature.IsPresent(SystemParameter.CaretWidthMetric));
        Assert.False(OSFeature.IsPresent((SystemParameter)66));
    }

    [Fact]
    public void TreeImageSlotsPreserveTheRawIndexAndResetKeysWhenChangingModes()
    {
        TestPlatform.Install();
        using var bitmap = new Bitmap(16, 16);
        using var icons = new ImageList();
        icons.Images.Add("folder", bitmap);
        icons.Images.Add("file", bitmap);
        using var states = new ImageList();
        states.Images.Add("checked", bitmap);
        using var tree = new TreeView { ImageIndex = 8 };
        var node = tree.Nodes.Add("test");
        node.ImageIndex = 7;
        node.StateImageIndex = 4;
        Assert.Equal((-1, 7, 4), (tree.ImageIndex, node.ImageIndex, node.StateImageIndex));
        tree.ImageList = icons;
        tree.StateImageList = states;
        Assert.Equal((1, 1, 0), (tree.ImageIndex, node.ImageIndex, node.StateImageIndex));
        Assert.Equal(0, tree.SelectedImageIndex);
        var clone = (TreeNode)node.Clone();
        tree.ImageList = null;
        Assert.Equal((-1, 7, 7), (tree.ImageIndex, node.ImageIndex, clone.ImageIndex));
        tree.ImageList = icons;
        node.SelectedImageKey = "file";
        Assert.Equal(-1, node.SelectedImageIndex);
        node.SelectedImageIndex = -2;
        Assert.Empty(node.SelectedImageKey);
        Assert.Throws<ArgumentOutOfRangeException>(() => node.StateImageIndex = 15);
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.ImageIndex = -2);
        node.StateImageKey = "checked";
        Assert.Equal(-1, node.StateImageIndex);
        var props = TypeDescriptor.GetProperties(node);
        Assert.Same(states, RelatedImages.Find(node, props["StateImageIndex"]));
        Assert.Same(icons, RelatedImages.Find(node, props["SelectedImageKey"]));
        using var button = new Button { ImageList = icons, ImageKey = "folder" };
        button.ImageIndex = -1;
        Assert.Empty(button.ImageKey);
        icons.Dispose();
        Assert.Null(tree.ImageList);
        Assert.Null(button.ImageList);
        Assert.Same(states, tree.StateImageList);
    }

    [Fact]
    public void DesignersCanReadTheDockingStripAndImageListAnnotations()
    {
        static T Annotation<T>(Type type) where T : Attribute => Assert.IsType<T>(TypeDescriptor.GetAttributes(type)[typeof(T)]);
        Assert.Equal(DockingBehavior.AutoDock, Annotation<DockingAttribute>(typeof(SplitContainer)).DockingBehavior);
        Assert.Equal(DockingBehavior.Ask, Annotation<DockingAttribute>(typeof(Panel)).DockingBehavior);
        Assert.True(Annotation<DockingAttribute>(typeof(TableLayoutPanel)).IsDefaultAttribute());
        Assert.Equal(ToolStripItemDesignerAvailability.MenuStrip | ToolStripItemDesignerAvailability.ContextMenuStrip,
            Annotation<ToolStripItemDesignerAvailabilityAttribute>(typeof(ToolStripMenuItem)).ItemAdditionVisibility);
        Assert.Equal("TreeView.StateImageList", Assert.IsType<RelatedImageListAttribute>(
            TypeDescriptor.GetProperties(typeof(TreeNode))["StateImageIndex"]!.Attributes[typeof(RelatedImageListAttribute)]).RelatedImageList);
    }
}
