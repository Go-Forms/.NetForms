using System.Threading.Tasks;
using NetForms.Platform;

namespace System.Windows.Forms;

public sealed partial class Application
{
    private static IAsyncPlatformIO AsyncIO => Platform as IAsyncPlatformIO
        ?? throw new PlatformNotSupportedException("This host does not implement asynchronous platform I/O.");
    public static Task<IPlatformFile?> OpenFileAsync(Form? owner = null, FileDialogOptions? options = null)
        => AsyncIO.OpenFileAsync(owner?.PlatformWindow, options ?? new());
    public static Task<IPlatformFile?> SaveFileAsync(Form? owner = null, FileDialogOptions? options = null)
        => AsyncIO.SaveFileAsync(owner?.PlatformWindow, options ?? new());
    public static Task<string?> GetClipboardTextAsync() => AsyncIO.GetClipboardTextAsync();
    public static Task SetClipboardTextAsync(string text) => AsyncIO.SetClipboardTextAsync(text);
}
