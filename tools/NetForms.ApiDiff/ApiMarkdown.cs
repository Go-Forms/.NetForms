using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static NetForms.ApiDiff.ApiCoverage;

namespace NetForms.ApiDiff;

internal static class ApiMarkdown
{
    internal static void Write(string directory, TypeResult[] types, string version, bool extended)
    {
        Directory.CreateDirectory(directory);
        var index = new List<string>
        {
            "# Windows Forms API coverage",
            "",
            $"NetForms is compared with the public and protected API in `Microsoft.WindowsDesktop.App.Ref` {version}.",
            "The counts below show matches against the reference. Each declaration counts once on the type that declares it.",
            "Inherited members are checked separately on each derived type.",
            "",
            "| Namespace | Types | Declarations | Inherited members |",
            "|---|---:|---:|---:|"
        };
        foreach (var group in types.GroupBy(t => t.Namespace).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            string file = group.Key + ".md";
            index.Add(Row($"[{group.Key}]({file})", Totals(group)));
            var page = new List<string>
            {
                $"# {group.Key}",
                "",
                $"[All namespaces](README.md) · [Platform differences](../compatibility.md)",
                "",
                $"Each type links to Microsoft Learn. Counts show matches against `Microsoft.WindowsDesktop.App.Ref` {version}.",
                "",
                "| Type | Kind | Type match | Declarations | Inherited members |",
                "|---|---|---|---:|---:|"
            };
            var issues = new List<string>();
            foreach (var type in group.OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                string name = type.Name[(group.Key.Length + 1)..].Replace("`1", "<T>").Replace("`2", "<T1,T2>");
                string url = type.Name.ToLowerInvariant().Replace('`', '-');
                string link = $"[`{name}`](https://learn.microsoft.com/dotnet/api/{url}?view=windowsdesktop-10.0)";
                string kind = (type.ProtectedNested ? "protected " : "") + type.Kind;
                string status = type.Implementation == null ? "missing" : type.Compatible ? "yes" : "differs";
                string Counts(MemberResult[] members) => members.Length == 0 ? "—" : $"{members.Count(m => m.Compatible)}/{members.Length}";
                page.Add($"| {link} | {kind} | {status} | {Counts(type.Declared)} | {Counts(type.Inherited)} |");
                if (type.Implementation == null) continue;
                var differences = type.Declared.Concat(type.Inherited).Where(m => !m.Compatible).ToList();
                if (type.Compatible && differences.Count == 0) continue;
                issues.Add($"### `{name}`");
                issues.Add("");
                foreach (string issue in type.Issues) issues.Add($"- {issue}");
                foreach (var m in differences)
                {
                    string reason = m.Present ? string.Join(", ", m.Issues) : "missing";
                    issues.Add($"- `{m.Signature}` ({reason})");
                }
                issues.Add("");
            }
            if (issues.Count > 0) page.AddRange(["", "## Differences", "", .. issues]);
            Save(file, page);
        }

        index.Add(Row("**Total**", Totals(types)));
        index.AddRange([
            "",
            "## What the comparison covers",
            "",
            "The tool checks type names, inheritance, interfaces, member signatures, accessibility for callers and overrides,",
            "parameter names, default values, generic constraints and enum values. A type match concerns the type itself.",
            "The two member columns report its methods, constructors, properties, events and fields.",
            ""
        ]);
        if (extended)
            index.AddRange([
                "The extended check includes protected nested types, resources and `NetForms.WindowsForms.Design`.",
                "The Microsoft `Accessibility.dll` shipped with NetForms supplies the accessibility contracts.",
                ""
            ]);
        index.AddRange([
            "See [platform differences](../compatibility.md) for runtime limits and [source compatibility](usage.md) for tests with existing projects.",
            "A signature match alone cannot verify behavior or binary compatibility.",
            "",
            "## Reproduce the comparison",
            "",
            "```sh",
            $"dotnet run --project tools/NetForms.ApiDiff -c Release -- {(extended ? "--extended " : "")}--check --summary docs/api/coverage.json --markdown docs/api",
            "```"
        ]);
        Save("README.md", index);

        static string Row(string name, Counts counts)
        {
            static string Format(Count count) => count.Total == 0 ? "—" : $"{count.Matched}/{count.Total}";
            return $"| {name} | {Format(counts.Types)} | {Format(counts.Declared)} | {Format(counts.Inherited)} |";
        }

        void Save(string file, IEnumerable<string> lines) =>
            File.WriteAllText(Path.Combine(directory, file), string.Join("\n", lines).TrimEnd() + "\n");
    }
}
