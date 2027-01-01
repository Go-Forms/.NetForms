using System.Runtime.ExceptionServices;

namespace System.ComponentModel.Design.Serialization;

public abstract class BasicDesignerLoader : DesignerLoader, IDesignerLoaderService
{
    [Flags]
    protected enum ReloadOptions { Default = 0, ModifyOnError = 1, Force = 2, NoFlush = 4 }

    private IDesignerLoaderHost? _host;
    private DesignerSerializationManager? _manager;
    private IDisposable? _session;
    private string? _className;
    private object? _properties;
    private ArrayList _errors = new();
    private int _dependencies;
    private bool _failed;
    private bool _modified;
    private bool _notifications;
    private bool _loaded;
    private bool _flushing;
    private bool _unloading;
    private bool _disposed;
    private ReloadOptions _reload;

    protected BasicDesignerLoader() { }
    public override bool Loading => _dependencies != 0;
    protected bool ReloadPending { get; private set; }
    protected IDesignerLoaderHost LoaderHost => _host ?? throw new InvalidOperationException("The designer loader has not been initialized.");
    protected object? GetService(Type serviceType) => LoaderHost.GetService(serviceType);

    protected object? PropertyProvider
    {
        get => _properties;
        set
        {
            _properties = value;
            if (_manager != null) _manager.PropertyProvider = value;
        }
    }

    protected virtual bool Modified
    {
        get => _modified;
        set
        {
            if (_modified == value) return;
            if (value) OnModifying();
            _modified = value;
        }
    }

    protected virtual void OnModifying() { }
    protected virtual void Initialize()
    {
        if (GetService(typeof(IDesignerLoaderService)) == null)
            LoaderHost.AddService(typeof(IDesignerLoaderService), this);
        if (GetService(typeof(IDesignerSerializationManager)) == null)
            LoaderHost.AddService(typeof(IDesignerSerializationManager), _manager!);
    }

    public override void BeginLoad(IDesignerLoaderHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Loading || _flushing || _host != null && !ReferenceEquals(_host, host))
            throw new InvalidOperationException("The loader is already attached to a designer.");
        if (_host == null)
        {
            _host = host;
            _manager = new DesignerSerializationManager(host) { Container = host.Container, PropertyProvider = PropertyProvider };
            Initialize();
        }
        _errors = new ArrayList();
        _dependencies = 1;
        _className = null;
        _failed = false;
        _unloading = false;
        try
        {
            _session = _manager!.CreateSession();
            OnBeginLoad();
            PerformLoad(_manager);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _errors.Add(ex);
            _failed = true;
            _dependencies = 1;
        }
        CompleteDependency();
    }

    protected virtual void OnBeginLoad() => EnableComponentNotification(false);
    protected abstract void PerformLoad(IDesignerSerializationManager serializationManager);

    void IDesignerLoaderService.AddLoadDependency() => _dependencies++;

    void IDesignerLoaderService.DependentLoadComplete(bool successful, ICollection? errorCollection)
    {
        if (!Loading) throw new InvalidOperationException("No outstanding load dependency.");
        if (!successful) _failed = true;
        if (errorCollection is { Count: > 0 }) _errors.AddRange(errorCollection);
        CompleteDependency();
    }

    private void CompleteDependency()
    {
        if (--_dependencies != 0) return;
        try
        {
            if (_session != null) _errors.AddRange(_manager!.Errors);
            _session?.Dispose();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _errors.Add(ex); }
        finally { _session = null; }
        _loaded = !_failed && (_errors.Count == 0 || LoaderHost is IDesignerLoaderHost2 { IgnoreErrorsDuringReload: true });
        OnEndLoad(_loaded, _errors);
    }

    protected virtual void OnEndLoad(bool successful, ICollection errors)
    {
        Modified = false;
        EnableComponentNotification(successful);
        LoaderHost.EndLoad(_className ?? LoaderHost.RootComponent?.Site?.Name ?? string.Empty, successful, errors);
    }

    protected virtual void OnBeginUnload() { }
    protected void SetBaseComponentClassName(string name) => _className = name;

    protected virtual bool EnableComponentNotification(bool enable)
    {
        bool previous = _notifications;
        if (previous == enable || _host?.GetService(typeof(IComponentChangeService)) is not IComponentChangeService changes)
            return previous;
        _notifications = enable;
        if (enable)
        {
            changes.ComponentAdded += OnChange;
            changes.ComponentRemoved += OnChange;
            changes.ComponentChanged += OnChange;
            changes.ComponentRename += OnChange;
        }
        else
        {
            changes.ComponentAdded -= OnChange;
            changes.ComponentRemoved -= OnChange;
            changes.ComponentChanged -= OnChange;
            changes.ComponentRename -= OnChange;
        }
        return previous;
    }

    private void OnChange(object? sender, EventArgs e)
    {
        if (_loaded && !Loading && !_flushing && !_unloading && !_disposed && _host is not DesignerHost { Clearing: true })
            Modified = true;
    }

    public override void Flush()
    {
        if (_manager == null || !Modified || Loading || _flushing || _disposed) return;
        var errors = new ArrayList();
        _flushing = true;
        try
        {
            using var session = _manager.CreateSession();
            try { PerformFlush(_manager); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { errors.Add(ex); }
            errors.AddRange(_manager.Errors);
        }
        finally { _flushing = false; }
        if (errors.Count == 0) Modified = false;
        else ReportFlushErrors(errors);
    }

    protected abstract void PerformFlush(IDesignerSerializationManager serializationManager);

    protected virtual void ReportFlushErrors(ICollection errors)
    {
        if (errors.Count == 0) return;
        if (errors.Cast<object>().First() is Exception exception) ExceptionDispatchInfo.Capture(exception).Throw();
        throw new InvalidOperationException(string.Join(Environment.NewLine, errors.Cast<object>()));
    }

    protected virtual bool IsReloadNeeded() => true;

    bool IDesignerLoaderService.Reload()
    {
        if (_disposed || ReloadPending || Loading) return false;
        Reload(ReloadOptions.Force);
        return true;
    }

    protected void Reload(ReloadOptions flags)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _reload |= flags;
        if (ReloadPending) return;
        ReloadPending = true;
        Application.Idle += OnIdle;
    }

    private void OnIdle(object? sender, EventArgs e)
    {
        if (Loading || _flushing || _host == null || _host.InTransaction) return;
        Application.Idle -= OnIdle;
        ReloadPending = false;
        var flags = _reload;
        _reload = ReloadOptions.Default;
        try
        {
            if (!flags.HasFlag(ReloadOptions.Force) && !IsReloadNeeded()) return;
            if (!flags.HasFlag(ReloadOptions.NoFlush)) Flush();
            _unloading = true;
            OnBeginUnload();
            _host.Reload();
            if (!_loaded && !Loading && flags.HasFlag(ReloadOptions.ModifyOnError)) Modified = true;
        }
        catch
        {
            _unloading = false;
            if (flags.HasFlag(ReloadOptions.ModifyOnError)) Modified = true;
            throw;
        }
    }

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Application.Idle -= OnIdle;
        ReloadPending = false;
        _session?.Dispose();
        _session = null;
        _dependencies = 0;
        if (_host == null) return;
        if (!_unloading) OnBeginUnload();
        EnableComponentNotification(false);
        if (GetService(typeof(IDesignerSerializationManager)) == _manager)
            _host.RemoveService(typeof(IDesignerSerializationManager));
        if (GetService(typeof(IDesignerLoaderService)) == this)
            _host.RemoveService(typeof(IDesignerLoaderService));
        _manager = null;
        _host = null;
    }
}
