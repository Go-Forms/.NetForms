using System.CodeDom;
using System.Globalization;
using System.Reflection;

namespace System.ComponentModel.Design.Serialization;

[DefaultSerializationProvider(typeof(DesignerSerializerProvider))]
public class TypeCodeDomSerializer : CodeDomSerializerBase
{
    protected virtual CodeMemberMethod GetInitializeMethod(IDesignerSerializationManager manager, CodeTypeDeclaration declaration, object value)
    {
        if (declaration.Members.OfType<CodeMemberMethod>().FirstOrDefault(m => m.Name == "InitializeComponent") is { } existing)
            return existing;
        var method = new CodeMemberMethod { Name = "InitializeComponent", Attributes = MemberAttributes.Private };
        declaration.Members.Add(method);
        return method;
    }

    protected virtual CodeMemberMethod[] GetInitializeMethods(IDesignerSerializationManager manager, CodeTypeDeclaration declaration) =>
        declaration.Members.OfType<CodeMemberMethod>().Where(m => m.Name == "InitializeComponent" && m.Parameters.Count == 0).ToArray();

    public virtual CodeTypeDeclaration Serialize(IDesignerSerializationManager manager, object root, ICollection members)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(members);
        var declaration = new CodeTypeDeclaration(GetUniqueName(manager, root)) { TypeAttributes = TypeAttributes.Public };
        declaration.BaseTypes.Add(root.GetType());
        var constructor = new CodeConstructor { Attributes = MemberAttributes.Public };
        declaration.Members.Add(constructor);
        var init = GetInitializeMethod(manager, declaration, root);
        constructor.Statements.Add(new CodeMethodInvokeExpression(new CodeThisReferenceExpression(), init.Name));
        var statements = init.Statements;
        var objects = members.Cast<object>().Where(m => m != null && !ReferenceEquals(m, root))
            .Distinct(ReferenceEqualityComparer.Instance).Append(root).ToArray();
        var state = For(manager);
        state.ResourcesDeclared = false;
        state.AppliedResources.Clear();
        var context = new RootContext(new CodeThisReferenceExpression(), root);
        manager.Context.Push(declaration);
        manager.Context.Push(context);
        manager.Context.Push(statements);
        try
        {
            // Reserve all names first, so that a property can reference a later field.
            SetExpression(manager, root, context.Expression, true);
            foreach (var member in objects)
            {
                if (ReferenceEquals(root, member)) continue;
                string name = GetUniqueName(manager, member);
                var field = new CodeFieldReferenceExpression(context.Expression, name);
                SetExpression(manager, member, field, true);
                if (manager.GetService(typeof(IInheritanceService)) is IInheritanceService inheritance &&
                    member is IComponent inherited && inheritance.GetInheritanceAttribute(inherited) != InheritanceAttribute.NotInherited) continue;
                declaration.Members.Add(new CodeMemberField(member.GetType(), name) { Attributes = MemberAttributes.Private });
                var expression = SerializeCreationExpression(manager, member, out _);
                if (expression != null) statements.Add(new CodeAssignStatement(field, expression));
            }
            foreach (var member in objects)
            {
                if (member is ISupportInitialize)
                    statements.Add(InitializeCall(member, nameof(ISupportInitialize.BeginInit)));
                if (member is Control { HasChildren: true })
                    statements.Add(new CodeMethodInvokeExpression(GetExpression(manager, member)!, nameof(Control.SuspendLayout)));
            }
            foreach (var member in objects)
            {
                var serializer = GetSerializer(manager, member);
                if (serializer == null) continue;
                var serialized = serializer.Serialize(manager, member);
                Append(statements, serialized);
                if (manager.GetService(typeof(IResourceService)) != null && member is IComponent component)
                {
                    string name = ReferenceEquals(root, component) ? "$this" : GetUniqueName(manager, component);
                    string prefix = ">>" + name + ".";
                    SerializeResourceInvariant(manager, prefix + "Name", GetUniqueName(manager, component));
                    SerializeResourceInvariant(manager, prefix + "Type", component.GetType().AssemblyQualifiedName);
                    if (component is Control { Parent: { } parent } control)
                    {
                        SerializeResourceInvariant(manager, prefix + "Parent", ReferenceEquals(parent, root) ? "$this" : GetUniqueName(manager, parent));
                        SerializeResourceInvariant(manager, prefix + "ZOrder", parent.Controls.GetChildIndex(control).ToString(CultureInfo.InvariantCulture));
                    }
                    if (component == root && TypeDescriptor.GetProperties(component)["Localizable"]?.GetValue(component) is true)
                        SerializeResourceInvariant(manager, "$this.Localizable", true);
                }
            }
            foreach (var member in objects)
            {
                if (member is ISupportInitialize)
                    statements.Add(InitializeCall(member, nameof(ISupportInitialize.EndInit)));
                if (member is Control { HasChildren: true })
                    statements.Add(new CodeMethodInvokeExpression(GetExpression(manager, member)!, nameof(Control.ResumeLayout), new CodePrimitiveExpression(false)));
            }
            return declaration;
        }
        finally { manager.Context.Pop(); manager.Context.Pop(); manager.Context.Pop(); }

        CodeMethodInvokeExpression InitializeCall(object instance, string method) =>
            new(new CodeCastExpression(typeof(ISupportInitialize), GetExpression(manager, instance)!), method);
    }

    public virtual object Deserialize(IDesignerSerializationManager manager, CodeTypeDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(declaration);
        var type = declaration.BaseTypes.Count == 0 ? typeof(Component) : ResolveType(manager, declaration.BaseTypes[0]);
        var root = DeserializeInstance(manager, type, null, declaration.Name, true);
        var context = new RootContext(new CodeThisReferenceExpression(), root);
        SetExpression(manager, root, context.Expression);
        manager.Context.Push(declaration);
        manager.Context.Push(context);
        try
        {
            if (manager.GetService(typeof(IResourceService)) is IResourceService service &&
                service.GetResourceReader(CultureInfo.InvariantCulture) is { } reader)
            {
                foreach (DictionaryEntry item in reader)
                    if (item.Key is "$this.Localizable" && item.Value is bool localizable)
                        TypeDescriptor.GetProperties(root)["Localizable"]?.SetValue(root, localizable);
            }
            foreach (var method in GetInitializeMethods(manager, declaration))
            {
                manager.Context.Push(method.Statements);
                try { foreach (CodeStatement statement in method.Statements) Execute(manager, statement); }
                finally { manager.Context.Pop(); }
            }
        }
        finally { manager.Context.Pop(); manager.Context.Pop(); }
        return root;
    }
}
