using System.CodeDom;
using System.CodeDom.Compiler;
using System.Globalization;

namespace System.ComponentModel.Design.Serialization;

public abstract class CodeDomDesignerLoader : BasicDesignerLoader, INameCreationService, IDesignerSerializationService
{
    private readonly Dictionary<Type, object> _installed = new();
    private readonly HashSet<string> _generated = new(StringComparer.Ordinal);
    private CodeCompileUnit? _document;
    private CodeCompileUnit? _pending;
    private CodeTypeDeclaration? _type;
    private CodeDomLocalizationProvider? _localization;
    private IComponentChangeService? _changes;
    private bool _disposed;

    protected CodeDomDesignerLoader() { }
    protected abstract CodeDomProvider CodeDomProvider { get; }
    protected abstract ITypeResolutionService TypeResolutionService { get; }
    protected abstract CodeCompileUnit Parse();
    protected abstract void Write(CodeCompileUnit unit);

    protected override void Initialize()
    {
        base.Initialize();
        Install(typeof(INameCreationService), this);
        Install(typeof(IDesignerSerializationService), this);
        Install(typeof(ComponentSerializationService), new CodeDomComponentSerializationService(LoaderHost));
        Install(typeof(ITypeResolutionService), TypeResolutionService ??
            throw new InvalidOperationException("The designer loader must supply a type resolution service."));
        if (GetService(typeof(IResourceService)) != null &&
            GetService(typeof(IDesignerSerializationManager)) is IDesignerSerializationManager manager)
        {
            _localization = new CodeDomLocalizationProvider(LoaderHost, CodeDomLocalizationModel.PropertyReflection);
            manager.AddSerializationProvider(_localization);
        }

        void Install(Type type, object service)
        {
            if (GetService(type) != null) return;
            LoaderHost.AddService(type, service);
            _installed[type] = service;
        }
    }

    protected override bool IsReloadNeeded()
    {
        var next = Parse();
        var reload = _document as ICodeDomDesignerReload ?? GetService(typeof(ICodeDomDesignerReload)) as ICodeDomDesignerReload;
        if (reload != null && !reload.ShouldReloadDesigner(next)) return false;
        _pending = next;
        return true;
    }

    protected override void OnBeginLoad()
    {
        base.OnBeginLoad();
        _localization?.BeginLoad();
        _generated.Clear();
    }

    protected override void PerformLoad(IDesignerSerializationManager manager)
    {
        _document = _pending ?? Parse() ?? throw new InvalidOperationException("The code provider did not return a document.");
        _pending = null;
        foreach (CodeNamespace space in _document.Namespaces)
        {
            foreach (CodeTypeDeclaration type in space.Types)
            {
                if (!type.IsClass) continue;
                foreach (CodeTypeReference reference in type.BaseTypes)
                {
                    Type baseType;
                    try { baseType = CodeDomSerializerBase.ResolveType(manager, reference); }
                    catch (TypeLoadException) { continue; }
                    if (!typeof(IComponent).IsAssignableFrom(baseType)) continue;
                    _type = type;
                    SetBaseComponentClassName(string.IsNullOrEmpty(space.Name) ? type.Name : space.Name + "." + type.Name);
                    var serializer = GetSerializer(manager, baseType);
                    serializer.Deserialize(manager, type);
                    foreach (var field in type.Members.OfType<CodeMemberField>())
                        if (LoaderHost.Container.Components[field.Name] != null) _generated.Add(field.Name);
                    return;
                }
            }
        }
        throw new InvalidOperationException("The document contains no designable component class.");
    }

    private static TypeCodeDomSerializer GetSerializer(IDesignerSerializationManager manager, Type type) =>
        manager.GetSerializer(type, typeof(TypeCodeDomSerializer)) as TypeCodeDomSerializer ??
        throw new InvalidOperationException($"There is no type serializer for '{type}'.");

    protected override void OnEndLoad(bool successful, ICollection errors)
    {
        if (successful && GetService(typeof(IComponentChangeService)) is IComponentChangeService changes)
        {
            _changes = changes;
            changes.ComponentRename += Renamed;
        }
        base.OnEndLoad(successful, errors);
    }

    private void Renamed(object? sender, ComponentRenameEventArgs e)
    {
        if (e.Component != null) OnComponentRename(e.Component, e.OldName ?? string.Empty, e.NewName ?? string.Empty);
    }

    protected virtual void OnComponentRename(object component, string oldName, string newName)
    {
        if (component == LoaderHost.RootComponent && _type != null) _type.Name = newName;
    }

    protected override void OnBeginUnload()
    {
        if (_changes != null) _changes.ComponentRename -= Renamed;
        _changes = null;
        _document = null;
        _type = null;
        base.OnBeginUnload();
    }

    protected override void PerformFlush(IDesignerSerializationManager manager)
    {
        if (_type == null || _document == null || LoaderHost.RootComponent == null)
            throw new InvalidOperationException("No component document is loaded.");
        var root = LoaderHost.RootComponent;
        var updated = GetSerializer(manager, root.GetType()).Serialize(manager, root, LoaderHost.Container.Components);
        if (manager is DesignerSerializationManager { Errors.Count: > 0 }) return;
        var original = _type.Members.Cast<CodeTypeMember>().ToArray();
        var fields = updated.Members.OfType<CodeMemberField>().ToDictionary(f => f.Name, StringComparer.Ordinal);
        // Keep user methods, constructors, helper fields, namespace imports and sibling types.
        // Only fields owned by the previous designer and the initialization body are replaced.
        var existingInit = original.OfType<CodeMemberMethod>().FirstOrDefault(IsInitialize);
        var initializer = updated.Members.OfType<CodeMemberMethod>().FirstOrDefault(IsInitialize);
        var previousBody = existingInit?.Statements.Cast<CodeStatement>().ToArray();
        string previousName = _type.Name;
        try
        {
            _type.Name = updated.Name;
            foreach (var field in original.OfType<CodeMemberField>())
            {
                if (!_generated.Contains(field.Name)) continue;
                if (!fields.TryGetValue(field.Name, out var replacement) || replacement.Type.BaseType != field.Type.BaseType)
                    _type.Members.Remove(field);
            }
            foreach (var member in fields.Values)
                if (!_type.Members.OfType<CodeMemberField>().Any(f => f.Name == member.Name)) _type.Members.Add(member);
            if (initializer != null)
            {
                if (existingInit == null) _type.Members.Add(initializer);
                else
                {
                    existingInit.Statements.Clear();
                    existingInit.Statements.AddRange(initializer.Statements);
                }
            }
            if (!original.OfType<CodeConstructor>().Any() && updated.Members.OfType<CodeConstructor>().FirstOrDefault() is { } constructor)
                _type.Members.Add(constructor);
            Write(_document);
            _generated.Clear();
            _generated.UnionWith(fields.Keys);
        }
        catch
        {
            _type.Name = previousName;
            _type.Members.Clear();
            _type.Members.AddRange(original);
            if (existingInit != null && previousBody != null)
            {
                existingInit.Statements.Clear();
                existingInit.Statements.AddRange(previousBody);
            }
            throw;
        }

        static bool IsInitialize(CodeMemberMethod m) => m.Name == "InitializeComponent" && m.Parameters.Count == 0;
    }

    string INameCreationService.CreateName(IContainer? container, Type dataType)
    {
        ArgumentNullException.ThrowIfNull(dataType);
        string name = dataType.Name.Split('`')[0];
        int letters = 1;
        while (letters < name.Length && char.IsUpper(name[letters]) &&
            (letters + 1 == name.Length || char.IsUpper(name[letters + 1]))) letters++;
        string prefix = name[..letters].ToLowerInvariant() + name[letters..];
        for (int i = 1; ; i++)
        {
            var candidate = prefix + i.ToString(CultureInfo.InvariantCulture);
            if (container?.Components[candidate] == null && ((INameCreationService)this).IsValidName(candidate)) return candidate;
        }
    }

    bool INameCreationService.IsValidName(string name) =>
        !string.IsNullOrWhiteSpace(name) && CodeDomProvider.IsValidIdentifier(name) &&
        (Loading || _type == null || !_type.Members.OfType<CodeTypeMember>().Any(m =>
            string.Equals(m.Name, name, (CodeDomProvider.LanguageOptions & LanguageOptions.CaseInsensitive) != 0
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) && !_generated.Contains(m.Name)));

    void INameCreationService.ValidateName(string name)
    {
        if (!((INameCreationService)this).IsValidName(name)) throw new ArgumentException($"'{name}' is not a valid component name.", nameof(name));
    }

    object IDesignerSerializationService.Serialize(ICollection objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var service = (ComponentSerializationService)GetService(typeof(ComponentSerializationService))!;
        var store = service.CreateStore();
        foreach (object value in objects) service.Serialize(store, value);
        store.Close();
        return store;
    }

    ICollection IDesignerSerializationService.Deserialize(object serializationData)
    {
        if (serializationData is not SerializationStore store)
            throw new ArgumentException("Expected a component serialization store.", nameof(serializationData));
        var service = (ComponentSerializationService)GetService(typeof(ComponentSerializationService))!;
        return service.Deserialize(store, LoaderHost.Container);
    }

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_localization != null)
        {
            if (GetService(typeof(IDesignerSerializationManager)) is IDesignerSerializationManager manager)
                manager.RemoveSerializationProvider(_localization);
            _localization.Dispose();
        }
        foreach (var (type, service) in _installed)
            if (GetService(type) == service) LoaderHost.RemoveService(type);
        _installed.Clear();
        _pending = null;
        base.Dispose();
    }
}
