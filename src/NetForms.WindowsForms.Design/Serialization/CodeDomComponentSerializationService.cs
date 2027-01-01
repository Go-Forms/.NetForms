using System.CodeDom;
using System.Globalization;
using System.IO;
using System.Resources;

namespace System.ComponentModel.Design.Serialization;

/// <summary>In-memory snapshots used for copying components and reversing design changes.</summary>
public sealed class CodeDomComponentSerializationService : ComponentSerializationService
{
    private readonly IServiceProvider? _provider;

    public CodeDomComponentSerializationService() { }
    public CodeDomComponentSerializationService(IServiceProvider? provider) => _provider = provider;

    public override SerializationStore CreateStore() => new Store(_provider);

    // .NET 10 disabled formatter-based SerializationStore streams. CodeDOM in a store may invoke
    // constructors and methods, so it must never be accepted here from untrusted bytes.
    public override SerializationStore LoadStore(Stream stream) =>
        throw new PlatformNotSupportedException("Formatter-based serialization stores are not supported.");

    public override void Serialize(SerializationStore store, object value) => Get(store).Record(value, null, false);
    public override void SerializeAbsolute(SerializationStore store, object value) => Get(store).Record(value, null, true);

    public override void SerializeMember(SerializationStore store, object owningObject, MemberDescriptor member) =>
        Get(store).Record(owningObject, member ?? throw new ArgumentNullException(nameof(member)), false);

    public override void SerializeMemberAbsolute(SerializationStore store, object owningObject, MemberDescriptor member) =>
        Get(store).Record(owningObject, member ?? throw new ArgumentNullException(nameof(member)), true);

    public override ICollection Deserialize(SerializationStore store) => Get(store).Read(_provider, null, false, false, false);

    public override ICollection Deserialize(SerializationStore store, IContainer container) =>
        Get(store).Read(_provider, container ?? throw new ArgumentNullException(nameof(container)), false, false, false);

    public override void DeserializeTo(SerializationStore store, IContainer container, bool validateRecycledTypes, bool applyDefaults) =>
        Get(store).Read(_provider, container ?? throw new ArgumentNullException(nameof(container)), true, validateRecycledTypes, applyDefaults);

    private static Store Get(SerializationStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        return store as Store ?? throw new InvalidOperationException("The store belongs to another serialization service.");
    }

    private sealed class Entry
    {
        internal readonly Dictionary<string, (MemberDescriptor Member, bool Absolute)> Members = new(StringComparer.Ordinal);
        internal bool All;
        internal bool Absolute;
    }

    private sealed record Snapshot(string Name, Type Type, bool All, string[] Reset, string[] Clear,
        CodeStatementCollection Code, CodeExpression? Expression);

    private sealed class Provider(IServiceProvider? services, IContainer? container, Resources resources) : IServiceProvider
    {
        public object? GetService(Type type) => type == typeof(IResourceService) ? resources :
            type == typeof(IContainer) ? container : type == typeof(IDesignerHost) ? container as IDesignerHost :
            (container as IServiceProvider)?.GetService(type) ?? services?.GetService(type);
    }

    private sealed class Store(IServiceProvider? services) : SerializationStore
    {
        private Dictionary<object, Entry>? _pending = new(ReferenceEqualityComparer.Instance);
        private readonly ArrayList _errors = new();
        private readonly List<Snapshot> _snapshots = new();
        private readonly Resources _resources = new();
        public override ICollection Errors => ArrayList.ReadOnly(_errors);

        public override void Save(Stream stream) =>
            throw new PlatformNotSupportedException("Formatter-based serialization stores are not supported.");

        internal void Record(object value, MemberDescriptor? member, bool absolute)
        {
            ArgumentNullException.ThrowIfNull(value);
            if (_pending == null) throw new InvalidOperationException("The store is already closed.");
            if (!_pending.TryGetValue(value, out var item)) _pending[value] = item = new Entry();
            if (member == null)
            {
                item.All = true;
                item.Absolute |= absolute;
            }
            else item.Members[member.Name] = (member, absolute);
        }

        public override void Close()
        {
            if (_pending is not { } pending) return;
            _pending = null;
            var container = services?.GetService(typeof(IContainer)) as IContainer;
            var m = new DesignerSerializationManager(new Provider(services, container, _resources));
            using var session = m.CreateSession();
            IDesignerSerializationManager manager = m;
            var serializer = new StoreSerializer();
            // Reserve references before serializing any object. This works when a child is
            // serialized before its parent, and when two properties refer to each other.
            var visited = new HashSet<IContainer>(ReferenceEqualityComparer.Instance);
            foreach (var value in pending.Keys)
            {
                if (value is IComponent { Site.Container: { } sites } && visited.Add(sites))
                    foreach (IComponent component in sites.Components)
                        if (!string.IsNullOrEmpty(component.Site?.Name)) serializer.Reserve(manager, component);
                serializer.Reserve(manager, value);
            }
            foreach (var (value, entry) in pending)
            {
                try { _snapshots.Add(serializer.Capture(manager, value, entry)); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { _errors.Add(ex); }
            }
            _errors.AddRange(m.Errors);
        }

        internal ICollection Read(IServiceProvider? provider, IContainer? container, bool reuse, bool validate, bool applyDefaults)
        {
            Close();
            var m = new DesignerSerializationManager(new Provider(provider, container, _resources))
            {
                Container = container,
                PreserveNames = reuse,
                RecycleInstances = reuse,
                ValidateRecycledTypes = validate
            };
            using var session = m.CreateSession();
            IDesignerSerializationManager manager = m;
            var serializer = new CodeDomSerializer();
            var result = new ArrayList();
            var targets = new Dictionary<Snapshot, object>();
            var state = CodeDomSerializerBase.For(manager);
            foreach (var item in _snapshots)
            {
                var old = container?.Components[item.Name];
                if (old != null && reuse && validate && !item.Type.IsInstanceOfType(old))
                {
                    _errors.Add(new InvalidOperationException($"'{item.Name}' is not a {item.Type.FullName}."));
                    continue;
                }
                try
                {
                    var value = !item.All || reuse && old != null ? old :
                        item.Expression != null ? serializer.Deserialize(manager, item.Expression) :
                        manager.CreateInstance(item.Type, null, item.Name, container != null);
                    if (value == null) continue;
                    state.Locals[item.Name] = value;
                    targets[item] = value;
                    result.Add(value);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { _errors.Add(ex); }
            }
            // References to objects outside this snapshot are resolved against the destination.
            manager.ResolveName += (_, e) => e.Value = container?.Components[e.Name];
            foreach (var value in targets.Values)
            {
                if (value is Control control) control.SuspendLayout();
                if (value is ISupportInitialize init) init.BeginInit();
            }
            try
            {
                foreach (var (item, value) in targets)
                {
                    try
                    {
                        var properties = TypeDescriptor.GetProperties(value);
                        if (applyDefaults)
                            foreach (string name in item.Reset)
                                if (properties[name] is { } property && property.CanResetValue(value)) property.ResetValue(value);
                        foreach (string name in item.Clear)
                        {
                            if (properties[name]?.GetValue(value) is IList { IsFixedSize: false, IsReadOnly: false } list)
                                list.Clear();
                        }
                        foreach (CodeStatement statement in item.Code)
                        {
                            if (!reuse && item.All && container != null && value is IComponent c && c.Site?.Name != item.Name &&
                                statement is CodeAssignStatement { Left: CodePropertyReferenceExpression { PropertyName: "Name" } }) continue;
                            serializer.Execute(manager, statement);
                        }
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { _errors.Add(ex); }
                }
            }
            finally
            {
                foreach (var value in targets.Values.Reverse())
                {
                    if (value is ISupportInitialize init) init.EndInit();
                    if (value is Control control) control.ResumeLayout(false);
                }
            }
            _errors.AddRange(m.Errors);
            return result;
        }
    }

    private sealed class StoreSerializer : CodeDomSerializer
    {
        internal void Reserve(IDesignerSerializationManager manager, object value)
        {
            if (GetExpression(manager, value) == null)
                SetExpression(manager, value, new CodeVariableReferenceExpression(GetUniqueName(manager, value)), true);
        }

        internal Snapshot Capture(IDesignerSerializationManager manager, object value, Entry entry)
        {
            var name = GetUniqueName(manager, value);
            var code = new CodeStatementCollection();
            var reset = new List<string>();
            var clear = new List<string>();
            var serializer = GetSerializer(manager, value) ?? this;
            var events = manager.GetService(typeof(IEventBindingService)) as IEventBindingService;
            CodeExpression? expression = null;
            manager.Context.Push(code);
            try
            {
                if (entry.All)
                {
                    var output = entry.Absolute && serializer.GetType().GetMethod(nameof(SerializeAbsolute))?.DeclaringType != typeof(CodeDomSerializer)
                        ? serializer.SerializeAbsolute(manager, value) : serializer.Serialize(manager, value);
                    if (output is CodeExpression expr) expression = expr;
                    else Append(code, output);
                    foreach (PropertyDescriptor p in TypeDescriptor.GetProperties(value))
                    {
                        if (p.DesignTimeOnly || p.SerializationVisibility == DesignerSerializationVisibility.Hidden) continue;
                        if (p.SerializationVisibility == DesignerSerializationVisibility.Content) clear.Add(p.Name);
                        else if (!p.IsReadOnly && !p.ShouldSerializeValue(value)) reset.Add(p.Name);
                    }
                }
                else
                {
                    foreach (var (member, absolute) in entry.Members.Values)
                    {
                        MemberDescriptor descriptor = member;
                        if (member is PropertyDescriptor property)
                        {
                            if (events?.GetEvent(property) is { } ev) descriptor = ev;
                            else if (property.SerializationVisibility == DesignerSerializationVisibility.Content) clear.Add(property.Name);
                            else if (!property.ShouldSerializeValue(value))
                            {
                                reset.Add(property.Name);
                                continue;
                            }
                        }
                        var statements = absolute ? serializer.SerializeMemberAbsolute(manager, value, descriptor) :
                            serializer.SerializeMember(manager, value, descriptor);
                        if (descriptor is EventDescriptor unbound && absolute && statements.Count == 0)
                            code.Add(new CodeRemoveEventStatement(Target(manager, value), unbound.Name, new CodePrimitiveExpression(null)));
                        Append(code, statements);
                    }
                }
            }
            finally { manager.Context.Pop(); }
            return new Snapshot(name, value.GetType(), entry.All, reset.ToArray(), clear.ToArray(), code, expression);
        }
    }

    // A snapshot must outlive the components it was taken from. Keep private copies of disposable
    // image resources and hand a fresh copy to every repeated paste/redo.
    private sealed class Resources : IResourceService, IResourceWriter, IResourceReader
    {
        private readonly Hashtable _values = new(StringComparer.Ordinal);
        public IResourceReader? GetResourceReader(CultureInfo info) => info.Equals(CultureInfo.InvariantCulture) ? this : null;
        public IResourceWriter GetResourceWriter(CultureInfo info) => this;
        public void AddResource(string name, object? value) => _values[name] = Copy(value);
        public void AddResource(string name, byte[]? value) => AddResource(name, (object?)value);
        public void AddResource(string name, string? value) => AddResource(name, (object?)value);
        public void Close() { }
        public void Generate() { }
        public void Dispose() { }
        public IDictionaryEnumerator GetEnumerator()
        {
            var values = new Hashtable(StringComparer.Ordinal);
            foreach (DictionaryEntry item in _values) values[item.Key] = Copy(item.Value);
            return values.GetEnumerator();
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        private static object? Copy(object? value) => value switch
        {
            ImageListStreamer stream => new ImageListStreamer(stream.Serialize()),
            ICloneable cloneable => cloneable.Clone(),
            _ => value
        };
    }
}
