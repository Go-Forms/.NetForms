using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using System.Windows.Forms.Design.Behavior;
using Xunit;
using NetForms.Platform;

namespace NetForms.Tests;

public sealed class DesignEditorTests
{
    private sealed class EditorHost : IServiceProvider, IWindowsFormsEditorService
    {
        public Action<Control>? OnDrop;
        public Func<Form, DialogResult>? OnDialog;
        public bool Closed;

        public object? GetService(Type serviceType) => serviceType == typeof(IWindowsFormsEditorService) ? this : null;
        public void CloseDropDown() => Closed = true;
        public void DropDownControl(Control control)
        {
            Closed = false;
            using var bitmap = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(bitmap, control.ClientRectangle);
            OnDrop?.Invoke(control);
        }
        public DialogResult ShowDialog(Form dialog)
        {
            dialog.Show();
            try
            {
                using var bitmap = new Bitmap(dialog.Width, dialog.Height);
                dialog.DrawToBitmap(bitmap, dialog.ClientRectangle);
                return OnDialog?.Invoke(dialog) ?? DialogResult.Cancel;
            }
            finally { dialog.Hide(); }
        }
    }

    private static void SendControlKey(Control editor, Keys code)
    {
        var platform = TestPlatform.Install();
        using var form = new Form();
        form.Controls.Add(editor);
        try
        {
            form.Show();
            editor.Focus();
            var host = platform.Windows.Last().Host;
            host.KeyDown((int)code, InputModifiers.Control);
            host.KeyUp((int)code, InputModifiers.None);
        }
        finally { form.Controls.Remove(editor); }
    }

    [Fact]
    public void TypeDescriptorFindsEditorsAndDropDownsCommitOnlyTheChosenValue()
    {
        TestPlatform.Install();
        static T Editor<T>(Type type) where T : UITypeEditor => Assert.IsType<T>(TypeDescriptor.GetEditor(type, typeof(UITypeEditor)));
        var service = new EditorHost();
        var color = Editor<ColorEditor>(typeof(Color));
        Assert.Equal(UITypeEditorEditStyle.DropDown, color.GetEditStyle());
        using var sample = new Bitmap(10, 10);
        using (var graphics = Graphics.FromImage(sample)) color.PaintValue(Color.Red, graphics, new Rectangle(0, 0, 10, 10));
        Assert.Equal(Color.Red.ToArgb(), sample.GetPixel(2, 2).ToArgb());
        service.OnDrop = control =>
        {
            var list = Assert.IsType<ListBox>(control);
            list.SelectedItem = Color.Blue;
            list.RaiseKeyDown(Keys.Enter);
        };
        Assert.Equal(Color.Blue, color.EditValue(service, Color.Red));
        Assert.True(service.Closed);
        service.OnDrop = control =>
        {
            var list = Assert.IsType<ListBox>(control);
            list.SelectedItem = DockStyle.Fill;
            list.RaiseKeyDown(Keys.Escape);
        };
        Assert.Equal(DockStyle.Top, Editor<DockEditor>(typeof(DockStyle)).EditValue(service, DockStyle.Top));
        service.OnDrop = control =>
        {
            var list = Assert.IsType<CheckedListBox>(control);
            list.SetItemChecked(list.Items.IndexOf(AnchorStyles.Bottom), true);
            list.RaiseKeyDown(Keys.Enter);
        };
        Assert.Equal(AnchorStyles.Left | AnchorStyles.Bottom,
            Editor<AnchorEditor>(typeof(AnchorStyles)).EditValue(service, AnchorStyles.Left));
        service.OnDrop = control => SendControlKey(control, Keys.K);
        Assert.Equal(Keys.Control | Keys.K, Editor<ShortcutKeysEditor>(typeof(Keys)).EditValue(service, Keys.None));
        Assert.True(Editor<CursorEditor>(typeof(Cursor)).IsDropDownResizable);
        Assert.Equal(UITypeEditorEditStyle.Modal, Editor<FontEditor>(typeof(Font)).GetEditStyle());
        Editor<BinaryEditor>(typeof(byte[]));
        Editor<ArrayEditor>(typeof(int[]));
        Editor<CollectionEditor>(typeof(List<Button>));
        Editor<ContentAlignmentEditor>(typeof(ContentAlignment));
        Editor<BorderSidesEditor>(typeof(ToolStripStatusLabelBorderSides));
        Editor<ImageEditor>(typeof(Image));
        Editor<IconEditor>(typeof(Icon));
        Editor<BitmapEditor>(typeof(Bitmap));
    }

    private sealed class Choices(object first, object second) : ObjectSelectorEditor(true)
    {
        protected override void FillTreeWithData(Selector selector, ITypeDescriptorContext? context, IServiceProvider provider)
        {
            var parent = selector.AddNode("first", first, null);
            selector.AddNode("second", second, parent);
        }
    }

    [Fact]
    public void TreeChoiceMultilineAndCalendarUseTheEditorService()
    {
        TestPlatform.Install();
        var first = new object();
        var second = new object();
        var service = new EditorHost { OnDrop = control =>
        {
            var tree = Assert.IsType<ObjectSelectorEditor.Selector>(control);
            Assert.Equal("first", tree.SelectedNode?.Text);
            Assert.True(tree.SetSelection(second, tree.Nodes));
            tree.RaiseKeyDown(Keys.Enter);
        } };
        Assert.Same(second, new Choices(first, second).EditValue(service, first));
        Assert.True(service.Closed);
        service.OnDrop = control => { control.Text = "первая\r\nвторая"; SendControlKey(control, Keys.Enter); };
        Assert.Equal("первая\r\nвторая", new MultilineStringEditor().EditValue(service, "initial"));
        var date = new DateTime(2026, 12, 20, 12, 5, 1, DateTimeKind.Utc);
        service.OnDrop = control =>
        {
            var calendar = Assert.IsType<MonthCalendar>(control);
            Assert.Equal(date.Date, calendar.SelectionStart);
            calendar.SetDate(date.AddDays(4));
            calendar.RaiseKeyDown(Keys.Enter);
        };
        var result = Assert.IsType<DateTime>(new DateTimeEditor().EditValue(service, date));
        Assert.Equal(date.AddDays(4), result);
        Assert.Equal(date.Kind, result.Kind);
    }

    [Fact]
    public void CollectionDialogCommitsTypedValuesAndOrderOrDiscardsChanges()
    {
        TestPlatform.Install();
        var service = new EditorHost();
        var editor = new CollectionEditor(typeof(List<string>));
        var values = new List<string> { "a", "b" };
        DialogResult response = DialogResult.Cancel;
        service.OnDialog = form =>
        {
            var list = (ListBox)form.Controls["members"]!;
            Assert.Equal(2, list.Items.Count);
            ((Button)form.Controls["add"]!).PerformClick();
            Assert.Equal(3, list.Items.Count);
            form.Controls["value"]!.Text = "c";
            ((Button)form.Controls["up"]!).PerformClick();
            Assert.Equal("c", list.Items[1]);
            return response;
        };
        Assert.Same(values, editor.EditValue(service, values));
        Assert.Equal(["a", "b"], values);
        response = DialogResult.OK;
        Assert.Same(values, editor.EditValue(service, values));
        Assert.Equal(["a", "c", "b"], values);
        int[] numbers = [10, 20, 30];
        service.OnDialog = form =>
        {
            ((Button)form.Controls["remove"]!).PerformClick();
            return DialogResult.OK;
        };
        var updated = Assert.IsType<int[]>(new ArrayEditor(typeof(int[])).EditValue(service, numbers));
        Assert.Equal([20, 30], updated);
        Assert.Equal([10, 20, 30], numbers);
    }

    private sealed class Row
    {
        public string Name { get; set; } = "";
        public Size Size { get; set; }
    }

    [Theory]
    [InlineData(DialogResult.Cancel)]
    [InlineData(DialogResult.OK)]
    public void CollectionDialogTracksEverySelectedTargetAndNestedValue(DialogResult result)
    {
        TestPlatform.Install();
        var rows = new List<Row>
        {
            new() { Name = "left", Size = new Size(10, 12) },
            new() { Name = "right", Size = new Size(15, 14) }
        };
        var service = new EditorHost();
        service.OnDialog = form =>
        {
            var list = (ListBox)form.Controls["members"]!;
            var grid = (PropertyGrid)form.Controls["properties"]!;
            grid.PropertySort = PropertySort.Alphabetical;
            list.SetSelected(1, true);
            Assert.Equal(2, grid.SelectedObjects.Length);
            var name = grid.RootGridItem!.GridItems["Name"]!;
            Assert.Null(name.Value);
            grid.SetValueOnTargets(name.PropertyDescriptor!, "new");
            grid.SetValueOnTargets(name.PropertyDescriptor!, "edited");
            Assert.All(rows, row => Assert.Equal("edited", row.Name));
            list.SetSelected(1, false);
            var size = grid.RootGridItem.GridItems["Size"]!;
            size.Expanded = true;
            var width = size.GridItems["Width"]!;
            Assert.True(width.Select());
            grid.SetValueOnTargets(width.PropertyDescriptor!, 48);
            Assert.Equal(new Size(48, 12), rows[0].Size);
            return result;
        };
        var editor = new CollectionEditor(typeof(List<Row>));
        Assert.Same(rows, editor.EditValue(service, rows));
        Assert.Equal(result == DialogResult.OK ? "edited" : "left", rows[0].Name);
        Assert.Equal(result == DialogResult.OK ? "edited" : "right", rows[1].Name);
        Assert.Equal(new Size(result == DialogResult.OK ? 48 : 10, 12), rows[0].Size);
        Assert.Equal(new Size(15, 14), rows[1].Size);
    }

    [Fact]
    public void BinaryEditorRespectsStreamPositionAndCancelAndLoadsOnlyVisibleRows()
    {
        TestPlatform.Install();
        var service = new EditorHost();
        using var stream = new MemoryStream();
        stream.Write([1, 2, 3]);
        stream.Position = 1;
        var editor = new BinaryEditor();
        DialogResult response = DialogResult.Cancel;
        service.OnDialog = form =>
        {
            var viewer = Assert.Single(form.Controls.OfType<ByteViewer>());
            Assert.Equal([1, 2, 3], viewer.GetBytes());
            viewer.SetBytes([5, 6, 7, 8]);
            return response;
        };
        Assert.Same(stream, editor.EditValue(service, stream));
        Assert.Equal(1, stream.Position);
        Assert.Equal([1, 2, 3], stream.ToArray());
        response = DialogResult.OK;
        Assert.Same(stream, editor.EditValue(service, stream));
        Assert.Equal(1, stream.Position);
        Assert.Equal([5, 6, 7, 8], stream.ToArray());
        using var viewer = new ByteViewer { Size = new Size(620, 240) };
        byte[] source = new byte[1_000_000];
        source[^1] = 65;
        viewer.SetBytes(source);
        using var image = new Bitmap(620, 240);
        foreach (var mode in Enum.GetValues<DisplayMode>())
        {
            viewer.SetDisplayMode(mode);
            viewer.SetStartLine(int.MaxValue);
            viewer.DrawToBitmap(image, viewer.ClientRectangle);
            Assert.Equal(mode, viewer.GetDisplayMode());
            Assert.Same(source, viewer.GetBytes());
        }
        Assert.Throws<InvalidEnumArgumentException>(() => viewer.SetDisplayMode((DisplayMode)17));
    }

    [Fact]
    public void ImagePickerReturnsAnIndependentBitmapAndKeepsTheOriginalOnCancel()
    {
        var platform = TestPlatform.Install();
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".png");
        var old = platform.OpenFileResult;
        try
        {
            using var source = new Bitmap(7, 5);
            source.SetPixel(1, 2, Color.Green);
            source.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            platform.OpenFileResult = [file];
            var service = new EditorHost();
            var editor = new BitmapEditor();
            using var result = Assert.IsType<Bitmap>(editor.EditValue(service, null));
            File.Delete(file);
            Assert.Equal(Color.Green.ToArgb(), result.GetPixel(1, 2).ToArgb());
            platform.OpenFileResult = null;
            Assert.Same(result, editor.EditValue(service, result));
        }
        finally { platform.OpenFileResult = old; File.Delete(file); }
    }
}
