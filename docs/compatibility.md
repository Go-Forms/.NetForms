# Compatibility with Windows Forms

Use [Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms?view=windowsdesktop-10.0)
to look up types and signatures. The [generated API report](api/README.md) describes the current source tree.
Published versions may differ.

## 1. What runs NetForms

Build desktop projects with the .NET 10 SDK and target `net10.0`. Referencing NetForms alongside
`UseWindowsForms` in the same project can introduce two definitions of the same type.

### Operating systems

| Target | What to check |
|---|---|
| Windows | Desktop applications use Avalonia and SkiaSharp. Native handles and COM require Windows. |
| Linux | Desktop applications need X11 or XWayland, fonts and [system libraries](install.md#2-system-libraries-linux). Font substitution affects text measurements. |
| Browser | The experimental WebAssembly host runs the form in a single view. Use asynchronous dialogs and file access. |
| Android | The experimental Android host targets arm64 and x64. The sample builds an APK. Validate input, lifecycle and storage on a device. |
| macOS and iOS | No runtime results for this revision. |

The [portable sample](../samples/Portable/README.md) shares a single form across desktop, WebAssembly and Android.

## 2. Which projects move over

Run `netforms-convert MyApp.csproj` to review references and warnings before editing the project.
The [migration guide](migrating.md) covers SDK-style and .NET Framework projects.
Rebuild third-party controls from source where possible. Prebuilt DLLs may rely on Microsoft's assembly identity,
Windows Desktop, COM or platform-specific resources. See [control libraries](control-libraries.md).

## 3. Controls and components

The [type index](api/README.md) includes controls, components, drawing types, design-time services and accessibility
interfaces. The Visual Studio design-time contracts are provided by the optional `NetForms.WindowsForms.Design`
package. The [VS Code designer](designer.md) has its own editing and serialization workflow.

## 4. Subsystems

- **Graphics.** Compare custom paint code on each target. Font metrics, complex text, colour rounding, indexed images, TIFF compression and metafile playback can differ. The portable pixel pipeline has 8-bit channels.
- **WebBrowser.** The managed HTML implementation supports a DOM, links and basic styling. It does not execute arbitrary JavaScript. Applications that require a full browser engine need a separate web view.
- **Files and dialogs.** On view hosts, prefer `ShowDialogAsync`, `Application.OpenFileAsync` and `Application.SaveFileAsync`. Use the returned streams, since a local file path may be unavailable.
- **Integration.** Printing, clipboard access, drag and drop, tray icons and accessibility depend on the host and its permissions. Test these with the target devices and assistive software.

## 5. Windows-only API

The Windows host supports native window messaging and windowed ActiveX controls. A portable control may have
no native window. Check `OperatingSystem.IsWindows()` before calling Win32 or COM. Windowless ActiveX and
controls that require property-bag-only persistence have limitations.

## 6. Measuring compatibility

The [API comparison](api/README.md) counts public and protected types and declarations against
`Microsoft.WindowsDesktop.App.Ref` 10.0.0. Each declaration appears once. Inheritance is checked per derived type.
The scan includes the separate design-time package and Microsoft's `Accessibility.dll`.

[Source analysis](api/usage.md) checks calls in existing C# projects. Tests in the repository also compare
behaviour, rendering and serialization against Windows Forms. No single percentage describes runtime
compatibility on every platform.
