using System.CodeDom;
using System.Globalization;
using System.Reflection;

namespace System.ComponentModel.Design.Serialization;

public abstract partial class CodeDomSerializerBase
{
    protected void SerializeProperties(IDesignerSerializationManager manager, CodeStatementCollection statements, object value,
        Attribute[]? filter)
    {
        bool push = manager.Context.Current != statements;
        if (push) manager.Context.Push(statements);
        try
        {
            foreach (PropertyDescriptor property in GetPropertiesHelper(manager, value, filter).Sort())
            {
                if (property.DesignTimeOnly || property.SerializationVisibility == DesignerSerializationVisibility.Hidden) continue;
                try { SerializeProperty(manager, statements, value, property); }
                catch (Exception ex) { manager.ReportError(new CodeDomSerializerException(ex, manager)); }
            }
        }
        finally { if (push) manager.Context.Pop(); }
    }

    protected void SerializeProperty(IDesignerSerializationManager manager, CodeStatementCollection statements,
        object value, PropertyDescriptor propertyToSerialize)
    {
        var property = propertyToSerialize;
        if (property.SerializationVisibility == DesignerSerializationVisibility.Hidden) return;
        if (manager.GetService(typeof(Resources.Tools.ITargetAwareCodeDomProvider)) is Resources.Tools.ITargetAwareCodeDomProvider target &&
            !target.SupportsProperty(value.GetType(), property.Name, !property.IsReadOnly)) return;
        if (property.IsReadOnly && property.SerializationVisibility != DesignerSerializationVisibility.Content) return;
        // ImageListCodeDomSerializer writes the image stream and its keys together.
        if (value is ImageList && property.Name == nameof(ImageList.ImageStream)) return;
        if (manager.GetSerializer(property.GetType(), typeof(MemberCodeDomSerializer)) is MemberCodeDomSerializer custom)
        {
            if (custom.ShouldSerialize(manager, value, property)) custom.Serialize(manager, value, property, statements);
            return;
        }
        SerializePropertyCore(manager, statements, value, property, CodeDomLocalizationModel.None);
    }

    internal void SerializePropertyCore(IDesignerSerializationManager manager, CodeStatementCollection statements,
        object value, PropertyDescriptor property, CodeDomLocalizationModel model)
    {
        bool content = property.SerializationVisibility == DesignerSerializationVisibility.Content;
        bool absolute = model == CodeDomLocalizationModel.PropertyAssignment || manager.Context[typeof(SerializeAbsoluteContext)] is SerializeAbsoluteContext all && all.ShouldSerialize(property);
        bool root = manager.Context[typeof(RootContext)] is RootContext rc && ReferenceEquals(rc.Value, value);
        if (!content && !absolute && !property.ShouldSerializeValue(value) &&
            !(value is Control && !root && property.Name is "Location" or "Size" or "Name" or "TabIndex")) return;
        if (root && value is Form && property.Name is "Size" or "Location" or "Visible" or "Enabled" or "TabIndex") return;
        if (root && value is Control && property.Name == "Name" && string.IsNullOrEmpty((string?)property.GetValue(value))) return;
        var target = Target(manager, value);
        var member = new CodePropertyReferenceExpression(target, property.Name);
        var current = property.GetValue(value);
        if (content)
        {
            if (current == null || ReferenceEquals(current, value) || !For(manager).Visiting.Add(current)) return;
            try
            {
                SetExpression(manager, current, member);
                if (current is ICollection items)
                {
                    if (items.Count == 0) return;
                    foreach (var item in items)
                    {
                        if (item is Control child && child.Site == null && !For(manager).Expressions.ContainsKey(child)) continue;
                        if (SerializeToExpression(manager, item) is CodeExpression expr)
                            statements.Add(new CodeMethodInvokeExpression(member, "Add", expr));
                    }
                }
                else SerializeProperties(manager, statements, current, null);
            }
            finally { For(manager).Visiting.Remove(current); }
            return;
        }

        manager.Context.Push(property);
        manager.Context.Push(new ExpressionContext(member, property.PropertyType, value));
        try
        {
            CodeExpression? expression;
            if (model is CodeDomLocalizationModel.PropertyAssignment or CodeDomLocalizationModel.PropertyReflection)
            {
                string prefix = Prefix(manager, value);
                string key = prefix + "." + property.Name;
                SerializeResource(manager, key, current);
                EnsureResources(manager, statements);
                if (model == CodeDomLocalizationModel.PropertyReflection &&
                    property.Attributes[typeof(ExtenderProvidedPropertyAttribute)] is not ExtenderProvidedPropertyAttribute { Provider: not null })
                {
                    if (For(manager).AppliedResources.Add(value))
                        statements.Add(new CodeMethodInvokeExpression(new CodeVariableReferenceExpression("resources"),
                            "ApplyResources", target, new CodePrimitiveExpression(prefix)));
                    return;
                }
                expression = ResourceExpression(key, property.PropertyType);
            }
            else expression = SerializeToExpression(manager, current);
            if (expression == null) return;
            if (property.Attributes[typeof(ExtenderProvidedPropertyAttribute)] is ExtenderProvidedPropertyAttribute { Provider: { } extender } &&
                SerializeToExpression(manager, extender) is { } provider)
                statements.Add(new CodeMethodInvokeExpression(provider, "Set" + property.Name, target, expression));
            else statements.Add(new CodeAssignStatement(member, expression));
        }
        finally { manager.Context.Pop(); manager.Context.Pop(); }
    }

    internal CodeExpression Target(IDesignerSerializationManager manager, object value)
    {
        if (GetExpression(manager, value) is { } expression) return expression;
        if (manager.Context[typeof(RootContext)] is RootContext root)
        {
            if (root.Value == value) return root.Expression;
            return new CodeFieldReferenceExpression(root.Expression, GetUniqueName(manager, value));
        }
        return new CodeVariableReferenceExpression(GetUniqueName(manager, value));
    }

    protected void SerializeEvents(IDesignerSerializationManager manager, CodeStatementCollection statements, object value,
        params Attribute[]? filter)
    {
        if (manager.GetService(typeof(IEventBindingService)) == null) return;
        foreach (EventDescriptor descriptor in GetEventsHelper(manager, value, filter).Sort())
            SerializeEvent(manager, statements, value, descriptor);
    }

    protected void SerializeEvent(IDesignerSerializationManager manager, CodeStatementCollection statements, object value,
        EventDescriptor descriptor)
    {
        if (manager.GetService(typeof(IEventBindingService)) is not IEventBindingService events) return;
        if (events.GetEventProperty(descriptor).GetValue(value) is not string { Length: > 0 } handler) return;
        var root = manager.Context[typeof(RootContext)] as RootContext;
        statements.Add(new CodeAttachEventStatement(Target(manager, value), descriptor.Name,
            new CodeDelegateCreateExpression(new CodeTypeReference(descriptor.EventType), root?.Expression ?? new CodeThisReferenceExpression(), handler)));
    }

    private static CultureInfo Culture(IDesignerSerializationManager manager)
    {
        var root = (manager.Context[typeof(RootContext)] as RootContext)?.Value;
        if (root == null) return CultureInfo.InvariantCulture;
        var properties = TypeDescriptor.GetProperties(root);
        return (properties["LoadLanguage"] ?? properties["Language"])?.GetValue(root) as CultureInfo ?? CultureInfo.InvariantCulture;
    }

    private static string Prefix(IDesignerSerializationManager manager, object instance) =>
        manager.Context[typeof(RootContext)] is RootContext root && root.Value == instance ? "$this" :
            manager.GetName(instance) ?? instance.GetType().Name;

    protected void SerializePropertiesToResources(IDesignerSerializationManager manager, CodeStatementCollection statements,
        object value, Attribute[]? filter)
    {
        if (manager.GetService(typeof(IResourceService)) is not IResourceService service) return;
        var writer = service.GetResourceWriter(Culture(manager));
        if (writer == null) return;
        var name = Prefix(manager, value);
        foreach (PropertyDescriptor property in GetPropertiesHelper(manager, value, filter))
        {
            if (property.IsReadOnly || property.SerializationVisibility != DesignerSerializationVisibility.Visible ||
                !property.ShouldSerializeValue(value)) continue;
            writer.AddResource(name + "." + property.Name, property.GetValue(value));
        }
    }

    protected void DeserializePropertiesFromResources(IDesignerSerializationManager manager, object value, Attribute[]? filter)
    {
        if (manager.GetService(typeof(IResourceService)) is not IResourceService service) return;
        var prefix = Prefix(manager, value) + ".";
        var properties = GetPropertiesHelper(manager, value, filter);
        var cultures = new Stack<CultureInfo>();
        for (var culture = Culture(manager); ; culture = culture.Parent)
        {
            cultures.Push(culture);
            if (culture.Equals(CultureInfo.InvariantCulture)) break;
        }
        foreach (var culture in cultures)
        {
            var reader = service.GetResourceReader(culture);
            if (reader == null) continue;
            foreach (DictionaryEntry item in reader)
                if (item.Key is string key && key.StartsWith(prefix, StringComparison.Ordinal) &&
                    properties[key[prefix.Length..]] is { IsReadOnly: false } property) property.SetValue(value, item.Value);
        }
    }

    protected void SerializeResource(IDesignerSerializationManager manager, string resourceName, object? value) =>
        (manager.GetService(typeof(IResourceService)) as IResourceService)?.GetResourceWriter(Culture(manager))?.AddResource(resourceName, value);
    protected void SerializeResourceInvariant(IDesignerSerializationManager manager, string resourceName, object? value) =>
        (manager.GetService(typeof(IResourceService)) as IResourceService)?.GetResourceWriter(CultureInfo.InvariantCulture)?.AddResource(resourceName, value);

    protected CodeExpression SerializeToResourceExpression(IDesignerSerializationManager manager, object? value) =>
        SerializeToResourceExpression(manager, value, false);

    protected CodeExpression SerializeToResourceExpression(IDesignerSerializationManager manager, object? value, bool ensureInvariant)
    {
        if (value == null) return new CodePrimitiveExpression(null);
        var state = For(manager);
        string name = manager.Context[typeof(ExpressionContext)] is ExpressionContext { Expression: CodePropertyReferenceExpression property } context ?
            Prefix(manager, context.Owner) + "." + property.PropertyName : "resource" + (++state.ResourceNumber).ToString(CultureInfo.InvariantCulture);
        if (ensureInvariant) SerializeResourceInvariant(manager, name, value);
        else SerializeResource(manager, name, value);
        if (manager.Context[typeof(CodeStatementCollection)] is CodeStatementCollection statements)
            EnsureResources(manager, statements);
        return ResourceExpression(name, value.GetType());
    }

    internal static void EnsureResources(IDesignerSerializationManager manager, CodeStatementCollection statements)
    {
        var state = For(manager);
        if (state.ResourcesDeclared) return;
        state.ResourcesDeclared = true;
        var type = manager.Context[typeof(CodeTypeDeclaration)] is CodeTypeDeclaration declaration ?
            new CodeTypeOfExpression(declaration.Name) : new CodeTypeOfExpression(typeof(object));
        statements.Insert(0, new CodeVariableDeclarationStatement(typeof(ComponentResourceManager), "resources",
            new CodeObjectCreateExpression(typeof(ComponentResourceManager), type)));
    }

    internal static CodeExpression ResourceExpression(string name, Type type)
    {
        var expression = new CodeMethodInvokeExpression(new CodeVariableReferenceExpression("resources"),
            type == typeof(string) ? "GetString" : "GetObject", new CodePrimitiveExpression(name));
        return type == typeof(string) ? expression : new CodeCastExpression(type, expression);
    }
}
