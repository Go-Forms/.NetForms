using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using NetForms.ApiDiff;
using static NetForms.ApiDiff.ApiSignature;

// dotnet NetForms.ApiDiff.dll [--types] [--type <FullName>] [--namespace <prefix>] [--ref <dir>] [--markdown <dir>]
//                             [--extended] [--check] [--json <file>] [--summary <file>]
//                             [--usage <dir> [--out <file.md>] [--diagnostics <file.json>]]
//
// --extended includes the designer, resources, accessibility contracts and protected nested types.
// --check fails on missing declarations or incompatible members, including inherited APIs.
// --summary writes compact counts for the documentation. --json also includes individual signatures.
// Lists what the real WinForms (System.Windows.Forms + System.Drawing.Common, from the reference pack)
// has and NetForms has not: missing types, then per type the missing public/protected members, as
// C#-ish signatures. --types: only the missing types. --type: one type's missing members.
// --markdown: the coverage reference docs/api (one page per namespace, links to the Microsoft docs).
// --usage: which missing types and members the code of the repositories under <dir> uses (the corpus clones,
// one folder per repository), ranked by the number of repositories; --out writes it as docs/api/usage.md.
var refDir = ArgValue("--ref") ?? typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
    .First(a => a.Key == "WindowsDesktopRef").Value!;
if (!Directory.Exists(refDir)) { Console.Error.WriteLine($"No reference pack at {refDir} (restore the project, or pass --ref)."); return 2; }
bool typesOnly = args.Contains("--types");
var onlyType = ArgValue("--type");
var ns = ArgValue("--namespace");

bool extended = args.Contains("--extended");
var ourDir = AppContext.BaseDirectory;
using var real = OpenMetadata(refDir);
using var ours = OpenMetadata(ourDir);
var realFiles = new[] { "System.Windows.Forms.dll", "System.Windows.Forms.Primitives.dll", "System.Drawing.Common.dll" };
var ourFiles = new[] { "NetForms.dll", "NetForms.Drawing.dll" };
if (extended)
{
    realFiles = [.. realFiles, "System.Windows.Forms.Design.dll", "System.Windows.Forms.Design.Editors.dll",
        "System.Drawing.Design.dll", "System.Drawing.dll", "Accessibility.dll"];
    ourFiles = [.. ourFiles, "System.Windows.Forms.Design.dll", "Accessibility.dll"];
}

var realTypes = ReadTypes(real, refDir, realFiles)
    .Where(t => extended || t.Namespace!.StartsWith("System.Windows.Forms", StringComparison.Ordinal)
                         || t.Namespace!.StartsWith("System.Drawing", StringComparison.Ordinal))
    .Where(t => ns == null || t.Namespace!.StartsWith(ns, StringComparison.Ordinal)).ToDictionary(Name);
var ourTypes = ReadTypes(ours, ourDir, ourFiles).GroupBy(Name).ToDictionary(g => g.Key, g => g.First());

foreach (var option in new[] { "--ref", "--type", "--namespace", "--json", "--summary", "--markdown", "--show", "--usage", "--out", "--diagnostics" })
{
    if (!args.Contains(option) || ArgValue(option) != null) continue;
    Console.Error.WriteLine($"Specify an argument after {option}.");
    return 2;
}

if (args.Contains("--check") || args.Contains("--json") || args.Contains("--summary") || args.Contains("--markdown") ||
    (extended && onlyType == null && !typesOnly && !args.Contains("--show") && !args.Contains("--usage") && !args.Contains("--forwards") && !args.Contains("--forwards-winforms")))
{
    var selected = realTypes.Values.Where(t => onlyType == null || Name(t) == onlyType);
    var comparison = ApiCoverage.Compare(selected, ourTypes, extended);
    if (comparison.Length == 0)
    {
        Console.Error.WriteLine("No reference types match the requested filter.");
        return 2;
    }
    string version = real.LoadFromAssemblyPath(Path.Combine(refDir, "System.Windows.Forms.dll")).CustomAttributes
        .FirstOrDefault(a => a.AttributeType.FullName == typeof(AssemblyInformationalVersionAttribute).FullName)?
        .ConstructorArguments[0].Value as string
        ?? realTypes.Values.First().Assembly.GetName().Version!.ToString();
    version = version.Split('+')[0];
    var complete = ApiCoverage.Report(comparison, version, extended, ArgValue("--json"), ArgValue("--summary"));
    if (ArgValue("--markdown") is { } mdDir) ApiMarkdown.Write(mdDir, comparison, version, extended);
    if (args.Contains("--check") && !complete) return 1;
    if (!args.Contains("--usage")) return 0;
}

if (args.Contains("--forwards") || args.Contains("--forwards-winforms"))
{
    // --forwards:          src/NetForms.Drawing.Common/Forwards.cs, the types NetForms.Drawing shares with System.Drawing.Common;
    // --forwards-winforms: src/NetForms.WindowsForms/Forwards.cs, the types NetForms shares with System.Windows.Forms
    //                      (and System.Windows.Forms.Primitives, whose public types WinForms code sees under that name too).
    bool winforms = args.Contains("--forwards-winforms");
    var facadeFiles = winforms ? new[] { "System.Windows.Forms.dll", "System.Windows.Forms.Primitives.dll" } : new[] { "System.Drawing.Common.dll" };
    var common = facadeFiles.SelectMany(f => real.LoadFromAssemblyPath(Path.Combine(refDir, f)).GetExportedTypes()).Where(t => !t.IsNested).Select(Name).ToHashSet();
    var shared = ours.LoadFromAssemblyPath(Path.Combine(ourDir, winforms ? "NetForms.dll" : "NetForms.Drawing.dll")).GetExportedTypes()
        .Where(t => !t.IsNested && common.Contains(Name(t))).Select(t => t.IsGenericTypeDefinition ? Name(t).Split('`')[0] + "<>" : Name(t)).OrderBy(n => n, StringComparer.Ordinal);
    Console.WriteLine(winforms
        ? "// Generated by tools/NetForms.ApiDiff --forwards-winforms: the types NetForms shares with System.Windows.Forms (decision 123)."
        : "// Generated by tools/NetForms.ApiDiff --forwards: the types NetForms.Drawing shares with System.Drawing.Common (decision 107).");
    Console.WriteLine();
    foreach (var n in shared) Console.WriteLine($"[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof({n}))]");
    return 0;
}

if (ArgValue("--show") is { } show)
{
    // One real type in full: base, interfaces, attributes of the type, every public/protected member.
    foreach (var name in show.Split(','))
    {
        if (!realTypes.TryGetValue(name, out var t)) { Console.WriteLine($"// {name}: not in the reference pack"); continue; }
        var kind = t.IsEnum ? "enum" : t.IsInterface ? "interface" : t.IsValueType ? "struct" : t.IsSubclassOf(t.BaseType?.Assembly.GetType("System.MulticastDelegate") ?? typeof(object)) && t.BaseType?.FullName == "System.MulticastDelegate" ? "delegate" : (t.IsAbstract && t.IsSealed ? "static class" : t.IsAbstract ? "abstract class" : t.IsSealed ? "sealed class" : "class");
        var bases = new[] { t.BaseType is { } b && b.FullName is not ("System.Object" or "System.ValueType" or "System.Enum" or "System.MulticastDelegate") ? TypeName(b) : null }
            .Concat(t.GetInterfaces().Where(i => t.BaseType == null || !t.BaseType.GetInterfaces().Contains(i)).Select(TypeName)).Where(x => x != null);
        foreach (var a in t.CustomAttributes)
            Console.WriteLine($"[{a.AttributeType.Name.Replace("Attribute", "")}({string.Join(", ", a.ConstructorArguments.Select(c => c.Value is Type ct ? $"typeof({TypeName(ct)})" : c.Value is string sv ? $"\"{sv}\"" : c.Value?.ToString()))})]");
        Console.WriteLine($"{kind} {name}{(bases.Any() ? " : " + string.Join(", ", bases) : "")}");
        if (t.IsEnum)
        {
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Static)) Console.WriteLine($"  {f.Name} = {f.GetRawConstantValue()}");
            continue;
        }
        if (kind == "delegate") { Console.WriteLine("  " + Signature(t.GetMethod("Invoke")!)); continue; }
        foreach (var m in Members(t, inherited: false).OrderBy(m => m.MemberType).ThenBy(m => m.Name))
        {
            var attrs = string.Join("", m.CustomAttributes.Where(a => a.AttributeType.Name is "DefaultValueAttribute" or "BrowsableAttribute" or "EditorBrowsableAttribute" or "DesignerSerializationVisibilityAttribute" or "ObsoleteAttribute" or "LocalizableAttribute")
                .Select(a => $"[{a.AttributeType.Name.Replace("Attribute", "")}({string.Join(", ", a.ConstructorArguments.Select(c => c.Value is Type ct ? $"typeof({TypeName(ct)})" : c.Value is string sv ? $"\"{sv}\"" : c.Value?.ToString()))})]"));
            var access = m switch { MethodBase mb => mb.IsFamily ? "protected " : "", PropertyInfo p => (p.GetMethod ?? p.SetMethod)!.IsFamily ? "protected " : "", _ => "" };
            var virt = m switch { MethodInfo mi => mi.IsAbstract ? "abstract " : mi.IsVirtual && !mi.IsFinal ? "virtual " : "", PropertyInfo p => (p.GetMethod ?? p.SetMethod) is { } a && a.IsAbstract ? "abstract " : (p.GetMethod ?? p.SetMethod) is { IsVirtual: true, IsFinal: false } ? "virtual " : "", _ => "" };
            Console.WriteLine($"  {attrs}{access}{virt}{Signature(m)}");
        }
    }
    return 0;
}

if (ArgValue("--usage") is { } usageDir)
{
    // Decision 146: the missing API ranked by how many real projects use it (Usage.cs).
    // A member WinForms declares on the type: missing as the coverage tables count it. A member it inherits (asked
    // when the declaring base is missing in NetForms): missing unless our type has it, declared or inherited.
    var memberKeys = new Dictionary<string, (HashSet<string> Declared, HashSet<string> Missing, HashSet<string> Ours)>(StringComparer.Ordinal);
    bool IsMissing(string type, string? member)
    {
        if (!realTypes.TryGetValue(type, out var real)) return false;
        if (!ourTypes.TryGetValue(type, out var mine)) return member == null;
        if (member == null) return false;
        if (!memberKeys.TryGetValue(type, out var keys))
        {
            var have = new HashSet<string>(Members(mine, inherited: true).Select(Signature));
            memberKeys[type] = keys = (
                Members(real, inherited: false).Select(ApiUsage.Key).ToHashSet(StringComparer.Ordinal),
                Members(real, inherited: false).Where(m => !have.Contains(Signature(m))).Select(ApiUsage.Key).ToHashSet(StringComparer.Ordinal),
                Members(mine, inherited: true).Select(ApiUsage.Key).ToHashSet(StringComparer.Ordinal));
        }
        return keys.Declared.Contains(member) ? keys.Missing.Contains(member) : !keys.Ours.Contains(member);
    }
    string? diagnostics = ArgValue("--diagnostics");
    var source = new SourceComparison(ourDir);
    var usage = ApiUsage.Scan(usageDir, refDir, IsMissing, diagnostics == null ? null : source.Compare);
    if (diagnostics != null) source.Save(diagnostics);
    var summary = $"{usage.Repositories.Count} repositories, {usage.Projects} projects, {usage.References} references to WinForms API; " +
        $"{usage.Rows.Count} missing types and members used";
    if (ArgValue("--out") is { } outFile)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
        File.WriteAllText(outFile, ApiUsage.Markdown(usage, (t, _) => ourTypes.ContainsKey(t) ? "partial" : "missing",
            extended, diagnostics == null ? null : source.Results));
        Console.WriteLine($"{summary} -> {outFile}");
        return 0;
    }
    foreach (var r in usage.Rows) Console.WriteLine($"{r.Repositories.Count,3} {r.Uses,5}  {r.Display}  [{string.Join(", ", r.Repositories)}]");
    Console.WriteLine(summary);
    return 0;
}

var missingTypes = realTypes.Keys.Where(k => !ourTypes.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
if (onlyType == null)
{
    Console.WriteLine($"# Missing types: {missingTypes.Count} of {realTypes.Count}");
    foreach (var t in missingTypes) Console.WriteLine(t);
    if (typesOnly) return 0;
}

int total = 0;
foreach (var (name, type) in realTypes.OrderBy(p => p.Key, StringComparer.Ordinal))
{
    if (onlyType != null && name != onlyType) continue;
    if (!ourTypes.TryGetValue(name, out var mine)) continue;
    var have = new HashSet<string>(Members(mine, inherited: true).Select(Signature));
    var missing = Members(type, inherited: false).Select(Signature).Where(s => !have.Contains(s)).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
    if (missing.Count == 0) continue;
    total += missing.Count;
    Console.WriteLine($"\n## {name} ({missing.Count})");
    foreach (var m in missing) Console.WriteLine("  " + m);
}
Console.WriteLine($"\n# Missing members of existing types: {total}");
return 0;

string? ArgValue(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
}


static MetadataLoadContext OpenMetadata(string directory)
{
    var assemblies = Directory.GetFiles(directory, "*.dll").Concat(Directory.GetFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll"))
        .DistinctBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
    return new MetadataLoadContext(new PathAssemblyResolver(assemblies));
}

IEnumerable<Type> ReadTypes(MetadataLoadContext context, string directory, IEnumerable<string> assemblies)
{
    foreach (string file in assemblies)
    {
        var assembly = context.LoadFromAssemblyPath(Path.Combine(directory, file));
        var types = extended ? assembly.GetTypes().Where(Accessible) : assembly.GetExportedTypes();
        foreach (var type in types)
            if (type.Namespace != null) yield return type;
    }

    static bool Accessible(Type t) => t.IsPublic || (t.IsNestedPublic || t.IsNestedFamily || t.IsNestedFamORAssem)
        && t.DeclaringType != null && Accessible(t.DeclaringType);
}
