using System.Reflection;

namespace System.ComponentModel.Design;

public class InheritanceService : IInheritanceService, IDisposable
{
    private readonly Dictionary<IComponent, InheritanceAttribute> _members = new(ReferenceEqualityComparer.Instance);

    public void AddInheritedComponents(IComponent component, IContainer container)
    {
        ArgumentNullException.ThrowIfNull(component);
        AddInheritedComponents(component.GetType(), component, container);
    }

    protected virtual void AddInheritedComponents(Type type, IComponent component, IContainer container)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(container);
        for (Type? current = type; current != null && current != typeof(object); current = current.BaseType)
        {
            foreach (var field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (!typeof(IComponent).IsAssignableFrom(field.FieldType) || field.GetValue(component) is not IComponent child ||
                    ReferenceEquals(child, component) || _members.ContainsKey(child) || IgnoreInheritedMember(field, child)) continue;
                _members.Add(child, field.IsPrivate || field.IsAssembly || field.IsFamilyAndAssembly
                    ? InheritanceAttribute.InheritedReadOnly : InheritanceAttribute.Inherited);
                try { container.Add(child, field.Name); }
                catch { _members.Remove(child); throw; }
            }
        }
    }

    protected virtual bool IgnoreInheritedMember(MemberInfo member, IComponent component) =>
        member is FieldInfo field && !(field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly);

    public InheritanceAttribute GetInheritanceAttribute(IComponent component) =>
        _members.TryGetValue(component, out var value) ? value : InheritanceAttribute.NotInherited;

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing) _members.Clear();
    }
}
