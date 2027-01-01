using System.Reflection;

namespace System.ComponentModel.Design;

public abstract class DesignerActionItem
{
    public DesignerActionItem(string? displayName, string? category, string? description)
    {
        DisplayName = displayName;
        Category = category;
        Description = description;
    }

    public virtual string? DisplayName { get; }
    public virtual string? Category { get; }
    public virtual string? Description { get; }
    public bool AllowAssociate { get; set; }
    public bool ShowInSourceView { get; set; } = true;
    public IDictionary Properties { get; } = new Hashtable();
}

public class DesignerActionTextItem(string? displayName, string? category) : DesignerActionItem(displayName, category, null);

public sealed class DesignerActionHeaderItem : DesignerActionTextItem
{
    public DesignerActionHeaderItem(string displayName) : this(displayName, displayName) { }
    public DesignerActionHeaderItem(string displayName, string? category) : base(displayName, category) { }
}

public sealed class DesignerActionPropertyItem : DesignerActionItem
{
    public DesignerActionPropertyItem(string memberName, string displayName) : this(memberName, displayName, null, null) { }
    public DesignerActionPropertyItem(string memberName, string displayName, string? category) : this(memberName, displayName, category, null) { }
    public DesignerActionPropertyItem(string memberName, string displayName, string? category, string? description)
        : base(displayName, category, description) => MemberName = memberName;
    public string MemberName { get; }
    public IComponent? RelatedComponent { get; set; }
}

public class DesignerActionMethodItem : DesignerActionItem
{
    private readonly DesignerActionList _list;
    private MethodInfo? _method;

    public DesignerActionMethodItem(DesignerActionList actionList, string memberName, string displayName)
        : this(actionList, memberName, displayName, null, null, false) { }
    public DesignerActionMethodItem(DesignerActionList actionList, string memberName, string displayName, bool includeAsDesignerVerb)
        : this(actionList, memberName, displayName, null, null, includeAsDesignerVerb) { }
    public DesignerActionMethodItem(DesignerActionList actionList, string memberName, string displayName, string? category)
        : this(actionList, memberName, displayName, category, null, false) { }
    public DesignerActionMethodItem(DesignerActionList actionList, string memberName, string displayName, string? category, bool includeAsDesignerVerb)
        : this(actionList, memberName, displayName, category, null, includeAsDesignerVerb) { }
    public DesignerActionMethodItem(DesignerActionList actionList, string memberName, string displayName, string? category, string? description)
        : this(actionList, memberName, displayName, category, description, false) { }
    public DesignerActionMethodItem(DesignerActionList actionList, string memberName, string displayName, string? category,
        string? description, bool includeAsDesignerVerb) : base(displayName, category, description)
    {
        _list = actionList;
        MemberName = memberName;
        IncludeAsDesignerVerb = includeAsDesignerVerb;
    }

    public virtual string MemberName { get; }
    public virtual bool IncludeAsDesignerVerb { get; }
    public IComponent? RelatedComponent { get; set; }

    public virtual void Invoke()
    {
        _method ??= _list.GetType().GetMethod(MemberName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
            null, Type.EmptyTypes, null) ?? throw new InvalidOperationException($"Action '{MemberName}' was not found.");
        _method.Invoke(_list, null);
    }
}

public class DesignerActionList(IComponent? component)
{
    public IComponent? Component { get; } = component;
    public virtual bool AutoShow { get; set; }
    public object? GetService(Type serviceType) => Component?.Site?.GetService(serviceType);

    public virtual DesignerActionItemCollection GetSortedActionItems()
    {
        var items = new List<DesignerActionItem>();
        foreach (var member in GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public))
        {
            if (member.DeclaringType == typeof(object) || member.DeclaringType == typeof(DesignerActionList)) continue;
            string title = member.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? member.Name;
            string category = member.GetCustomAttribute<CategoryAttribute>()?.Category ?? string.Empty;
            string description = member.GetCustomAttribute<DescriptionAttribute>()?.Description ?? string.Empty;
            if (member is PropertyInfo property && property.GetIndexParameters().Length == 0 &&
                member.Name is not (nameof(AutoShow) or nameof(Component)))
                items.Add(new DesignerActionPropertyItem(member.Name, title, category, description));
            else if (member is MethodInfo { IsSpecialName: false, ContainsGenericParameters: false } method &&
                method.GetParameters().Length == 0 && method.GetBaseDefinition().DeclaringType != typeof(object) &&
                method.Name != nameof(GetSortedActionItems))
                items.Add(new DesignerActionMethodItem(this, member.Name, title, category, description));
        }
        var result = new DesignerActionItemCollection();
        foreach (var item in items.OrderBy(i => i.DisplayName, StringComparer.CurrentCulture)) result.Add(item);
        return result;
    }
}

public class DesignerActionItemCollection : CollectionBase
{
    public DesignerActionItem this[int index] { get => (DesignerActionItem)List[index]!; set => List[index] = value; }
    public int Add(DesignerActionItem value) => List.Add(value);
    public void Insert(int index, DesignerActionItem value) => List.Insert(index, value);
    public void Remove(DesignerActionItem value) => List.Remove(value);
    public bool Contains(DesignerActionItem value) => List.Contains(value);
    public int IndexOf(DesignerActionItem value) => List.IndexOf(value);
    public void CopyTo(DesignerActionItem[] array, int index) => List.CopyTo(array, index);
}

public class DesignerActionListCollection : CollectionBase
{
    public DesignerActionListCollection() { }
    public DesignerActionListCollection(DesignerActionList[] value) => AddRange(value);
    public DesignerActionList this[int index] { get => (DesignerActionList)List[index]!; set => List[index] = value; }
    public int Add(DesignerActionList value) => List.Add(value);
    public void Insert(int index, DesignerActionList value) => List.Insert(index, value);
    public void Remove(DesignerActionList value) => List.Remove(value);
    public bool Contains(DesignerActionList value) => List.Contains(value);
    public int IndexOf(DesignerActionList value) => List.IndexOf(value);
    public void CopyTo(DesignerActionList[] array, int index) => List.CopyTo(array, index);
    public void AddRange(params DesignerActionList[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        foreach (var item in value) Add(item);
    }
    public void AddRange(DesignerActionListCollection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        AddRange(value.Cast<DesignerActionList>().ToArray());
    }
    protected override void OnValidate(object value)
    {
        base.OnValidate(value);
        if (value is not DesignerActionList) throw new ArgumentException("Expected a designer action list.", nameof(value));
    }
}

public class DesignerCommandSet
{
    public DesignerVerbCollection? Verbs => GetCommands(nameof(Verbs)) as DesignerVerbCollection;
    public DesignerActionListCollection? ActionLists => GetCommands(nameof(ActionLists)) as DesignerActionListCollection;
    public virtual ICollection? GetCommands(string name) => null;
}
