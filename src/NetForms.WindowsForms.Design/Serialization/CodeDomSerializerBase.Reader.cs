using System.CodeDom;
using System.Globalization;
using System.Reflection;

namespace System.ComponentModel.Design.Serialization;

// This interpreter consumes in-memory CodeDOM supplied by a designer or one of its serializers.
// The source-file preview reads syntax in NetForms.Design.Serialization without invoking this code.
public abstract partial class CodeDomSerializerBase
{
    internal static Type ResolveType(IDesignerSerializationManager manager, CodeTypeReference reference)
    {
        if (reference.ArrayRank > 0 && reference.ArrayElementType != null)
        {
            var element = ResolveType(manager, reference.ArrayElementType);
            return reference.ArrayRank == 1 ? element.MakeArrayType() : element.MakeArrayType(reference.ArrayRank);
        }
        string name = reference.BaseType;
        var type = manager.GetType(name) ?? Type.GetType(name, false) ??
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name, false)).FirstOrDefault(t => t != null);
        if (type == null && manager.Context[typeof(CodeTypeDeclaration)] is CodeTypeDeclaration declaration &&
            name == declaration.Name && manager.Context[typeof(RootContext)] is RootContext root) return root.Value.GetType();
        if (type == null) throw new TypeLoadException($"Cannot resolve the design type '{name}'.");
        if (type.IsGenericTypeDefinition && reference.TypeArguments.Count > 0)
            type = type.MakeGenericType(reference.TypeArguments.Cast<CodeTypeReference>().Select(t => ResolveType(manager, t)).ToArray());
        return type;
    }

    private static object? ConvertValue(object? value, Type type)
    {
        if (value == null || type.IsInstanceOfType(value)) return value;
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsEnum) return value is string name ? Enum.Parse(type, name) : Enum.ToObject(type, value);
        if (TypeDescriptor.GetConverter(type) is { } converter && converter.CanConvertFrom(value.GetType()))
            return converter.ConvertFrom(null, CultureInfo.InvariantCulture, value);
        return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
    }

    private static object? Lookup(IDesignerSerializationManager manager, string name)
    {
        if (For(manager).Locals.TryGetValue(name, out var value)) return value;
        return manager.GetInstance(name) ?? throw new InvalidOperationException($"Unknown design object '{name}'.");
    }

    protected object? DeserializeExpression(IDesignerSerializationManager manager, string? name, CodeExpression expression)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(expression);
        object? Evaluate(CodeExpression item) => DeserializeExpression(manager, null, item);
        object?[] Arguments(CodeExpressionCollection args) => args.Cast<CodeExpression>().Select(Evaluate).ToArray();
        object? result;
        switch (expression)
        {
            case CodePrimitiveExpression literal: result = literal.Value; break;
            case CodeThisReferenceExpression or CodeBaseReferenceExpression:
                result = (manager.Context[typeof(RootContext)] as RootContext)?.Value ??
                    (manager.GetService(typeof(IDesignerHost)) as IDesignerHost)?.RootComponent;
                break;
            case CodeTypeOfExpression typeOf: result = ResolveType(manager, typeOf.Type); break;
            case CodeTypeReferenceExpression reference: result = ResolveType(manager, reference.Type); break;
            case CodeVariableReferenceExpression variable: result = Lookup(manager, variable.VariableName); break;
            case CodeArgumentReferenceExpression argument: result = Lookup(manager, argument.ParameterName); break;
            case CodeDefaultValueExpression defaultValue:
                Type type = ResolveType(manager, defaultValue.Type);
                result = type.IsValueType ? Activator.CreateInstance(type) : null;
                break;
            case CodeObjectCreateExpression creation:
            {
                var createdType = ResolveType(manager, creation.CreateType);
                if (createdType == typeof(ComponentResourceManager) && manager.GetService(typeof(IResourceService)) is IResourceService service)
                    result = new DesignResources(service, Culture(manager));
                else
                    result = DeserializeInstance(manager, createdType, Arguments(creation.Parameters), name,
                        name != null && typeof(IComponent).IsAssignableFrom(createdType));
                break;
            }
            case CodeArrayCreateExpression array:
            {
                var element = ResolveType(manager, array.CreateType);
                if (element.IsArray) element = element.GetElementType()!;
                int count = array.Initializers.Count != 0 ? array.Initializers.Count :
                    array.SizeExpression == null ? array.Size : Convert.ToInt32(Evaluate(array.SizeExpression), CultureInfo.InvariantCulture);
                var items = Array.CreateInstance(element, count);
                for (int i = 0; i < array.Initializers.Count; ++i)
                    items.SetValue(ConvertValue(Evaluate(array.Initializers[i]), element), i);
                result = items;
                break;
            }
            case CodeCastExpression cast:
                result = ConvertValue(Evaluate(cast.Expression!), ResolveType(manager, cast.TargetType));
                break;
            case CodeFieldReferenceExpression field:
            {
                if (field.TargetObject is null or CodeThisReferenceExpression &&
                    (For(manager).Locals.TryGetValue(field.FieldName, out result) || (result = manager.GetInstance(field.FieldName)) != null))
                    break;
                result = ReadMember(Evaluate(field.TargetObject ?? new CodeThisReferenceExpression()), field.FieldName);
                break;
            }
            case CodePropertyReferenceExpression property:
                result = ReadMember(Evaluate(property.TargetObject ?? new CodeThisReferenceExpression()), property.PropertyName);
                break;
            case CodeArrayIndexerExpression index:
                result = ((Array)Evaluate(index.TargetObject!)!).GetValue(Arguments(index.Indices).Select(i => Convert.ToInt32(i)).ToArray());
                break;
            case CodeIndexerExpression index:
            {
                object target = Evaluate(index.TargetObject!) ?? throw new InvalidOperationException("The indexer target is null.");
                result = target.GetType().InvokeMember("Item", BindingFlags.Public | BindingFlags.Instance | BindingFlags.GetProperty,
                    null, target, Arguments(index.Indices), CultureInfo.InvariantCulture);
                break;
            }
            case CodeBinaryOperatorExpression binary:
                result = Binary(Evaluate(binary.Left!), binary.Operator, Evaluate(binary.Right!));
                break;
            case CodeMethodInvokeExpression invoke:
            {
                var target = Evaluate(invoke.Method.TargetObject ?? new CodeThisReferenceExpression());
                var args = Arguments(invoke.Parameters);
                string method = invoke.Method.MethodName;
                if (target is DesignResources resources)
                {
                    if (method == "ApplyResources" && args is [object obj, string prefix])
                    {
                        resources.Apply(obj, prefix);
                        return null;
                    }
                    if (method is "GetObject" or "GetString" && args is [string key]) return resources.Values.GetValueOrDefault(key);
                    throw new InvalidOperationException("Unsupported resource operation.");
                }
                bool isStatic = invoke.Method.TargetObject is CodeTypeReferenceExpression;
                Type owner = isStatic ? (Type)target! : target?.GetType() ?? throw new InvalidOperationException("The method target is null.");
                const BindingFlags flags = BindingFlags.Public | BindingFlags.InvokeMethod | BindingFlags.OptionalParamBinding;
                result = owner.InvokeMember(method, flags | (isStatic ? BindingFlags.Static : BindingFlags.Instance),
                    null, isStatic ? null : target, args, CultureInfo.InvariantCulture);
                break;
            }
            default:
                throw new NotSupportedException($"Unsupported design expression '{expression.GetType().Name}'.");
        }
        if (!string.IsNullOrEmpty(name))
        {
            For(manager).Locals[name] = result;
            if (result != null && expression is not CodeObjectCreateExpression && manager.GetName(result) == null)
                manager.SetName(result, name);
        }
        return result;
    }

    private static object? ReadMember(object? target, string name)
    {
        if (target == null) throw new InvalidOperationException($"The target of '{name}' is null.");
        if (target is not Type && TypeDescriptor.GetProperties(target)[name] is { } property) return property.GetValue(target);
        var type = target as Type ?? target.GetType();
        const BindingFlags flags = BindingFlags.Public | BindingFlags.GetProperty | BindingFlags.GetField;
        return type.InvokeMember(name, flags | (target is Type ? BindingFlags.Static : BindingFlags.Instance), null,
            target is Type ? null : target, null, CultureInfo.InvariantCulture);
    }

    private static object? Binary(object? left, CodeBinaryOperatorType op, object? right)
    {
        if (op == CodeBinaryOperatorType.Add && (left is string || right is string)) return string.Concat(left, right);
        if (op == CodeBinaryOperatorType.ValueEquality) return Equals(left, right);
        if (op == CodeBinaryOperatorType.IdentityEquality) return ReferenceEquals(left, right);
        if (op == CodeBinaryOperatorType.IdentityInequality) return !ReferenceEquals(left, right);
        if (left is bool a && right is bool b) return op switch
        {
            CodeBinaryOperatorType.BooleanAnd or CodeBinaryOperatorType.BitwiseAnd => a && b,
            CodeBinaryOperatorType.BooleanOr or CodeBinaryOperatorType.BitwiseOr => a || b,
            _ => throw new NotSupportedException(op.ToString())
        };
        Type type = left?.GetType() ?? typeof(int);
        if (op is CodeBinaryOperatorType.BitwiseAnd or CodeBinaryOperatorType.BitwiseOr)
        {
            long x = Convert.ToInt64(left, CultureInfo.InvariantCulture), y = Convert.ToInt64(right, CultureInfo.InvariantCulture);
            return ConvertValue(op == CodeBinaryOperatorType.BitwiseAnd ? x & y : x | y, type);
        }
        decimal first = Convert.ToDecimal(left, CultureInfo.InvariantCulture), second = Convert.ToDecimal(right, CultureInfo.InvariantCulture);
        return op switch
        {
            CodeBinaryOperatorType.Add => ConvertValue(first + second, type),
            CodeBinaryOperatorType.Subtract => ConvertValue(first - second, type),
            CodeBinaryOperatorType.Multiply => ConvertValue(first * second, type),
            CodeBinaryOperatorType.Divide => ConvertValue(first / second, type),
            CodeBinaryOperatorType.Modulus => ConvertValue(first % second, type),
            CodeBinaryOperatorType.LessThan => first < second, CodeBinaryOperatorType.GreaterThan => first > second,
            CodeBinaryOperatorType.LessThanOrEqual => first <= second, CodeBinaryOperatorType.GreaterThanOrEqual => first >= second,
            _ => throw new NotSupportedException(op.ToString())
        };
    }

    protected void DeserializeStatement(IDesignerSerializationManager manager, CodeStatement statement) => Execute(manager, statement);

    internal object? Execute(IDesignerSerializationManager manager, CodeStatement statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        object? Evaluate(CodeExpression expression) => DeserializeExpression(manager, null, expression);
        manager.Context.Push(statement);
        try
        {
            switch (statement)
            {
                case CodeCommentStatement: return null;
                case CodeVariableDeclarationStatement variable:
                    if (variable.InitExpression == null) return null;
                    return DeserializeExpression(manager, variable.Name, variable.InitExpression);
                case CodeAssignStatement assign when assign.Left is CodeVariableReferenceExpression variable:
                    return DeserializeExpression(manager, variable.VariableName, assign.Right);
                case CodeAssignStatement assign when assign.Left is CodeFieldReferenceExpression field &&
                    field.TargetObject is null or CodeThisReferenceExpression:
                    return DeserializeExpression(manager, field.FieldName, assign.Right);
                case CodeAssignStatement assign when assign.Left is CodePropertyReferenceExpression property:
                {
                    object target = Evaluate(property.TargetObject ?? new CodeThisReferenceExpression()) ??
                        throw new InvalidOperationException("The property target is null.");
                    var descriptor = TypeDescriptor.GetProperties(target)[property.PropertyName] ??
                        throw new MissingMemberException(target.GetType().FullName, property.PropertyName);
                    descriptor.SetValue(target, ConvertValue(Evaluate(assign.Right), descriptor.PropertyType));
                    return null;
                }
                case CodeAssignStatement assign when assign.Left is CodeFieldReferenceExpression field:
                {
                    var target = Evaluate(field.TargetObject!)!;
                    var info = target.GetType().GetField(field.FieldName) ?? throw new MissingFieldException(field.FieldName);
                    info.SetValue(target, ConvertValue(Evaluate(assign.Right), info.FieldType));
                    return null;
                }
                case CodeAssignStatement assign when assign.Left is CodeArrayIndexerExpression index:
                {
                    var array = (Array)Evaluate(index.TargetObject!)!;
                    array.SetValue(Evaluate(assign.Right), index.Indices.Cast<CodeExpression>().Select(i => Convert.ToInt32(Evaluate(i))).ToArray());
                    return null;
                }
                case CodeAttachEventStatement attach:
                    Bind(attach.Event, attach.Listener);
                    return null;
                case CodeRemoveEventStatement remove:
                    Bind(remove.Event, null);
                    return null;
                case CodeExpressionStatement expression: return Evaluate(expression.Expression);
                case CodeMethodReturnStatement returned: return returned.Expression == null ? null : Evaluate(returned.Expression);
                case CodeConditionStatement condition:
                    var branch = Evaluate(condition.Condition) is true ? condition.TrueStatements : condition.FalseStatements;
                    foreach (CodeStatement item in branch) Execute(manager, item);
                    return null;
                default: throw new NotSupportedException($"Unsupported design statement '{statement.GetType().Name}'.");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            manager.ReportError(new CodeDomSerializerException(ex is TargetInvocationException { InnerException: { } inner } ? inner : ex,
                statement.LinePragma));
            return null;
        }
        finally { manager.Context.Pop(); }

        void Bind(CodeEventReferenceExpression reference, CodeExpression? listener)
        {
            if (manager.GetService(typeof(IEventBindingService)) is not IEventBindingService binding) return;
            object target = Evaluate(reference.TargetObject ?? new CodeThisReferenceExpression())!;
            var descriptor = TypeDescriptor.GetEvents(target)[reference.EventName] ?? throw new MissingMemberException(reference.EventName);
            string? methodName = listener switch
            {
                CodeDelegateCreateExpression creation => creation.MethodName,
                CodeMethodReferenceExpression method => method.MethodName,
                _ => null
            };
            binding.GetEventProperty(descriptor).SetValue(target, methodName);
        }
    }

    private sealed class DesignResources
    {
        internal readonly Dictionary<string, object?> Values = new(StringComparer.Ordinal);

        internal DesignResources(IResourceService resources, CultureInfo culture)
        {
            var cultures = new Stack<CultureInfo>();
            for (; ; culture = culture.Parent)
            {
                cultures.Push(culture);
                if (culture.Equals(CultureInfo.InvariantCulture)) break;
            }
            foreach (var info in cultures)
                if (resources.GetResourceReader(info) is { } reader)
                    foreach (DictionaryEntry item in reader)
                        if (item.Key is string key) Values[key] = item.Value;
        }

        internal void Apply(object target, string name)
        {
            var properties = TypeDescriptor.GetProperties(target);
            foreach (var (key, value) in Values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                if (key.StartsWith(name + ".", StringComparison.Ordinal) &&
                    properties[key[(name.Length + 1)..]] is { IsReadOnly: false } property) property.SetValue(target, value);
        }
    }
}
