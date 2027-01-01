<p align="center"><img src="eng/branding/icon-128.png" width="96" alt="NetForms logo"></p>

<h1 align="center">NetForms</h1>

<p align="center"><b>Windows Forms for Windows and Linux.</b><br>
<a href="https://go-forms.github.io/.NetForms/"><b>Website</b></a> ·
<a href="https://go-forms.github.io/.NetForms/docs/">Documentation</a> ·
<a href="https://go-forms.github.io/.NetForms/docs/install.html">Install</a> ·
<a href="README.ru.md">По-русски</a></p>

<p align="center">
<a href="https://github.com/Go-Forms/.NetForms/actions/workflows/ci.yml"><img src="https://github.com/Go-Forms/.NetForms/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
<a href="https://www.nuget.org/packages/NetForms"><img src="https://img.shields.io/nuget/vpre/NetForms?label=NuGet" alt="NuGet"></a>
<a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT"></a>
</p>

NetForms implements the Windows Forms API on .NET 10. Keep your `Program.cs`, `MainForm.cs` and
`MainForm.Designer.cs`. Avalonia hosts the windows and SkiaSharp draws the controls.

```diff
-    <TargetFramework>net8.0-windows</TargetFramework>
-    <UseWindowsForms>true</UseWindowsForms>
+    <TargetFramework>net10.0</TargetFramework>
+    <PackageReference Include="NetForms" Version="0.2.0" />
```

The converter updates the project file and flags Windows-specific dependencies for review.
Run `netforms-convert MyApp.csproj` to preview changes before using `--apply`.

| The control gallery — the same pixels on Windows and Linux | A Visual Studio WinForms project after `netforms-convert`, running on Linux |
|---|---|
| ![Gallery](docs/images/gallery-controls.png) | ![HelloForms on Linux, from the NuGet package](docs/images/hello-linux.png) |

## Get it

Everything comes from NuGet.

```sh
# a new app
dotnet new install NetForms.Templates::0.2.0
dotnet new netforms -n MyApp && cd MyApp && dotnet run

# an existing WinForms app
dotnet tool install -g NetForms.Convert
netforms-convert MyApp.csproj --apply
```

Needs the .NET 10 SDK; on Linux, a few system libraries. Step by step for Windows, Ubuntu, Debian, Fedora,
Astra Linux, RED OS and ALT: **[Install and set up](https://go-forms.github.io/.NetForms/docs/install.html)**.

Visual designer: **NetForms Designer** for VS Code (Marketplace and Open VSX) — see [designer/](designer/README.md).

![The designer in VS Code](docs/images/designer.png)

## Documentation

[Commands and API coverage](https://go-forms.github.io/.NetForms/docs/) · [Migration](docs/migrating.md) ·
[Designer](docs/designer.md) · [Control libraries](docs/control-libraries.md) · [Portable sample](samples/Portable/README.md)

## Compatibility in this source tree

The [API comparison](docs/api/README.md) with .NET 10 matches **1,429 of 1,429 types** and
**16,434 of 16,434 declarations** across five assemblies. This includes protected nested types,
the optional `NetForms.WindowsForms.Design` package and the Microsoft accessibility contracts.
Use [Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms?view=windowsdesktop-10.0)
for the API reference.

Check [runtime differences](docs/compatibility.md) before porting applications that depend on native windows,
ActiveX, printing or an embedded browser. [Source compatibility results](docs/api/usage.md) cover 63 C# source sets.
Published packages may lag behind this branch.

## Repository

```
src/NetForms                  System.Windows.Forms: Control, Form, Application, the controls
src/NetForms.Drawing          System.Drawing on SkiaSharp
src/NetForms.Platform*        platform layer (Avalonia 12)
src/NetForms.Design*          designer host: reads/writes InitializeComponent with Roslyn
src/NetForms.WindowsForms.Design   optional design-time API and serializers
src/NetForms.ExtraControls    extra controls (NuGet package NetForms.ExtraControls)
designer/                     VS Code extension
templates/                    dotnet new templates (NuGet package NetForms.Templates)
tools/NetForms.Convert        WinForms → NetForms converter (netforms-convert)
tests/                        golden rendering, behaviour, diff tests against real WinForms, corpus
site/                         the website; docs/ is rendered into it
docs/PLAN.md                  architecture, roadmap, decision log (Russian)
```

Build and test: `dotnet test NetForms.slnx`; extension: `cd designer && npm ci && npm test`; website:
`cd site && npm ci && npm run build`. Releases go out when `<Version>` changes on `main`:
[docs/RELEASING.md](docs/RELEASING.md).

MIT licensed — see [LICENSE](LICENSE) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
