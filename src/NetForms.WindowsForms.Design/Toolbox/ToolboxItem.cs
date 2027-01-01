using System.Reflection;
using System.Runtime.Serialization;

namespace System.Drawing.Design;

[Serializable]
public class ToolboxItem : ISerializable
{
    private readonly ItemProperties _properties;
    private bool _locked;
    private Type? _initializedType;

    public ToolboxItem() => _properties = new(this);
    public ToolboxItem(Type? toolType) : this() => Initialize(toolType);

    public event ToolboxComponentsCreatedEventHandler? ComponentsCreated;
    public event ToolboxComponentsCreatingEventHandler? ComponentsCreating;
    public IDictionary Properties => _properties;
    public virtual bool Locked => _locked;
    public virtual string ComponentType => Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ?
        "Компонент .NET" : ".NET Component";
    public virtual string Version => AssemblyName?.Version?.ToString() ?? string.Empty;
    public AssemblyName? AssemblyName
    {
        get => (AssemblyName?)Properties[nameof(AssemblyName)];
        set => Properties[nameof(AssemblyName)] = value;
    }
    public AssemblyName[]? DependentAssemblies
    {
        get => (AssemblyName[]?)Properties[nameof(DependentAssemblies)];
        set => Properties[nameof(DependentAssemblies)] = value;
    }
    public Bitmap? Bitmap
    {
        get => (Bitmap?)Properties[nameof(Bitmap)];
        set => Properties[nameof(Bitmap)] = value;
    }
    public Bitmap? OriginalBitmap
    {
        get => (Bitmap?)Properties[nameof(OriginalBitmap)];
        set => Properties[nameof(OriginalBitmap)] = value;
    }
    public string Company
    {
        get => (string?)Properties[nameof(Company)] ?? string.Empty;
        set => Properties[nameof(Company)] = value;
    }
    public string? Description
    {
        get => (string?)Properties[nameof(Description)];
        set => Properties[nameof(Description)] = value;
    }
    public string DisplayName
    {
        get => (string?)Properties[nameof(DisplayName)] ?? string.Empty;
        set => Properties[nameof(DisplayName)] = value;
    }
    public string TypeName
    {
        get => (string?)Properties[nameof(TypeName)] ?? string.Empty;
        set => Properties[nameof(TypeName)] = value;
    }
    public bool IsTransient
    {
        get => Properties[nameof(IsTransient)] is true;
        set => Properties[nameof(IsTransient)] = value;
    }
    public ICollection Filter
    {
        get => (ICollection?)Properties[nameof(Filter)] ?? Array.Empty<ToolboxItemFilterAttribute>();
        set => Properties[nameof(Filter)] = value;
    }

    protected void CheckUnlocked()
    {
        if (Locked) throw new InvalidOperationException("The toolbox item is locked.");
    }
    public virtual void Lock() => _locked = true;

    public virtual void Initialize(Type? type)
    {
        CheckUnlocked();
        if (type == null) return;
        _initializedType = type;
        var assembly = type.Assembly;
        AssemblyName = assembly.GetName();
        TypeName = type.FullName ?? type.Name;
        DisplayName = type.Name;
        Company = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? string.Empty;
        Description = type.GetCustomAttribute<DescriptionAttribute>()?.Description ?? string.Empty;
        var assemblies = new List<AssemblyName>();
        for (Type? current = type; current != null; current = current.BaseType)
        {
            if (current == typeof(object) && type != typeof(object)) break;
            if (current.Assembly == typeof(object).Assembly && assemblies.Count > 0) break;
            if (assemblies.All(a => a.Name != current.Assembly.GetName().Name)) assemblies.Add(current.Assembly.GetName());
        }
        DependentAssemblies = assemblies.ToArray();
        var attributes = TypeDescriptor.GetAttributes(type);
        var filters = attributes.OfType<ToolboxItemFilterAttribute>().ToList();
        if (typeof(IComponent).IsAssignableFrom(type) && type.Assembly == typeof(Control).Assembly &&
            !filters.Any(a => a.FilterString == "System.Windows.Forms"))
            filters.Add(new ToolboxItemFilterAttribute("System.Windows.Forms"));
        if (!filters.Any(a => a.FilterString == TypeName)) filters.Add(new ToolboxItemFilterAttribute(TypeName));
        Filter = filters.ToArray();
        var image = (attributes[typeof(ToolboxBitmapAttribute)] as ToolboxBitmapAttribute ?? ToolboxBitmapAttribute.Default).GetImage(type);
        var original = image as Bitmap ?? (image == null ? DefaultImage(type) : new Bitmap(image));
        OriginalBitmap = original;
        Bitmap = original.Size == new Size(16, 16) ? original : new Bitmap(original, 16, 16);
    }

    private static Bitmap DefaultImage(Type type)
    {
        var bitmap = new Bitmap(16, 16);
        using var graphics = Graphics.FromImage(bitmap);
        if (typeof(Control).IsAssignableFrom(type))
        {
            graphics.FillRectangle(SystemBrushes.Control, 1, 3, 14, 10);
            graphics.DrawRectangle(SystemPens.ControlDarkDark, 1, 3, 13, 9);
            graphics.DrawLine(SystemPens.ControlText, 4, 8, 11, 8);
        }
        else
        {
            graphics.FillRectangle(SystemBrushes.ControlLight, 3, 3, 10, 10);
            graphics.DrawRectangle(SystemPens.ControlDarkDark, 3, 3, 9, 9);
            for (int i = 4; i < 13; i += 4)
            {
                graphics.DrawLine(SystemPens.ControlDarkDark, 1, i, 3, i);
                graphics.DrawLine(SystemPens.ControlDarkDark, 12, i, 14, i);
            }
        }
        return bitmap;
    }

    public Type? GetType(IDesignerHost? host) => GetType(host, AssemblyName, TypeName, false);

    protected virtual Type? GetType(IDesignerHost? host, AssemblyName? assemblyName, string typeName, bool reference)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        if (typeName.Length == 0) return null;
        if (host?.GetService(typeof(ITypeResolutionService)) is ITypeResolutionService resolver)
        {
            if (reference && assemblyName != null) resolver.ReferenceAssembly(assemblyName);
            if (resolver.GetType(typeName, false) is Type resolved) return resolved;
            if (assemblyName != null && resolver.GetAssembly(assemblyName, false)?.GetType(typeName) is Type loaded) return loaded;
        }
        if (_initializedType?.FullName == typeName && (assemblyName == null || _initializedType.Assembly.GetName().Name == assemblyName.Name))
            return _initializedType;
        var type = host?.GetType(typeName);
        if (type != null) return type;
        return Type.GetType(assemblyName == null ? typeName : typeName + ", " + assemblyName.FullName, false);
    }

    public IComponent[] CreateComponents() => CreateComponents(null);
    public IComponent[] CreateComponents(IDesignerHost? host) => CreateComponents(host, null);
    public IComponent[] CreateComponents(IDesignerHost? host, IDictionary? defaultValues)
    {
        OnComponentsCreating(new ToolboxComponentsCreatingEventArgs(host));
        var result = CreateComponentsCore(host, defaultValues);
        if (result.Length > 0) OnComponentsCreated(new ToolboxComponentsCreatedEventArgs(result));
        return result;
    }

    protected virtual IComponent[] CreateComponentsCore(IDesignerHost? host)
    {
        Type? type = GetType(host, AssemblyName, TypeName, true);
        if (type == null) return [];
        if (host != null) return [host.CreateComponent(type)];
        return typeof(IComponent).IsAssignableFrom(type) && Activator.CreateInstance(type) is IComponent component ? [component] : [];
    }

    protected virtual IComponent[] CreateComponentsCore(IDesignerHost? host, IDictionary? defaultValues)
    {
        var components = CreateComponentsCore(host);
        if (host == null) return components;
        try
        {
            foreach (var component in components)
                if (host.GetDesigner(component) is IComponentInitializer initializer) initializer.InitializeNewComponent(defaultValues);
            return components;
        }
        catch
        {
            foreach (var component in components.AsEnumerable().Reverse()) host.DestroyComponent(component);
            throw;
        }
    }

    protected virtual void OnComponentsCreated(ToolboxComponentsCreatedEventArgs args) => ComponentsCreated?.Invoke(this, args);
    protected virtual void OnComponentsCreating(ToolboxComponentsCreatingEventArgs args) => ComponentsCreating?.Invoke(this, args);

    protected void ValidatePropertyType(string propertyName, object? value, Type expectedType, bool allowNull)
    {
        if (value == null)
        {
            if (!allowNull) throw new ArgumentNullException(nameof(value));
            return;
        }
        if (!expectedType.IsInstanceOfType(value))
            throw new ArgumentException($"Property '{propertyName}' requires a {expectedType.Name}.", nameof(value));
    }

    protected virtual object? ValidatePropertyValue(string propertyName, object? value)
    {
        var expected = propertyName switch
        {
            nameof(AssemblyName) => typeof(AssemblyName),
            nameof(DependentAssemblies) => typeof(AssemblyName[]),
            nameof(Bitmap) or nameof(OriginalBitmap) => typeof(Bitmap),
            nameof(Company) or nameof(DisplayName) or nameof(Description) or nameof(TypeName) => typeof(string),
            nameof(IsTransient) => typeof(bool),
            nameof(Filter) => typeof(ICollection),
            _ => null
        };
        if (expected != null) ValidatePropertyType(propertyName, value, expected, expected != typeof(bool));
        if (expected == typeof(string)) return value ?? string.Empty;
        if (propertyName == nameof(Filter))
            return value is ICollection items ? items.OfType<ToolboxItemFilterAttribute>().ToArray() : Array.Empty<ToolboxItemFilterAttribute>();
        return value;
    }

    protected virtual object? FilterPropertyValue(string propertyName, object? value) =>
        value is AssemblyName assembly ? assembly.Clone() : value;

    public override bool Equals(object? obj) => obj is ToolboxItem other && GetType() == other.GetType() &&
        TypeName == other.TypeName && DisplayName == other.DisplayName && AssemblyName?.FullName == other.AssemblyName?.FullName;
    public override int GetHashCode() => HashCode.Combine(TypeName, DisplayName, AssemblyName?.FullName);
    public override string ToString() => DisplayName;

    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context) => Serialize(info, context);
    protected virtual void Serialize(SerializationInfo info, StreamingContext context) =>
        throw new PlatformNotSupportedException("Binary serialization of toolbox items is disabled in .NET.");
    protected virtual void Deserialize(SerializationInfo info, StreamingContext context) =>
        throw new PlatformNotSupportedException("Binary serialization of toolbox items is disabled in .NET.");

    private sealed class ItemProperties(ToolboxItem owner) : IDictionary
    {
        private readonly Hashtable _entries = new(StringComparer.Ordinal);
        public object? this[object key]
        {
            get => owner.FilterPropertyValue(Key(key), _entries[key]);
            set { owner.CheckUnlocked(); _entries[key] = owner.ValidatePropertyValue(Key(key), value); }
        }
        private static string Key(object key) => key as string ?? throw new ArgumentException("Expected a property name.", nameof(key));
        public int Count => _entries.Count;
        public bool IsReadOnly => owner.Locked;
        public bool IsFixedSize => owner.Locked;
        public bool IsSynchronized => false;
        public object SyncRoot => this;
        public ICollection Keys => _entries.Keys;
        public ICollection Values => _entries.Values;
        public void Add(object key, object? value)
        {
            owner.CheckUnlocked();
            _entries.Add(key, owner.ValidatePropertyValue(Key(key), value));
        }
        public void Clear() { owner.CheckUnlocked(); _entries.Clear(); }
        public bool Contains(object key) => _entries.Contains(key);
        public void Remove(object key) { owner.CheckUnlocked(); _entries.Remove(key); }
        public void CopyTo(Array array, int index) => _entries.CopyTo(array, index);
        public IDictionaryEnumerator GetEnumerator() => _entries.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
