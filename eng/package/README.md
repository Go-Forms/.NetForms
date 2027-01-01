# NetForms — Windows Forms for Windows and Linux

NetForms implements the Windows Forms API for .NET 10. Forms use the usual
`System.Windows.Forms` and `System.Drawing` namespaces, `Application.Run`, and
`InitializeComponent` in the designer file. SkiaSharp draws controls. Avalonia 12
provides windows, input and platform services.

Before moving a project, check its native Windows calls and third-party controls in
the [compatibility guide](https://github.com/Go-Forms/.NetForms/blob/main/docs/compatibility.md).

## Use it

Replace `UseWindowsForms` in your project file with a package reference.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0</TargetFramework>   <!-- was net8.0-windows -->
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="NetForms" Version="0.2.0" />
    <Using Include="System.Drawing" />
    <Using Include="System.Windows.Forms" />
  </ItemGroup>
</Project>
```

The converter can inspect a project before changing it.

```sh
dotnet tool install -g NetForms.Convert
netforms-convert MyApp.csproj            # report only
netforms-convert MyApp.csproj --apply    # rewrite the project (the original is kept as .winforms.bak)
```

To start a new application, install the project templates.

```sh
dotnet new install NetForms.Templates::0.2.0
dotnet new netforms -n MyApp
```

## Packages

| Package | What it is |
|---|---|
| `NetForms` | Application runtime and its platform dependencies. |
| `NetForms.Drawing` | `System.Drawing` on SkiaSharp. |
| `NetForms.Drawing.Common` | Type-forwarding `System.Drawing.Common` facade (resources and libraries that name it). |
| `NetForms.Platform`, `NetForms.Platform.Avalonia`, `NetForms.Platform.Avalonia.Desktop` | Windowing, drawing surfaces and input. |
| `NetForms.WindowsForms.Design` | Optional design services, editors and CodeDOM serialization. |
| `NetForms.ExtraControls` | Additional controls for NetForms. |
| `NetForms.Templates` | `dotnet new netforms`, `netforms-form`, `netforms-usercontrol`. |
| `NetForms.Convert` | `netforms-convert`, a .NET tool that moves a WinForms project to NetForms. |

## Requirements

- .NET 10 SDK. Target `net10.0` for desktop applications.
- Windows 10+ (x64, arm64) or Linux with X11 or XWayland (x64, arm64). macOS is not a goal of this release.
- .NET Framework projects (old `.csproj` format, `packages.config`) are rewritten to SDK style by
  `netforms-convert` itself.
- A library compiled against Microsoft's strong-named assemblies may need to be rebuilt against NetForms.
- The [WebAssembly and Android samples](https://github.com/Go-Forms/.NetForms/tree/main/samples/Portable) use a separate host and build configuration.

## Documentation

[Commands and API coverage](https://go-forms.github.io/.NetForms/docs/) · [По-русски](https://go-forms.github.io/.NetForms/ru/docs/) · [Microsoft WinForms reference](https://learn.microsoft.com/dotnet/api/system.windows.forms?view=windowsdesktop-10.0)

[Source, issues and the VS Code designer](https://github.com/Go-Forms/.NetForms) · MIT
