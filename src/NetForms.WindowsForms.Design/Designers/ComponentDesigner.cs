namespace System.ComponentModel.Design;

/// <summary>Base class for designers. Filtered properties belong to the site, not to the runtime component.</summary>
public class ComponentDesigner : ITreeDesigner, IDesignerFilter, IComponentInitializer
{
    private IComponent? _component;
    private ShadowPropertyCollection? _shadows;
    private Commands? _commands;

    public IComponent Component => _component ?? throw new InvalidOperationException("The designer does not have a component.");
    public virtual DesignerActionListCollection ActionLists { get; } = new();
    public virtual DesignerVerbCollection Verbs { get; } = new();
    public virtual ICollection AssociatedComponents => Array.Empty<IComponent>();
    protected ShadowPropertyCollection ShadowProperties => _shadows ??= new ShadowPropertyCollection(this);
    protected virtual bool SetTextualDefaultProperty => true;
    protected virtual IComponent? ParentComponent
    {
        get
        {
            var root = (GetService(typeof(IDesignerHost)) as IDesignerHost)?.RootComponent;
            return root == Component ? null : root;
        }
    }

    protected virtual InheritanceAttribute InheritanceAttribute =>
        (GetService(typeof(IInheritanceService)) as IInheritanceService)?.GetInheritanceAttribute(Component) ??
        TypeDescriptor.GetAttributes(Component)[typeof(InheritanceAttribute)] as InheritanceAttribute ?? InheritanceAttribute.NotInherited;
    protected bool Inherited => InheritanceAttribute.InheritanceLevel != InheritanceLevel.NotInherited;
    protected InheritanceAttribute InvokeGetInheritanceAttribute(ComponentDesigner toInvoke) => toInvoke.InheritanceAttribute;
    protected virtual object? GetService(Type serviceType) => _component?.Site?.GetService(serviceType);

    IDesigner? ITreeDesigner.Parent => ParentComponent is { } parent && GetService(typeof(IDesignerHost)) is IDesignerHost host ?
        host.GetDesigner(parent) : null;

    ICollection ITreeDesigner.Children
    {
        get
        {
            if (GetService(typeof(IDesignerHost)) is not IDesignerHost host) return Array.Empty<IDesigner>();
            return host.Container.Components.Cast<IComponent>().Where(c => c != _component)
                .Select(host.GetDesigner).OfType<ITreeDesigner>().Where(t => ReferenceEquals(t.Parent, this)).ToArray();
        }
    }

    public virtual void Initialize(IComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);
        if (ReferenceEquals(_component, component)) return;
        Detach();
        _component = component;
        if (component.Site is IServiceContainer services && services.GetService(typeof(DesignerCommandSet)) == null)
        {
            _commands = new Commands(this);
            services.AddService(typeof(DesignerCommandSet), _commands);
        }
    }

    public virtual void InitializeExistingComponent(IDictionary? defaultValues) => InitializeNonDefault();
    public virtual void InitializeNewComponent(IDictionary? defaultValues) => OnSetComponentDefaults();
    public virtual void InitializeNonDefault() { }
    public virtual void OnSetComponentDefaults()
    {
        if (!SetTextualDefaultProperty || string.IsNullOrEmpty(Component.Site?.Name)) return;
        var property = TypeDescriptor.GetDefaultProperty(Component);
        if (property is { IsReadOnly: false, IsBrowsable: true } && property.PropertyType == typeof(string) &&
            string.IsNullOrEmpty(property.GetValue(Component) as string))
            property.SetValue(Component, Component.Site.Name);
    }

    public virtual void DoDefaultAction()
    {
        if (GetService(typeof(IEventBindingService)) is not IEventBindingService binding) return;
        var host = GetService(typeof(IDesignerHost)) as IDesignerHost;
        var selection = GetService(typeof(ISelectionService)) as ISelectionService;
        var primary = selection?.PrimarySelection as IComponent ?? Component;
        var components = selection?.SelectionCount > 0 ?
            selection.GetSelectedComponents().OfType<IComponent>() : new[] { Component };
        var defaultEvent = TypeDescriptor.GetDefaultEvent(primary);
        if (defaultEvent == null) return;
        using var transaction = host?.CreateTransaction("Bind " + defaultEvent.Name);
        foreach (var target in components)
        {
            var ev = TypeDescriptor.GetDefaultEvent(target);
            if (ev?.EventType != defaultEvent.EventType) continue;
            var property = binding.GetEventProperty(ev);
            if (property.IsReadOnly) continue;
            if (string.IsNullOrEmpty(property.GetValue(target) as string))
                property.SetValue(target, binding.CreateUniqueMethodName(target, ev));
        }
        transaction?.Commit();
        binding.ShowCode(primary, defaultEvent);
    }

    protected void RaiseComponentChanging(MemberDescriptor? member) =>
        (GetService(typeof(IComponentChangeService)) as IComponentChangeService)?.OnComponentChanging(Component, member);

    protected void RaiseComponentChanged(MemberDescriptor? member, object? oldValue, object? newValue) =>
        (GetService(typeof(IComponentChangeService)) as IComponentChangeService)?.OnComponentChanged(Component, member, oldValue, newValue);

    void IDesignerFilter.PreFilterAttributes(IDictionary attributes) => PreFilterAttributes(attributes);
    void IDesignerFilter.PreFilterEvents(IDictionary events) => PreFilterEvents(events);
    void IDesignerFilter.PreFilterProperties(IDictionary properties) => PreFilterProperties(properties);
    void IDesignerFilter.PostFilterAttributes(IDictionary attributes) => PostFilterAttributes(attributes);
    void IDesignerFilter.PostFilterEvents(IDictionary events) => PostFilterEvents(events);
    void IDesignerFilter.PostFilterProperties(IDictionary properties) => PostFilterProperties(properties);

    protected virtual void PreFilterAttributes(IDictionary attributes) { }
    protected virtual void PreFilterEvents(IDictionary events) { }
    protected virtual void PreFilterProperties(IDictionary properties) { }
    protected virtual void PostFilterAttributes(IDictionary attributes)
    {
        if (GetService(typeof(IInheritanceService)) is IInheritanceService service)
            attributes[typeof(InheritanceAttribute)] = service.GetInheritanceAttribute(Component);
    }
    protected virtual void PostFilterEvents(IDictionary events) { }

    protected virtual void PostFilterProperties(IDictionary properties)
    {
        if (InheritanceAttribute.InheritanceLevel != InheritanceLevel.InheritedReadOnly) return;
        foreach (PropertyDescriptor property in properties.Values.OfType<PropertyDescriptor>().ToArray())
            if (!property.IsReadOnly)
                properties[property.Name] = TypeDescriptor.CreateProperty(property.ComponentType, property, ReadOnlyAttribute.Yes);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing) Detach();
    }

    private void Detach()
    {
        if (_commands != null && _component?.Site is IServiceContainer services && services.GetService(typeof(DesignerCommandSet)) == _commands)
            services.RemoveService(typeof(DesignerCommandSet));
        _commands = null;
        _component = null;
        _shadows = null;
    }

    private sealed class Commands(ComponentDesigner designer) : DesignerCommandSet
    {
        public override ICollection? GetCommands(string name) => name switch
        {
            nameof(Verbs) => designer.Verbs,
            nameof(ActionLists) => designer.ActionLists,
            _ => base.GetCommands(name)
        };
    }

    protected sealed class ShadowPropertyCollection
    {
        private readonly ComponentDesigner _owner;
        private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);
        internal ShadowPropertyCollection(ComponentDesigner owner) => _owner = owner;
        public bool Contains(string propertyName) => _values.ContainsKey(propertyName);
        public object? this[string propertyName]
        {
            get
            {
                if (_values.TryGetValue(propertyName, out var value)) return value;
                var component = _owner.Component;
                var property = TypeDescriptor.GetProperties(component.GetType())[propertyName] ??
                    throw new ArgumentException($"Property '{propertyName}' was not found.", nameof(propertyName));
                return property.GetValue(component);
            }
            set => _values[propertyName] = value;
        }
    }
}
