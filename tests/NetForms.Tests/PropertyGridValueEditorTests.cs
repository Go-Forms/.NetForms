using System.ComponentModel;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public sealed class PropertyGridValueEditorTests
{
    private sealed class Sample
    {
        [Editor(typeof(Chooser), typeof(UITypeEditor))]
        public int Choice { get; set; } = 1;

        [Editor(typeof(Prompt), typeof(UITypeEditor))]
        public string Name { get; set; } = "before";
    }

    public sealed class Chooser : UITypeEditor
    {
        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
        public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;
        public override void PaintValue(PaintValueEventArgs e)
        {
            Assert.Equal(nameof(Sample.Choice), e.Context?.PropertyDescriptor?.Name);
            e.Graphics.FillRectangle(Brushes.Magenta, e.Bounds);
        }

        public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        {
            Assert.IsType<Sample>(context?.Instance);
            var service = Assert.IsAssignableFrom<IWindowsFormsEditorService>(
                provider.GetService(typeof(IWindowsFormsEditorService)));
            using var list = new ListBox { Size = new Size(175, 85) };
            list.Items.AddRange(1, 2, 3);
            list.SelectedItem = value;
            list.SelectedIndexChanged += (_, _) => service.CloseDropDown();
            var before = list.Bounds;
            service.DropDownControl(list);
            Assert.False(list.IsDisposed);
            Assert.Null(list.Parent);
            Assert.Equal(DockStyle.None, list.Dock);
            Assert.True(list.IntegralHeight);
            Assert.Equal(0, (list.Height - 4) % list.ItemHeight);
            // Once created, a list trims a partial final row. Verify the requested
            // size was restored by the editor independently of that adjustment.
            list.IntegralHeight = false;
            Assert.Equal(before, list.Bounds);
            return list.SelectedItem;
        }
    }

    public sealed class Prompt : UITypeEditor
    {
        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;
        public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        {
            var service = Assert.IsAssignableFrom<IWindowsFormsEditorService>(
                context?.GetService(typeof(IWindowsFormsEditorService)));
            using var prompt = new Form { Text = "Name" };
            return service.ShowDialog(prompt) == DialogResult.OK ? "after" : value;
        }
    }

    [Fact]
    public void F4HostsDropDownAndPaintsPreviewWithoutTakingOwnership()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(320, 220) };
        var first = new Sample();
        var second = new Sample();
        var grid = new PropertyGrid
        {
            Dock = DockStyle.Fill, ToolbarVisible = false, PropertySort = PropertySort.Alphabetical,
            SelectedObjects = [first, second]
        };
        form.Controls.Add(grid);
        form.Show();
        var host = platform.Windows.Last().Host;
        grid.SelectedGridItem = grid.RootGridItem!.GridItems["Choice"];
        using var paint = new Bitmap(320, 220);
        grid.DrawToBitmap(paint, grid.ClientRectangle);
        Assert.Equal(Color.Magenta.ToArgb(), paint.GetPixel(grid.SplitterPosition + 10, 10).ToArgb());
        int changes = 0;
        grid.PropertyValueChanged += (_, e) => { changes++; Assert.Equal(1, e.OldValue); };
        platform.OnMessageLoop = () =>
        {
            var list = Assert.IsType<ListBox>(Assert.Single(Form.ActiveForm!.Controls.Cast<Control>()));
            Assert.Equal(1, list.SelectedItem);
            list.SelectedIndex = 2;
        };
        host.KeyDown((int)Keys.F4, InputModifiers.None);
        Assert.Null(platform.OnMessageLoop);
        Assert.Equal(3, first.Choice);
        Assert.Equal(3, second.Choice);
        Assert.Equal(1, changes);
        Assert.Same(form, Assert.Single(Application.OpenForms.Cast<Form>()));
    }

    [Fact]
    public void MouseAndKeyboardModalEditorsHandleCancellationAndSuccessfulChange()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(320, 220) };
        var sample = new Sample();
        var grid = new PropertyGrid
        {
            Dock = DockStyle.Fill, ToolbarVisible = false,
            PropertySort = PropertySort.Alphabetical, SelectedObject = sample
        };
        form.Controls.Add(grid);
        form.Show();
        var host = platform.Windows.Last().Host;
        int changes = 0;
        grid.PropertyValueChanged += (_, _) => changes++;
        platform.OnMessageLoop = () =>
        {
            var dialog = Form.ActiveForm!;
            Assert.Equal("Name", dialog.Text);
            dialog.DialogResult = DialogResult.Cancel;
        };
        host.MouseDown(MouseButton.Left, new Point(308, 30), 1, InputModifiers.None);
        host.MouseUp(MouseButton.Left, new Point(308, 30), InputModifiers.None);
        Assert.Null(platform.OnMessageLoop);
        Assert.Equal("before", sample.Name);
        Assert.Equal(0, changes);
        platform.OnMessageLoop = () => Form.ActiveForm!.DialogResult = DialogResult.OK;
        host.KeyDown((int)Keys.F4, InputModifiers.None);
        Assert.Equal("after", sample.Name);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void EditorDefaultsAndDesignCollectionsMatchTheFramework()
    {
        var editor = new UITypeEditor();
        Assert.Equal(UITypeEditorEditStyle.None, editor.GetEditStyle());
        Assert.False(editor.GetPaintValueSupported());
        var target = new object();
        Assert.Same(target, editor.EditValue(null!, target));
        var names = new[] { "A", "B" };
        var categories = new CategoryNameCollection(names);
        names[1] = "C";
        Assert.Equal("B", new CategoryNameCollection(categories)[1]);
        Assert.Equal(-1, categories.IndexOf("a"));
        Assert.Throws<ArgumentNullException>("graphics", () => new PaintValueEventArgs(null, null, null!, default));
        Assert.Throws<ArgumentNullException>("uiItemImage", () => new PropertyValueUIItem(null!, null!, null));
    }
}
