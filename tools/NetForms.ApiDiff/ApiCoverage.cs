using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using static NetForms.ApiDiff.ApiSignature;

namespace NetForms.ApiDiff;

/// <summary>Source-level API checks. No target assembly is executed and no behaviour is inferred.</summary>
internal static class ApiCoverage
{
    internal sealed record MemberResult(string Signature, string Kind, bool Public, string? InheritedFrom, bool Present, string[] Issues)
    {
        public bool Compatible => Present && Issues.Length == 0;
    }

    internal sealed record TypeResult(string Name, string Assembly, string? Implementation, string Namespace, string Kind,
        bool ProtectedNested, bool Control, bool Obsolete, string[] Issues, MemberResult[] Declared, MemberResult[] Inherited)
    {
        public bool Compatible => Implementation != null && Issues.Length == 0;
    }

    internal sealed record Count(int Matched, int Total);
    internal sealed record Counts(Count Types, Count Declared, Count Inherited)
    {
        public bool Complete => Types.Matched == Types.Total && Declared.Matched == Declared.Total && Inherited.Matched == Inherited.Total;
    }

    internal static TypeResult[] Compare(IEnumerable<Type> reference, IReadOnlyDictionary<string, Type> implementations, bool extended)
    {
        var results = new List<TypeResult>();
        foreach (var type in reference.OrderBy(Name, StringComparer.Ordinal))
        {
            string name = Name(type);
            implementations.TryGetValue(name, out var ours);
            var candidates = (ours == null ? Enumerable.Empty<MemberInfo>() : Members(ours, true)).ToLookup(Signature);
            MemberResult Check(MemberInfo member, bool inherited)
            {
                string key = Signature(member);
                var issues = candidates[key].Select(m => Differences(member, m).Distinct().ToArray()).OrderBy(x => x.Length).FirstOrDefault();
                bool isPublic = member switch
                {
                    MethodBase method => method.IsPublic,
                    FieldInfo field => field.IsPublic,
                    PropertyInfo property => property.GetMethod?.IsPublic == true || property.SetMethod?.IsPublic == true,
                    EventInfo evt => evt.AddMethod?.IsPublic == true,
                    _ => false
                };
                return new(key, member.MemberType.ToString(), isPublic, inherited ? Name(member.DeclaringType!) : null, issues != null, issues ?? []);
            }

            var declared = Members(type, false).DistinctBy(Signature).Select(m => Check(m, false))
                .OrderBy(m => m.Signature, StringComparer.Ordinal).ToArray();
            var own = declared.Select(m => m.Signature).ToHashSet(StringComparer.Ordinal);
            var inherited = Members(type, true).Where(m => m.DeclaringType != type && InScope(m.DeclaringType!, extended))
                .DistinctBy(Signature).Where(m => !own.Contains(Signature(m))).Select(m => Check(m, true))
                .OrderBy(m => m.Signature, StringComparer.Ordinal).ToArray();
            results.Add(new(name, type.Assembly.GetName().Name!, ours?.Assembly.GetName().Name, type.Namespace!, Kind(type), !type.IsVisible,
                name == "System.Windows.Forms.Control" || Parents(type).Contains("System.Windows.Forms.Control"),
                type.CustomAttributes.Any(a => a.AttributeType.FullName == typeof(ObsoleteAttribute).FullName),
                ours == null ? [] : TypeDifferences(type, ours).ToArray(), declared, inherited));
        }
        return results.ToArray();
    }

    private static bool InScope(Type type, bool extended) => type.Assembly.GetName().Name switch
    {
        "System.Windows.Forms" or "System.Windows.Forms.Primitives" or "System.Drawing.Common" => true,
        "System.Windows.Forms.Design" or "Accessibility" => extended,
        _ => false
    };

    private static string Kind(Type type) => type.IsEnum ? "enum" : type.IsInterface ? "interface" : type.IsValueType ? "struct" :
        type.BaseType?.FullName == "System.MulticastDelegate" ? "delegate" : "class";

    private static IEnumerable<string> Parents(Type type)
    {
        for (Type? current = type.BaseType; current != null; current = current.BaseType) yield return TypeName(current);
    }

    private static IEnumerable<string> TypeDifferences(Type expected, Type actual)
    {
        if (Kind(expected) != Kind(actual)) yield return $"expected {Kind(expected)}, found {Kind(actual)}";
        if (expected.IsVisible && !actual.IsVisible) yield return "less visible type";
        if (expected.IsNestedPublic && !actual.IsNestedPublic) yield return "less visible nested type";
        if (expected.IsClass && !expected.IsSealed && actual.IsSealed) yield return "sealed";
        if (expected.IsClass && !expected.IsAbstract && actual.IsAbstract) yield return "abstract";
        if (expected.IsGenericTypeDefinition)
            foreach (var issue in GenericDifferences(expected.GetGenericArguments(), actual.GetGenericArguments())) yield return issue;
        if (expected.IsEnum && actual.IsEnum &&
            HasAttribute(expected, typeof(FlagsAttribute)) != HasAttribute(actual, typeof(FlagsAttribute)))
            yield return "flags attribute";
        if (expected.BaseType is { } parent && !Parents(actual).Contains(TypeName(parent))) yield return "missing base " + TypeName(parent);
        foreach (var name in expected.GetInterfaces().Where(i => i.IsVisible).Select(TypeName).Except(actual.GetInterfaces().Select(TypeName)))
            yield return "missing interface " + name;
        if (expected.IsEnum && actual.IsEnum && TypeName(expected.GetEnumUnderlyingType()) != TypeName(actual.GetEnumUnderlyingType()))
            yield return "enum underlying type";
    }

    private static bool HasAttribute(MemberInfo member, Type attribute) =>
        member.CustomAttributes.Any(a => a.AttributeType.FullName == attribute.FullName);

    private static IEnumerable<string> GenericDifferences(Type[] expected, Type[] actual)
    {
        if (expected.Length != actual.Length) { yield return "generic arity"; yield break; }
        for (int i = 0; i < expected.Length; i++)
        {
            Type a = expected[i], b = actual[i];
            var before = a.GenericParameterAttributes;
            var after = b.GenericParameterAttributes;
            if ((before & GenericParameterAttributes.VarianceMask) != (after & GenericParameterAttributes.VarianceMask))
                yield return "variance for " + a.Name;
            if ((after & ~before & GenericParameterAttributes.SpecialConstraintMask) != 0 ||
                (before & ~after & GenericParameterAttributes.AllowByRefLike) != 0 ||
                b.GetGenericParameterConstraints().Select(TypeName).Except(a.GetGenericParameterConstraints().Select(TypeName)).Any())
                yield return "stricter constraint for " + a.Name;
        }
    }

    private static IEnumerable<string> Differences(MemberInfo expected, MemberInfo actual)
    {
        if (expected is FieldInfo field && actual is FieldInfo other)
        {
            if (field.IsPublic && !other.IsPublic) yield return "less visible";
            if (!field.IsInitOnly && other.IsInitOnly) yield return "readonly field";
            if (field.IsLiteral && other.IsLiteral && !Equals(field.GetRawConstantValue(), other.GetRawConstantValue()))
                yield return $"constant {field.GetRawConstantValue()} changed to {other.GetRawConstantValue()}";
            yield break;
        }
        if (expected is PropertyInfo property && actual is PropertyInfo candidate)
        {
            foreach (var issue in MethodDifferences(property.GetMethod, candidate.GetMethod)) yield return issue;
            foreach (var issue in MethodDifferences(property.SetMethod, candidate.SetMethod)) yield return issue;
            yield break;
        }
        if (expected is EventInfo evt && actual is EventInfo match)
        {
            foreach (var issue in MethodDifferences(evt.AddMethod, match.AddMethod)) yield return issue;
            foreach (var issue in MethodDifferences(evt.RemoveMethod, match.RemoveMethod)) yield return issue;
            yield break;
        }
        if (expected is MethodBase method && actual is MethodBase replacement)
        {
            foreach (var issue in MethodDifferences(method, replacement)) yield return issue;
            yield break;
        }
        yield return "member kind";
    }

    private static IEnumerable<string> MethodDifferences(MethodBase? expected, MethodBase? actual)
    {
        if (expected == null || !Visible(expected)) yield break;
        if (actual == null || !Visible(actual)) { yield return "accessor missing"; yield break; }
        if (expected.IsPublic && !actual.IsPublic) yield return "less visible";
        if (expected.IsVirtual && !expected.IsFinal && (!actual.IsVirtual || actual.IsFinal) && !expected.DeclaringType!.IsSealed)
            yield return "cannot override";
        if (expected.IsVirtual && !expected.IsFinal && !expected.IsPublic && actual.IsPublic && !expected.DeclaringType!.IsSealed)
            yield return "override requires public access";
        if (expected.IsGenericMethod)
            foreach (var issue in GenericDifferences(expected.GetGenericArguments(), actual.GetGenericArguments())) yield return issue;
        if (!expected.IsAbstract && actual.IsAbstract) yield return "abstract";
        if (expected.IsStatic != actual.IsStatic) yield return "static/instance";
        var a = expected.GetParameters();
        var b = actual.GetParameters();
        if (a.Length != b.Length) { yield return "parameter count"; yield break; }
        for (int i = 0; i < a.Length; ++i)
        {
            if (a[i].ParameterType.IsByRef && (a[i].IsOut != b[i].IsOut || a[i].IsIn != b[i].IsIn)) yield return "ref/out/in";
            if (a[i].IsOptional && !b[i].IsOptional) yield return "required parameter";
            if (a[i].HasDefaultValue && (!b[i].HasDefaultValue || !Equals(a[i].RawDefaultValue, b[i].RawDefaultValue)))
                yield return "default for " + a[i].Name;
            if (a[i].Name != b[i].Name) yield return $"parameter {a[i].Name} renamed to {b[i].Name}";
            // Adding params to an existing array overload can make a previously legal
            // invocation ambiguous, for example Graphics.FillPolygon(brush).
            if (Params(a[i]) != Params(b[i])) yield return Params(a[i]) ? "params absent" : "params added";
        }

        static bool Params(ParameterInfo p) => p.CustomAttributes.Any(a => a.AttributeType.Name is "ParamArrayAttribute" or "ParamCollectionAttribute");
    }

    internal static Counts Totals(IEnumerable<TypeResult> types)
    {
        int typeCount = 0, compatible = 0, declared = 0, matched = 0, inherited = 0, inheritedMatched = 0;
        foreach (var t in types)
        {
            typeCount++;
            if (t.Compatible) compatible++;
            declared += t.Declared.Length;
            matched += t.Declared.Count(m => m.Compatible);
            inherited += t.Inherited.Length;
            inheritedMatched += t.Inherited.Count(m => m.Compatible);
        }
        return new(new(compatible, typeCount), new(matched, declared), new(inheritedMatched, inherited));
    }

    internal static bool Report(TypeResult[] types, string version, bool extended, string? json, string? summary)
    {
        var totals = Totals(types);
        var counts = new
        {
            Reference = "Microsoft.WindowsDesktop.App.Ref",
            Version = version,
            Extended = extended,
            Totals = totals,
            Exported = Totals(types.Where(t => !t.ProtectedNested)),
            Assemblies = types.GroupBy(t => t.Assembly).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new { Name = g.Key, Counts = Totals(g) }).ToArray()
        };
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
        if (summary != null) Write(summary, counts, options);
        if (json != null) Write(json, new { Summary = counts, Types = types }, options);
        foreach (var type in types)
        {
            if (type.Implementation == null)
            {
                Console.WriteLine($"Missing type {type.Name}");
                continue;
            }
            foreach (var issue in type.Issues) Console.WriteLine($"{type.Name} ({issue})");
            foreach (var member in type.Declared.Concat(type.Inherited).Where(m => !m.Compatible))
            {
                string reason = member.Present ? string.Join(", ", member.Issues) : "missing";
                Console.WriteLine($"{type.Name}  {member.Signature} ({reason})");
            }
        }
        string Format(Count c) => $"{c.Matched}/{c.Total}";
        Console.WriteLine($"{counts.Reference} {version}  types {Format(totals.Types)}  declarations {Format(totals.Declared)}  inherited {Format(totals.Inherited)}");
        return totals.Complete;
    }

    private static void Write(string file, object data, JsonSerializerOptions options)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllText(file, JsonSerializer.Serialize(data, options).ReplaceLineEndings("\n") + "\n");
    }
}
