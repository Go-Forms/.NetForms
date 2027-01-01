using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace NetForms.Platform.Avalonia;

/// <summary>
/// The Avalonia 12 implementation of the platform layer. Avalonia plays the role Win32
/// played for WinForms: it owns the windows, the message loop and the raw input; nothing
/// above this assembly sees an Avalonia type.
/// </summary>
public sealed class AvaloniaPlatform : IPlatform, IAsyncPlatformIO
{
    public PlatformColors Colors => HostColors.Read() ??
        (OperatingSystem.IsWindows() ? WindowsDesktop.InitialColors() : default);

    public IPlatformDesktop? Desktop => OperatingSystem.IsWindows() ? WindowsDesktop.Instance : null;

    public IPlatformClipboard? Clipboard => WindowsClipboard.Available
        ? WindowsClipboard.Instance
        : FindClipboard() is { } clipboard ? new DesktopClipboard(clipboard, () => StorageProviderFor(null)) : null;

    public IPlatformInputLanguages? InputLanguages =>
        OperatingSystem.IsWindows() ? WindowsInputLanguages.Instance : null;

    public System.Runtime.InteropServices.SafeHandle? OpenVisualStyle(string className) =>
        OperatingSystem.IsWindows() ? WindowsTheme.Open(className) : null;

    public PlatformPowerStatus GetPowerStatus() => DesktopPower.Read();

    public bool SetSuspendState(bool hibernate, bool force, bool disableWakeEvent) =>
        OperatingSystem.IsWindows() && DesktopPower.SetSuspendState(hibernate, force, disableWakeEvent);

    public System.Threading.Tasks.Task<IPlatformFile?> OpenFileAsync(IPlatformWindow? owner, FileDialogOptions options)
        => AvaloniaStorage.OpenAsync(StorageProviderFor(owner) ?? throw new InvalidOperationException("Show a form before picking a file."), options);
    public System.Threading.Tasks.Task<IPlatformFile?> SaveFileAsync(IPlatformWindow? owner, FileDialogOptions options)
        => AvaloniaStorage.SaveAsync(StorageProviderFor(owner) ?? throw new InvalidOperationException("Show a form before picking a file."), options);
    public System.Threading.Tasks.Task<string?> GetClipboardTextAsync()
        => global::Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(FindClipboard() ?? throw new PlatformNotSupportedException("Clipboard unavailable."));
    public System.Threading.Tasks.Task SetClipboardTextAsync(string text)
        => global::Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(FindClipboard() ?? throw new PlatformNotSupportedException("Clipboard unavailable."), text);
    private static bool s_initialized;
    private readonly Stack<DispatcherFrame> _frames = new();

    public void Initialize()
    {
        if (s_initialized) return;
        s_initialized = true;

        var lifetime = new ClassicDesktopStyleApplicationLifetime
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown,
            Args = Array.Empty<string>(),
        };

        // The desktop runtime owns the caller's synchronization context.
        // Avalonia also supplies a temporary one while it dispatches jobs.
        var previous = System.Threading.SynchronizationContext.Current;
        try
        {
            AppBuilder.Configure<NetFormsApp>()
                .UsePlatformDetect()
                .UseSkia()
                .SetupWithLifetime(lifetime);
        }
        finally
        {
            if (IsDispatcherContext) System.Threading.SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    public IPlatformWindow CreateWindow(IWindowHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        Initialize();
        return new AvaloniaWindow(host);
    }

    /// <summary>Runs a nested dispatcher frame; nesting gives modal dialogs their own loop for free.</summary>
    public void RunMessageLoop()
    {
        var frame = new DispatcherFrame();
        _frames.Push(frame);
        try
        {
            Dispatcher.UIThread.PushFrame(frame);
        }
        finally
        {
            if (_frames.Count > 0 && ReferenceEquals(_frames.Peek(), frame)) _frames.Pop();
        }
    }

    public void ExitMessageLoop()
    {
        if (_frames.Count > 0)
        {
            _frames.Peek().Continue = false;
        }
    }

    public void ExitAllMessageLoops()
    {
        foreach (var frame in _frames) frame.Continue = false;
    }

    public Action? PrepareRestart()
    {
        if (Environment.ProcessPath is not { } path) return null;
        var start = RestartInfo(path, Environment.GetCommandLineArgs(), Environment.CurrentDirectory);
        return () => System.Diagnostics.Process.Start(start)?.Dispose();
    }

    internal static System.Diagnostics.ProcessStartInfo RestartInfo(string path, string[] arguments, string directory)
    {
        var info = new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = directory };
        // A framework-dependent assembly needs its DLL as the first argument
        // to dotnet. An apphost or a self-contained executable does not.
        bool dotnet = string.Equals(System.IO.Path.GetFileNameWithoutExtension(path), "dotnet", StringComparison.OrdinalIgnoreCase);
        for (int i = dotnet ? 0 : 1; i < arguments.Length; i++) info.ArgumentList.Add(arguments[i]);
        return info;
    }

    public void DoEvents() => Dispatcher.UIThread.RunJobs();

    internal bool IsDispatcherContext => System.Threading.SynchronizationContext.Current is AvaloniaSynchronizationContext;

    public bool IsUIThread => Dispatcher.UIThread.CheckAccess();

    public void Post(Action action) => Dispatcher.UIThread.Post(action);
    public void PostIdle(Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.ApplicationIdle);

    public IPlatformTimer CreateTimer(Action tick) => new AvaloniaTimer(tick);

    public IPlatformTrayIcon? CreateTrayIcon(ITrayIconHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        Initialize();
        return new AvaloniaTrayIcon(host);
    }

    private static global::Avalonia.Input.Platform.IClipboard? FindClipboard()
    {
        var lifetime = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (lifetime == null) return null;
        foreach (var w in lifetime.Windows)
        {
            var c = w.Clipboard;
            if (c != null) return c;
        }
        return null;
    }

    /// <summary>Avalonia's clipboard is asynchronous; pump a nested frame until the task completes so the WinForms API can stay synchronous.</summary>
    internal static T WaitOnUIThread<T>(System.Threading.Tasks.Task<T> task)
    {
        if (task.IsCompleted) return task.GetAwaiter().GetResult();
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false, System.Threading.Tasks.TaskScheduler.Default);
        Dispatcher.UIThread.PushFrame(frame);
        return task.GetAwaiter().GetResult();
    }

    internal static void WaitOnUIThread(System.Threading.Tasks.Task task)
    {
        if (task.IsCompleted) { task.GetAwaiter().GetResult(); return; }
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false, System.Threading.Tasks.TaskScheduler.Default);
        Dispatcher.UIThread.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    public string? GetClipboardText()
    {
        var clipboard = FindClipboard();
        if (clipboard == null) return null;
        try
        {
            return WaitOnUIThread(global::Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard));
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void SetClipboardText(string text)
    {
        var clipboard = FindClipboard();
        if (clipboard == null) return;
        try
        {
            WaitOnUIThread(global::Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text));
        }
        catch (Exception)
        {
            // A clipboard that is unavailable (no display, no window yet) is not an error for the caller.
        }
    }

    // --- native file dialogs ---------------------------------------------------------------
    // The Windows shell exposes FileOk vetoes and custom places through the COM dialog.
    // Other desktop hosts use their Avalonia storage provider.

    public string[]? ShowOpenFileDialog(IPlatformWindow? owner, FileDialogOptions options)
    {
        if (OperatingSystem.IsWindows() && WindowsPicker.Available)
            return WindowsPicker.Show(owner, options);
        var provider = StorageProviderFor(owner);
        if (provider == null) return null;

        return AvaloniaStorage.Paths(WaitOnUIThread(AvaloniaStorage.OpenFilesAsync(provider, options, options.Multiselect)));
    }

    public string? ShowSaveFileDialog(IPlatformWindow? owner, FileDialogOptions options)
    {
        if (OperatingSystem.IsWindows() && WindowsPicker.Available)
            return WindowsPicker.Show(owner, options, save: true)?[0];
        var provider = StorageProviderFor(owner);
        if (provider == null) return null;
        using var file = WaitOnUIThread(AvaloniaStorage.ChooseSaveFileAsync(provider, options));
        return file?.Path.LocalPath;
    }

    public string? ShowFolderDialog(IPlatformWindow? owner, FolderDialogOptions options) =>
        ShowFolderDialogs(owner, options)?[0];

    public string[]? ShowFolderDialogs(IPlatformWindow? owner, FolderDialogOptions options)
    {
        if (OperatingSystem.IsWindows() && WindowsPicker.Available)
            return WindowsPicker.Show(owner, options);
        var provider = StorageProviderFor(owner);
        return provider == null ? null : WaitOnUIThread(AvaloniaStorage.ChooseFoldersAsync(provider, options));
    }

    private IStorageProvider? StorageProviderFor(IPlatformWindow? owner)
    {
        Initialize();
        if (owner is AvaloniaWindow window) return window.Native.StorageProvider;
        var lifetime = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (lifetime == null) return null;
        foreach (var w in lifetime.Windows) return w.StorageProvider;
        return null;
    }

    public ScreenInfo[] GetScreens()
    {
        if (OperatingSystem.IsWindows() && WindowsDesktop.Instance.GetScreens() is { Length: > 0 } monitors)
            return monitors;
        Initialize();
        // Screens hang off a window in Avalonia; borrow the first one there is, or report a default.
        var lifetime = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        Window? window = null;
        if (lifetime != null)
        {
            foreach (var w in lifetime.Windows) { window = w; break; }
        }
        var screens = window?.Screens;
        if (screens == null || screens.All.Count == 0)
        {
            return new[] { new ScreenInfo("default", new System.Drawing.Rectangle(0, 0, 1920, 1080), new System.Drawing.Rectangle(0, 0, 1920, 1080), true, 32) };
        }
        var result = new List<ScreenInfo>();
        foreach (var s in screens.All)
        {
            double scale = s.Scaling;
            System.Drawing.Rectangle Dip(PixelRect r) => new((int)Math.Round(r.X / scale), (int)Math.Round(r.Y / scale), (int)Math.Round(r.Width / scale), (int)Math.Round(r.Height / scale));
            result.Add(new ScreenInfo(s.DisplayName ?? "screen", Dip(s.Bounds), Dip(s.WorkingArea), s.IsPrimary, 32));
        }
        result.Sort((a, b) => b.Primary.CompareTo(a.Primary));
        return result.ToArray();
    }

    private sealed class AvaloniaTimer : IPlatformTimer
    {
        private readonly DispatcherTimer _timer;

        public AvaloniaTimer(Action tick)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
            _timer.Tick += (_, _) => tick();
        }

        public TimeSpan Interval
        {
            get => _timer.Interval;
            set => _timer.Interval = value;
        }

        public bool IsRunning => _timer.IsEnabled;
        public void Start() => _timer.Start();
        public void Stop() => _timer.Stop();
        public void Dispose() => _timer.Stop();
    }
}
