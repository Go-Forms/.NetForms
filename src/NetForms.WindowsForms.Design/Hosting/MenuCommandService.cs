namespace System.ComponentModel.Design;

public enum MenuCommandsChangedType { CommandAdded, CommandRemoved, CommandChanged }
public delegate void MenuCommandsChangedEventHandler(object? sender, MenuCommandsChangedEventArgs e);

public class MenuCommandsChangedEventArgs(MenuCommandsChangedType changeType, MenuCommand? command) : EventArgs
{
    public MenuCommandsChangedType ChangeType { get; } = changeType;
    public MenuCommand? Command { get; } = command;
}

public class MenuCommandService : IMenuCommandService, IDisposable
{
    private readonly Dictionary<Guid, List<MenuCommand>> _groups = new();
    private readonly DesignerVerbCollection _global = new();
    private readonly IServiceProvider? _provider;
    private readonly ISelectionService? _selection;
    private DesignerVerbCollection? _verbs;
    private bool _disposed;

    public MenuCommandService(IServiceProvider? serviceProvider)
    {
        _provider = serviceProvider;
        _selection = GetService(typeof(ISelectionService)) as ISelectionService;
        if (_selection != null) _selection.SelectionChanged += SelectionChanged;
    }

    protected object? GetService(Type serviceType) => _provider?.GetService(serviceType);
    public event MenuCommandsChangedEventHandler? MenuCommandsChanged;

    protected virtual void OnCommandsChanged(MenuCommandsChangedEventArgs e) => MenuCommandsChanged?.Invoke(this, e);

    public virtual void AddCommand(MenuCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var id = command.CommandID ?? throw new ArgumentException("Command ID is missing.", nameof(command));
        if (FindCommand(id) != null) throw new ArgumentException("The command ID is already registered.", nameof(command));
        if (!_groups.TryGetValue(id.Guid, out var group)) _groups[id.Guid] = group = new();
        group.Add(command);
        command.CommandChanged += Changed;
        OnCommandsChanged(new MenuCommandsChangedEventArgs(MenuCommandsChangedType.CommandAdded, command));
    }

    public virtual void RemoveCommand(MenuCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.CommandID is not { } id || !_groups.TryGetValue(id.Guid, out var group) || !group.Remove(command)) return;
        if (group.Count == 0) _groups.Remove(id.Guid);
        command.CommandChanged -= Changed;
        OnCommandsChanged(new MenuCommandsChangedEventArgs(MenuCommandsChangedType.CommandRemoved, command));
    }

    public virtual void AddVerb(DesignerVerb verb)
    {
        ArgumentNullException.ThrowIfNull(verb);
        if (_global.Contains(verb)) return;
        _global.Add(verb);
        _verbs = null;
        verb.CommandChanged += Changed;
        OnCommandsChanged(new MenuCommandsChangedEventArgs(MenuCommandsChangedType.CommandAdded, verb));
    }

    public virtual void RemoveVerb(DesignerVerb verb)
    {
        ArgumentNullException.ThrowIfNull(verb);
        if (!_global.Contains(verb)) return;
        _global.Remove(verb);
        _verbs = null;
        verb.CommandChanged -= Changed;
        OnCommandsChanged(new MenuCommandsChangedEventArgs(MenuCommandsChangedType.CommandRemoved, verb));
    }

    private void Changed(object? sender, EventArgs e) =>
        OnCommandsChanged(new MenuCommandsChangedEventArgs(MenuCommandsChangedType.CommandChanged, sender as MenuCommand));

    private void SelectionChanged(object? sender, EventArgs e)
    {
        _verbs = null;
        Changed(null, e);
    }

    public virtual DesignerVerbCollection Verbs
    {
        get { EnsureVerbs(); return _verbs!; }
    }

    protected void EnsureVerbs()
    {
        if (_verbs != null) return;
        _verbs = new DesignerVerbCollection();
        var host = GetService(typeof(IDesignerHost)) as IDesignerHost;
        var component = _selection?.PrimarySelection as IComponent;
        if (component == null || component == host?.RootComponent) _verbs.AddRange(_global);
        if (component == null || _selection?.SelectionCount != 1) return;
        if (GetService(typeof(DesignerActionService)) is DesignerActionService service)
        {
            foreach (DesignerActionList list in service.GetComponentActions(component))
            foreach (DesignerActionMethodItem item in list.GetSortedActionItems().OfType<DesignerActionMethodItem>())
                if (item.IncludeAsDesignerVerb && !string.IsNullOrEmpty(item.DisplayName))
                    Append(new DesignerVerb(item.DisplayName, (_, _) => item.Invoke()));
        }
        if (host?.GetDesigner(component)?.Verbs is { } verbs)
            foreach (DesignerVerb verb in verbs) Append(verb);

        void Append(DesignerVerb verb)
        {
            for (int i = 0; i < _verbs.Count; i++)
                if (string.Equals(_verbs[i]?.Text, verb.Text, StringComparison.OrdinalIgnoreCase)) { _verbs[i] = verb; return; }
            _verbs.Add(verb);
        }
    }

    protected ICollection? GetCommandList(Guid guid) => _groups.GetValueOrDefault(guid);
    public MenuCommand? FindCommand(CommandID commandID)
    {
        ArgumentNullException.ThrowIfNull(commandID);
        return FindCommand(commandID.Guid, commandID.ID);
    }

    protected MenuCommand? FindCommand(Guid guid, int id)
    {
        if (_groups.TryGetValue(guid, out var group))
            foreach (var command in group)
                if (command.CommandID?.ID == id) return command;
        int next = StandardCommands.VerbFirst.ID;
        foreach (DesignerVerb verb in Verbs)
        {
            var command = verb.CommandID;
            if (command == null || guid != command.Guid) continue;
            int number = command.Equals(StandardCommands.VerbFirst) ? next++ : command.ID;
            if (number == id) return verb;
        }
        return null;
    }

    public virtual bool GlobalInvoke(CommandID commandID)
    {
        if (FindCommand(commandID) is not { } command) return false;
        command.Invoke();
        return true;
    }

    public virtual bool GlobalInvoke(CommandID commandId, object? arg)
    {
        if (FindCommand(commandId) is not { } command) return false;
        command.Invoke(arg!);
        return true;
    }

    public virtual void ShowContextMenu(CommandID menuID, int x, int y)
    {
        if (FindCommand(menuID) is { } handler) { handler.Invoke(new Point(x, y)); return; }
        if (GetService(typeof(DesignSurface)) is not DesignSurface { IsLoaded: true } surface || surface.View is not Control view) return;
        var menu = new ContextMenuStrip();
        foreach (DesignerVerb verb in Verbs)
        {
            if (!verb.Supported || !verb.Visible) continue;
            var item = new ToolStripMenuItem(verb.Text, null, (_, _) => verb.Invoke()) { Enabled = verb.Enabled, Checked = verb.Checked };
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0) { menu.Dispose(); return; }
        menu.Closed += (_, _) => menu.Dispose();
        menu.Show(view, view.PointToClient(new Point(x, y)));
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
        if (_selection != null) _selection.SelectionChanged -= SelectionChanged;
        foreach (var command in _groups.Values.SelectMany(g => g)) command.CommandChanged -= Changed;
        foreach (DesignerVerb verb in _global) verb.CommandChanged -= Changed;
        _groups.Clear();
        _global.Clear();
        _verbs = null;
    }
}
