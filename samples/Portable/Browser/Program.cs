using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using PortableSample;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

[SupportedOSPlatform("browser")]
internal static partial class Program
{
    [JSImport("download", "netforms")]
    private static partial void Download(string name, byte[] bytes);

    private static Task Main(string[] args) => AppBuilder.Configure(() => new DemoApp { DownloadFile = Download })
        .With(new BrowserPlatformOptions
        {
            PreferFileDialogPolyfill = true,
            // The lazy storage import also needs the resolver after application startup.
            // Avalonia ships storage.js beside dotnet.js in the _framework directory.
            FrameworkAssetPathResolver = static name => "./" + name
        })
        .StartBrowserAppAsync("out");
}
