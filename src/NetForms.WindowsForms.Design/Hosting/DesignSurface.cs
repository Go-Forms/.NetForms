namespace System.ComponentModel.Design;

public delegate void LoadedEventHandler(object? sender, LoadedEventArgs e);

public sealed class LoadedEventArgs(bool succeeded, ICollection? errors) : EventArgs
{
    public bool HasSucceeded { get; } = succeeded;
    public ICollection Errors { get; } = errors ?? Array.Empty<object>();
}

/// <summary>A component document. Its services and component sites share one lifetime.</summary>
public class DesignSurface : IDisposable, IServiceProvider
{
    private readonly DesignerHost _host;
    private readonly SurfaceServices _services;
    private DesignerLoader? _loader;
    private bool _disposed;
    private bool _begun;

    public DesignSurface() : this((IServiceProvider?)null) { }

    public DesignSurface(IServiceProvider? parentProvider)
    {
        _services = new SurfaceServices(parentProvider);
        _host = new DesignerHost(this, _services);
        _services.AddService(typeof(DesignSurface), this);
        _services.AddService(typeof(IDesignerHost), _host);
        _services.AddService(typeof(IContainer), _host);
        _services.AddService(typeof(IComponentChangeService), _host);
        _services.AddService(typeof(ISelectionService), _host.Selection);
        _services.AddService(typeof(IExtenderProviderService), _host.Providers);
        _services.AddService(typeof(IExtenderListService), _host.Providers);
        _services.AddService(typeof(IReferenceService), new ReferenceService(_host));
        _services.AddService(typeof(ITypeDescriptorFilterService), new DescriptorFilter(_host));
        _services.ProtectDefaults();
    }

    public DesignSurface(Type rootComponentType) : this() => BeginLoad(rootComponentType);
    public DesignSurface(IServiceProvider? parentProvider, Type rootComponentType) : this(parentProvider) => BeginLoad(rootComponentType);

    protected ServiceContainer ServiceContainer => _services;
    public object? GetService(Type serviceType) => _disposed ? null : _services.GetService(serviceType);
    public IContainer ComponentContainer => _host;
    public bool IsLoaded { get; private set; }
    public bool DtelLoading { get; set; }
    public ICollection LoadErrors { get; private set; } = Array.Empty<object>();
    public object View
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!IsLoaded || _host.RootComponent is not { } root || _host.GetDesigner(root) is not IRootDesigner designer)
                throw new InvalidOperationException("The design surface has no root designer.", LoadErrors.OfType<Exception>().FirstOrDefault());
            var technologies = designer.SupportedTechnologies;
            if (technologies.Length == 0) throw new InvalidOperationException("The root designer has no supported view.");
            return designer.GetView(technologies[0]);
        }
    }

    public event EventHandler? Disposed;
    public event EventHandler? Flushed;
    public event LoadedEventHandler? Loaded;
    public event EventHandler? Loading;
    public event EventHandler? Unloaded;
    public event EventHandler? Unloading;
    public event EventHandler? ViewActivated;

    protected virtual void OnLoaded(LoadedEventArgs e) => Loaded?.Invoke(this, e);
    protected virtual void OnLoading(EventArgs e) => Loading?.Invoke(this, e);
    protected virtual void OnUnloaded(EventArgs e) => Unloaded?.Invoke(this, e);
    protected virtual void OnUnloading(EventArgs e) => Unloading?.Invoke(this, e);
    protected virtual void OnViewActivate(EventArgs e) => ViewActivated?.Invoke(this, e);

    public void BeginLoad(Type rootComponentType)
    {
        ArgumentNullException.ThrowIfNull(rootComponentType);
        BeginLoad(new TypeLoader(rootComponentType));
    }

    public void BeginLoad(DesignerLoader loader)
    {
        ArgumentNullException.ThrowIfNull(loader);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_begun) throw new InvalidOperationException("A loader is already attached to this design surface.");
        _loader = loader;
        _begun = true;
        Load();
    }

    private void Load()
    {
        _host.Loading = true;
        LoadErrors = Array.Empty<object>();
        OnLoading(EventArgs.Empty);
        try { _loader!.BeginLoad(_host); }
        catch (Exception ex) when (_host.Loading) { _host.EndLoad(null, false, new[] { ex }); }
    }

    internal void Complete(bool success, ICollection? errors)
    {
        LoadErrors = errors ?? Array.Empty<object>();
        IsLoaded = success;
        if (!IsLoaded) _host.ClearDocument();
        OnLoaded(new LoadedEventArgs(success, LoadErrors));
    }

    internal void Reload()
    {
        if (!_begun || _host.Loading) throw new InvalidOperationException("There is no document to reload.");
        Unload();
        Load();
    }

    private void Unload()
    {
        if (!_begun) return;
        OnUnloading(EventArgs.Empty);
        IsLoaded = false;
        _host.ClearDocument();
        OnUnloaded(EventArgs.Empty);
    }

    internal void Activate() => OnViewActivate(EventArgs.Empty);

    public void Flush()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _loader?.Flush();
        Flushed?.Invoke(this, EventArgs.Empty);
    }

    protected internal virtual object CreateInstance(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Activator.CreateInstance(type, nonPublic: true) ?? throw new InvalidOperationException("The instance could not be created.");
    }

    protected internal virtual IComponent CreateComponent(Type componentType)
    {
        ArgumentNullException.ThrowIfNull(componentType);
        var constructor = componentType.GetConstructor([typeof(IContainer)]);
        var component = constructor != null && componentType.GetConstructor(Type.EmptyTypes) == null
            ? constructor.Invoke([_host]) : CreateInstance(componentType);
        return component as IComponent ?? throw new InvalidOperationException($"'{componentType}' is not a component.");
    }

    protected internal virtual IDesigner? CreateDesigner(IComponent component, bool rootDesigner)
    {
        ArgumentNullException.ThrowIfNull(component);
        Type contract = rootDesigner ? typeof(IRootDesigner) : typeof(IDesigner);
        foreach (DesignerAttribute attribute in TypeDescriptor.GetAttributes(component).OfType<DesignerAttribute>())
        {
            if (attribute.DesignerBaseTypeName.Split(',')[0] != contract.FullName) continue;
            // Component's inherited System.Design attributes are fallbacks. A control needs a visual designer.
            if (component is Control && attribute.DesignerTypeName.Split(',')[0] is
                "System.ComponentModel.Design.ComponentDesigner" or "System.Windows.Forms.Design.ComponentDocumentDesigner")
                continue;
            var designerType = _host.GetType(attribute.DesignerTypeName);
            if (designerType != null && contract.IsAssignableFrom(designerType))
                return (IDesigner)CreateInstance(designerType);
        }
        if (rootDesigner)
        {
            if (component is Form or UserControl) return new DocumentDesigner();
            return null;
        }
        return component switch
        {
            ScrollableControl => new ScrollableControlDesigner(),
            GroupBox or TabControl or SplitContainer => new ParentControlDesigner(),
            Control => new ControlDesigner(),
            _ => new ComponentDesigner()
        };
    }

    public INestedContainer CreateNestedContainer(IComponent owningComponent) => CreateNestedContainer(owningComponent, null);

    public INestedContainer CreateNestedContainer(IComponent owningComponent, string? containerName)
    {
        ArgumentNullException.ThrowIfNull(owningComponent);
        return new ChildContainer(owningComponent, containerName, this);
    }

    private sealed class ChildContainer(IComponent owner, string? name, DesignSurface surface) : NestedContainer(owner)
    {
        protected override string? OwnerName => string.IsNullOrEmpty(name) ? base.OwnerName :
            string.IsNullOrEmpty(base.OwnerName) ? name : base.OwnerName + "." + name;
        protected override object? GetService(Type service) => base.GetService(service) ?? surface.GetService(service);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || _disposed) return;
        _disposed = true;
        try
        {
            Disposed?.Invoke(this, EventArgs.Empty);
            _loader?.Dispose();
        }
        finally
        {
            try { Unload(); }
            finally
            {
                _services.Dispose();
                _host.Dispose();
                _loader = null;
            }
        }
    }

    private sealed class TypeLoader(Type type) : DesignerLoader
    {
        public override void BeginLoad(IDesignerLoaderHost host)
        {
            host.CreateComponent(type);
            host.EndLoad(type.FullName!, true, null);
        }

        public override void Dispose() { }
    }

    private sealed class SurfaceServices(IServiceProvider? parent) : ServiceContainer(parent)
    {
        private bool _protect;
        internal void ProtectDefaults() => _protect = true;
        public override void RemoveService(Type serviceType, bool promote)
        {
            if (_protect && (serviceType == typeof(IContainer)
                || serviceType == typeof(IComponentChangeService) || serviceType == typeof(IDesignerHost)))
                throw new InvalidOperationException($"'{serviceType}' is a required service.");
            base.RemoveService(serviceType, promote);
        }
    }
}
