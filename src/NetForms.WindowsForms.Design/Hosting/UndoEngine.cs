using System.Globalization;

namespace System.ComponentModel.Design;

/// <summary>Groups component notifications and designer transactions into reversible units.</summary>
public abstract partial class UndoEngine : IDisposable
{
    private readonly IServiceProvider _provider;
    private readonly IDesignerHost _host;
    private readonly ComponentSerializationService _serializer;
    private readonly IComponentChangeService _changes;
    private readonly Stack<UndoUnit> _transactions = new();
    private UndoUnit? _pending;
    private bool _enabled = true;
    private bool _disposed;

    protected UndoEngine(IServiceProvider provider)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _host = (IDesignerHost)GetRequiredService(typeof(IDesignerHost));
        _changes = (IComponentChangeService)GetRequiredService(typeof(IComponentChangeService));
        _serializer = (ComponentSerializationService)GetRequiredService(typeof(ComponentSerializationService));
        _host.TransactionOpening += Opening;
        _host.TransactionClosed += Closed;
        _changes.ComponentAdding += Adding;
        _changes.ComponentAdded += Added;
        _changes.ComponentRemoving += Removing;
        _changes.ComponentRemoved += Removed;
        _changes.ComponentChanging += Changing;
        _changes.ComponentChanged += Changed;
        _changes.ComponentRename += Renamed;
    }

    protected abstract void AddUndoUnit(UndoUnit unit);
    protected virtual UndoUnit CreateUndoUnit(string name, bool primary) => new(this, name);
    protected virtual void DiscardUndoUnit(UndoUnit unit) { }
    protected object? GetService(Type serviceType) => _provider.GetService(serviceType);
    protected object GetRequiredService(Type serviceType) => GetService(serviceType) ??
        throw new InvalidOperationException($"Undo requires a '{serviceType.FullName}' service.");

    public bool UndoInProgress { get; private set; }
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            if (!value) DiscardPending();
        }
    }

    public event EventHandler? Undoing;
    public event EventHandler? Undone;
    protected virtual void OnUndoing(EventArgs e) => Undoing?.Invoke(this, e);
    protected virtual void OnUndone(EventArgs e) => Undone?.Invoke(this, e);

    private bool Recording => Enabled && !_disposed && !UndoInProgress && !_host.Loading &&
        _host is not DesignerHost { Clearing: true };
    private static bool Russian => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
    private static string Name(object? value) => (value as IComponent)?.Site?.Name is { Length: > 0 } name
        ? name : value?.GetType().Name ?? string.Empty;

    private void Opening(object? sender, EventArgs e)
    {
        if (!Recording) return;
        Finish();
        _transactions.Push(CreateUndoUnit(_host.TransactionDescription, _transactions.Count == 0));
    }

    private void Closed(object? sender, DesignerTransactionCloseEventArgs e)
    {
        if (!Recording || !_transactions.TryPop(out var unit)) return;
        unit.Close();
        if (!e.TransactionCommitted)
        {
            try { if (!unit.IsEmpty) unit.Undo(); }
            finally { DiscardUndoUnit(unit); }
        }
        else Publish(unit);
    }

    private void Publish(UndoUnit unit)
    {
        if (unit.IsEmpty) DiscardUndoUnit(unit);
        else if (_transactions.TryPeek(out var parent)) parent.Append(unit);
        else AddUndoUnit(unit);
    }

    private UndoUnit? Current => _transactions.TryPeek(out var unit) ? unit : _pending;
    private UndoUnit Begin(string name) => Current ?? (_pending = CreateUndoUnit(name, true));

    private void Finish()
    {
        if (_pending is not { } unit) return;
        _pending = null;
        unit.Close();
        Publish(unit);
    }

    private void Adding(object? sender, ComponentEventArgs e)
    {
        if (Recording) Begin((Russian ? "Добавить " : "Add ") + Name(e.Component)).ComponentAdding(e);
    }

    private void Added(object? sender, ComponentEventArgs e)
    {
        if (!Recording) return;
        Current?.ComponentAdded(e);
        Finish();
    }

    private void Removing(object? sender, ComponentEventArgs e)
    {
        if (Recording) Begin((Russian ? "Удалить " : "Remove ") + Name(e.Component)).ComponentRemoving(e);
    }

    private void Removed(object? sender, ComponentEventArgs e)
    {
        if (!Recording) return;
        Current?.ComponentRemoved(e);
        Finish();
    }

    private void Changing(object? sender, ComponentChangingEventArgs e)
    {
        if (!Recording) return;
        string target = Name(e.Component) + (e.Member == null ? "" : "." + e.Member.Name);
        Begin((Russian ? "Изменить " : "Change ") + target).ComponentChanging(e);
    }

    private void Changed(object? sender, ComponentChangedEventArgs e)
    {
        if (!Recording) return;
        Current?.ComponentChanged(e);
        Finish();
    }

    private void Renamed(object? sender, ComponentRenameEventArgs e)
    {
        if (!Recording) return;
        bool created = Current == null;
        Begin(Russian ? $"Переименовать {e.OldName} в {e.NewName}" : $"Rename {e.OldName} to {e.NewName}").ComponentRename(e);
        if (created) Finish();
    }

    private void DiscardPending()
    {
        if (_pending != null) DiscardUndoUnit(_pending);
        _pending = null;
        while (_transactions.TryPop(out var unit)) DiscardUndoUnit(unit);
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
        _host.TransactionOpening -= Opening;
        _host.TransactionClosed -= Closed;
        _changes.ComponentAdding -= Adding;
        _changes.ComponentAdded -= Added;
        _changes.ComponentRemoving -= Removing;
        _changes.ComponentRemoved -= Removed;
        _changes.ComponentChanging -= Changing;
        _changes.ComponentChanged -= Changed;
        _changes.ComponentRename -= Renamed;
        DiscardPending();
    }
}
