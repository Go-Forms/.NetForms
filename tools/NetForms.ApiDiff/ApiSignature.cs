using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace NetForms.ApiDiff;

internal static class ApiSignature
{
    internal static bool Visible(MethodBase? method) =>
        method != null && (method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly);

    internal static IEnumerable<MemberInfo> Members(Type type, bool inherited)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        foreach (var member in type.GetMembers(flags | (inherited ? BindingFlags.FlattenHierarchy : BindingFlags.DeclaredOnly)))
        {
            bool visible = member switch
            {
                MethodBase method => Visible(method),
                FieldInfo field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly,
                PropertyInfo property => Visible(property.GetMethod) || Visible(property.SetMethod),
                EventInfo evt => Visible(evt.AddMethod) || Visible(evt.RemoveMethod),
                _ => false
            };
            // Nested types are counted separately. Accessors belong to their property or event.
            // Operators are callable API, including implicit conversions.
            if (!visible || member is MethodInfo { IsSpecialName: true } && !member.Name.StartsWith("op_", StringComparison.Ordinal))
                continue;
            yield return member;
        }
    }

    internal static string Name(Type type) => (type.FullName ?? type.Name).Replace('+', '.');

    internal static string TypeName(Type type)
    {
        if (type.IsByRef) return "ref " + TypeName(type.GetElementType()!);
        if (type.IsArray) return TypeName(type.GetElementType()!) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
        if (type.IsPointer) return TypeName(type.GetElementType()!) + "*";
        if (type.IsGenericParameter) return type.Name;
        if (!type.IsGenericType) return Name(type);
        string name = Name(type.GetGenericTypeDefinition());
        return name[..name.IndexOf('`')] + "<" + string.Join(",", type.GetGenericArguments().Select(TypeName)) + ">";
    }

    private static string Parameters(IEnumerable<ParameterInfo> args) => string.Join(", ", args.Select(p => TypeName(p.ParameterType)));

    internal static string Signature(MemberInfo member) => member switch
    {
        ConstructorInfo c => $".ctor({Parameters(c.GetParameters())})",
        MethodInfo m => $"{(m.IsStatic ? "static " : "")}{TypeName(m.ReturnType)} {m.Name}" +
            (m.IsGenericMethod ? "<" + string.Join(",", m.GetGenericArguments().Select(a => a.Name)) + ">" : "") +
            $"({Parameters(m.GetParameters())})",
        PropertyInfo p => $"{TypeName(p.PropertyType)} {p.Name}" +
            (p.GetIndexParameters() is { Length: > 0 } index ? "[" + Parameters(index) + "]" : "") +
            $" {{{(Visible(p.GetMethod) ? " get;" : "")}{(Visible(p.SetMethod) ? " set;" : "")} }}",
        EventInfo e => $"event {TypeName(e.EventHandlerType!)} {e.Name}",
        FieldInfo f => $"{(f.IsLiteral ? "const " : f.IsStatic ? "static " : "")}{TypeName(f.FieldType)} {f.Name}",
        _ => member.Name
    };
}
