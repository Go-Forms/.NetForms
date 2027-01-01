using System.CodeDom;
using System.Collections.Specialized;
using System.Runtime.Serialization;

namespace System.ComponentModel.Design.Serialization;

public sealed class ExpressionContext
{
    public ExpressionContext(CodeExpression expression, Type expressionType, object owner) : this(expression, expressionType, owner, null) { }
    public ExpressionContext(CodeExpression expression, Type expressionType, object owner, object? presetValue)
    {
        Expression = expression ?? throw new ArgumentNullException(nameof(expression));
        ExpressionType = expressionType ?? throw new ArgumentNullException(nameof(expressionType));
        Owner = owner ?? throw new ArgumentNullException(nameof(owner));
        PresetValue = presetValue;
    }

    public CodeExpression Expression { get; }
    public Type ExpressionType { get; }
    public object Owner { get; }
    public object? PresetValue { get; }
}

public sealed class RootContext(CodeExpression expression, object value)
{
    public CodeExpression Expression { get; } = expression ?? throw new ArgumentNullException(nameof(expression));
    public object Value { get; } = value ?? throw new ArgumentNullException(nameof(value));
}

public sealed class SerializeAbsoluteContext
{
    public SerializeAbsoluteContext() { }
    public SerializeAbsoluteContext(MemberDescriptor? member) => Member = member;
    public MemberDescriptor? Member { get; }
    public bool ShouldSerialize(MemberDescriptor? member) => Member == null || Member.Equals(member);
}

public sealed class StatementContext
{
    public ObjectStatementCollection StatementCollection { get; } = new();
}

public sealed class ObjectStatementCollection : IEnumerable
{
    private readonly OrderedDictionary _statements = new(ReferenceEqualityComparer.Instance);
    internal ObjectStatementCollection() { }
    public CodeStatementCollection? this[object statementOwner]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(statementOwner);
            return (CodeStatementCollection?)_statements[statementOwner];
        }
    }

    public bool ContainsKey(object statementOwner) => _statements.Contains(statementOwner);
    public IDictionaryEnumerator GetEnumerator() => _statements.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public void Populate(ICollection statementOwners)
    {
        ArgumentNullException.ThrowIfNull(statementOwners);
        foreach (object owner in statementOwners) Populate(owner);
    }
    public void Populate(object owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (ContainsKey(owner)) throw new InvalidOperationException("The statement owner is already registered.");
        _statements.Add(owner, new CodeStatementCollection());
    }
}

public interface ICodeDomDesignerReload
{
    bool ShouldReloadDesigner(CodeCompileUnit newTree);
}

[Serializable]
public class CodeDomSerializerException : SystemException
{
    public CodeDomSerializerException(string message, CodeLinePragma? linePragma) : base(message) => LinePragma = linePragma;
    public CodeDomSerializerException(Exception ex, CodeLinePragma? linePragma) : base(ex.Message, ex) => LinePragma = linePragma;
    public CodeDomSerializerException(string message, IDesignerSerializationManager manager) : this(message, FindLine(manager)) { }
    public CodeDomSerializerException(Exception ex, IDesignerSerializationManager manager) : this(ex, FindLine(manager)) { }
    public CodeLinePragma? LinePragma { get; }
    private static CodeLinePragma? FindLine(IDesignerSerializationManager manager) =>
        (manager.Context[typeof(CodeStatement)] as CodeStatement)?.LinePragma;
    [Obsolete("Formatter-based serialization is obsolete.")]
    public override void GetObjectData(SerializationInfo info, StreamingContext context)
    {
        base.GetObjectData(info, context);
        info.AddValue(nameof(LinePragma), LinePragma);
    }
}
