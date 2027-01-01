# One form on desktop, WebAssembly and Android

The three launchers share [MainForm](Shared/MainForm.cs) and its resources. Run these commands from the
repository root with the .NET 10 SDK. The browser and Android hosts are experimental.

## Desktop

```sh
dotnet run --project samples/Portable/Desktop
```

## Browser

Install the `wasm-tools` workload for your SDK. Publish to an empty output directory and serve the
resulting `wwwroot` over HTTP. The example uses Python 3 for the local server.

```sh
dotnet publish samples/Portable/Browser -c Release -p:NetFormsExternalHost=true -o artifacts/browser
python -m http.server 8000 --bind 127.0.0.1 --directory artifacts/browser/wwwroot
```

Open [the local app](http://127.0.0.1:8000/). Edit the text, click **Нажать** to append a row, then
open **Диалог**. The timer continues while the owner is blocked. Saving a file starts a browser download.

The default publish preserves metadata used by binding and resources. To experiment with trimming, pass
`-p:PublishTrimmed=true` and use a separate output directory. Review the linker warnings and check
reflection-dependent code before shipping.

## Android

Install the `android` workload and configure the Android SDK and JDK. Build a test APK with the default signing key.

```sh
dotnet build samples/Portable/Android -c Release -t:SignAndroidPackage -p:NetFormsExternalHost=true
```

The signed package is under `samples/Portable/Android/bin/external/Release/net10.0-android/`.
Use your own signing configuration for distribution.

## Host differences

Pass `-p:NetFormsExternalHost=true` to both restore and build for the browser and Android launchers.
Their outputs are isolated from the desktop dependency graph. The view host starts a session with
`Application.Start` and uses asynchronous dialogs and file streams. Native window handles are unavailable
in the browser. See [platform differences](../../docs/compatibility.md).
