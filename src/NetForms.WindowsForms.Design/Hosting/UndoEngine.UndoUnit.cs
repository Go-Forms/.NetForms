namespace System.ComponentModel.Design;

public abstract partial class UndoEngine
{
    protected class UndoUnit
    {
        private readonly List<Action> _edits = new();
        private readonly ISelectionService? _selection;
        private Reference[] _selected;
        private bool _closed;

        public UndoUnit(UndoEngine engine, string name)
        {
            UndoEngine = engine ?? throw new ArgumentNullException(nameof(engine));
            Name = name;
            _selection = GetService(typeof(ISelectionService)) as ISelectionService;
            _selected = Selection();
        }

        public string Name { get; }
        public virtual bool IsEmpty => _edits.Count == 0;
        protected UndoEngine UndoEngine { get; }
        private IDesignerHost Host => UndoEngine._host;
        private ComponentSerializationService Serializer => UndoEngine._serializer;
        protected object? GetService(Type serviceType) => UndoEngine.GetService(serviceType);
        public override string ToString() => Name;
        public virtual void Close() => _closed = true;

        // A removal destroys the original instance. A later undo can recreate it under
        // the same name. Always look up the live object before applying an earlier edit.
        private sealed class Reference(IComponent component)
        {
            private readonly string? _name = component.Site?.Name;
            internal IComponent? Resolve(IContainer container) => component.Site?.Container == container ? component :
                string.IsNullOrEmpty(_name) ? null : container.Components[_name];
        }

        private Reference[] Selection() => _selection?.GetSelectedComponents().OfType<IComponent>()
            .Select(c => new Reference(c)).ToArray() ?? [];

        private SerializationStore Save(object target, MemberDescriptor? member)
        {
            var store = Serializer.CreateStore();
            if (member == null) Serializer.SerializeAbsolute(store, target);
            else Serializer.SerializeMemberAbsolute(store, target, member);
            store.Close();
            return store;
        }

        private void Record(Action action)
        {
            if (!_closed) _edits.Add(action);
        }

        internal void Append(UndoUnit child) => Record(child.UndoCore);

        public virtual void ComponentChanging(ComponentChangingEventArgs e)
        {
            ArgumentNullException.ThrowIfNull(e);
            if (_closed || e.Component == null || e.Member?.Name == "Name" && e.Component is IComponent) return;
            var target = e.Component;
            var reference = target is IComponent component ? new Reference(component) : null;
            var member = e.Member;
            if (member is PropertyDescriptor { IsReadOnly: false } property &&
                (property.SerializationVisibility == DesignerSerializationVisibility.Hidden || property.DesignTimeOnly ||
                    (target as IComponent)?.Site?.Name is null or ""))
            {
                object? prior = property.GetValue(target);
                Record(() =>
                {
                    var current = reference?.Resolve(Host.Container) ?? target;
                    var live = TypeDescriptor.GetProperties(current)[property.Name] ?? property;
                    var next = live.GetValue(current);
                    live.SetValue(current, prior);
                    prior = next;
                });
                return;
            }

            var stored = Save(target, member);
            Record(() =>
            {
                var current = reference?.Resolve(Host.Container) ?? target;
                var descriptor = member is PropertyDescriptor p ? TypeDescriptor.GetProperties(current)[p.Name] ?? p : member;
                var next = Save(current, descriptor);
                Serializer.DeserializeTo(stored, Host.Container, true, true);
                stored = next;
            });
        }

        public virtual void ComponentChanged(ComponentChangedEventArgs e) { }

        public virtual void ComponentRename(ComponentRenameEventArgs e)
        {
            ArgumentNullException.ThrowIfNull(e);
            if (e.Component is not IComponent component || e.OldName == e.NewName) return;
            var name = e.OldName;
            var current = e.NewName;
            Record(() =>
            {
                var target = component.Site?.Container == Host.Container ? component :
                    current == null ? null : Host.Container.Components[current];
                if (target?.Site == null) return;
                target.Site.Name = name;
                (name, current) = (current, name);
            });
        }

        public virtual void ComponentAdding(ComponentEventArgs e) { }
        public virtual void ComponentAdded(ComponentEventArgs e)
        {
            ArgumentNullException.ThrowIfNull(e);
            if (e.Component != null) RecordLifetime(e.Component, true);
        }

        public virtual void ComponentRemoving(ComponentEventArgs e)
        {
            ArgumentNullException.ThrowIfNull(e);
            if (e.Component != null) RecordLifetime(e.Component, false);
        }
        public virtual void ComponentRemoved(ComponentEventArgs e) { }

        private void RecordLifetime(IComponent component, bool present)
        {
            if (_closed || component == Host.RootComponent) return;
            var reference = new Reference(component);
            SerializationStore? saved = null;
            Reference? parent = null;
            int index = -1;
            void Capture(IComponent live)
            {
                saved = Save(live, null);
                if (live is Control { Parent: { } owner } child)
                {
                    parent = new Reference(owner);
                    index = owner.Controls.GetChildIndex(child);
                }
                else parent = null;
            }
            if (!present) Capture(component);
            Record(() =>
            {
                if (present)
                {
                    if (reference.Resolve(Host.Container) is not { } target) return;
                    Capture(target);
                    Host.DestroyComponent(target);
                }
                else
                {
                    var copy = Serializer.Deserialize(saved!, Host.Container).OfType<IComponent>().FirstOrDefault();
                    if (copy == null) throw new InvalidOperationException("The component could not be restored.");
                    reference = new Reference(copy);
                    if (copy is Control child && parent?.Resolve(Host.Container) is Control owner)
                    {
                        owner.Controls.Add(child);
                        owner.Controls.SetChildIndex(child, Math.Min(index, owner.Controls.Count - 1));
                    }
                }
                present = !present;
            });
        }

        public void Undo()
        {
            if (UndoEngine.UndoInProgress) throw new InvalidOperationException("An undo operation is already in progress.");
            UndoEngine.UndoInProgress = true;
            try
            {
                UndoEngine.OnUndoing(EventArgs.Empty);
                using var transaction = Host.CreateTransaction(Name);
                var previous = Selection();
                UndoCore();
                _selection?.SetSelectedComponents(_selected.Select(r => r.Resolve(Host.Container)).OfType<IComponent>().ToArray());
                _selected = previous;
                transaction.Commit();
            }
            finally
            {
                UndoEngine.UndoInProgress = false;
                UndoEngine.OnUndone(EventArgs.Empty);
            }
        }

        protected virtual void UndoCore()
        {
            // Each edit exchanges the live and captured state. Reversing the list after
            // replay makes the next call redo the whole group in its original order.
            int index = _edits.Count - 1;
            try
            {
                for (; index >= 0; index--) _edits[index]();
                _edits.Reverse();
            }
            catch
            {
                for (int i = index + 1; i < _edits.Count; i++) _edits[i]();
                throw;
            }
        }
    }
}
