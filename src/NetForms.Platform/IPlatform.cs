using System;
using System.Collections.Generic;
using System.Drawing;

namespace NetForms.Platform;

/// <summary>
/// What the OS gave WinForms and what Avalonia gives us: windows, a message loop,
/// an input stream. Everything above this line (the Control tree, painting, focus,
/// layout) belongs to NetForms itself and never sees the toolkit behind this interface.
/// </summary>
public interface IPlatform
{
    /// <summary>The OS appearance preference, independent of the application's requested mode.</summary>
    PlatformColors Colors => default;

    /// <summary>Keyboard layouts known by the host, when it supports selecting one.</summary>
    IPlatformInputLanguages? InputLanguages => null;

    /// <summary>Optional native handle for applications interoperating with the host's visual style API.</summary>
    System.Runtime.InteropServices.SafeHandle? OpenVisualStyle(string className) => null;

    /// <summary>Reports power and battery state if available from the host.</summary>
    PlatformPowerStatus GetPowerStatus() => PlatformPowerStatus.Unknown;

    /// <summary>Request suspension or hibernation. A host without power management declines the request.</summary>
    bool SetSuspendState(bool hibernate, bool force, bool disableWakeEvent) => false;

    /// <summary>False for hosts whose event loop is owned by Android or the browser.</summary>
    bool SupportsNestedMessageLoops => true;
    /// <summary>Initialise the toolkit on the calling thread. Idempotent.</summary>
    void Initialize();

    /// <summary>Create a top-level window that reports to <paramref name="host"/>.</summary>
    IPlatformWindow CreateWindow(IWindowHost host);

    /// <summary>Run the message loop on the current thread until <see cref="ExitMessageLoop"/>.</summary>
    void RunMessageLoop();

    /// <summary>Make the innermost <see cref="RunMessageLoop"/> return.</summary>
    void ExitMessageLoop();

    /// <summary>Stop all dispatcher frames, including a modal dialog inside the application loop.</summary>
    void ExitAllMessageLoops() => ExitMessageLoop();

    /// <summary>Prepare a restart without closing the existing application. Null for embedded hosts.</summary>
    Action? PrepareRestart() => null;

    /// <summary>Process pending messages without blocking (Application.DoEvents).</summary>
    void DoEvents();

    /// <summary>True when called on the UI thread.</summary>
    bool IsUIThread { get; }

    /// <summary>Queue <paramref name="action"/> on the UI thread.</summary>
    void Post(Action action);

    /// <summary>Queue one action after normal input, paint and other pending callbacks.</summary>
    void PostIdle(Action action) => Post(action);

    /// <summary>Create a UI-thread timer that calls <paramref name="tick"/> every interval while started.</summary>
    IPlatformTimer CreateTimer(Action tick);

    /// <summary>Desktop coordinates and drawing, if the host can control the system pointer.</summary>
    IPlatformDesktop? Desktop => null;

    /// <summary>The monitors, primary first.</summary>
    ScreenInfo[] GetScreens();

    /// <summary>Multiple clipboard formats on hosts that can transfer them.</summary>
    IPlatformClipboard? Clipboard => null;

    /// <summary>Plain text on the system clipboard, or null when there is none.</summary>
    string? GetClipboardText();

    /// <summary>Put plain text on the system clipboard (empty string clears it).</summary>
    void SetClipboardText(string text);

    /// <summary>
    /// The system's own file and folder pickers. Runs modally against <paramref name="owner"/> and
    /// returns null when the user cancels; an empty array means the same for the multi-select forms.
    /// </summary>
    string[]? ShowOpenFileDialog(IPlatformWindow? owner, FileDialogOptions options);

    string? ShowSaveFileDialog(IPlatformWindow? owner, FileDialogOptions options);

    string? ShowFolderDialog(IPlatformWindow? owner, FolderDialogOptions options);

    /// <summary>Returns all selected folders. Hosts implementing only the original picker can return one.</summary>
    string[]? ShowFolderDialogs(IPlatformWindow? owner, FolderDialogOptions options) =>
        ShowFolderDialog(owner, options) is { } path ? new[] { path } : null;

    /// <summary>
    /// An icon in the notification area (WinForms' NotifyIcon), or null where there is none - the
    /// default, so platforms without a tray (tests, the designer) need not implement it.
    /// </summary>
    IPlatformTrayIcon? CreateTrayIcon(ITrayIconHost host) => null;
}

/// <summary>A notification-area icon. Setters take effect at once; nothing shows until <see cref="Visible"/>.</summary>
public interface IPlatformTrayIcon : IDisposable
{
    /// <summary>The icon as PNG bytes; null for none (the shell then shows nothing).</summary>
    byte[]? IconPng { set; }

    string ToolTip { set; }

    bool Visible { set; }

    /// <summary>The menu the shell shows on a right click; null for none.</summary>
    IReadOnlyList<TrayMenuItem>? Menu { set; }
}

/// <summary>What the tray icon reports back.</summary>
public interface ITrayIconHost
{
    /// <summary>The icon was clicked (the primary button: that is all the shells report).</summary>
    void Clicked();

    /// <summary>The shell is about to show the menu: the host may set a new <see cref="IPlatformTrayIcon.Menu"/>.</summary>
    void MenuOpening();

    /// <summary>The menu was dismissed, with or without a choice.</summary>
    void MenuClosed();
}

/// <summary>One entry of a tray menu: a command, a sub-menu (<see cref="Items"/>) or a separator.</summary>
public sealed class TrayMenuItem
{
    public string Text { get; init; } = string.Empty;
    public bool Enabled { get; init; } = true;
    public bool Checked { get; init; }
    public bool IsSeparator { get; init; }
    public Action? Click { get; init; }
    public IReadOnlyList<TrayMenuItem>? Items { get; init; }
}

/// <summary>Settings shared by native file and folder pickers. Availability depends on the system picker.</summary>
public abstract class PickerOptions
{
    public string Title { get; set; } = string.Empty;
    public string InitialDirectory { get; set; } = string.Empty;
    public bool Multiselect { get; set; }
    public Guid? ClientGuid { get; set; }
    public bool AddToRecent { get; set; } = true;
    public bool ShowHiddenFiles { get; set; }
    public bool ShowPinnedPlaces { get; set; } = true;
    public bool OkRequiresInteraction { get; set; }
}

public sealed record FileDialogPlace(string Path, Guid KnownFolderGuid);

/// <summary>What a file picker should offer; the managed side owns the WinForms-shaped API above it.</summary>
public sealed class FileDialogOptions : PickerOptions
{

    /// <summary>WinForms' filter string: "Text files|*.txt|All files|*.*".</summary>
    public string Filter { get; set; } = string.Empty;

    /// <summary>One-based index into <see cref="Filter"/>, as WinForms counts it.</summary>
    public int FilterIndex { get; set; } = 1;

    public string FileName { get; set; } = string.Empty;

    public string DefaultExt { get; set; } = string.Empty;

    public bool AddExtension { get; set; } = true;
    public bool SupportMultiDottedExtensions { get; set; }

    /// <summary>Extension to suggest when the user types a name without an extension.</summary>
    public string? GetDefaultExtension()
    {
        if (!AddExtension) return null;
        if (!string.IsNullOrEmpty(DefaultExt)) return DefaultExt;
        var parts = Filter?.Split('|');
        if (parts == null || FilterIndex < 1 || FilterIndex > parts.Length / 2) return null;
        foreach (var pattern in parts[FilterIndex * 2 - 1].Split(';', StringSplitOptions.TrimEntries))
        {
            int dot = SupportMultiDottedExtensions ? pattern.IndexOf('.') : pattern.LastIndexOf('.');
            if (dot < 0 || dot == pattern.Length - 1) continue;
            string extension = pattern[(dot + 1)..];
            if (!extension.Contains('*') && !extension.Contains('?')) return extension;
        }
        return null;
    }

    public bool OverwritePrompt { get; set; } = true;
    public bool CreatePrompt { get; set; }
    public bool CheckWriteAccess { get; set; } = true;
    public bool CheckFileExists { get; set; }
    public bool CheckPathExists { get; set; } = true;
    public bool DereferenceLinks { get; set; } = true;
    public bool ValidateNames { get; set; } = true;
    public bool RestoreDirectory { get; set; }
    public bool SelectReadOnly { get; set; } = true;
    public bool ShowReadOnly { get; set; }
    public bool ReadOnlyChecked { get; set; }
    public bool ShowPreview { get; set; }
    public bool ExpandedMode { get; set; } = true;
    public IReadOnlyList<FileDialogPlace> CustomPlaces { get; set; } = Array.Empty<FileDialogPlace>();
    public string ReadOnlyLabel { get; set; } = "Open as read-only";
    public string HelpLabel { get; set; } = "Help";
    public Action? RequestHelp { get; set; }

    /// <summary>A picker supporting validation can call this before closing. A false result keeps the picker open.</summary>
    public Func<string[], bool>? ConfirmSelection { get; set; }
}

public sealed class FolderDialogOptions : PickerOptions
{
    public bool ShowNewFolderButton { get; set; } = true;
    public bool UseDescriptionForTitle { get; set; }
    public string SelectedPath { get; set; } = string.Empty;
}

public interface IPlatformTimer : IDisposable
{
    TimeSpan Interval { get; set; }
    bool IsRunning { get; }
    void Start();
    void Stop();
}

public sealed record ScreenInfo(string DeviceName, Rectangle Bounds, Rectangle WorkingArea, bool Primary, int BitsPerPixel);

/// <summary>Power values use WinForms line and charge codes. Durations are in seconds, or -1 if unavailable.</summary>
public readonly record struct PlatformPowerStatus(byte LineStatus, byte ChargeStatus, int Percent, int LifeRemaining, int FullLifetime)
{
    public static PlatformPowerStatus Unknown => new(255, 255, -1, -1, -1);
}

/// <summary>A top-level native window. All coordinates are device-independent pixels (96 DPI).</summary>
public interface IPlatformWindow : IDisposable
{
    string Title { get; set; }
    Size ClientSize { get; set; }
    Point Location { get; set; }
    bool Resizable { get; set; }
    bool ShowInTaskbar { get; set; }
    Size MinimumClientSize { get; set; }
    Size MaximumClientSize { get; set; }
    WindowStartPosition StartPosition { get; set; }
    IPlatformWindow? Owner { get; set; }
    PlatformWindowState State { get; set; }
    /// <summary>Title bar and frame on/off (FormBorderStyle.None).</summary>
    bool Decorations { get; set; }
    bool CanMinimize { get; set; }
    bool CanMaximize { get; set; }
    bool TopMost { get; set; }
    double Opacity { get => 1d; set { } }
    /// <summary>False for popups (drop-downs, tooltips) that must not take the focus from their owner.</summary>
    bool ShowActivated { get; set; }
    bool IsVisible { get; }
    bool IsActive { get; }
    double Scaling { get; }
    /// <summary>The actual native window, or zero for a windowless host.</summary>
    IntPtr NativeHandle => IntPtr.Zero;
    bool ContainsNativeChild(IntPtr handle) => false;
    void SetFrameAppearance(WindowFrameAppearance appearance) { }
    void SetIcon(byte[]? iconPng) { }
    bool TrySetCaptureMode(WindowCaptureMode mode) => mode == WindowCaptureMode.Allow;

    void Show();
    /// <summary>Show as a modal dialog of <paramref name="owner"/> (or application-modal when null): the owner stops receiving input until this window closes.</summary>
    void ShowModal(IPlatformWindow? owner);
    void Hide();
    /// <summary>Close the window. The host's <see cref="IWindowHost.Closing"/> is consulted first.</summary>
    void Close();
    void Activate();
    /// <summary>Request a repaint; <c>null</c> means the whole client area.</summary>
    void Invalidate(Rectangle? area);

    /// <summary>Report an accessibility change to a listening platform peer.</summary>
    bool NotifyAccessibility(IAccessibleNode source, AccessibilityChange change, string? text) => false;
    void SetCapture(bool capture);
    /// <summary>Set the pointer cursor by its WinForms name ("Default", "Hand", "IBeam", "SizeWE", ...).</summary>
    void SetCursor(string cursorName);
    /// <summary>Set a custom pointer from its PNG and pixel hot spot.</summary>
    void SetCursor(byte[] png, Point hotSpot) => SetCursor("Default");
}

public readonly record struct WindowFrameAppearance(Color Border, Color Caption, Color CaptionText, int CornerPreference)
{
    public bool Dark { get; init; }
    public bool HideControlBox { get; init; }
    public bool HideIcon { get; init; }
    public bool HelpButton { get; init; }
    public Color TransparencyKey { get; init; }
}

public readonly record struct PlatformColors(bool PrefersDark, bool HighContrast, bool DarkUnsupported = false);

public enum WindowCaptureMode
{
    Allow,
    HideContent,
    HideWindow
}

public enum PlatformWindowState
{
    Normal,
    Minimized,
    Maximized,
}

public enum WindowStartPosition
{
    Manual,
    CenterScreen,
    CenterOwner,
    WindowsDefault,
}
