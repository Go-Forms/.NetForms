using System.CodeDom;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace System.ComponentModel.Design.Serialization;

[EditorBrowsable(EditorBrowsableState.Advanced)]
public abstract partial class CodeDomSerializerBase
{
    internal sealed class State
    {
        internal readonly Dictionary<object, (CodeExpression Expression, bool Preset)> Expressions = new(ReferenceEqualityComparer.Instance);
        internal readonly Dictionary<string, object?> Locals = new(StringComparer.Ordinal);
        internal readonly HashSet<object> Visiting = new(ReferenceEqualityComparer.Instance);
        internal readonly HashSet<string> Names = new(StringComparer.Ordinal);
        internal readonly HashSet<object> AppliedResources = new(ReferenceEqualityComparer.Instance);
        internal int ResourceNumber;
        internal bool ResourcesDeclared;
    }

    private static readonly ConditionalWeakTable<IDesignerSerializationManager, State> Sessions = new();
    internal static State For(IDesignerSerializationManager manager) => Sessions.GetValue(manager, static m =>
    {
        m.SerializationComplete += Clear;
        return new State();
        void Clear(object? sender, EventArgs args)
        {
            Sessions.Remove(m);
            m.SerializationComplete -= Clear;
        }
    });

    protected static TypeDescriptionProvider GetTargetFrameworkProvider(IServiceProvider provider, object instance)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(instance);
        var service = provider.GetService(typeof(TypeDescriptionProviderService)) as TypeDescriptionProviderService;
        return instance is Type type ? service?.GetProvider(type) ?? TypeDescriptor.GetProvider(type)
            : service?.GetProvider(instance) ?? TypeDescriptor.GetProvider(instance);
    }

    protected static Type GetReflectionTypeFromTypeHelper(IDesignerSerializationManager manager, Type type) =>
        GetTargetFrameworkProvider(manager, type).GetReflectionType(type);
    protected static Type GetReflectionTypeHelper(IDesignerSerializationManager manager, object instance) =>
        GetTargetFrameworkProvider(manager, instance).GetReflectionType(instance);

    private static ICustomTypeDescriptor? Descriptor(IDesignerSerializationManager manager, object instance) =>
        manager.GetService(typeof(TypeDescriptionProviderService)) is TypeDescriptionProviderService service
            ? service.GetProvider(instance)?.GetTypeDescriptor(instance) : null;

    protected static PropertyDescriptorCollection GetPropertiesHelper(IDesignerSerializationManager manager, object instance, Attribute[]? attributes) =>
        Descriptor(manager, instance)?.GetProperties(attributes) ?? TypeDescriptor.GetProperties(instance, attributes);
    protected static EventDescriptorCollection GetEventsHelper(IDesignerSerializationManager manager, object instance, Attribute[]? attributes) =>
        Descriptor(manager, instance)?.GetEvents(attributes) ?? TypeDescriptor.GetEvents(instance, attributes ?? []);
    protected static AttributeCollection GetAttributesHelper(IDesignerSerializationManager manager, object instance) =>
        Descriptor(manager, instance)?.GetAttributes() ?? TypeDescriptor.GetAttributes(instance);
    protected static AttributeCollection GetAttributesFromTypeHelper(IDesignerSerializationManager manager, Type type) =>
        GetTargetFrameworkProvider(manager, type).GetTypeDescriptor(type)?.GetAttributes() ?? TypeDescriptor.GetAttributes(type);

    protected virtual object DeserializeInstance(IDesignerSerializationManager manager, Type type, object?[]? parameters,
        string? name, bool addToContainer) => manager.CreateInstance(type, parameters, name, addToContainer);

    protected CodeDomSerializer? GetSerializer(IDesignerSerializationManager manager, object? value) => GetSerializer(manager, value?.GetType());
    protected CodeDomSerializer? GetSerializer(IDesignerSerializationManager manager, Type? valueType) =>
        manager.GetSerializer(valueType, typeof(CodeDomSerializer)) as CodeDomSerializer;

    protected CodeExpression? GetExpression(IDesignerSerializationManager manager, object value)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(value);
        if (For(manager).Expressions.TryGetValue(value, out var expression)) return expression.Expression;
        if (manager.Context[typeof(RootContext)] is RootContext root && ReferenceEquals(root.Value, value)) return root.Expression;
        if (manager.Context[typeof(ExpressionContext)] is ExpressionContext context && ReferenceEquals(context.PresetValue, value))
            return context.Expression;
        return null;
    }

    protected void SetExpression(IDesignerSerializationManager manager, object value, CodeExpression expression) =>
        SetExpression(manager, value, expression, false);
    protected void SetExpression(IDesignerSerializationManager manager, object value, CodeExpression expression, bool isPreset)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(expression);
        For(manager).Expressions[value] = (expression, isPreset);
    }

    protected bool IsSerialized(IDesignerSerializationManager manager, object value) => IsSerialized(manager, value, false);
    protected bool IsSerialized(IDesignerSerializationManager manager, object value, bool honorPreset)
    {
        if (For(manager).Expressions.TryGetValue(value, out var entry)) return !entry.Preset || honorPreset;
        return honorPreset && GetExpression(manager, value) != null;
    }

    protected string GetUniqueName(IDesignerSerializationManager manager, object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (manager.GetName(value) is { Length: > 0 } existing) return existing;
        var state = For(manager);
        var type = value.GetType();
        string? name = (manager.GetService(typeof(INameCreationService)) as INameCreationService)?
            .CreateName(manager.GetService(typeof(IContainer)) as IContainer, type);
        if (string.IsNullOrEmpty(name) || state.Names.Contains(name))
        {
            string prefix = type.Name.Split('`')[0];
            prefix = char.ToLowerInvariant(prefix[0]) + prefix[1..];
            int i = 1;
            do { name = prefix + i++.ToString(CultureInfo.InvariantCulture); }
            while (state.Names.Contains(name) || manager.GetInstance(name) != null);
        }
        state.Names.Add(name);
        manager.SetName(value, name);
        return name;
    }

    protected CodeExpression? SerializeCreationExpression(IDesignerSerializationManager manager, object value, out bool isComplete)
    {
        ArgumentNullException.ThrowIfNull(value);
        isComplete = true;
        var type = value.GetType();
        if (type.IsEnum) return EnumExpression(type, value);
        if (value is Type reflected) return new CodeTypeOfExpression(reflected);
        if (type.IsPrimitive || value is string or decimal) return new CodePrimitiveExpression(value);
        if (value is Array array && array.Rank == 1) return ArrayExpression(manager, array);
        if (value is TimeSpan time) return new CodeObjectCreateExpression(typeof(TimeSpan), new CodePrimitiveExpression(time.Ticks));
        if (value is DateTime date) return new CodeObjectCreateExpression(typeof(DateTime),
            new CodePrimitiveExpression(date.Ticks), EnumExpression(typeof(DateTimeKind), date.Kind));
        if (value is Guid id) return new CodeObjectCreateExpression(typeof(Guid), new CodePrimitiveExpression(id.ToString()));
        if (value is Color color)
        {
            if (color.IsEmpty) return new CodeFieldReferenceExpression(new CodeTypeReferenceExpression(typeof(Color)), "Empty");
            if (color.IsKnownColor) return new CodePropertyReferenceExpression(new CodeTypeReferenceExpression(
                color.IsSystemColor ? typeof(SystemColors) : typeof(Color)), color.Name);
            return new CodeMethodInvokeExpression(new CodeTypeReferenceExpression(typeof(Color)), nameof(Color.FromArgb),
                new CodePrimitiveExpression(color.ToArgb()));
        }
        if (value is IComponent)
        {
            isComplete = false;
            return new CodeObjectCreateExpression(type);
        }
        var converter = TypeDescriptor.GetConverter(value);
        if (converter.CanConvertTo(typeof(InstanceDescriptor)) &&
            converter.ConvertTo(null, CultureInfo.InvariantCulture, value, typeof(InstanceDescriptor)) is InstanceDescriptor descriptor)
        {
            isComplete = descriptor.IsComplete;
            var arguments = descriptor.Arguments.Cast<object?>().Select(v =>
                SerializeToExpression(manager, v) ?? new CodePrimitiveExpression(null)).ToArray();
            var member = descriptor.MemberInfo;
            if (member?.DeclaringType is { } declaring)
            {
                var target = new CodeTypeReferenceExpression(declaring);
                switch (member)
                {
                    case ConstructorInfo: return new CodeObjectCreateExpression(declaring, arguments);
                    case MethodInfo method when method.IsStatic: return new CodeMethodInvokeExpression(target, member.Name, arguments);
                    case PropertyInfo: return new CodePropertyReferenceExpression(target, member.Name);
                    case FieldInfo: return new CodeFieldReferenceExpression(target, member.Name);
                }
            }
        }
        if (value is Image or Icon || type.GetConstructor(Type.EmptyTypes) == null)
            return SerializeToResourceExpression(manager, value);
        isComplete = false;
        return new CodeObjectCreateExpression(type);
    }

    private static CodeExpression EnumExpression(Type type, object value)
    {
        var names = value.ToString()!.Split(", ", StringSplitOptions.RemoveEmptyEntries);
        if (names.Length == 0 || !Enum.IsDefined(type, names[0]))
            return new CodeCastExpression(type, new CodePrimitiveExpression(Convert.ChangeType(value, Enum.GetUnderlyingType(type), CultureInfo.InvariantCulture)));
        CodeExpression expression = new CodeFieldReferenceExpression(new CodeTypeReferenceExpression(type), names[0]);
        foreach (var name in names.Skip(1))
            expression = new CodeBinaryOperatorExpression(expression, CodeBinaryOperatorType.BitwiseOr,
                new CodeFieldReferenceExpression(new CodeTypeReferenceExpression(type), name));
        return expression;
    }

    internal CodeArrayCreateExpression ArrayExpression(IDesignerSerializationManager manager, Array array)
    {
        var type = array.GetType().GetElementType()!;
        return new CodeArrayCreateExpression(type, array.Cast<object?>().Select(item => SerializeToExpression(manager, item) ??
            new CodePrimitiveExpression(null)).ToArray());
    }

    protected CodeExpression? SerializeToExpression(IDesignerSerializationManager manager, object? value)
    {
        if (value == null) return new CodePrimitiveExpression(null);
        if (GetExpression(manager, value) is { } existing) return existing;
        if (value is IComponent && manager.GetName(value) is { Length: > 0 } name &&
            manager.Context[typeof(RootContext)] is RootContext root)
            return new CodeFieldReferenceExpression(root.Expression, name);
        if (!For(manager).Visiting.Add(value)) return null;
        try
        {
            var output = GetSerializer(manager, value)?.Serialize(manager, value);
            if (output is CodeExpression expression) return expression;
            if (manager.Context[typeof(CodeStatementCollection)] is CodeStatementCollection statements)
                Append(statements, output);
            return GetExpression(manager, value);
        }
        finally { For(manager).Visiting.Remove(value); }
    }

    internal static void Append(CodeStatementCollection target, object? serialized)
    {
        if (serialized is CodeStatement statement) target.Add(statement);
        else if (serialized is CodeStatementCollection items && !ReferenceEquals(target, items)) target.AddRange(items);
    }
}
