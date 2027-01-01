using System.Reflection;
using NetForms.Design;
using NetForms.Design.Serialization;
using Xunit;

namespace NetForms.Tests;

/// <summary>
/// Ф6: .resx. A form's image and icon live in its .resx the way Visual Studio keeps them - base64 bytes
/// typed "System.Drawing.Bitmap, System.Drawing" - and ComponentResourceManager reads them at run time.
/// The name binds through the shared framework's System.Drawing facade to System.Drawing.Common, which
/// NetForms ships as a facade forwarding to NetForms.Drawing (decision 107).
/// </summary>
public class ResourcesTests
{
    [Fact]
    public void ImagesAndIconsComeOutOfTheResx()
    {
        TestPlatform.Install();
        using var form = new Gallery.ResourcesForm();
        var picture = form.Controls.OfType<PictureBox>().Single();
        var image = Assert.IsType<Bitmap>(picture.Image);
        Assert.Equal(new Size(24, 24), image.Size);
        Assert.Equal(Color.FromArgb(255, 140, 0), image.GetPixel(12, 12));   // the orange disc
        Assert.Equal(Color.FromArgb(30, 90, 200), image.GetPixel(1, 1));     // the blue square
        Assert.NotNull(form.Icon);
        Assert.Equal(Color.FromArgb(0, 150, 60), form.Icon!.ToBitmap().GetPixel(8, 8));
    }

    [Fact]
    public void TheOldAssemblyNamesBindToNetForms()
    {
        // What a .resx says and what a library compiled against System.Drawing.Common references.
        var bitmap = Type.GetType("System.Drawing.Bitmap, System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a", throwOnError: true);
        Assert.Same(typeof(Bitmap), bitmap);
        Assert.Same(typeof(Icon), Type.GetType("System.Drawing.Icon, System.Drawing.Common", throwOnError: true));
        Assert.Same(typeof(Font), Type.GetType("System.Drawing.Font, System.Drawing.Common", throwOnError: true));
    }

    [Fact]
    public void TheFacadeForwardsEveryTypeNetFormsDrawingSharesWithSystemDrawingCommon()
    {
        using var stream = typeof(NetForms.Converter.ProjectConverter).Assembly.GetManifestResourceStream("NetForms.Converter.winforms-types.txt")!;
        var real = new StreamReader(stream).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
        var shared = typeof(Bitmap).Assembly.GetExportedTypes().Where(t => !t.IsNested && real.Contains(t.FullName!)).ToList();
        var facade = Assembly.Load("System.Drawing.Common");
        var forwarded = facade.GetForwardedTypes().ToHashSet();
        Assert.Empty(shared.Where(t => !forwarded.Contains(t)).Select(t => t.FullName));
    }

    /// <summary>
    /// The same for System.Windows.Forms (decision 123): regenerate src/NetForms.WindowsForms/Forwards.cs with
    /// <c>tools/NetForms.ApiDiff --forwards-winforms</c> when this fails.
    /// </summary>
    [Fact]
    public void TheFacadeForwardsEveryTypeNetFormsSharesWithSystemWindowsForms()
    {
        using var stream = typeof(NetForms.Converter.ProjectConverter).Assembly.GetManifestResourceStream("NetForms.Converter.winforms-types.txt")!;
        var real = new StreamReader(stream).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
        var shared = typeof(Control).Assembly.GetExportedTypes().Where(t => !t.IsNested && real.Contains(t.FullName!)).ToList();
        var facade = Assembly.Load("System.Windows.Forms");
        var forwarded = facade.GetForwardedTypes().ToHashSet();
        Assert.Empty(shared.Where(t => !forwarded.Contains(t)).Select(t => t.FullName));
        // What a .resx names a binary-formatted ImageList stream by.
        Assert.Same(typeof(ImageListStreamer), Type.GetType("System.Windows.Forms.ImageListStreamer, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", throwOnError: true));
    }
}

/// <summary>A localizable form keeps its neutral property values outside the C# file.</summary>
public sealed class LocalizableFormTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "netforms-loc-" + Guid.NewGuid().ToString("N"));

    public LocalizableFormTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private string CreateForm()
    {
        TestPlatform.Install();
        File.WriteAllText(Path.Combine(_dir, "LocForm.cs"), "namespace Loc { public partial class LocForm : Form { public LocForm() { InitializeComponent(); } } }");
        var designer = Path.Combine(_dir, "LocForm.Designer.cs");
        File.WriteAllText(designer, """
            namespace Loc
            {
                partial class LocForm
                {
                    private System.ComponentModel.IContainer components = null;

                    private void InitializeComponent()
                    {
                        System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(LocForm));
                        button1 = new Button();
                        SuspendLayout();
                        //
                        // button1
                        //
                        resources.ApplyResources(button1, "button1");
                        button1.Name = "button1";
                        //
                        // LocForm
                        //
                        resources.ApplyResources(this, "$this");
                        AutoScaleMode = AutoScaleMode.Font;
                        Controls.Add(button1);
                        Name = "LocForm";
                        ResumeLayout(false);
                    }

                    private Button button1;
                }
            }
            """);
        File.WriteAllText(Path.Combine(_dir, "LocForm.resx"), """
            <?xml version="1.0" encoding="utf-8"?>
            <root>
              <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
              <assembly alias="System.Drawing" name="System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a" />
              <metadata name="$this.Localizable" type="System.Boolean, mscorlib"><value>True</value></metadata>
              <data name="button1.Location" type="System.Drawing.Point, System.Drawing"><value>12, 12</value></data>
              <data name="button1.Size" type="System.Drawing.Size, System.Drawing"><value>90, 23</value></data>
              <data xml:space="preserve" name="button1.Text"><value>Сохранить</value><comment>Caption for translators</comment></data>
              <!-- <data name="button1.Text"><value>Example</value></data> -->
              <data name="unrelated" type="External.Type, Other"><value>Unchanged</value></data>
              <data name="$this.ClientSize" type="System.Drawing.Size, System.Drawing"><value>200, 80</value></data>
              <data name="$this.Text" xml:space="preserve"><value>Localized</value></data>
            </root>
            """);

        return designer;
    }

    [Fact]
    public void ALocalizableFormEditsOnlyItsNeutralResourceFile()
    {
        var designer = CreateForm();
        string satellite = Path.Combine(_dir, "LocForm.es.resx");
        const string translation = """<root><data name="button1.Text"><value>Guardar</value></data></root>""";
        File.WriteAllText(satellite, translation);
        using var surface = DesignSurface.Open(designer);
        surface.AutoSave = true;
        var button = (Button)surface.Model.Find("button1")!.Instance;
        Assert.Equal("Сохранить", button.Text);
        Assert.Equal(new Rectangle(12, 12, 90, 23), button.Bounds);
        Assert.Equal("Localized", ((Form)surface.Model.Root.Instance).Text);
        Assert.NotEmpty(surface.Render().Png);

        var before = surface.ResxSource;
        var code = surface.Source;
        const string caption = "  &Открыть <текст> — ёж  ";
        surface.Apply([
            new DesignerOp { Op = "setBounds", Id = "button1", X = 41, Y = 32, W = 120 },
            new DesignerOp { Op = "setProp", Id = "button1", Prop = "Text", Value = caption },
            new DesignerOp { Op = "setProp", Prop = "Text", Value = "Новая форма" },
            new DesignerOp { Op = "setForm", W = 280, H = 110 }
        ]);
        var changed = surface.ResxSource;
        Assert.Equal(code, surface.Source);
        Assert.Equal(code, File.ReadAllText(designer));
        Assert.Equal(translation, File.ReadAllText(satellite));
        Assert.Equal(changed, File.ReadAllText(surface.ResxPath!));
        Assert.Contains("<comment>Caption for translators</comment>", changed);
        Assert.Contains("""<!-- <data name="button1.Text"><value>Example</value></data> -->""", changed);
        Assert.Contains("""<data name="unrelated" type="External.Type, Other"><value>Unchanged</value></data>""", changed);
        Assert.True(surface.Undo());
        Assert.Equal(before, File.ReadAllText(surface.ResxPath!));
        Assert.True(surface.Redo());
        Assert.Equal(changed, File.ReadAllText(surface.ResxPath!));
        using var reopened = DesignSurface.Open(designer);
        Assert.Equal(caption, ((Button)reopened.Resolve("button1")).Text);
        Assert.Equal(new Rectangle(41, 32, 120, 23), ((Button)reopened.Resolve("button1")).Bounds);
        Assert.Equal("Новая форма", ((Form)reopened.Resolve("")).Text);
        Assert.Equal(new Size(280, 110), ((Form)reopened.Resolve("")).ClientSize);
    }

    [Fact]
    public void StructuralEditsPreserveTranslationsAndLocalizeNewControls()
    {
        using var surface = DesignSurface.Open(CreateForm());
        surface.Apply([
            new DesignerOp { Op = "rename", Id = "button1", Value = "saveButton" },
            new DesignerOp { Op = "setProp", Id = "saveButton", Prop = "Enabled", Value = "False" },
            new DesignerOp { Op = "add", Type = "Button", X = 33, Y = 42 },
            new DesignerOp { Op = "setProp", Id = "button1", Prop = "Text", Value = "Вторая" }
        ]);
        Assert.Contains("""resources.ApplyResources(saveButton, "button1");""", surface.Source);
        Assert.Contains("""resources.ApplyResources(button1, "button1_1");""", surface.Source);
        Assert.Contains("""resources.ApplyResources(this, "$this");""", surface.Source);
        Assert.DoesNotContain("Сохранить", surface.Source);
        Assert.DoesNotContain("Вторая", surface.Source);
        Assert.Contains("button1_1.Text", surface.ResxSource);
        Assert.Equal("Вторая", ((Button)surface.Resolve("button1")).Text);
        Assert.Equal(new Point(33, 42), ((Button)surface.Resolve("button1")).Location);
        Assert.Equal("Сохранить", ((Button)surface.Resolve("saveButton")).Text);
        Assert.False((bool)surface.Model.Find("saveButton")!.ShadowProperties["Enabled"]!);
        surface.Apply([new DesignerOp { Op = "setProp", Id = "saveButton", Prop = "Enabled", Value = "True" }]);
        Assert.Empty(surface.Model.Find("saveButton")!.ShadowProperties);
        Assert.Equal("Вторая", ((Button)surface.Resolve("button1")).Text);
    }

    [Fact]
    public void ExternalChangesAndFailedBatchesDoNotLoseResources()
    {
        using var surface = DesignSurface.Open(CreateForm());
        surface.AutoSave = true;
        surface.Apply([new DesignerOp { Op = "setBounds", Id = "button1", X = 21 }]);
        string external = surface.ResxSource!.Replace("Сохранить", "Имя в редакторе XML");
        File.WriteAllText(surface.ResxPath!, external);
        Assert.Throws<DesignerEditException>(() => surface.Apply([
            new DesignerOp { Op = "setBounds", Id = "button1", X = 47 },
            new DesignerOp { Op = "setProp", Id = "button1", Prop = "BadProperty", Value = "1" }
        ]));
        Assert.False(surface.CanUndo);
        Assert.Equal(external, File.ReadAllText(surface.ResxPath!));
        Assert.Equal(21, ((Button)surface.Resolve("button1")).Left);
        Assert.Equal("Имя в редакторе XML", ((Button)surface.Resolve("button1")).Text);
    }

    [Fact]
    public void ListReorderCarriesTranslationsAndGetStringSurvivesACodeEdit()
    {
        var designer = CreateForm();
        File.WriteAllText(designer, File.ReadAllText(designer)
            .Replace("resources", "messages")
            .Replace("private Button button1;", "private Button button1; private ComboBox cities; private ToolTip hint;")
            .Replace("button1 = new Button();", """
                button1 = new Button();
                cities = new ComboBox();
                hint = new ToolTip();
                messages.ApplyResources(cities, "cities");
                cities.Items.AddRange(new object[] { messages.GetString("cities.Items"), messages.GetString("cities.Items1") });
                cities.Text = messages.GetString("prompt");
                hint.SetToolTip(cities, messages.GetString("cities.ToolTip"));
                Controls.Add(cities);
                """));
        var resx = ResxResources.ResxPathOf(designer)!;
        File.WriteAllText(resx, File.ReadAllText(resx).Replace("</root>", """
            <data name="cities.Items"><value>Казань</value></data>
            <data name="cities.Items1"><value>Омск</value></data>
            <data name="prompt"><value>Выберите город</value></data>
            <data name="cities.ToolTip"><value>Города</value></data>
            </root>
            """));
        using var surface = DesignSurface.Open(designer);
        surface.Apply([
            new DesignerOp { Op = "setItems", Id = "cities", Prop = "Items", Values = ["Омск", "Казань", "Орёл"] },
            new DesignerOp { Op = "setProp", Id = "cities", Prop = "Text", Value = "Ваш город" },
            new DesignerOp { Op = "setProp", Id = "button1", Prop = "FlatStyle", Value = "Flat" }
        ]);
        Assert.Contains("""messages.GetString("cities.Items1"), messages.GetString("cities.Items"), messages.GetString("cities.Items2")""", surface.Source.Replace("!", ""));
        Assert.Contains("""cities.Text = messages.GetString("prompt");""", surface.Source);
        Assert.Contains("""hint.SetToolTip(cities, messages.GetString("cities.ToolTip"));""", surface.Source);
        Assert.DoesNotContain("Орёл", surface.Source);
        var cities = (ComboBox)surface.Resolve("cities");
        Assert.Equal(new[] { "Омск", "Казань", "Орёл" }, cities.Items.Cast<string>());
        Assert.Equal("Ваш город", cities.Text);
        Assert.Equal("Города", ((ToolTip)surface.Resolve("hint")).GetToolTip(cities));
        surface.Apply([new DesignerOp { Op = "setItems", Id = "cities", Prop = "Items", Values = ["Омск", "Казань", "Самара"] }]);
        Assert.Contains("Самара", surface.ResxSource);
        Assert.DoesNotContain("Орёл", surface.ResxSource);
    }

    [Fact]
    public void LanguageEditsOnlyOverridesAndUndoTracksTheRightFile()
    {
        string designer = CreateForm();
        string french = Path.Combine(_dir, "LocForm.fr.resx");
        string canadian = Path.Combine(_dir, "LocForm.fr-CA.resx");
        const string translation = """<root><data name="button1.Text"><value>Enregistrer</value></data></root>""";
        File.WriteAllText(french, translation);
        using var surface = DesignSurface.Open(designer);
        surface.AutoSave = true;
        var source = surface.Source;
        var neutral = surface.ResxSource;
        void Select(string name) =>
            surface.Apply([new DesignerOp { Op = "setProp", Prop = "Language", Value = name }]);
        var language = surface.GetProperties("").Single(p => p.Name == "Language");
        Assert.Contains("fr-CA", language.Options!);
        Assert.Throws<DesignerEditException>(() => Select("../other"));
        Select("fr-ca");
        Assert.Equal("fr-CA", surface.Render().Language);
        Assert.False(File.Exists(canadian));
        Assert.False(surface.CanUndo);
        Assert.Equal("Enregistrer", ((Button)surface.Resolve("button1")).Text);
        Assert.Equal("Localized", ((Form)surface.Resolve("")).Text);
        Assert.False(surface.GetProperties("button1").Single(p => p.Name == "Text").Modified);
        Assert.False(surface.GetProperties("button1").Single(p => p.Name == "FlatStyle").ReadOnly);
        Assert.True(surface.GetProperties("button1").Single(p => p.Name == "DialogResult").ReadOnly);
        Assert.Throws<DesignerEditException>(() => surface.Apply([new DesignerOp { Op = "add", Type = "Button" }]));
        Assert.Throws<DesignerEditException>(() => surface.Apply([new DesignerOp { Op = "setProp", Id = "button1", Prop = "DialogResult", Value = "Cancel" }]));
        surface.Apply([
            new DesignerOp { Op = "setProp", Id = "button1", Prop = "Text", Value = "Sauvegarder" },
            new DesignerOp { Op = "setBounds", Id = "button1", X = 16, Y = 32 }
        ]);
        var content = File.ReadAllText(canadian);
        Assert.Contains("Sauvegarder", content);
        Assert.Contains("button1.Location", content);
        Assert.DoesNotContain("button1.Size", content);
        Assert.DoesNotContain("$this.Text", content);
        Assert.True(surface.GetProperties("button1").Single(p => p.Name == "Text").Modified);
        Assert.Equal(source, File.ReadAllText(designer));
        Assert.Equal(neutral, File.ReadAllText(surface.ResxPath!));
        Assert.Equal(translation, File.ReadAllText(french));
        Select("(Default)");
        Assert.Equal("Сохранить", ((Button)surface.Resolve("button1")).Text);
        Assert.True(surface.Undo());
        Assert.Equal("fr-CA", surface.Language);
        Assert.False(File.Exists(canadian));
        Assert.True(surface.Redo());
        Assert.Equal(content, File.ReadAllText(canadian));
        surface.Apply([new DesignerOp { Op = "resetProp", Id = "button1", Prop = "Text" }]);
        Assert.Equal("Enregistrer", ((Button)surface.Resolve("button1")).Text);
        Assert.Equal(16, ((Button)surface.Resolve("button1")).Left);
        Assert.DoesNotContain("button1.Text", File.ReadAllText(canadian));
        File.WriteAllText(french, translation.Replace("Enregistrer", "Confirmer"));
        Assert.True(surface.SyncWithDisk());
        Assert.False(surface.CanUndo);
        Assert.Equal("Confirmer", ((Button)surface.Resolve("button1")).Text);
    }

    [Fact]
    public void LocalizationCanBeEnabledAndUndoneOnARegularForm()
    {
        TestPlatform.Install();
        string original = DesignerCodeReaderTests.Sample("HelloForms/MainForm.Designer.cs");
        string path = Path.Combine(_dir, "MainForm.Designer.cs");
        File.Copy(original, path);
        File.Copy(DesignerCodeReader.CompanionPath(original)!, DesignerCodeReader.CompanionPath(path)!);
        using var surface = DesignSurface.Open(path);
        surface.AutoSave = true;
        var source = surface.Source;
        string? text = ((Button)surface.Resolve("button1")).Text;
        var bounds = ((Button)surface.Resolve("button1")).Bounds;
        Assert.Equal("False", surface.GetProperties("").Single(p => p.Name == "Localizable").Value);
        surface.Apply([new DesignerOp { Op = "setProp", Prop = "Localizable", Value = "True" }]);
        Assert.True(surface.Model.IsLocalizable);
        Assert.True(ResxResources.Parse(surface.ResxSource!, surface.ResxPath!, _ => null).Localizable);
        Assert.Contains("ApplyResources(", surface.Source);
        Assert.Contains("button1.Text", surface.ResxSource);
        Assert.Equal(text, ((Button)surface.Resolve("button1")).Text);
        Assert.Equal(bounds, ((Button)surface.Resolve("button1")).Bounds);
        Assert.True(surface.Undo());
        Assert.Equal(source, File.ReadAllText(path));
        Assert.False(File.Exists(surface.ResxPath));
        Assert.True(surface.Redo());
        Assert.True(File.Exists(surface.ResxPath));
        surface.Apply([new DesignerOp { Op = "setProp", Prop = "Localizable", Value = "False" }]);
        Assert.False(surface.Model.IsLocalizable);
        Assert.False(ResxResources.Parse(surface.ResxSource!, surface.ResxPath!, _ => null).Localizable);
        Assert.DoesNotContain("ApplyResources(", surface.Source);
        Assert.Equal(text, ((Button)surface.Resolve("button1")).Text);
        Assert.Equal(bounds, ((Button)surface.Resolve("button1")).Bounds);
        surface.Apply([new DesignerOp { Op = "setProp", Id = "button1", Prop = "Text", Value = "Дальше" }]);
        surface.Apply([new DesignerOp { Op = "setProp", Prop = "Localizable", Value = "True" }]);
        Assert.Equal("Дальше", ((Button)surface.Resolve("button1")).Text);
    }

    [Fact]
    public void EmptyResourceDocumentAcceptsTheFirstTranslation()
    {
        var path = CreateForm();
        string satellite = Path.Combine(_dir, "LocForm.ru.resx");
        File.WriteAllText(satellite, "<!-- translator -->\n<root xml:space=\"preserve\" />");
        using var surface = DesignSurface.Open(path);
        surface.AutoSave = true;
        surface.Apply([new DesignerOp { Op = "setProp", Prop = "Language", Value = "ru" }]);
        surface.Apply([new DesignerOp { Op = "setProp", Prop = "Text", Value = "Документ" }]);
        Assert.Equal("Документ", ((Form)surface.Resolve("")).Text);
        Assert.StartsWith("<!-- translator -->\n<root xml:space=\"preserve\"", File.ReadAllText(satellite));
        Assert.True(surface.Undo());
        Assert.Equal("<!-- translator -->\n<root xml:space=\"preserve\" />", File.ReadAllText(satellite));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LocalizedPositionsUseTheOriginalDesignGridEvenAfterAStructuralEdit(bool sizeInResources)
    {
        var path = CreateForm();
        var resource = Path.Combine(_dir, "LocForm.resx");
        if (sizeInResources)
            File.WriteAllText(resource, File.ReadAllText(resource).Replace("</root>",
                """<data name="$this.AutoScaleDimensions" type="System.Drawing.SizeF, System.Drawing"><value>6, 13</value></data></root>"""));
        else
            File.WriteAllText(path, File.ReadAllText(path).Replace("AutoScaleMode =",
                "AutoScaleDimensions = new SizeF(6F, 13F); AutoScaleMode ="));
        using var surface = DesignSurface.Open(path);
        surface.AutoSave = true;
        var updated = new Rectangle(70, 45, 140, 30);
        Assert.Equal(new Point(14, 14), ((Button)surface.Resolve("button1")).Location);
        surface.Apply([new DesignerOp { Op = "setBounds", Id = "button1", X = 70, Y = 45, W = 140, H = 30 }]);
        Assert.Equal(updated, ((Button)surface.Resolve("button1")).Bounds);
        Assert.Contains("<value>60, 39</value>", surface.ResxSource);
        surface.Apply([new DesignerOp { Op = "add", Type = "System.Windows.Forms.Button", Parent = "", X = 35, Y = 15, W = 70, H = 30 }]);
        Assert.Equal(updated, ((Button)surface.Resolve("button1")).Bounds);
        Assert.Equal(new Rectangle(35, 15, 70, 30), ((Button)surface.Resolve("button2")).Bounds);
        surface.Apply([new DesignerOp { Op = "setProp", Prop = "Language", Value = "ru" }]);
        surface.Apply([new DesignerOp { Op = "setBounds", Id = "button1", X = 56, Y = 30 }]);
        Assert.Equal(new Point(56, 30), ((Button)surface.Resolve("button1")).Location);
        Assert.Contains("<value>48, 26</value>", File.ReadAllText(Path.Combine(_dir, "LocForm.ru.resx")));
        surface.Apply([new DesignerOp { Op = "resetProp", Prop = "Language" }]);
        Assert.Equal(updated, ((Button)surface.Resolve("button1")).Bounds);
    }

    [Fact]
    public void ReturningToLocalizationDoesNotResurrectClearedProperties()
    {
        var path = CreateForm();
        using var surface = DesignSurface.Open(path);
        surface.Apply([new DesignerOp { Op = "setProp", Prop = "Localizable", Value = "False" }]);
        surface.Apply([new DesignerOp { Op = "setProp", Id = "button1", Prop = "Text", Value = "" }]);
        Assert.Equal("", ((Button)surface.Resolve("button1")).Text);
        surface.Apply([new DesignerOp { Op = "setProp", Prop = "Localizable", Value = "True" }]);
        Assert.Equal("", ((Button)surface.Resolve("button1")).Text);
        Assert.Contains("External.Type, Other", surface.ResxSource);
    }

    [Fact]
    public void ResourcesApplySizeBeforeTheSplitterPositionRegardlessOfFileOrder()
    {
        TestPlatform.Install();
        const string data = """
            <root>
                <data name="split.SplitterDistance" type="System.Int32, mscorlib"><value>180</value></data>
                <data name="split.Size" type="System.Drawing.Size, System.Drawing"><value>546, 282</value></data>
            </root>
            """;
        var resources = ResxResources.Parse(data, "Form.resx", type => type == "System.Drawing.Size" ? typeof(Size) : null);
        using var split = new SplitContainer();
        resources.ApplyResources(split, "split");
        Assert.Equal(546, split.Width);
        Assert.Equal(180, split.SplitterDistance);
        Assert.Equal(362, split.Panel2.Width);
    }

    [Fact]
    public void LocalizedControlsKeepTheirLayoutAndSelection()
    {
        TestPlatform.Install();
        foreach (var sample in new[] { "Gallery/GalleryForm", "MdiDemo/DocumentForm", "Portable/Shared/MainForm" })
        {
            string original = DesignerCodeReaderTests.Sample(sample + ".Designer.cs");
            string target = Path.Combine(_dir, Path.GetFileName(original));
            File.Copy(original, target);
            File.Copy(DesignerCodeReader.CompanionPath(original)!, DesignerCodeReader.CompanionPath(target)!);
            if (File.Exists(ResxResources.ResxPathOf(original))) File.Copy(ResxResources.ResxPathOf(original)!, ResxResources.ResxPathOf(target)!);
            using var surface = DesignSurface.Open(target);
            var before = surface.Render();
            surface.Apply([new DesignerOp { Op = "setProp", Prop = "Localizable", Value = "True" }]);
            Assert.Equal(before.Png, surface.Render().Png);
            if (surface.Model.Find("choices")?.Instance is not ComboBox choices) continue;
            Assert.Equal(0, choices.SelectedIndex);
            Assert.Contains("choices.SelectedIndex = 0;", surface.Source);
            surface.Apply([new DesignerOp { Op = "setProp", Prop = "Language", Value = "en" }]);
            surface.Apply([new DesignerOp { Op = "setItems", Id = "choices", Prop = "Items", Values = ["Moscow", "Kazan", "Novosibirsk"] }]);
            Assert.Equal("Moscow", ((ComboBox)surface.Resolve("choices")).Text);
            Assert.Contains("Москва", surface.ResxSource);
            Assert.Contains("Moscow", surface.CurrentResourceSource);
        }
    }

    [Fact]
    public void ResourceTextRoundTripsXmlEntitiesAndWindowsLineBreaks()
    {
        var xml = """<root><data name='a.Text'><value><![CDATA[</data>]]></value></data><data name="other"><value>2</value></data></root>""";
        const string value = "строка 1\r\n<>&\nстрока 2";
        xml = ResxWriter.Update(xml, new Dictionary<string, object> { ["a.Text"] = value, ["b.Text"] = value }, ["other"])!;
        var data = ResxResources.Parse(xml, "Example.resx", _ => null);
        Assert.Equal(value, data.GetString("a.Text"));
        Assert.Equal(value, data.GetString("b.Text"));
        Assert.Null(data.GetString("other"));
    }
}
