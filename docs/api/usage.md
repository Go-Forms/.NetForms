# Windows Forms source compatibility

Roslyn found 25887 references to framework types and members across 63 C# source sets in 24 repositories.
All resolved references had a matching type or member in NetForms.

The same source files were checked twice, changing only the framework assemblies.

| Compiler check | Source sets |
|---|---:|
| No errors with Microsoft WinForms | 27/63 |
| No errors with NetForms | 34/63 |
| New errors with NetForms | 0/63 |

Roslyn reads the C# files and project imports. Missing dependencies and generated sources can leave errors
in both runs. The scan does not run builds or launch any of the applications.

## Reproduce the scan

Place the [pinned repositories](../../tests/corpus/corpus.json) in separate directories under `corpus`.

```sh
dotnet run --project tools/NetForms.ApiDiff -c Release -- --extended --usage corpus --diagnostics artifacts/source-errors.json --out docs/api/usage.md
```

[API coverage by namespace](README.md) · [Platform differences](../compatibility.md)
