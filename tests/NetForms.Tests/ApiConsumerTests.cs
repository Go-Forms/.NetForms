using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NetForms.ApiDiff;
using Xunit;
using Xunit.Abstractions;
using Access = Microsoft.CodeAnalysis.Accessibility;

namespace NetForms.Tests;

/// <summary>
/// A signature can exist on a base type and still be hidden or ambiguous in C#. Generate
/// consumers from the reference symbols only. Never run the generated code. Keep only the
/// expressions accepted by the reference compiler, then require that same source to compile
/// against NetForms. A separate abstract subclass exercises the virtual slots.
/// </summary>
public sealed class ApiConsumerTests(ITestOutputHelper output)
{
    private static readonly HashSet<string> Assemblies =
    [
        "System.Windows.Forms", "System.Windows.Forms.Primitives", "System.Drawing.Common",
        "System.Windows.Forms.Design", "Accessibility"
    ];

    [Fact]
    public void ReferenceCallsAndOverridesCompileAgainstNetForms()
    {
        var references = ApiUsage.References(ApiUsage.DefaultReferencePack);
        var library = CSharpCompilation.Create("UserCode", references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, warningLevel: 0));
        var types = references.Where(r => Assemblies.Contains(Path.GetFileNameWithoutExtension(r.Display)!))
            .Select(r => (IAssemblySymbol)library.GetAssemblyOrModuleSymbol(r)!)
            .SelectMany(a => PublicTypes(a.GlobalNamespace))
            .Where(t => t.TypeKind != TypeKind.Delegate && !t.IsGenericType)
            .OrderBy(t => t.ToDisplayString(), StringComparer.Ordinal);

        var source = new StringBuilder("#pragma warning disable\n");
        int number = 0;
        foreach (var type in types)
        {
            string name = Name(type);
            var receiver = type.IsStatic ? "" : name + " receiver";
            source.AppendLine($"internal static unsafe class Probe{++number} {{ public static void Run({receiver}) {{");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var parent in Hierarchy(type))
            {
                foreach (var member in parent.GetMembers())
                {
                    if (!Public(member) || member.IsImplicitlyDeclared) continue;
                    foreach (var expression in Uses(library, type, member))
                    {
                        if (seen.Add(expression)) source.AppendLine("{ " + expression + " }");
                    }
                }
            }
            source.AppendLine("}}");
            WriteOverrides(source, type, number);
        }

        // Empty params, a literal null or a hidden base member can be illegal even in
        // WinForms. Each candidate occupies one line so those calls can be removed in isolation.
        var candidates = source.ToString().Split('\n');
        var initial = WithProbes(library, candidates);
        var invalid = Errors(initial).Select(e => e.Location.GetLineSpan().StartLinePosition.Line).Distinct().ToArray();
        foreach (var line in invalid)
        {
            Assert.StartsWith("{ ", candidates[line]);
            candidates[line] = "";
        }
        var original = WithProbes(library, candidates);
        RequireSuccess(original, candidates);
        var calls = candidates.Count(l => l.StartsWith("{ ", StringComparison.Ordinal));
        var overrides = candidates.Count(l => l.Contains(" abstract override ", StringComparison.Ordinal));
        output.WriteLine($"{number} types, {calls} valid statements, {overrides} overrides, {invalid.Length} invalid candidates excluded.");
        Assert.True(calls > 44_000 && overrides > 16_000, "The reference pack or generated client scope changed.");

        var replacements = new SourceComparison(AppContext.BaseDirectory).Substitute(references);
        RequireSuccess(original.WithReferences(replacements), candidates);
    }

    private static CSharpCompilation WithProbes(CSharpCompilation library, string[] lines) =>
        library.AddSyntaxTrees(CSharpSyntaxTree.ParseText(string.Join("\n", lines), path: "Client.cs"));

    private static IEnumerable<Diagnostic> Errors(CSharpCompilation client) =>
        client.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);

    private static void RequireSuccess(CSharpCompilation client, string[] lines)
    {
        var errors = Errors(client).Take(20).Select(d =>
        {
            var line = d.Location.GetLineSpan().StartLinePosition.Line;
            return $"{d.Id} {d.GetMessage(CultureInfo.InvariantCulture)}\n{lines[line]}";
        }).ToArray();
        Assert.True(errors.Length == 0, string.Join("\n", errors));
    }

    private static bool Public(ISymbol? s) => s?.DeclaredAccessibility == Access.Public;

    private static bool Accessible(ISymbol? s) =>
        s?.DeclaredAccessibility is Access.Public or Access.Protected or Access.ProtectedOrInternal;

    private static string Name(ITypeSymbol t) => t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static IEnumerable<INamedTypeSymbol> PublicTypes(INamespaceOrTypeSymbol symbol)
    {
        foreach (var member in symbol.GetMembers().OfType<INamespaceOrTypeSymbol>())
        {
            if (member is INamedTypeSymbol type)
            {
                if (!Public(type) || !type.CanBeReferencedByName || type.GetAttributes().Any(a =>
                    a.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute" &&
                    a.ConstructorArguments.Length == 2 && a.ConstructorArguments[1].Value is true)) continue;
                yield return type;
            }
            foreach (var nested in PublicTypes(member)) yield return nested;
        }
    }

    private static IEnumerable<INamedTypeSymbol> Hierarchy(INamedTypeSymbol type)
    {
        for (var t = type; t != null && Assemblies.Contains(t.ContainingAssembly.Name); t = t.BaseType)
            yield return t;
    }

    private static string Modifier(RefKind kind) => kind switch
    {
        RefKind.In => "in ",
        RefKind.RefReadOnlyParameter => "ref readonly ",
        RefKind.Ref => "ref ",
        RefKind.Out => "out ",
        _ => ""
    };

    private static IEnumerable<string> Uses(CSharpCompilation library, INamedTypeSymbol type, ISymbol member)
    {
        string receiver = member.IsStatic ? Name(type) : "receiver";
        string target = receiver + ".@" + member.Name;
        switch (member)
        {
            case IMethodSymbol { MethodKind: MethodKind.Constructor } ctor when
                SymbolEqualityComparer.Default.Equals(type, ctor.ContainingType) && !type.IsAbstract:
                return Invocations(ctor.Parameters, args => $"_ = new {Name(type)}({args});");
            case IMethodSymbol { MethodKind: MethodKind.Ordinary } method:
                if (method.IsGenericMethod)
                {
                    if (method.TypeParameters.Any(t => t.ConstraintTypes.Length > 0)) return [];
                    method = method.Construct(method.TypeParameters.Select(t => (ITypeSymbol)library.GetSpecialType(
                        t.HasReferenceTypeConstraint ? SpecialType.System_Object : SpecialType.System_Int32)).ToArray());
                    target += "<" + string.Join(", ", method.TypeArguments.Select(Name)) + ">";
                }
                string result = method.ReturnsVoid ? "" : Name(method.ReturnType) + " result = ";
                return Invocations(method.Parameters, args => result + target + "(" + args + ");");
            case IPropertySymbol property:
                return Invocations(property.Parameters, args =>
                {
                    string access = property.IsIndexer ? $"{receiver}[{args}]" : args.Length > 0 ? $"{target}[{args}]" : target;
                    string value = Name(property.Type);
                    return (Public(property.GetMethod) ? $"{value} result = {access};" : "") +
                           (Public(property.SetMethod) && !property.SetMethod!.IsInitOnly ? $" {access} = default({value});" : "");
                });
            case IEventSymbol evt:
                return [$"{target} += default({Name(evt.Type)}); {target} -= default({Name(evt.Type)});"];
            case IFieldSymbol field when !field.IsFixedSizeBuffer && field.Name != "value__":
                return [$"{Name(field.Type)} result = {target};" + (field.IsConst || field.IsReadOnly ? "" : $" {target} = result;")];
            default:
                return [];
        }
    }

    private static IEnumerable<string> Invocations(ImmutableArray<IParameterSymbol> parameters, Func<string, string> call)
    {
        var named = new List<string>();
        var positional = new List<string>();
        var nulls = new List<string>();
        string setup = "";
        foreach (var p in parameters)
        {
            var id = "v" + p.Ordinal;
            var modifier = p.RefKind == RefKind.RefReadOnlyParameter ? "in " : Modifier(p.RefKind);
            if (modifier != "") setup += $"{Name(p.Type)} {id} = default; ";
            var arg = modifier == "" ? $"default({Name(p.Type)})" : modifier + id;
            named.Add((p.Name.Length == 0 ? "" : "@" + p.Name + ": ") + arg);
            positional.Add(arg);
            nulls.Add(modifier == "" && p.Type.IsReferenceType ? "null" : arg);
        }
        yield return setup + call(string.Join(", ", nulls));
        for (int n = parameters.Length; ; n--)
        {
            yield return setup + call(string.Join(", ", named.Take(n)));
            yield return setup + call(string.Join(", ", positional.Take(n)));
            if (n == 0 || !(parameters[n - 1].IsOptional || parameters[n - 1].IsParams)) break;
        }
    }

    private static void WriteOverrides(StringBuilder source, INamedTypeSymbol type, int number)
    {
        if (type.TypeKind != TypeKind.Class || type.IsSealed || type.IsStatic) return;
        var ctor = type.InstanceConstructors.FirstOrDefault(c => Accessible(c) && c.Parameters.All(p => p.RefKind == RefKind.None));
        if (ctor == null) return;
        string initializer = string.Join(", ", ctor.Parameters.Select(p => $"default({Name(p.Type)})"));
        source.AppendLine($"internal abstract unsafe class Inheritor{number} : {Name(type)} {{");
        source.AppendLine($"protected Inheritor{number}() : base({initializer}) {{ }}");

        var seen = new HashSet<string>();
        foreach (var member in Hierarchy(type).SelectMany(t => t.GetMembers()))
        {
            if (member.IsStatic || !Accessible(member) || member is IMethodSymbol { MethodKind: not MethodKind.Ordinary }) continue;
            var parameters = member switch
            {
                IMethodSymbol method => Parameters(method.Parameters),
                IPropertySymbol property => Parameters(property.Parameters),
                _ => ""
            };
            if (!seen.Add(member.Name + " " + parameters) || member.IsSealed ||
                !(member.IsVirtual || member.IsAbstract || member.IsOverride)) continue;
            string prefix = Level(member) + " abstract override ";
            switch (member)
            {
                case IMethodSymbol method when !method.IsGenericMethod:
                    source.AppendLine($"{prefix}{Name(method.ReturnType)} @{method.Name}({parameters});");
                    break;
                case IPropertySymbol property:
                    string Accessor(IMethodSymbol? m, string word) => !Accessible(m) ? "" :
                        (Level(m!) == Level(member) ? "" : Level(m!) + " ") + word + "; ";
                    string name = property.IsIndexer ? "this[" + parameters + "]" : "@" + property.Name;
                    string accessors = Accessor(property.GetMethod, "get") + Accessor(property.SetMethod, "set");
                    source.AppendLine($"{prefix}{Name(property.Type)} {name} {{ {accessors}}}");
                    break;
                case IEventSymbol evt:
                    source.AppendLine($"{prefix}event {Name(evt.Type)} @{evt.Name};");
                    break;
            }
        }
        source.AppendLine("}");

        static string Level(ISymbol s) => Public(s) ? "public" : "protected";
        static string Parameters(ImmutableArray<IParameterSymbol> ps) =>
            string.Join(", ", ps.Select(p => $"{Modifier(p.RefKind)}{Name(p.Type)} v{p.Ordinal}"));
    }
}
