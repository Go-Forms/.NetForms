namespace System.Windows.Forms.Design
{
    public enum ComponentActionsType { All, Component, Service }
}

namespace System.ComponentModel.Design
{
    public enum DesignerActionListsChangedType { ActionListsAdded, ActionListsRemoved }
    public delegate void DesignerActionListsChangedEventHandler(object? sender, DesignerActionListsChangedEventArgs e);

    public class DesignerActionListsChangedEventArgs(object relatedObject, DesignerActionListsChangedType changeType,
        DesignerActionListCollection actionLists) : EventArgs
    {
        public object RelatedObject { get; } = relatedObject;
        public DesignerActionListsChangedType ChangeType { get; } = changeType;
        public DesignerActionListCollection ActionLists { get; } = actionLists;
    }

    public class DesignerActionService : IDisposable
    {
        private readonly Dictionary<IComponent, DesignerActionListCollection> _lists = new(ReferenceEqualityComparer.Instance);
        private readonly IServiceProvider? _provider;
        private readonly IComponentChangeService? _changes;
        private bool _disposed;

        public DesignerActionService(IServiceProvider? serviceProvider)
        {
            _provider = serviceProvider;
            if (serviceProvider?.GetService(typeof(IServiceContainer)) is IServiceContainer container)
                container.AddService(typeof(DesignerActionService), this);
            _changes = serviceProvider?.GetService(typeof(IComponentChangeService)) as IComponentChangeService;
            if (_changes != null) _changes.ComponentRemoved += Removed;
        }

        public event DesignerActionListsChangedEventHandler? DesignerActionListsChanged;

        public void Add(IComponent comp, DesignerActionList actionList)
        {
            ArgumentNullException.ThrowIfNull(actionList);
            Add(comp, new DesignerActionListCollection([actionList]));
        }

        public void Add(IComponent comp, DesignerActionListCollection designerActionListCollection)
        {
            ArgumentNullException.ThrowIfNull(comp);
            ArgumentNullException.ThrowIfNull(designerActionListCollection);
            if (!_lists.TryGetValue(comp, out var lists)) _lists[comp] = lists = new();
            lists.AddRange(designerActionListCollection);
            Notify(comp, DesignerActionListsChangedType.ActionListsAdded);
        }

        public bool Contains(IComponent comp) => _lists.ContainsKey(comp);
        public void Clear()
        {
            foreach (var component in _lists.Keys.ToArray()) Remove(component);
        }

        public void Remove(IComponent comp)
        {
            if (_lists.Remove(comp)) Notify(comp, DesignerActionListsChangedType.ActionListsRemoved);
        }

        public void Remove(DesignerActionList actionList)
        {
            ArgumentNullException.ThrowIfNull(actionList);
            foreach (var component in _lists.Keys.ToArray()) Remove(component, actionList);
        }

        public void Remove(IComponent comp, DesignerActionList actionList)
        {
            if (!_lists.TryGetValue(comp, out var lists) || !lists.Contains(actionList)) return;
            while (lists.Contains(actionList)) lists.Remove(actionList);
            Notify(comp, DesignerActionListsChangedType.ActionListsRemoved);
        }

        private void Removed(object? sender, ComponentEventArgs e)
        {
            if (e.Component != null) Remove(e.Component);
        }

        private void Notify(IComponent component, DesignerActionListsChangedType type) =>
            DesignerActionListsChanged?.Invoke(this, new DesignerActionListsChangedEventArgs(component, type, GetComponentActions(component)));

        public DesignerActionListCollection GetComponentActions(IComponent component) =>
            GetComponentActions(component, ComponentActionsType.All);

        public virtual DesignerActionListCollection GetComponentActions(IComponent component, ComponentActionsType type)
        {
            ArgumentNullException.ThrowIfNull(component);
            var result = new DesignerActionListCollection();
            if (type is ComponentActionsType.Component or ComponentActionsType.All) GetComponentDesignerActions(component, result);
            if (type is ComponentActionsType.Service or ComponentActionsType.All) GetComponentServiceActions(component, result);
            return result;
        }

        protected virtual void GetComponentDesignerActions(IComponent component, DesignerActionListCollection actionLists)
        {
            if (component.Site?.GetService(typeof(DesignerCommandSet)) is not DesignerCommandSet commands) return;
            if (commands.ActionLists is { } lists) AppendVisible(lists, actionLists);
            if (actionLists.Count == 0 && commands.Verbs is { Count: > 0 } verbs)
                AppendVisible(new DesignerActionListCollection([new VerbList(component, verbs)]), actionLists);
        }

        protected virtual void GetComponentServiceActions(IComponent component, DesignerActionListCollection actionLists)
        {
            if (_lists.TryGetValue(component, out var lists)) AppendVisible(lists, actionLists);
        }

        private static void AppendVisible(DesignerActionListCollection source, DesignerActionListCollection target)
        {
            foreach (DesignerActionList list in source)
                if (list.GetSortedActionItems() is { Count: > 0 }) target.Add(list);
        }

        private sealed class VerbList(IComponent component, DesignerVerbCollection verbs) : DesignerActionList(component)
        {
            public override DesignerActionItemCollection GetSortedActionItems()
            {
                var items = new DesignerActionItemCollection();
                foreach (DesignerVerb verb in verbs)
                    if (verb.Supported && verb.Visible && verb.Enabled) items.Add(new VerbItem(this, verb));
                return items;
            }
        }

        private sealed class VerbItem(DesignerActionList owner, DesignerVerb verb)
            : DesignerActionMethodItem(owner, verb.Text, verb.Text, null, verb.Description, true)
        {
            public override void Invoke() => verb.Invoke();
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
            if (_changes != null) _changes.ComponentRemoved -= Removed;
            _lists.Clear();
            if (_provider?.GetService(typeof(IServiceContainer)) is IServiceContainer container &&
                ReferenceEquals(container.GetService(typeof(DesignerActionService)), this))
                container.RemoveService(typeof(DesignerActionService));
        }
    }

    public enum DesignerActionUIStateChangeType { Show, Hide, Refresh }
    public delegate void DesignerActionUIStateChangeEventHandler(object? sender, DesignerActionUIStateChangeEventArgs e);

    public class DesignerActionUIStateChangeEventArgs(object relatedObject, DesignerActionUIStateChangeType changeType) : EventArgs
    {
        public object RelatedObject { get; } = relatedObject;
        public DesignerActionUIStateChangeType ChangeType { get; } = changeType;
    }

    public sealed class DesignerActionUIService : IDisposable
    {
        private IServiceProvider? _provider;
        internal DesignerActionUIService(IServiceProvider provider) => _provider = provider;
        public event DesignerActionUIStateChangeEventHandler? DesignerActionUIStateChange;
        public void ShowUI(IComponent component) => Notify(component, DesignerActionUIStateChangeType.Show);
        public void HideUI(IComponent component) => Notify(component, DesignerActionUIStateChangeType.Hide);
        public void Refresh(IComponent component) => Notify(component, DesignerActionUIStateChangeType.Refresh);

        private void Notify(IComponent component, DesignerActionUIStateChangeType type)
        {
            ArgumentNullException.ThrowIfNull(component);
            if (_provider != null) DesignerActionUIStateChange?.Invoke(this, new DesignerActionUIStateChangeEventArgs(component, type));
        }

        public bool ShouldAutoShow(IComponent component)
        {
            if (_provider?.GetService(typeof(DesignerActionService)) is not DesignerActionService actions) return false;
            if (_provider.GetService(typeof(IDesignerOptionService)) is IDesignerOptionService options &&
                options.GetOptionValue("DesignerOptions", "ObjectBoundSmartTagAutoShow") is false) return false;
            return actions.GetComponentActions(component).Cast<DesignerActionList>().Any(l => l.AutoShow);
        }

        public void Dispose()
        {
            _provider = null;
            DesignerActionUIStateChange = null;
        }
    }
}
