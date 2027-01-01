using System.CodeDom.Compiler;
using System.Collections.Specialized;
using System.Reflection;
using System.Resources.Tools;
using Microsoft.CSharp;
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


public sealed class DesignLoaderTests
{
    private static IDesignerHost Host(DesignSurface surface) => (IDesignerHost)surface.GetService(typeof(IDesignerHost))!;

    [Fact]
    public void WaitsForDependenciesAndCoalescesReloadRequestsUntilIdle()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface();
        var loader = new DeferredLoader();
        var host = Host(surface);
        var events = new List<string>();
        surface.Loaded += (_, e) => events.Add("loaded " + e.HasSucceeded);
        host.LoadComplete += (_, _) => events.Add("complete");
        surface.BeginLoad(loader);
        Assert.True(loader.Loading);
        Assert.True(host.Loading);
        Assert.False(surface.IsLoaded);
        var service = Assert.IsAssignableFrom<IDesignerLoaderService>(surface.GetService(typeof(IDesignerLoaderService)));
        service.DependentLoadComplete(true, null);
        Assert.Equal(["loaded True", "complete"], events);
        Assert.False(loader.Loading);
        Assert.False(loader.Dirty);
        Assert.Equal("Demo.Window", host.RootComponentClassName);
        var button = (Button)host.CreateComponent(typeof(Button), "submit");
        Assert.True(loader.Dirty);
        surface.Flush();
        surface.Flush();
        Assert.Equal(1, loader.Flushes);
        Assert.False(loader.Dirty);
        TypeDescriptor.GetProperties(button)["Text"]!.SetValue(button, "Test");
        Assert.True(loader.Dirty);
        Assert.True(service.Reload());
        Assert.False(service.Reload());
        Assert.True(loader.Pending);
        Assert.False(button.IsDisposed);
        Application.RaiseIdle(EventArgs.Empty);
        Assert.True(button.IsDisposed);
        Assert.Equal(2, loader.Flushes);
        Assert.Equal(2, loader.Loads);
        Assert.False(loader.Pending);
        Assert.True(surface.IsLoaded);
        Assert.Equal(["loaded True", "complete", "loaded True", "complete"], events);
        loader.Invalidate();
        Application.RaiseIdle(EventArgs.Empty);
        Assert.Equal(2, loader.Loads);
    }

    [Fact]
    public void LoadAndFlushFailuresKeepDiagnosticAndAllowRetry()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface();
        var loader = new DeferredLoader();
        surface.BeginLoad(loader);
        ((IDesignerLoaderService)loader).DependentLoadComplete(false, new[] { "Failed dependency" });
        Assert.False(surface.IsLoaded);
        Assert.Equal("Failed dependency", Assert.Single(surface.LoadErrors));
        Assert.Empty(surface.ComponentContainer.Components);
        Assert.True(((IDesignerLoaderService)loader).Reload());
        Application.RaiseIdle(EventArgs.Empty);
        Assert.True(surface.IsLoaded);
        Host(surface).CreateComponent(typeof(Button));
        loader.FailFlush = true;
        Assert.Throws<InvalidOperationException>(surface.Flush);
        Assert.True(loader.Dirty);
        loader.FailFlush = false;
        surface.Flush();
        Assert.False(loader.Dirty);
    }

    private sealed class DeferredLoader : BasicDesignerLoader
    {
        public int Loads { get; private set; }
        public int Flushes { get; private set; }
        public bool Dirty => Modified;
        public bool Pending => ReloadPending;
        public bool FailFlush { get; set; }
        public void Invalidate() => Reload(ReloadOptions.Default);
        protected override bool IsReloadNeeded() => false;
        protected override void PerformLoad(IDesignerSerializationManager serializationManager)
        {
            Assert.True(Loading);
            Assert.Same(serializationManager, GetService(typeof(IDesignerSerializationManager)));
            SetBaseComponentClassName("Demo.Window");
            LoaderHost.CreateComponent(typeof(Form), "Window");
            if (++Loads == 1) ((IDesignerLoaderService)this).AddLoadDependency();
        }
        protected override void PerformFlush(IDesignerSerializationManager serializationManager)
        {
            if (FailFlush) serializationManager.ReportError("Nothing written");
            else Flushes++;
        }
    }

    [Fact]
    public void CodeDomLoaderKeepsUserCodeAndPastesWithUniqueNames()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface();
        using var provider = new CSharpCodeProvider();
        var loader = new SourceLoader(provider);
        surface.BeginLoad(loader);
        Assert.Empty(surface.LoadErrors);
        var host = Host(surface);
        var form = Assert.IsType<Form>(host.RootComponent);
        Assert.Equal("Sample.Example", host.RootComponentClassName);
        Assert.Equal("Start", form.Text);
        var names = (INameCreationService)loader;
        Assert.True(names.IsValidName("_ok"));
        Assert.False(names.IsValidName("class"));
        Assert.False(names.IsValidName("OnSubmit"));
        Assert.Throws<ArgumentException>(() => names.ValidateName("not valid"));
        var button = (Button)host.CreateComponent(typeof(Button));
        button.Text = "OK";
        form.Controls.Add(button);
        Assert.Equal("button1", button.Name);
        var service = (IDesignerSerializationService)loader;
        var data = service.Serialize(new[] { button });
        var copy = Assert.IsType<Button>(Assert.Single(service.Deserialize(data)));
        Assert.Equal("button2", copy.Site!.Name);
        Assert.Equal("button2", copy.Name);
        Assert.Equal(button.Text, copy.Text);
        form.Controls.Add(copy);
        form.Site!.Name = "Dialog";
        Assert.Equal("Sample.Dialog", host.RootComponentClassName);
        loader.Fail = true;
        Assert.Throws<IOException>(surface.Flush);
        Assert.Equal(3, loader.Root.Members.Count);
        loader.Fail = false;
        surface.Flush();
        Assert.Contains(loader.UserMethod, loader.Root.Members.Cast<CodeTypeMember>());
        Assert.Contains(loader.UserField, loader.Root.Members.Cast<CodeTypeMember>());
        Assert.Single(loader.Root.Members.OfType<CodeConstructor>());
        Assert.Equal("Dialog", loader.Root.Name);
        Assert.True(((IDesignerLoaderService)loader).Reload());
        Application.RaiseIdle(EventArgs.Empty);
        Assert.Empty(surface.LoadErrors);
        var reopened = Assert.IsType<Form>(host.RootComponent);
        Assert.NotSame(form, reopened);
        Assert.Equal("OK", reopened.Controls["button2"]!.Text);
        var other = reopened.Controls["button1"]!;
        host.DestroyComponent(other);
        surface.Flush();
        Assert.DoesNotContain(loader.Root.Members.OfType<CodeMemberField>(), field => field.Name == "button1");
        Assert.Single(loader.Root.Members.OfType<CodeConstructor>());
    }

    private sealed class SourceLoader(CSharpCodeProvider provider) : CodeDomDesignerLoader
    {
        public bool Fail { get; set; }
        public CodeMemberMethod UserMethod { get; } = new() { Name = "OnSubmit" };
        public CodeMemberField UserField { get; } = new(typeof(int), "count");
        public CodeTypeDeclaration Root { get; } = new("Example");
        private CodeCompileUnit? _unit;
        protected override CodeDomProvider CodeDomProvider => provider;
        protected override ITypeResolutionService TypeResolutionService { get; } = new Types();

        protected override CodeCompileUnit Parse()
        {
            if (_unit != null) return _unit;
            var unit = new CodeCompileUnit();
            var space = new CodeNamespace("Sample");
            unit.Namespaces.Add(space);
            Root.BaseTypes.Add(typeof(Form));
            space.Types.Add(Root);
            var initialize = new CodeMemberMethod { Name = "InitializeComponent" };
            initialize.Statements.Add(new CodeAssignStatement(
                new CodePropertyReferenceExpression(new CodeThisReferenceExpression(), "Text"), new CodePrimitiveExpression("Start")));
            Root.Members.Add(initialize);
            Root.Members.Add(UserMethod);
            Root.Members.Add(UserField);
            return unit;
        }

        protected override void Write(CodeCompileUnit unit)
        {
            if (Fail) throw new IOException("Could not save.");
            _unit = unit;
        }

        private sealed class Types : ITypeResolutionService
        {
            public Assembly? GetAssembly(AssemblyName name) => GetAssembly(name, false);
            public Assembly? GetAssembly(AssemblyName name, bool throwOnError) =>
                AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name.Name);
            public string? GetPathOfAssembly(AssemblyName name) => GetAssembly(name)?.Location;
            public Type? GetType(string name) => GetType(name, false, false);
            public Type? GetType(string name, bool throwOnError) => GetType(name, throwOnError, false);
            public Type? GetType(string name, bool throwOnError, bool ignoreCase) =>
                AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name.Split(',')[0], false, ignoreCase)).FirstOrDefault(t => t != null);
            public void ReferenceAssembly(AssemblyName name) { }
        }
    }

    [Fact]
    public void ResourceNamesAreValidIdentifiersAndConflictsDoNotGenerateDuplicateProperties()
    {
        using var provider = new CSharpCodeProvider();
        Assert.Equal("one_two", StronglyTypedResourceBuilder.VerifyResourceName("one.two", provider));
        Assert.Equal("_class", StronglyTypedResourceBuilder.VerifyResourceName("class", provider));
        Assert.Equal("_2_tests", StronglyTypedResourceBuilder.VerifyResourceName("2 tests", provider));
        Assert.Null(StronglyTypedResourceBuilder.VerifyResourceName("a$b", provider));
        var entries = new OrderedDictionary
        {
            ["a b"] = 1, ["a-b"] = 2, ["Culture"] = "", ["ResourceManager"] = 5,
            ["Пример"] = "тест", ["class"] = true, ["logo"] = new byte[] { 1, 2 }, ["$this.Text"] = "", [">>ok.Type"] = ""
        };
        var unit = StronglyTypedResourceBuilder.Create(entries, "User Strings", "Project.Code", "Resources", provider, false, out var errors);
        Assert.Equal(["a b", "a-b", "Culture", "ResourceManager"], errors);
        var type = unit.Namespaces[0].Types[0];
        Assert.Equal("User_Strings", type.Name);
        var properties = type.Members.OfType<CodeMemberProperty>().ToDictionary(p => p.Name);
        Assert.Equal(5, properties.Count);
        Assert.Equal(typeof(bool).FullName, properties["_class"].Type.BaseType);
        Assert.Equal(typeof(string).FullName, properties["Пример"].Type.BaseType);
        Assert.Equal(1, properties["logo"].Type.ArrayRank);
        var buffer = new StringWriter();
        provider.GenerateCodeFromCompileUnit(unit, buffer, new CodeGeneratorOptions());
        var code = buffer.ToString();
        Assert.Contains("Resources.User Strings", code);
        Assert.Contains("GetObject(\"class\"", code);
        Assert.DoesNotContain(">>ok", code);
    }

    [Fact]
    public void ResourceBuilderReadsTypesWithoutOpeningFileReferences()
    {
        string file = Path.GetTempFileName();
        try
        {
            using (var writer = new ResXResourceWriter(file))
            {
                writer.AddResource("title", "Окно");
                writer.AddResource("missing file", new ResXFileRef("does-not-exist.txt", typeof(string).AssemblyQualifiedName!));
                writer.AddResource("Count", 5);
            }
            using var provider = new CSharpCodeProvider();
            var unit = StronglyTypedResourceBuilder.Create(file, "Example", "App", provider, true, out var errors);
            Assert.Empty(errors);
            var properties = unit.Namespaces[0].Types[0].Members.OfType<CodeMemberProperty>().ToDictionary(p => p.Name);
            Assert.Equal(typeof(string).FullName, properties["missing_file"].Type.BaseType);
            Assert.Equal(typeof(int).FullName, properties["Count"].Type.BaseType);
        }
        finally { File.Delete(file); }
    }
}
