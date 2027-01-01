# Documentation

<!-- api-coverage -->

The current source is checked against the names and signatures in [five .NET 10 assemblies](api/README.md).
[Runtime behaviour varies by platform](compatibility.md).

Microsoft Learn · [Windows Forms](https://learn.microsoft.com/en-us/dotnet/desktop/winforms/) · [System.Windows.Forms](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms?view=windowsdesktop-10.0) · [System.Drawing](https://learn.microsoft.com/en-us/dotnet/api/system.drawing?view=windowsdesktop-10.0)

## NetForms commands

| Task | Command |
|---|---|
| [Install templates](install.md) | `dotnet new install NetForms.Templates` |
| [Create an application](getting-started.md) | `dotnet new netforms -n MyApp` |
| Run the application | `dotnet run --project MyApp` |
| Add a form | `dotnet new netforms-form -n SettingsForm` |
| Add a user control | `dotnet new netforms-usercontrol -n ColorPicker` |
| Install the converter | `dotnet tool install -g NetForms.Convert` |
| [Preview project changes](migrating.md) | `netforms-convert MyApp.csproj` |
| Apply changes | `netforms-convert MyApp.csproj --apply` |

Add forms and controls from the project directory after the first build.
Review the converter report before using `--apply`.
