using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using System.Windows.Forms.Design.Behavior;
using Xunit;

namespace NetForms.Tests;

public sealed class DesignCommandTests
{
    private static T Get<T>(IServiceProvider provider) => Assert.IsAssignableFrom<T>(provider.GetService(typeof(T)));

    private sealed class BindingService(IServiceProvider provider) : EventBindingService(provider)
    {
        public readonly List<string> Calls = new();
        protected override string CreateUniqueMethodName(IComponent component, EventDescriptor e) => component.Site!.Name + "_" + e.Name;
        protected override ICollection GetCompatibleMethods(EventDescriptor e) => new[] { "Compatible" };
        protected override bool ShowCode() => true;
        protected override bool ShowCode(int lineNumber) => true;
        protected override bool ShowCode(IComponent component, EventDescriptor e, string methodName)
        {
            Calls.Add("show " + methodName);
            return true;
        }
        protected override void UseMethod(IComponent component, EventDescriptor e, string methodName) => Calls.Add("use " + methodName);
        protected override void FreeMethod(IComponent component, EventDescriptor e, string methodName) => Calls.Add("free " + methodName);
        protected override void ValidateMethodName(string methodName)
        {
            if (methodName.Contains(' ')) throw new ArgumentException("Invalid method.");
        }
    }

    [Fact]
    public void EventBindingsOnTwoControlsDoNotOverwriteEachOther()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Get<IDesignerHost>(surface);
        var service = new BindingService(surface);
        IEventBindingService binding = service;
        host.AddService(typeof(IEventBindingService), binding);
        var a = host.CreateComponent(typeof(Button), "submit");
        var b = host.CreateComponent(typeof(Button), "other");
        var click = TypeDescriptor.GetEvents(a)["Click"]!;
        var property = binding.GetEventProperty(click);
        Assert.Same(click, binding.GetEvent(property));
        Assert.False(binding.ShowCode(a, click));
        Get<ISelectionService>(surface).SetSelectedComponents(new[] { a });
        host.GetDesigner(a)!.DoDefaultAction();
        Assert.Equal("submit_Click", property.GetValue(a));
        Assert.Null(property.GetValue(b));
        property.SetValue(a, "Send");
        property.SetValue(a, "Send");
        Assert.Throws<ArgumentException>(() => property.SetValue(a, "Bad name"));
        Assert.Equal("Send", binding.GetEventProperties(TypeDescriptor.GetEvents(a))["Click"]!.GetValue(a));
        Assert.Equal("Compatible", Assert.Single(property.Converter.GetStandardValues()!.Cast<string>()));
        property.ResetValue(a);
        Assert.False(property.ShouldSerializeValue(a));
        Assert.Equal(["use submit_Click", "show submit_Click", "use Send", "free submit_Click", "free Send"], service.Calls);
    }

    [Fact]
    public void VerbSlotsAndContextCommandsFollowSelection()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Get<IDesignerHost>(surface);
        using var menu = new MenuCommandService(surface);
        var calls = new List<string>();
        var cut = new MenuCommand((_, _) => calls.Add("cut"), StandardCommands.Cut);
        menu.AddCommand(cut);
        Assert.Throws<ArgumentException>(() => menu.AddCommand(new MenuCommand(null, StandardCommands.Cut)));
        Assert.True(menu.GlobalInvoke(StandardCommands.Cut));
        menu.RemoveCommand(cut);
        Assert.False(menu.GlobalInvoke(StandardCommands.Cut));
        menu.AddVerb(new DesignerVerb("One", (_, _) => calls.Add("one")));
        menu.AddVerb(new DesignerVerb("Two", (_, _) => calls.Add("two")));
        var first = StandardCommands.VerbFirst;
        Assert.True(menu.GlobalInvoke(new CommandID(first.Guid, first.ID + 1)));
        var label = host.CreateComponent(typeof(Label));
        host.GetDesigner(label)!.Verbs!.Add(new DesignerVerb("Label", (_, _) => calls.Add("label")));
        Get<ISelectionService>(surface).SetSelectedComponents(new[] { label });
        Assert.Single(menu.Verbs);
        Assert.True(menu.GlobalInvoke(first));
        Assert.Equal(["cut", "two", "label"], calls);
        var handlers = new EventHandlerService((Control)surface.View);
        handlers.PushHandler(host.RootComponent);
        handlers.PushHandler(label);
        Assert.Same(label, handlers.GetHandler(typeof(Control)));
        handlers.PopHandler(host.RootComponent);
        Assert.Null(handlers.GetHandler(typeof(Control)));
    }

    [Fact]
    public void NonVisualComponentsExposeAnEditableLocationAndDisappearOnRemoval()
    {
        TestPlatform.Install();
        using var surface = new DesignSurface(typeof(Form));
        var host = Get<IDesignerHost>(surface);
        var frame = (Control)surface.View;
        int originalHeight = frame.Height;
        var a = host.CreateComponent(typeof(System.Windows.Forms.Timer), "timer1");
        var b = host.CreateComponent(typeof(System.Windows.Forms.Timer), "timer2");
        var tray = Get<ComponentTray>(surface);
        Assert.Equal(2, tray.ComponentCount);
        Assert.True(frame.Height > originalHeight);
        Assert.Same(b, tray.GetNextComponent(a, true));
        Assert.True(tray.IsTrayComponent(a));
        TypeDescriptor.GetProperties(a)["TrayLocation"]!.SetValue(a, new Point(45, 28));
        Assert.Equal(new Point(45, 28), tray.GetTrayLocation(a));
        using var image = new Bitmap(frame.Width, frame.Height);
        frame.DrawToBitmap(image, frame.ClientRectangle);
        host.DestroyComponent(a);
        Assert.Equal(1, tray.ComponentCount);
        Assert.False(tray.IsTrayComponent(a));
        host.DestroyComponent(b);
        Assert.Equal(0, tray.ComponentCount);
        Assert.Equal(originalHeight, frame.Height);

        using var document = new DesignSurface(typeof(Component));
        var nonVisual = Assert.IsType<ComponentTray>(document.View);
        nonVisual.CreateComponentFromTool(new ToolboxItem(typeof(System.Windows.Forms.Timer)));
        Assert.Equal(1, nonVisual.ComponentCount);
    }

    private sealed class CodeMask(string mask, string sample, Type? type) : MaskDescriptor
    {
        public override string Name => "Code";
        public override string Mask => mask;
        public override string Sample => sample;
        public override Type? ValidatingType => type;
    }

    [Fact]
    public void MaskValidationUsesCultureAndTheDeclaredType()
    {
        Assert.True(MaskDescriptor.IsValidMaskDescriptor(new CodeMask("000", "123", typeof(int))));
        Assert.True(MaskDescriptor.IsValidMaskDescriptor(new CodeMask("000", "12", null)));
        Assert.False(MaskDescriptor.IsValidMaskDescriptor(new CodeMask("000", "12", typeof(int))));
        Assert.False(MaskDescriptor.IsValidMaskDescriptor(new CodeMask("LL", "AB", typeof(int)), out var error));
        Assert.NotEmpty(error);
        Assert.Equal(new CodeMask("000", "123", null), new CodeMask("000", "234", null));
    }
}
