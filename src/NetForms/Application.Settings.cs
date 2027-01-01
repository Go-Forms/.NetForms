using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

namespace System.Windows.Forms;

public sealed partial class Application
{
    // A regular desktop application has one startup phase. An embedded host can
    // set up a fresh form tree between independent sessions in the same process.
    private static bool s_started;
    private static int s_hostDpi = -1;
    internal static bool CompatibleTextRenderingDefault { get; private set; } = true;

    internal static void MarkStarted() => s_started = true;

    private static void CheckStartup()
    {
        if (s_started && (s_platform == null || IsInteractive || MessageLoop || s_openForms.Count != 0))
            throw new InvalidOperationException("Set application defaults before creating the first window.");
    }

    public static void SetCompatibleTextRenderingDefault(bool defaultValue)
    {
        CheckStartup();
        CompatibleTextRenderingDefault = defaultValue;
    }

    public static void SetDefaultFont(Font font)
    {
        ArgumentNullException.ThrowIfNull(font);
        CheckStartup();
        Control.DefaultFont = font;
    }

    public static bool UseWaitCursor
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            foreach (Form form in s_openForms) form.UseWaitCursor = value;
        }
    }

    public static bool SetHighDpiMode(HighDpiMode highDpiMode)
    {
        if (!Enum.IsDefined(highDpiMode))
            throw new InvalidEnumArgumentException(nameof(highDpiMode), (int)highDpiMode, typeof(HighDpiMode));
#if !NETFORMS_EXTERNAL_HOST
        // Honor the process manifest and report a rejected second request to callers.
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 15063))
            return SetProcessDpiAwarenessContext(Context(highDpiMode));
#endif
        if (s_started) return false;
        return Interlocked.CompareExchange(ref s_hostDpi, (int)highDpiMode, -1) == -1;
    }

    public static HighDpiMode HighDpiMode
    {
        get
        {
#if !NETFORMS_EXTERNAL_HOST
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 15063))
            {
                var current = GetThreadDpiAwarenessContext();
                foreach (var mode in Enum.GetValues<HighDpiMode>())
                    if (AreDpiAwarenessContextsEqual(current, Context(mode))) return mode;
            }
#endif
            return s_hostDpi < 0 ? HighDpiMode.PerMonitorV2 : (HighDpiMode)s_hostDpi;
        }
    }

#if !NETFORMS_EXTERNAL_HOST
    // DPI_AWARENESS_CONTEXT_UNAWARE through DPI_AWARENESS_CONTEXT_UNAWARE_GDISCALED.
    private static IntPtr Context(HighDpiMode mode) => new(-1 - (int)mode);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [DllImport("user32.dll")]
    private static extern IntPtr GetThreadDpiAwarenessContext();

    [DllImport("user32.dll")]
    private static extern bool AreDpiAwarenessContextsEqual(IntPtr left, IntPtr right);
#endif
}
