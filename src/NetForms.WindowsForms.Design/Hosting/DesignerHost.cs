namespace System.ComponentModel.Design;

/// <summary>Sites components, owns their designers and coordinates nested design transactions.</summary>
internal sealed class DesignerHost(DesignSurface surface, ServiceContainer services) :
    Container, IDesignerLoaderHost2, IDesignerHostTransactionState, IComponentChangeService
{
    private readonly Dictionary<IComponent, IDesigner> _designers = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IComponent> _removing = new(ReferenceEqualityComparer.Instance);
    private readonly Stack<Transaction> _transactions = new();
    private bool _clearing;
    internal bool Clearing => _clearing;
    private bool _active;
    internal SelectionService Selection { get; } = new();
    internal ExtenderProviders Providers { get; } = new();

    public bool CanReloadWithErrors { get; set; }
    public bool IgnoreErrorsDuringReload { get; set; }
    public bool IsClosingTransaction { get; private set; }
    public bool Loading { get; internal set; }
    public bool InTransaction => _transactions.Count > 0;
    public string TransactionDescription => _transactions.TryPeek(out var tx) ? tx.Description : string.Empty;
    public IContainer Container => this;
    public IComponent RootComponent { get; private set; } = null!;
    public string RootComponentClassName { get; private set; } = null!;

    public event EventHandler? Activated;
    public event EventHandler? Deactivated;
    public event EventHandler? LoadComplete;
    public event DesignerTransactionCloseEventHandler? TransactionClosed;
    public event DesignerTransactionCloseEventHandler? TransactionClosing;
    public event EventHandler? TransactionOpened;
    public event EventHandler? TransactionOpening;
    public event ComponentEventHandler? ComponentAdded;
    public event ComponentEventHandler? ComponentAdding;
    public event ComponentChangedEventHandler? ComponentChanged;
    public event ComponentChangingEventHandler? ComponentChanging;
    public event ComponentEventHandler? ComponentRemoved;
    public event ComponentEventHandler? ComponentRemoving;
    public event ComponentRenameEventHandler? ComponentRename;

    public void OnComponentChanged(object component, MemberDescriptor? member, object? oldValue, object? newValue)
    {
        if (!_clearing) ComponentChanged?.Invoke(this, new ComponentChangedEventArgs(component, member, oldValue, newValue));
    }

    public void OnComponentChanging(object component, MemberDescriptor? member)
    {
        if (!_clearing) ComponentChanging?.Invoke(this, new ComponentChangingEventArgs(component, member));
    }

    public void Activate() => surface.Activate();

    internal void SetActive(bool active)
    {
        if (_active == active) return;
        _active = active;
        (active ? Activated : Deactivated)?.Invoke(this, EventArgs.Empty);
    }

    protected override object? GetService(Type service) => services.GetService(service);
    object? IServiceProvider.GetService(Type serviceType) => GetService(serviceType);
    public void AddService(Type serviceType, object serviceInstance) => services.AddService(serviceType, serviceInstance);
    public void AddService(Type serviceType, object serviceInstance, bool promote) => services.AddService(serviceType, serviceInstance, promote);
    public void AddService(Type serviceType, ServiceCreatorCallback callback) => services.AddService(serviceType, callback);
    public void AddService(Type serviceType, ServiceCreatorCallback callback, bool promote) => services.AddService(serviceType, callback, promote);
    public void RemoveService(Type serviceType) => services.RemoveService(serviceType);
    public void RemoveService(Type serviceType, bool promote) => services.RemoveService(serviceType, promote);

    public Type? GetType(string typeName)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        if (GetService(typeof(ITypeResolutionService)) is ITypeResolutionService resolver &&
            resolver.GetType(typeName, false) is { } resolved) return resolved;
        if (Type.GetType(typeName, false) is { } actual) return actual;
        string name = typeName.Split(',')[0].Trim();
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            if (assembly.GetType(name, false) is { } type) return type;
        return null;
    }

    public IDesigner? GetDesigner(IComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return _designers.GetValueOrDefault(component);
    }

    public IComponent CreateComponent(Type componentClass) => CreateComponent(componentClass, null);

    public IComponent CreateComponent(Type componentClass, string? name)
    {
        ArgumentNullException.ThrowIfNull(componentClass);
        var component = surface.CreateComponent(componentClass);
        try
        {
            if (component.Site?.Container != this) Add(component, name);
            else if (!string.IsNullOrEmpty(name)) component.Site.Name = name;
            return component;
        }
        catch { component.Dispose(); throw; }
    }

    public void DestroyComponent(IComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);
        if (ReferenceEquals(component, RootComponent)) throw new InvalidOperationException("The root component cannot be destroyed.");
        if (component.Site?.Container != this) return;
        if (GetService(typeof(IInheritanceService)) is IInheritanceService inheritance &&
            inheritance.GetInheritanceAttribute(component).InheritanceLevel != InheritanceLevel.NotInherited)
            throw new InvalidOperationException("An inherited component cannot be removed.");
        Remove(component);
        component.Dispose();
    }

    protected override ISite CreateSite(IComponent component, string? name) => new ComponentSite(this, component, name);

    public override void Add(IComponent? component, string? name)
    {
        if (component == null || component.Site?.Container == this) return;
        if (_clearing) throw new InvalidOperationException("Cannot add components while unloading.");
        if (string.IsNullOrEmpty(name) && GetService(typeof(INameCreationService)) is INameCreationService names)
            name = names.CreateName(this, component.GetType());
        if (!string.IsNullOrEmpty(name)) ValidateSiteName(component, name);
        var args = new ComponentEventArgs(component);
        ComponentAdding?.Invoke(this, args);
        bool root = RootComponent == null;
        base.Add(component, name);
        try
        {
            if (root)
            {
                RootComponent = component;
                RootComponentClassName = component.Site?.Name ?? string.Empty;
            }
            if (component is Control control && !string.IsNullOrEmpty(name)) control.Name = name;
            var designer = surface.CreateDesigner(component, root);
            if (root && designer is not IRootDesigner)
                throw new NotImplementedException($"No root designer is registered for '{component.GetType().FullName}'.");
            if (designer != null)
            {
                _designers.Add(component, designer);
                designer.Initialize(component);
                if (designer is IExtenderProvider designerProvider) Providers.AddExtenderProvider(designerProvider);
            }
            if (component is IExtenderProvider provider) Providers.AddExtenderProvider(provider);
            ComponentAdded?.Invoke(this, args);
        }
        catch
        {
            ReleaseDesigner(component);
            (component.Site as ComponentSite)?.Detach();
            base.Remove(component);
            if (root) RootComponent = null!;
            throw;
        }
    }

    private void ReleaseDesigner(IComponent component)
    {
        if (component is IExtenderProvider provider) Providers.RemoveExtenderProvider(provider);
        if (_designers.Remove(component, out var designer))
        {
            if (designer is IExtenderProvider designerProvider) Providers.RemoveExtenderProvider(designerProvider);
            designer.Dispose();
        }
    }

    public override void Remove(IComponent? component)
    {
        if (component?.Site?.Container != this || !_removing.Add(component)) return;
        try
        {
            var args = new ComponentEventArgs(component);
            ComponentRemoving?.Invoke(this, args);
            Selection.Remove(component);
            ReleaseDesigner(component);
            try { ComponentRemoved?.Invoke(this, args); }
            finally
            {
                (component.Site as ComponentSite)?.Detach();
                base.Remove(component);
                if (ReferenceEquals(component, RootComponent)) RootComponent = null!;
            }
        }
        finally { _removing.Remove(component); }
    }

    private void ValidateSiteName(IComponent component, string name)
    {
        if (name.Length == 0) return;
        if (Components[name] is { } existing && !ReferenceEquals(existing, component))
            throw new InvalidOperationException($"A component named '{name}' already exists.");
        if (GetService(typeof(INameCreationService)) is INameCreationService names)
            names.ValidateName(name);
    }

    public DesignerTransaction CreateTransaction() => CreateTransaction("Designer transaction");

    public DesignerTransaction CreateTransaction(string? description)
    {
        var transaction = new Transaction(this, description ?? string.Empty);
        _transactions.Push(transaction);
        Selection.Suspend();
        try
        {
            TransactionOpening?.Invoke(this, EventArgs.Empty);
            TransactionOpened?.Invoke(this, EventArgs.Empty);
            return transaction;
        }
        catch
        {
            _transactions.Pop();
            Selection.Resume();
            throw;
        }
    }

    private void EndTransaction(Transaction transaction, bool commit)
    {
        if (!_transactions.TryPeek(out var top) || top != transaction)
            throw new InvalidOperationException("Designer transactions must be closed in reverse order.");
        _transactions.Pop();
        var e = new DesignerTransactionCloseEventArgs(commit, !InTransaction);
        bool previous = IsClosingTransaction;
        IsClosingTransaction = true;
        try
        {
            TransactionClosing?.Invoke(this, e);
            TransactionClosed?.Invoke(this, e);
        }
        finally
        {
            IsClosingTransaction = previous;
            Selection.Resume();
        }
    }

    public void EndLoad(string? baseClassName, bool successful, ICollection? errorCollection)
    {
        if (!Loading) throw new InvalidOperationException("No document is loading.");
        Loading = false;
        RootComponentClassName = baseClassName ?? RootComponent?.GetType().FullName!;
        if (successful && RootComponent == null)
        {
            successful = false;
            errorCollection = new[] { new InvalidOperationException("No root component was created.") };
        }
        surface.Complete(successful, errorCollection);
        if (!successful) return;
        LoadComplete?.Invoke(this, EventArgs.Empty);
        if (RootComponent != null) Selection.SetSelectedComponents(new[] { RootComponent });
    }

    public void Reload() => surface.Reload();

    internal void ClearDocument()
    {
        if (_clearing) return;
        _clearing = true;
        try
        {
            Selection.SetSelectedComponents(Array.Empty<object>());
            if (Components.Count > 0)
            {
                using var transaction = CreateTransaction();
                foreach (var component in Components.Cast<IComponent>().Reverse().ToArray())
                {
                    Remove(component);
                    component.Dispose();
                }
                transaction.Commit();
            }
            RootComponentClassName = null!;
            RootComponent = null!;
            Loading = false;
        }
        finally { _clearing = false; }
    }

    private sealed class Transaction(DesignerHost host, string description) : DesignerTransaction(description)
    {
        protected override void OnCancel() => host.EndTransaction(this, false);
        protected override void OnCommit() => host.EndTransaction(this, true);
    }

    private sealed class ComponentSite(DesignerHost host, IComponent component, string? initialName)
        : ISite, IDictionaryService, IServiceContainer
    {
        private readonly Dictionary<object, object> _data = new();
        private readonly ServiceContainer _local = new(host);
        private INestedContainer? _nested;
        private string? _name = initialName;
        public IComponent Component => component;
        public IContainer Container => host;
        public bool DesignMode => true;
        public string? Name
        {
            get => _name ?? (component as Control)?.Name;
            set
            {
                if (Name == value) return;
                if (value != null) host.ValidateSiteName(component, value);
                string? old = Name;
                _name = value;
                if (component == host.RootComponent)
                {
                    int start = host.RootComponentClassName?.LastIndexOf('.') + 1 ?? 0;
                    host.RootComponentClassName = (start == 0 ? "" : host.RootComponentClassName![..start]) + value;
                }
                if (component is Control control) control.Name = value ?? string.Empty;
                host.ComponentRename?.Invoke(host, new ComponentRenameEventArgs(component, old, value));
            }
        }
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IDictionaryService) ? this :
            serviceType == typeof(IServiceContainer) ? host.GetService(serviceType) :
            serviceType == typeof(INestedContainer) ? _nested ??= new NestedContainer(component) :
            _local.GetService(serviceType);

        internal void Detach()
        {
            _nested?.Dispose();
            _local.Dispose();
            _data.Clear();
        }
        public object? GetKey(object? value) => _data.FirstOrDefault(p => Equals(p.Value, value)).Key;
        public object? GetValue(object key) => _data.GetValueOrDefault(key);
        public void SetValue(object key, object? value)
        {
            if (value == null) _data.Remove(key);
            else _data[key] = value;
        }

        public void AddService(Type type, object service) => _local.AddService(type, service);
        public void AddService(Type type, object service, bool promote) => _local.AddService(type, service, promote);
        public void AddService(Type type, ServiceCreatorCallback callback) => _local.AddService(type, callback);
        public void AddService(Type type, ServiceCreatorCallback callback, bool promote) => _local.AddService(type, callback, promote);
        public void RemoveService(Type type) => _local.RemoveService(type);
        public void RemoveService(Type type, bool promote) => _local.RemoveService(type, promote);
    }
}
