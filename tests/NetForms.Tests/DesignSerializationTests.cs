using System.CodeDom;
using System.Globalization;
using System.Resources;
using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using System.Windows.Forms.Design.Behavior;
using Xunit;

namespace NetForms.Tests;


public sealed class DesignSerializationTests
{
    private static IDesignerHost Host(DesignSurface surface) => (IDesignerHost)surface.GetService(typeof(IDesignerHost))!;

    [Fact]
    public void SerializationSessionsScopeNamesObjectsErrorsAndProviders()
    {
        using var container = new Container();
        var manager = new DesignerSerializationManager { Container = container };
        IDesignerSerializationManager s = manager;
        Assert.Throws<InvalidOperationException>(() => s.Context);
        var events = new List<string>();
        manager.SessionCreated += (_, _) => events.Add("open");
        manager.SessionDisposed += (_, _) => events.Add("close");
        using (manager.CreateSession())
        {
            s.SerializationComplete += (_, _) => events.Add("complete");
            Assert.Throws<InvalidOperationException>(() => manager.CreateSession());
            Assert.Throws<InvalidOperationException>(() => manager.PreserveNames = false);
            var component = s.CreateInstance(typeof(Component), null, "timer", true);
            Assert.Same(component, container.Components["timer"]);
            Assert.Equal("timer", s.GetName(component));
            var item = new object();
            s.SetName(item, "object1");
            Assert.Same(item, s.GetInstance("object1"));
            Assert.Throws<ArgumentException>(() => s.SetName(new object(), "object1"));
            s.ResolveName += (_, e) => { if (e.Name == "forward") e.Value = item; };
            Assert.Same(item, s.GetInstance("forward"));
            s.ReportError("details");
            Assert.Single(manager.Errors);
            var root = new RootContext(new CodeThisReferenceExpression(), component);
            s.Context.Push(root);
            Assert.Same(root, s.Context[typeof(RootContext)]);
            Assert.Same(root, s.Context.Pop());
            var serializer = s.GetSerializer(typeof(ImageList), typeof(CodeDomSerializer));
            Assert.IsType<ImageListCodeDomSerializer>(serializer);
            Assert.Same(serializer, s.GetSerializer(typeof(ImageList), typeof(CodeDomSerializer)));
        }
        Assert.Equal(["open", "close", "complete"], events);
        manager.RecycleInstances = true;
        using (manager.CreateSession())
        {
            Assert.Null(s.GetInstance("forward"));
            Assert.Null(s.GetInstance("object1"));
            Assert.Empty(manager.Errors);
            Assert.Same(container.Components["timer"], s.CreateInstance(typeof(Component), null, "timer", true));
        }
    }

    [Fact]
    public void FormAndComponentReferencesEventsAndImagesSurviveCodeDomRoundTrip()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Host(surface);
        var root = (Form)host.RootComponent!;
        root.Site!.Name = "TestForm";
        root.ClientSize = new Size(420, 230);
        root.Text = "Диалог";
        var action = (Button)host.CreateComponent(typeof(Button), "submit");
        var panel = (Panel)host.CreateComponent(typeof(Panel), "panel");
        var check = (CheckBox)host.CreateComponent(typeof(CheckBox), "remember");
        var images = (ImageList)host.CreateComponent(typeof(ImageList), "icons");
        using var bitmap = new Bitmap(16, 16);
        bitmap.SetPixel(7, 9, Color.Red);
        images.Images.Add("red", bitmap);
        action.ImageList = images;
        action.ImageKey = "red";
        action.Text = "Применить";
        action.Location = new Point(32, 24);
        check.Checked = true;
        panel.Controls.Add(check);
        root.Controls.AddRange(action, panel);
        root.AcceptButton = action;
        IEventBindingService binding = new Bindings(surface);
        host.AddService(typeof(IEventBindingService), binding);
        var click = binding.GetEventProperty(TypeDescriptor.GetEvents(action)["Click"]!);
        click.SetValue(action, "Submit_Click");
        var resources = new Resources();
        host.AddService(typeof(IResourceService), resources);
        var manager = new DesignerSerializationManager(surface);
        var serializer = new TypeCodeDomSerializer();
        CodeTypeDeclaration declaration;
        using (manager.CreateSession())
        {
            declaration = serializer.Serialize(manager, root, host.Container.Components);
            Assert.Empty(manager.Errors);
        }
        Assert.Equal("TestForm", declaration.Name);
        Assert.Equal(4, declaration.Members.OfType<CodeMemberField>().Count());
        Assert.IsType<ImageListStreamer>(resources.Values[""]["icons.ImageStream"]);
        using var target = new DesignSurface();
        Host(target).AddService(typeof(IResourceService), resources);
        Host(target).AddService(typeof(IEventBindingService), new Bindings(target));
        manager = new DesignerSerializationManager(target);
        using var session = manager.CreateSession();
        var form = Assert.IsType<Form>(serializer.Deserialize(manager, declaration));
        Assert.Empty(manager.Errors);
        Assert.Equal(root.ClientSize, form.ClientSize);
        Assert.Equal("Диалог", form.Text);
        var copy = Assert.IsType<Button>(form.Controls["submit"]);
        Assert.Same(copy, form.AcceptButton);
        Assert.Equal(action.Location, copy.Location);
        Assert.Equal(action.Text, copy.Text);
        Assert.Equal("Submit_Click", click.GetValue(copy));
        Assert.True(Assert.IsType<CheckBox>(form.Controls["panel"]!.Controls["remember"]).Checked);
        Assert.NotSame(images, copy.ImageList);
        Assert.Equal("red", copy.ImageKey);
        Assert.Equal("red", Assert.Single(copy.ImageList!.Images.Keys.Cast<string>()));
        Assert.Equal(Color.Red.ToArgb(), ((Bitmap)copy.ImageList.Images[0]).GetPixel(7, 9).ToArgb());
    }

    [Theory]
    [InlineData(CodeDomLocalizationModel.None)]
    [InlineData(CodeDomLocalizationModel.PropertyAssignment)]
    [InlineData(CodeDomLocalizationModel.PropertyReflection)]
    public void ResourceModelsReapplyLocalizedValuesAndNeutralFallback(CodeDomLocalizationModel model)
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Host(surface);
        var root = (Form)host.RootComponent!;
        root.Site!.Name = "Dialog";
        root.Text = "About";
        var b = (Button)host.CreateComponent(typeof(Button), "submit");
        b.Text = "Save";
        b.Location = new Point(32, 15);
        root.Controls.Add(b);
        var resources = new Resources();
        host.AddService(typeof(IResourceService), resources);
        var m = new DesignerSerializationManager(surface);
        using var localization = new CodeDomLocalizationProvider(surface, model);
        ((IDesignerSerializationManager)m).AddSerializationProvider(localization);
        var properties = TypeDescriptor.GetProperties(root);
        Assert.Null(TypeDescriptor.GetProperties(b)["Localizable"]);
        properties["Language"]!.SetValue(root, CultureInfo.GetCultureInfo("ru"));
        Assert.Equal(true, properties["Localizable"]!.GetValue(root));
        properties["Localizable"]!.SetValue(root, false);
        Assert.Equal(CultureInfo.InvariantCulture, properties["Language"]!.GetValue(root));
        properties["Localizable"]!.SetValue(root, true);
        CodeTypeDeclaration type;
        var serializer = new TypeCodeDomSerializer();
        using (m.CreateSession())
        {
            type = serializer.Serialize(m, root, host.Container.Components);
            Assert.Empty(m.Errors);
        }
        var values = resources.Values[""];
        Assert.Equal("$this", values[">>submit.Parent"]);
        Assert.True((bool)values["$this.Localizable"]!);
        Assert.Equal(model != CodeDomLocalizationModel.None, values.ContainsKey("submit.Text"));
        var method = type.Members.OfType<CodeMemberMethod>().Single(x => x.Name == "InitializeComponent");
        Assert.Equal(model == CodeDomLocalizationModel.PropertyReflection ? 2 : 0,
            method.Statements.OfType<CodeExpressionStatement>().Count(s => s.Expression is CodeMethodInvokeExpression { Method.MethodName: "ApplyResources" }));
        resources.Values["ru"] = new() { ["submit.Text"] = "Сохранить" };
        using var target = new DesignSurface(typeof(Form));
        var next = Host(target);
        next.AddService(typeof(IResourceService), resources);
        using var language = new CodeDomLocalizationProvider(target, model);
        TypeDescriptor.GetProperties(next.RootComponent!)["Language"]!.SetValue(next.RootComponent, CultureInfo.GetCultureInfo("ru-RU"));
        using var prior = next.RootComponent!;
        next.Container.Remove(prior);
        m = new DesignerSerializationManager(target);
        using var session = m.CreateSession();
        var result = Assert.IsType<Form>(serializer.Deserialize(m, type));
        Assert.Empty(m.Errors);
        Assert.Equal("About", result.Text);
        Assert.Equal(b.Location, result.Controls["submit"]!.Location);
        Assert.Equal(model == CodeDomLocalizationModel.None ? "Save" : "Сохранить", result.Controls["submit"]!.Text);
    }

    [Fact]
    public void InvalidMembersAreReportedWithOriginalLineAndDoNotPreventOtherAssignments()
    {
        using var manager = new Container();
        var m = new DesignerSerializationManager { Container = manager };
        using var session = m.CreateSession();
        var button = new Button();
        ((IDesignerSerializationManager)m).SetName(button, "button");
        var variable = new CodeVariableReferenceExpression("button");
        var statements = new CodeStatementCollection
        {
            new CodeAssignStatement(new CodePropertyReferenceExpression(variable, "Missing"), new CodePrimitiveExpression(42))
                { LinePragma = new CodeLinePragma("Sample.Designer.cs", 36) },
            new CodeAssignStatement(new CodePropertyReferenceExpression(variable, "Text"), new CodePrimitiveExpression("after"))
        };
        new CodeDomSerializer().Deserialize(m, statements);
        Assert.Equal("after", button.Text);
        Assert.Equal(36, Assert.IsType<CodeDomSerializerException>(Assert.Single(m.Errors)).LinePragma?.LineNumber);
        button.Dispose();
    }

    private sealed class Bindings(IServiceProvider provider) : EventBindingService(provider)
    {
        protected override string CreateUniqueMethodName(IComponent component, EventDescriptor e) => e.Name;
        protected override ICollection GetCompatibleMethods(EventDescriptor e) => Array.Empty<string>();
        protected override bool ShowCode() => true;
        protected override bool ShowCode(int lineNumber) => true;
        protected override bool ShowCode(IComponent component, EventDescriptor e, string methodName) => true;
    }

    private sealed class Resources : IResourceService
    {
        public readonly Dictionary<string, Dictionary<string, object?>> Values = new();
        public IResourceReader? GetResourceReader(CultureInfo info) => Values.TryGetValue(info.Name, out var set) ? new Reader(set) : null;
        public IResourceWriter GetResourceWriter(CultureInfo info)
        {
            if (!Values.TryGetValue(info.Name, out var set)) Values[info.Name] = set = new();
            return new Writer(set);
        }

        private sealed class Reader(IDictionary values) : IResourceReader
        {
            public void Close() { }
            public void Dispose() { }
            public IDictionaryEnumerator GetEnumerator() => values.GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private sealed class Writer(Dictionary<string, object?> values) : IResourceWriter
        {
            public void Close() { }
            public void Dispose() { }
            public void Generate() { }
            public void AddResource(string key, object? value) => values.Add(key, value);
            public void AddResource(string key, byte[]? value) => values.Add(key, value);
            public void AddResource(string key, string? value) => values.Add(key, value);
        }
    }
}
