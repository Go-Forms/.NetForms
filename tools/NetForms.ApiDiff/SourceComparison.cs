using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace NetForms.ApiDiff;

/// <summary>
/// Bind each source set twice, changing only the framework references. This catches
/// ambiguous overloads and name hiding that a one-way API inventory cannot detect.
/// Neither compilation emits code or evaluates the project's build instructions.
/// </summary>
internal sealed class SourceComparison(string implementationDirectory)
{
    internal sealed record Issue(string File, int Line, int Column, string Code, string Message);
    internal sealed record Result(string Repository, string Project, int ReferenceErrors, int ImplementationErrors, Issue[] Additional);
    private readonly List<Result> _results = new();
    internal IReadOnlyList<Result> Results => _results;
    private MetadataReference[]? _references;

    private static readonly string[] s_replacements =
    [
        "NetForms.dll", "NetForms.Drawing.dll", "NetForms.Platform.dll",
        "System.Windows.Forms.dll", "System.Windows.Forms.Design.dll", "System.Drawing.Common.dll", "Accessibility.dll"
    ];

    internal MetadataReference[] Substitute(IEnumerable<MetadataReference> original)
    {
        var excluded = new HashSet<string>(s_replacements, StringComparer.OrdinalIgnoreCase)
        {
            "System.Windows.Forms.Primitives.dll", "System.Windows.Forms.Design.Editors.dll", "System.Drawing.Design.dll"
        };
        return original.Where(r => r.Display == null || !excluded.Contains(Path.GetFileName(r.Display)))
            .Concat(s_replacements.Select(n => MetadataReference.CreateFromFile(Path.Combine(implementationDirectory, n))))
            .ToArray();
    }

    internal void Compare(string repository, CSharpCompilation original)
    {
        _references ??= Substitute(original.References);
        var actual = original.WithReferences(_references);
        _results.Add(Compare(repository, original, actual));
    }

    internal static Result Compare(string repository, CSharpCompilation original, CSharpCompilation actual)
    {
        var expected = Errors(original);
        var found = Errors(actual);
        var added = found.Except(expected).OrderBy(e => e.File, StringComparer.Ordinal)
            .ThenBy(e => e.Line).ThenBy(e => e.Column).ThenBy(e => e.Code, StringComparer.Ordinal).ToArray();
        return new(Path.GetFileName(repository), original.AssemblyName ?? "", expected.Length, found.Length, added);

        Issue[] Errors(CSharpCompilation compilation) => compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d =>
            {
                var location = d.Location.GetLineSpan();
                string path = location.Path ?? "";
                if (Path.IsPathRooted(path)) path = Path.GetRelativePath(repository, path);
                return new Issue(path.Replace('\\', '/'), location.StartLinePosition.Line + 1,
                    location.StartLinePosition.Character + 1, d.Id, d.GetMessage(CultureInfo.InvariantCulture));
            }).ToArray();
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(_results, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true
        }).ReplaceLineEndings("\n") + "\n");
        Console.WriteLine($"{_results.Count} source sets, {_results.Count(r => r.ReferenceErrors == 0)} without reference errors, " +
            $"{_results.Count(r => r.ImplementationErrors == 0)} without NetForms errors, " +
            $"{_results.Sum(r => r.Additional.Length)} new diagnostics in {_results.Count(r => r.Additional.Length != 0)} sets.");
    }
}
