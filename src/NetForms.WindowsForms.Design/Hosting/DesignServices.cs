namespace System.ComponentModel.Design;

internal sealed class SelectionService : ISelectionService
{
    private List<object> _selection = new();
    private int _suspended;
    private bool _changed;

    public event EventHandler? SelectionChanged;
    public event EventHandler? SelectionChanging;
    public object? PrimarySelection => _selection.Count == 0 ? null : _selection[0];
    public int SelectionCount => _selection.Count;
    public bool GetComponentSelected(object component) => _selection.Contains(component, ReferenceEqualityComparer.Instance);
    public ICollection GetSelectedComponents() => _selection.ToArray();

    public void SetSelectedComponents(ICollection? components) => SetSelectedComponents(components, SelectionTypes.Auto);

    public void SetSelectedComponents(ICollection? components, SelectionTypes selectionType)
    {
        bool toggle = selectionType.HasFlag(SelectionTypes.Toggle);
        bool remove = selectionType.HasFlag(SelectionTypes.Remove);
        bool primary = selectionType.HasFlag(SelectionTypes.Primary);
        var next = toggle || remove || primary || selectionType.HasFlag(SelectionTypes.Add)
            ? new List<object>(_selection) : new List<object>();
        if (components != null)
        {
            foreach (object? item in components)
            {
                if (item == null) continue;
                int index = next.FindIndex(x => ReferenceEquals(x, item));
                if (index >= 0 && (toggle || remove || primary)) next.RemoveAt(index);
                if (remove || toggle && index >= 0) continue;
                if (primary) next.Insert(0, item);
                else if (index < 0) next.Add(item);
            }
        }
        if (next.SequenceEqual(_selection, ReferenceEqualityComparer.Instance)) return;
        if (_suspended == 0) SelectionChanging?.Invoke(this, EventArgs.Empty);
        _selection = next;
        if (_suspended == 0) SelectionChanged?.Invoke(this, EventArgs.Empty);
        else _changed = true;
    }

    internal void Remove(IComponent component)
    {
        if (GetComponentSelected(component)) SetSelectedComponents(new[] { component }, SelectionTypes.Remove);
    }

    internal void Suspend() => _suspended++;

    internal void Resume()
    {
        if (--_suspended != 0 || !_changed) return;
        _changed = false;
        SelectionChanging?.Invoke(this, EventArgs.Empty);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed class ExtenderProviders : IExtenderProviderService, IExtenderListService
{
    private readonly List<IExtenderProvider> _providers = new();
    public void AddExtenderProvider(IExtenderProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (!_providers.Contains(provider)) _providers.Add(provider);
    }
    public void RemoveExtenderProvider(IExtenderProvider provider) => _providers.Remove(provider);
    public IExtenderProvider[] GetExtenderProviders() => _providers.ToArray();
}

internal sealed class DescriptorFilter(IDesignerHost host) : ITypeDescriptorFilterService
{
    public bool FilterAttributes(IComponent component, IDictionary attributes)
    {
        if (host.GetDesigner(component) is not IDesignerFilter designer) return false;
        designer.PreFilterAttributes(attributes);
        designer.PostFilterAttributes(attributes);
        return true;
    }

    public bool FilterEvents(IComponent component, IDictionary events)
    {
        if (host.GetDesigner(component) is not IDesignerFilter designer) return false;
        designer.PreFilterEvents(events);
        designer.PostFilterEvents(events);
        return true;
    }

    public bool FilterProperties(IComponent component, IDictionary properties)
    {
        if (host.GetDesigner(component) is not IDesignerFilter designer) return false;
        designer.PreFilterProperties(properties);
        designer.PostFilterProperties(properties);
        return true;
    }
}

internal sealed class ReferenceService(IDesignerHost host) : IReferenceService
{
    // Content properties have stable identities even when their objects have no site of their own.
    private IEnumerable<(object Value, IComponent Owner, string? Name)> References()
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (IComponent component in host.Container.Components)
        {
            if (!seen.Add(component)) continue;
            string? name = component.Site?.Name;
            yield return (component, component, name);
            foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(component))
            {
                if (property.SerializationVisibility != DesignerSerializationVisibility.Content || property.PropertyType.IsValueType) continue;
                object? value;
                try { value = property.GetValue(component); }
                catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or System.Reflection.TargetInvocationException) { continue; }
                if (value is not null and not IComponent && seen.Add(value))
                    yield return (value, component, name + "." + property.Name);
            }
        }
    }

    public IComponent? GetComponent(object reference) => reference as IComponent ??
        References().FirstOrDefault(row => ReferenceEquals(reference, row.Value)).Owner;
    public object? GetReference(string name) =>
        References().FirstOrDefault(row => string.Equals(name, row.Name, StringComparison.OrdinalIgnoreCase)).Value;
    public string? GetName(object reference) => reference is IComponent component ? component.Site?.Name :
        References().FirstOrDefault(row => ReferenceEquals(reference, row.Value)).Name;
    public object[] GetReferences() => References().Select(row => row.Value).ToArray();
    public object[] GetReferences(Type baseType) => References().Where(r => baseType.IsInstanceOfType(r.Value)).Select(r => r.Value).ToArray();
}
