using System.CodeDom;
using System.Globalization;
using System.Reflection;

namespace System.ComponentModel.Design.Serialization;

internal sealed class DesignerSerializerProvider : IDesignerSerializationProvider
{
    public object? GetSerializer(IDesignerSerializationManager manager, object? currentSerializer, Type? objectType, Type serializerType)
    {
        if (currentSerializer != null) return currentSerializer;
        if (serializerType == typeof(TypeCodeDomSerializer)) return new TypeCodeDomSerializer();
        if (serializerType != typeof(CodeDomSerializer)) return null;
        if (objectType == typeof(ImageList)) return new ImageListCodeDomSerializer();
        if (objectType != null && typeof(ICollection).IsAssignableFrom(objectType)) return new CollectionCodeDomSerializer();
        return new CodeDomSerializer();
    }
}

public abstract class MemberCodeDomSerializer : CodeDomSerializerBase
{
    public abstract void Serialize(IDesignerSerializationManager manager, object value, MemberDescriptor descriptor, CodeStatementCollection statements);
    public abstract bool ShouldSerialize(IDesignerSerializationManager manager, object value, MemberDescriptor descriptor);
}

[DefaultSerializationProvider(typeof(DesignerSerializerProvider))]
public class CodeDomSerializer : CodeDomSerializerBase
{
    public virtual string? GetTargetComponentName(CodeStatement? statement, CodeExpression? expression, Type? targetType) => expression switch
    {
        CodeVariableReferenceExpression variable => variable.VariableName,
        CodeFieldReferenceExpression field => field.FieldName,
        _ => null
    };

    protected object? DeserializeStatementToInstance(IDesignerSerializationManager manager, CodeStatement statement) => Execute(manager, statement);

    public virtual object? Deserialize(IDesignerSerializationManager manager, object codeObject)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(codeObject);
        if (codeObject is CodeExpression expression) return DeserializeExpression(manager, null, expression);
        if (codeObject is CodeStatement statement) return Execute(manager, statement);
        if (codeObject is not CodeStatementCollection statements) throw new ArgumentException("Expected a design expression or statement.", nameof(codeObject));
        object? result = null;
        foreach (CodeStatement item in statements)
        {
            var value = Execute(manager, item);
            if (value != null && result == null && item is CodeVariableDeclarationStatement or CodeAssignStatement) result = value;
        }
        return result;
    }

    public virtual object? Serialize(IDesignerSerializationManager manager, object? value)
    {
        ArgumentNullException.ThrowIfNull(manager);
        if (value == null) return new CodePrimitiveExpression(null);
        if (IsSerialized(manager, value)) return GetExpression(manager, value);
        var creation = SerializeCreationExpression(manager, value, out bool complete);
        if (complete) return creation;
        var statements = new CodeStatementCollection();
        var reference = GetExpression(manager, value);
        if (reference == null)
        {
            var name = GetUniqueName(manager, value);
            if (manager.Context[typeof(CodeTypeDeclaration)] is CodeTypeDeclaration declaration)
            {
                if (!declaration.Members.OfType<CodeMemberField>().Any(f => f.Name == name))
                    declaration.Members.Add(new CodeMemberField(value.GetType(), name));
                reference = new CodeFieldReferenceExpression(new CodeThisReferenceExpression(), name);
                statements.Add(new CodeAssignStatement(reference, creation!));
            }
            else
            {
                reference = new CodeVariableReferenceExpression(name);
                statements.Add(new CodeVariableDeclarationStatement(value.GetType(), name, creation));
            }
        }
        SetExpression(manager, value, reference);
        WriteMembers(manager, statements, value);
        return statements;
    }

    internal void WriteMembers(IDesignerSerializationManager manager, CodeStatementCollection statements, object value)
    {
        SerializeProperties(manager, statements, value, null);
        SerializeEvents(manager, statements, value);
    }

    public virtual object? SerializeAbsolute(IDesignerSerializationManager manager, object value)
    {
        ArgumentNullException.ThrowIfNull(manager);
        manager.Context.Push(new SerializeAbsoluteContext());
        try { return Serialize(manager, value); }
        finally { manager.Context.Pop(); }
    }

    public virtual CodeStatementCollection SerializeMember(IDesignerSerializationManager manager, object owningObject, MemberDescriptor member)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(owningObject);
        ArgumentNullException.ThrowIfNull(member);
        var statements = new CodeStatementCollection();
        manager.Context.Push(statements);
        try
        {
            switch (member)
            {
                case PropertyDescriptor property: SerializeProperty(manager, statements, owningObject, property); break;
                case EventDescriptor descriptor: SerializeEvent(manager, statements, owningObject, descriptor); break;
                default: throw new ArgumentException("Expected a property or an event.", nameof(member));
            }
            return statements;
        }
        finally { manager.Context.Pop(); }
    }

    public virtual CodeStatementCollection SerializeMemberAbsolute(IDesignerSerializationManager manager, object owningObject, MemberDescriptor member)
    {
        manager.Context.Push(new SerializeAbsoluteContext(member));
        try { return SerializeMember(manager, owningObject, member); }
        finally { manager.Context.Pop(); }
    }

    protected CodeExpression? SerializeToReferenceExpression(IDesignerSerializationManager manager, object value)
    {
        if (GetExpression(manager, value) is { } known) return known;
        return manager.GetName(value) is { Length: > 0 } ? Target(manager, value) : SerializeToExpression(manager, value);
    }
}

public class CollectionCodeDomSerializer : CodeDomSerializer
{
    protected bool MethodSupportsSerialization(MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return method.IsPublic && !method.IsStatic && !method.ContainsGenericParameters &&
            method.GetCustomAttribute<DesignerSerializationVisibilityAttribute>()?.Visibility != DesignerSerializationVisibility.Hidden &&
            method.GetParameters().All(p => !p.ParameterType.IsByRef && !p.ParameterType.IsPointer);
    }

    public override object? Serialize(IDesignerSerializationManager manager, object? value)
    {
        if (value is not ICollection items) return base.Serialize(manager, value);
        var context = manager.Context[typeof(ExpressionContext)] as ExpressionContext;
        var target = context?.Expression ?? GetExpression(manager, value);
        return SerializeCollection(manager, target, context?.ExpressionType ?? value.GetType(), items, items);
    }

    protected virtual object? SerializeCollection(IDesignerSerializationManager manager, CodeExpression? targetExpression, Type targetType,
        ICollection originalCollection, ICollection valuesToSerialize)
    {
        ArgumentNullException.ThrowIfNull(valuesToSerialize);
        var items = valuesToSerialize.Cast<object?>().ToArray();
        if (targetType.IsArray || originalCollection is Array)
        {
            var element = targetType.GetElementType() ?? originalCollection.GetType().GetElementType() ?? typeof(object);
            return new CodeArrayCreateExpression(element, items.Select(item => SerializeToExpression(manager, item) ??
                new CodePrimitiveExpression(null)).ToArray());
        }
        var result = new CodeStatementCollection();
        if (targetExpression == null)
        {
            var name = GetUniqueName(manager, originalCollection);
            targetExpression = new CodeVariableReferenceExpression(name);
            result.Add(new CodeVariableDeclarationStatement(targetType, name, new CodeObjectCreateExpression(targetType)));
        }
        SetExpression(manager, originalCollection, targetExpression);
        var methods = targetType.GetMethods().Where(MethodSupportsSerialization).ToArray();
        var addRange = methods.FirstOrDefault(m => m.Name == "AddRange" && m.GetParameters() is [{ ParameterType.IsArray: true } p] &&
            items.All(item => item == null || p.ParameterType.GetElementType()!.IsInstanceOfType(item)));
        if (items.Length == 0) return result;
        if (addRange != null)
        {
            var element = addRange.GetParameters()[0].ParameterType.GetElementType()!;
            var expressions = items.Select(item => SerializeToExpression(manager, item) ?? new CodePrimitiveExpression(null)).ToArray();
            result.Add(new CodeMethodInvokeExpression(targetExpression, "AddRange", new CodeArrayCreateExpression(element, expressions)));
        }
        else
        {
            foreach (var item in items)
            {
                if (item is DictionaryEntry pair)
                    result.Add(new CodeMethodInvokeExpression(targetExpression, "Add",
                        SerializeToExpression(manager, pair.Key)!, SerializeToExpression(manager, pair.Value)!));
                else if (SerializeToExpression(manager, item) is { } expression)
                    result.Add(new CodeMethodInvokeExpression(targetExpression, "Add", expression));
            }
        }
        return result;
    }
}
