# Windows Forms API coverage

NetForms is compared with the public and protected API in `Microsoft.WindowsDesktop.App.Ref` 10.0.0.
The counts below show matches against the reference. Each declaration counts once on the type that declares it.
Inherited members are checked separately on each derived type.

| Namespace | Types | Declarations | Inherited members |
|---|---:|---:|---:|
| [Accessibility](Accessibility.md) | 10/10 | 60/60 | — |
| [System.ComponentModel.Design](System.ComponentModel.Design.md) | 55/55 | 408/408 | 1569/1569 |
| [System.ComponentModel.Design.Serialization](System.ComponentModel.Design.Serialization.md) | 19/19 | 156/156 | 140/140 |
| [System.Drawing](System.Drawing.md) | 48/48 | 1263/1263 | 52/52 |
| [System.Drawing.Design](System.Drawing.Design.md) | 27/27 | 183/183 | 66/66 |
| [System.Drawing.Drawing2D](System.Drawing.Drawing2D.md) | 36/36 | 452/452 | 22/22 |
| [System.Drawing.Imaging](System.Drawing.Imaging.md) | 36/36 | 679/679 | 45/45 |
| [System.Drawing.Imaging.Effects](System.Drawing.Imaging.Effects.md) | 23/23 | 58/58 | 75/75 |
| [System.Drawing.Interop](System.Drawing.Interop.md) | 2/2 | 15/15 | — |
| [System.Drawing.Printing](System.Drawing.Printing.md) | 31/31 | 343/343 | 2/2 |
| [System.Drawing.Text](System.Drawing.Text.md) | 6/6 | 25/25 | 6/6 |
| [System.Resources](System.Resources.md) | 6/6 | 73/73 | — |
| [System.Resources.Tools](System.Resources.Tools.md) | 2/2 | 6/6 | — |
| [System.Runtime.InteropServices](System.Runtime.InteropServices.md) | 1/1 | 6/6 | — |
| [System.Windows.Forms](System.Windows.Forms.md) | 821/821 | 11254/11254 | 30785/30785 |
| [System.Windows.Forms.Automation](System.Windows.Forms.Automation.md) | 4/4 | 17/17 | — |
| [System.Windows.Forms.ComponentModel.Com2Interop](System.Windows.Forms.ComponentModel.Com2Interop.md) | 3/3 | 9/9 | — |
| [System.Windows.Forms.Design](System.Windows.Forms.Design.md) | 40/40 | 417/417 | 1708/1708 |
| [System.Windows.Forms.Design.Behavior](System.Windows.Forms.Design.Behavior.md) | 15/15 | 127/127 | 7/7 |
| [System.Windows.Forms.Layout](System.Windows.Forms.Layout.md) | 3/3 | 14/14 | — |
| [System.Windows.Forms.PropertyGridInternal](System.Windows.Forms.PropertyGridInternal.md) | 3/3 | 16/16 | 7/7 |
| [System.Windows.Forms.VisualStyles](System.Windows.Forms.VisualStyles.md) | 238/238 | 853/853 | — |
| **Total** | 1429/1429 | 16434/16434 | 34484/34484 |

## What the comparison covers

The tool checks type names, inheritance, interfaces, member signatures, accessibility for callers and overrides,
parameter names, default values, generic constraints and enum values. A type match concerns the type itself.
The two member columns report its methods, constructors, properties, events and fields.

The extended check includes protected nested types, resources and `NetForms.WindowsForms.Design`.
The Microsoft `Accessibility.dll` shipped with NetForms supplies the accessibility contracts.

See [platform differences](../compatibility.md) for runtime limits and [source compatibility](usage.md) for tests with existing projects.
A signature match alone cannot verify behavior or binary compatibility.

## Reproduce the comparison

```sh
dotnet run --project tools/NetForms.ApiDiff -c Release -- --extended --check --summary docs/api/coverage.json --markdown docs/api
```
