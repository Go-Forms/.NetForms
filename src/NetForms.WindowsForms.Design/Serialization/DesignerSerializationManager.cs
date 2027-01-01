using System.Reflection;
using System.Runtime.Serialization;

namespace System.ComponentModel.Design.Serialization;

/// <summary>One identity map, context stack and error list per serialization session.</summary>
public class DesignerSerializationManager : IDesignerSerializationManager
{
    private readonly IServiceProvider? _provider;
    private readonly List<IDesignerSerializationProvider> _providers = new();
    private Session? _session;
    private IContainer? _container;
    private bool _preserveNames = true;
    private bool _recycle;
    private bool _validate = true;
    private ResolveNameEventHandler? _resolve;
    private EventHandler? _complete;

    public DesignerSerializationManager() { }
    public DesignerSerializationManager(IServiceProvider? provider) => _provider = provider;

    public IContainer? Container
    {
        get => _container ?? GetService(typeof(IContainer)) as IContainer;
        set { RequireIdle(); _container = value; }
    }

    public IList Errors => Active.Errors;
    public bool PreserveNames { get => _preserveNames; set { RequireIdle(); _preserveNames = value; } }
    public bool RecycleInstances { get => _recycle; set { RequireIdle(); _recycle = value; } }
    public bool ValidateRecycledTypes { get => _validate; set { RequireIdle(); _validate = value; } }
    public object? PropertyProvider { get; set; }
    public event EventHandler? SessionCreated;
    public event EventHandler? SessionDisposed;
    protected virtual void OnSessionCreated(EventArgs e) => SessionCreated?.Invoke(this, e);
    protected virtual void OnSessionDisposed(EventArgs e) => SessionDisposed?.Invoke(this, e);
    protected virtual void OnResolveName(ResolveNameEventArgs e) => _resolve?.Invoke(this, e);
    protected virtual object? GetService(Type serviceType) => _provider?.GetService(serviceType);
    object? IServiceProvider.GetService(Type serviceType) => GetService(serviceType);

    private Session Active => _session ?? throw new InvalidOperationException("No serialization session is active.");
    private void RequireIdle()
    {
        if (_session != null) throw new InvalidOperationException("A serialization session is already active.");
    }

    public IDisposable CreateSession()
    {
        RequireIdle();
        var session = _session = new Session(this);
        try { OnSessionCreated(EventArgs.Empty); }
        catch { _session = null; throw; }
        return session;
    }

    private sealed class Session(DesignerSerializationManager manager) : IDisposable
    {
        internal readonly ArrayList Errors = new();
        internal readonly ContextStack Context = new();
        internal readonly Dictionary<string, object> Instances = new(StringComparer.Ordinal);
        internal readonly Dictionary<object, string> Names = new(ReferenceEqualityComparer.Instance);
        internal readonly Dictionary<(Type?, Type), object?> Serializers = new();
        private bool _closing;
        public void Dispose()
        {
            if (_closing || manager._session != this) return;
            _closing = true;
            try
            {
                manager.OnSessionDisposed(EventArgs.Empty);
                manager._complete?.Invoke(manager, EventArgs.Empty);
            }
            finally
            {
                manager._session = null;
                manager._resolve = null;
                manager._complete = null;
                Names.Clear();
                Instances.Clear();
                Serializers.Clear();
                Errors.Clear();
                while (Context.Current != null) Context.Pop();
            }
        }
    }

    ContextStack IDesignerSerializationManager.Context => Active.Context;
    PropertyDescriptorCollection IDesignerSerializationManager.Properties =>
        PropertyProvider == null ? PropertyDescriptorCollection.Empty : TypeDescriptor.GetProperties(PropertyProvider);

    event ResolveNameEventHandler IDesignerSerializationManager.ResolveName
    {
        add { _ = Active; _resolve += value; }
        remove { _ = Active; _resolve -= value; }
    }
    event EventHandler IDesignerSerializationManager.SerializationComplete
    {
        add { _ = Active; _complete += value; }
        remove { _ = Active; _complete -= value; }
    }

    void IDesignerSerializationManager.ReportError(object errorInformation)
    {
        if (errorInformation != null) Active.Errors.Add(errorInformation);
    }

    string? IDesignerSerializationManager.GetName(object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Active.Names.GetValueOrDefault(value) ?? (value as IComponent)?.Site?.Name;
    }

    object? IDesignerSerializationManager.GetInstance(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (Active.Instances.TryGetValue(name, out var value)) return value;
        if (PreserveNames && Container?.Components[name] is { } component) return component;
        var args = new ResolveNameEventArgs(name);
        OnResolveName(args);
        return args.Value;
    }

    void IDesignerSerializationManager.SetName(object instance, string name)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(name);
        if (Active.Instances.ContainsKey(name)) throw new ArgumentException("The name is already assigned.", nameof(name));
        if (Active.Names.ContainsKey(instance)) throw new ArgumentException("The object already has a name.", nameof(instance));
        Active.Instances[name] = instance;
        Active.Names[instance] = name;
    }

    object IDesignerSerializationManager.CreateInstance(Type type, ICollection? arguments, string? name, bool addToContainer)
    {
        ArgumentNullException.ThrowIfNull(type);
        var session = Active;
        if (name != null && !RecycleInstances && session.Instances.ContainsKey(name))
            throw new SerializationException($"An instance named '{name}' already exists.");
        if (RecycleInstances && name != null)
        {
            var existing = session.Instances.GetValueOrDefault(name) ?? Container?.Components[name];
            if (existing != null && (!ValidateRecycledTypes || type.IsInstanceOfType(existing))) return existing;
        }
        var instance = CreateInstance(type, arguments, name, addToContainer);
        if (name != null && !RecycleInstances)
        {
            session.Instances[name] = instance;
            session.Names[instance] = name;
        }
        return instance;
    }

    protected virtual object CreateInstance(Type type, ICollection? arguments, string? name, bool addToContainer)
    {
        ArgumentNullException.ThrowIfNull(type);
        var args = arguments?.Cast<object?>().ToArray() ?? [];
        IContainer? container = addToContainer ? Container : null;
        if (name != null && !PreserveNames && container?.Components[name] != null) name = null;
        if (container is IDesignerHost host && typeof(IComponent).IsAssignableFrom(type) && args.Length == 0)
            return name == null ? host.CreateComponent(type) : host.CreateComponent(type, name);
        if (args.Length == 0 && container != null && type.GetConstructor(Type.EmptyTypes) == null &&
            type.GetConstructor([typeof(IContainer)]) != null) args = [container];
        object instance;
        try
        {
            instance = Activator.CreateInstance(type, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, args, Globalization.CultureInfo.InvariantCulture) ??
                throw new SerializationException($"Cannot instantiate {type}.");
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
        if (container != null && instance is IComponent component)
        {
            if (component.Site?.Container != container) container.Add(component, name);
            else if (name != null) component.Site.Name = name;
        }
        return instance;
    }

    public Type? GetRuntimeType(string typeName) => GetType(typeName);
    protected virtual Type? GetType(string typeName)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        if (GetService(typeof(ITypeResolutionService)) is ITypeResolutionService service &&
            service.GetType(typeName, false) is { } resolved) return resolved;
        if (Type.GetType(typeName, false) is { } type) return type;
        if (GetService(typeof(IDesignerHost)) is IDesignerHost host) return host.GetType(typeName);
        return null;
    }
    Type? IDesignerSerializationManager.GetType(string typeName) { _ = Active; return GetType(typeName); }

    void IDesignerSerializationManager.AddSerializationProvider(IDesignerSerializationProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _providers.Add(provider);
        _session?.Serializers.Clear();
    }
    void IDesignerSerializationManager.RemoveSerializationProvider(IDesignerSerializationProvider provider)
    {
        _providers.Remove(provider);
        _session?.Serializers.Clear();
    }

    public object? GetSerializer(Type? objectType, Type serializerType)
    {
        ArgumentNullException.ThrowIfNull(serializerType);
        var key = (objectType, serializerType);
        if (_session != null && _session.Serializers.TryGetValue(key, out var cached)) return cached;
        object? current = null;
        if (objectType != null)
        {
            foreach (var attribute in TypeDescriptor.GetAttributes(objectType).OfType<DesignerSerializerAttribute>())
            {
                if (attribute.SerializerBaseTypeName?.Split(',')[0] != serializerType.FullName) continue;
                if (attribute.SerializerTypeName is string name && Resolve(name) is { } type && serializerType.IsAssignableFrom(type))
                {
                    current = Activator.CreateInstance(type, true);
                    break;
                }
            }
        }
        var providers = _providers.AsEnumerable().Reverse().ToList();
        if (serializerType.GetCustomAttribute<DefaultSerializationProviderAttribute>() is { } attr &&
            Resolve(attr.ProviderTypeName) is { } providerType && Activator.CreateInstance(providerType, true) is IDesignerSerializationProvider fallback)
            providers.Add(fallback);
        // Providers can wrap the default serializer, including another provider's result.
        for (int pass = 0; pass <= providers.Count; pass++)
        {
            var before = current;
            foreach (var provider in providers)
            {
                var result = provider.GetSerializer(this, current, objectType, serializerType);
                if (result != null && serializerType.IsInstanceOfType(result)) current = result;
            }
            if (ReferenceEquals(current, before)) break;
        }
        if (_session != null) _session.Serializers[key] = current;
        return current;

        Type? Resolve(string name) => GetType(name) ?? typeof(DesignerSerializationManager).Assembly.GetType(name.Split(',')[0]);
    }
}
