namespace System.Windows.Forms.Design;

/// <summary>Root designer for documents made of nonvisual components.</summary>
public class ComponentDocumentDesigner : ComponentDesigner, IRootDesigner, IToolboxUser, ITypeDescriptorFilterService
{
    private ComponentTray? _tray;
    private IComponentChangeService? _changes;
    private IDesignerHost? _host;
    private ITypeDescriptorFilterService? _filter;

    public Control Control => Tray;
    private ComponentTray Tray => _tray ?? throw new InvalidOperationException("The designer has no component tray.");
    public bool TrayAutoArrange { get => Tray.AutoArrange; set => Tray.AutoArrange = value; }
    public bool TrayLargeIcon { get => Tray.ShowLargeIcons; set => Tray.ShowLargeIcons = value; }

    public override void Initialize(IComponent component)
    {
        base.Initialize(component);
        _host = GetService(typeof(IDesignerHost)) as IDesignerHost;
        _filter = _host != null ? new DescriptorFilter(_host) : null;
        _tray = new ComponentTray(this, component.Site) { Size = new Size(480, 320) };
        if (_host != null)
        {
            _host.AddService(typeof(ComponentTray), _tray);
            if (_host.GetService(typeof(IExtenderProviderService)) is IExtenderProviderService providers) providers.AddExtenderProvider(_tray);
        }
        _changes = GetService(typeof(IComponentChangeService)) as IComponentChangeService;
        if (_changes != null)
        {
            _changes.ComponentAdded += Added;
            _changes.ComponentRemoved += Removed;
        }
    }

    private void Added(object? sender, ComponentEventArgs e)
    {
        if (e.Component != null && e.Component != Component) Tray.AddComponent(e.Component);
    }
    private void Removed(object? sender, ComponentEventArgs e)
    {
        if (e.Component != null) Tray.RemoveComponent(e.Component);
    }

    protected virtual bool GetToolSupported(ToolboxItem tool)
    {
        var type = tool.GetType(_host);
        return type != null && !type.IsAbstract && typeof(IComponent).IsAssignableFrom(type) && !typeof(Control).IsAssignableFrom(type);
    }
    protected override void PreFilterProperties(IDictionary properties)
    {
        base.PreFilterProperties(properties);
        properties[nameof(TrayAutoArrange)] = new TrayOption(this, nameof(TrayAutoArrange));
        properties[nameof(TrayLargeIcon)] = new TrayOption(this, nameof(TrayLargeIcon));
    }

    private sealed class TrayOption(ComponentDocumentDesigner owner, string name)
        : PropertyDescriptor(name, [DesignOnlyAttribute.Yes, BrowsableAttribute.No, new DefaultValueAttribute(false)])
    {
        public override Type ComponentType => typeof(ComponentDocumentDesigner);
        public override Type PropertyType => typeof(bool);
        public override bool IsReadOnly => false;
        public override object GetValue(object? component) => Name == nameof(TrayAutoArrange) ? owner.TrayAutoArrange : owner.TrayLargeIcon;
        public override void SetValue(object? component, object? value)
        {
            if (Name == nameof(TrayAutoArrange)) owner.TrayAutoArrange = value is true;
            else owner.TrayLargeIcon = value is true;
            OnValueChanged(component, EventArgs.Empty);
        }
        public override void ResetValue(object component) => SetValue(component, false);
        public override bool ShouldSerializeValue(object component) => GetValue(component) is true;
        public override bool CanResetValue(object component) => ShouldSerializeValue(component);
    }

    bool IToolboxUser.GetToolSupported(ToolboxItem tool) => GetToolSupported(tool);
    void IToolboxUser.ToolPicked(ToolboxItem tool) { if (GetToolSupported(tool)) Tray.CreateComponentFromTool(tool); }
    ViewTechnology[] IRootDesigner.SupportedTechnologies => [ViewTechnology.Default];
    object IRootDesigner.GetView(ViewTechnology technology) => technology == ViewTechnology.Default ? Control :
        throw new ArgumentException("Unsupported view technology.", nameof(technology));
    bool ITypeDescriptorFilterService.FilterAttributes(IComponent component, IDictionary attributes) =>
        _filter?.FilterAttributes(component, attributes) == true;
    bool ITypeDescriptorFilterService.FilterEvents(IComponent component, IDictionary events) =>
        _filter?.FilterEvents(component, events) == true;
    bool ITypeDescriptorFilterService.FilterProperties(IComponent component, IDictionary properties) =>
        _filter?.FilterProperties(component, properties) == true;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_changes != null)
            {
                _changes.ComponentAdded -= Added;
                _changes.ComponentRemoved -= Removed;
            }
            if (_host != null && _tray != null)
            {
                if (_host.GetService(typeof(IExtenderProviderService)) is IExtenderProviderService providers)
                    providers.RemoveExtenderProvider(_tray);
                _host.RemoveService(typeof(ComponentTray));
            }
            _tray?.Dispose();
            _tray = null;
            _host = null;
        }
        base.Dispose(disposing);
    }
}
