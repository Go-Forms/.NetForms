namespace System.ComponentModel.Design;

public delegate void ActiveDesignSurfaceChangedEventHandler(object? sender, ActiveDesignSurfaceChangedEventArgs e);
public delegate void DesignSurfaceEventHandler(object? sender, DesignSurfaceEventArgs e);

public class ActiveDesignSurfaceChangedEventArgs(DesignSurface? oldSurface, DesignSurface? newSurface) : EventArgs
{
    public DesignSurface? OldSurface { get; } = oldSurface;
    public DesignSurface? NewSurface { get; } = newSurface;
}

public class DesignSurfaceEventArgs(DesignSurface surface) : EventArgs
{
    public DesignSurface Surface { get; } = surface;
}

public sealed class DesignSurfaceCollection : ICollection
{
    private readonly List<DesignSurface> _items;
    internal DesignSurfaceCollection(List<DesignSurface> items) => _items = items;
    public DesignSurface this[int index] => _items[index];
    public int Count => _items.Count;
    public void CopyTo(DesignSurface[] array, int index) => _items.CopyTo(array, index);
    public IEnumerator GetEnumerator() => _items.GetEnumerator();
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
}

public class DesignSurfaceManager : IServiceProvider, IDisposable
{
    private readonly List<DesignSurface> _surfaces = new();
    private readonly DesignerEvents _events;
    private DesignSurface? _active;
    private bool _disposed;

    public DesignSurfaceManager() : this(null) { }
    public DesignSurfaceManager(IServiceProvider? parentProvider)
    {
        ServiceContainer = new ServiceContainer(parentProvider);
        DesignSurfaces = new DesignSurfaceCollection(_surfaces);
        _events = new DesignerEvents(this);
        ServiceContainer.AddService(typeof(IDesignerEventService), _events);
    }

    protected ServiceContainer ServiceContainer { get; }
    public object? GetService(Type serviceType) => ServiceContainer.GetService(serviceType);
    public DesignSurfaceCollection DesignSurfaces { get; }
    public event ActiveDesignSurfaceChangedEventHandler? ActiveDesignSurfaceChanged;
    public event DesignSurfaceEventHandler? DesignSurfaceCreated;
    public event DesignSurfaceEventHandler? DesignSurfaceDisposed;
    public event EventHandler? SelectionChanged;

    public virtual DesignSurface? ActiveDesignSurface
    {
        get => _active;
        set
        {
            if (_active == value) return;
            var old = _active;
            _active = value;
            ActiveDesignSurfaceChanged?.Invoke(this, new ActiveDesignSurfaceChangedEventArgs(old, value));
            _events.Activate(old, value);
            if (old?.ComponentContainer is DesignerHost previous) previous.SetActive(false);
            if (value?.ComponentContainer is DesignerHost next) next.SetActive(true);
            NotifySelection();
        }
    }

    public DesignSurface CreateDesignSurface() => CreateDesignSurface(this);
    public DesignSurface CreateDesignSurface(IServiceProvider? parentProvider)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        DesignSurface surface = CreateDesignSurfaceCore(parentProvider ?? this);
        _surfaces.Add(surface);
        surface.Disposed += RemoveSurface;
        if (surface.GetService(typeof(ISelectionService)) is ISelectionService selection)
            selection.SelectionChanged += OnSelection;
        DesignSurfaceCreated?.Invoke(this, new DesignSurfaceEventArgs(surface));
        _events.Created(surface);
        return surface;
    }

    protected virtual DesignSurface CreateDesignSurfaceCore(IServiceProvider parentProvider) => new(parentProvider);

    private void RemoveSurface(object? sender, EventArgs e)
    {
        if (sender is not DesignSurface surface || !_surfaces.Contains(surface)) return;
        surface.Disposed -= RemoveSurface;
        if (surface.ComponentContainer is DesignerHost host)
            host.Selection.SelectionChanged -= OnSelection;
        DesignSurfaceDisposed?.Invoke(this, new DesignSurfaceEventArgs(surface));
        _events.Disposed(surface);
        _surfaces.Remove(surface);
        if (_active == surface) ActiveDesignSurface = null;
    }

    private void OnSelection(object? sender, EventArgs e)
    {
        if (_active?.GetService(typeof(ISelectionService)) == sender) NotifySelection();
    }

    private void NotifySelection()
    {
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        _events.Selected();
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
        foreach (var surface in _surfaces.ToArray()) surface.Dispose();
        ActiveDesignSurface = null;
        ServiceContainer.Dispose();
    }

    private sealed class DesignerEvents(DesignSurfaceManager owner) : IDesignerEventService
    {
        private static IDesignerHost? Host(DesignSurface? surface) => surface?.ComponentContainer as IDesignerHost;
        public IDesignerHost? ActiveDesigner => Host(owner.ActiveDesignSurface);
        public DesignerCollection Designers => new(owner._surfaces.Select(s => Host(s)!).ToArray());
        public event ActiveDesignerEventHandler? ActiveDesignerChanged;
        public event DesignerEventHandler? DesignerCreated;
        public event DesignerEventHandler? DesignerDisposed;
        public event EventHandler? SelectionChanged;
        internal void Created(DesignSurface surface) => DesignerCreated?.Invoke(this, new DesignerEventArgs(Host(surface)!));
        internal void Disposed(DesignSurface surface) => DesignerDisposed?.Invoke(this, new DesignerEventArgs(Host(surface)!));
        internal void Activate(DesignSurface? from, DesignSurface? to) =>
            ActiveDesignerChanged?.Invoke(this, new ActiveDesignerEventArgs(Host(from), Host(to)));
        internal void Selected() => SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
