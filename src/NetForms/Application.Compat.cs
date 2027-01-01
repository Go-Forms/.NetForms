using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;

namespace System.Windows.Forms;

/// <summary>
/// Application's WinForms surface beyond running forms (Ф6.К): exceptions of the message loop
/// (ThreadException, decision 115), application contexts, message filters, and the settings code
/// commonly reads (visual styles, culture, color mode).
/// </summary>
public sealed partial class Application
{
    private static UnhandledExceptionMode s_exceptionMode = UnhandledExceptionMode.Automatic;
    private static readonly List<IMessageFilter> s_messageFilters = new();

    /// <summary>
    /// An exception thrown by the application's code while the message loop dispatched to it - an event
    /// handler, a paint, a timer tick. Handled here, the application continues.
    /// </summary>
    public static event ThreadExceptionEventHandler? ThreadException;

    public static void SetUnhandledExceptionMode(UnhandledExceptionMode mode) => SetUnhandledExceptionMode(mode, threadScope: true);

    public static void SetUnhandledExceptionMode(UnhandledExceptionMode mode, bool threadScope)
    {
        if (!Enum.IsDefined(mode)) throw new InvalidEnumArgumentException(nameof(mode), (int)mode, typeof(UnhandledExceptionMode));
        if (s_openForms.Count > 0)
            throw new InvalidOperationException("Thread exception mode cannot be changed once any Controls are created on the thread.");
        s_exceptionMode = mode;
    }

    /// <summary>Raises ThreadException; without a handler, the WinForms dialog - Continue or Quit.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public static void OnThreadException(Exception t)
    {
        ArgumentNullException.ThrowIfNull(t);
        if (ThreadException is { } handler)
        {
            handler(Thread.CurrentThread, new ThreadExceptionEventArgs(t));
            return;
        }
        using var dialog = new ThreadExceptionDialog(t);
        var answer = dialog.ShowDialog(Form.ActiveForm);
        if (answer == DialogResult.Abort) Exit();
        else if (answer == DialogResult.Yes && t is WarningException warning)
            Help.ShowHelp(Form.ActiveForm, warning.HelpUrl, warning.HelpTopic);
    }

    /// <summary>
    /// Whether the message loop takes <paramref name="ex"/> (true: reported through ThreadException, the
    /// dispatch goes on). ThrowException mode, or no handler and no screen to show the dialog on (tests,
    /// the designer), lets it propagate - what happened before decision 115.
    /// </summary>
    internal static bool CatchThreadException(Exception ex)
    {
        if (s_exceptionMode == UnhandledExceptionMode.ThrowException) return false;
        if (ThreadException == null && !IsInteractive) return false;
        OnThreadException(ex);
        return true;
    }

    /// <summary>Runs a dispatch from the platform into the application's code (decision 115).</summary>
    internal static void Dispatch(Action action)
    {
        using var scope = WindowsFormsSynchronizationContext.EnterDispatch();
        try
        {
            action();
        }
        catch (Exception ex) when (CatchThreadException(ex))
        {
        }
        finally { QueueIdle(); }
    }

    internal static T Dispatch<T>(Func<T> action, T onException)
    {
        using var scope = WindowsFormsSynchronizationContext.EnterDispatch();
        try
        {
            return action();
        }
        catch (Exception ex) when (CatchThreadException(ex))
        {
            return onException;
        }
        finally { QueueIdle(); }
    }

    /// <summary>A real screen (the Avalonia platform), where a dialog can be shown.</summary>
    private static bool IsInteractive =>
#if NETFORMS_EXTERNAL_HOST
        false; // Errors must not try to open a synchronous MessageBox in a browser/activity.
#else
        s_platform is NetForms.Platform.Avalonia.AvaloniaPlatform;
#endif

    // --- application contexts ----------------------------------------------------------------------------

    public static void Run(ApplicationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        RunLoop(context.MainForm, context);
    }

    private static void OnContextExit(object? sender, EventArgs e) => ExitThread();

    // --- message filters: keyboard messages are offered to them (decision 115) -----------------------------

    public static void AddMessageFilter(IMessageFilter value)
    {
        ArgumentNullException.ThrowIfNull(value);
        s_messageFilters.Add(value);
    }

    public static void RemoveMessageFilter(IMessageFilter value) => s_messageFilters.Remove(value);

    /// <summary>Offers a message to the filters; true when one of them took it.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public static bool FilterMessage(ref Message message)
    {
        foreach (var filter in s_messageFilters.ToArray())
            if (filter.PreFilterMessage(ref message)) return true;
        return false;
    }

    internal static bool HasMessageFilters => s_messageFilters.Count > 0;

    // --- settings ------------------------------------------------------------------------------------------

    public static bool UseVisualStyles { get; private set; }

    public static bool RenderWithVisualStyles => UseVisualStyles &&
        (VisualStyleState & VisualStyles.VisualStyleState.ClientAreaEnabled) != 0;

    public static VisualStyles.VisualStyleState VisualStyleState { get; set; } = VisualStyles.VisualStyleState.ClientAndNonClientAreasEnabled;

    public static bool AllowQuit => OwnsMessageLoop;

    public static string SafeTopLevelCaptionFormat { get; set; } = "{1} - {0} - {2}";

    public static SystemColorMode ColorMode { get; private set; }

    internal static NetForms.Platform.PlatformColors HostColors =>
#if NETFORMS_EXTERNAL_HOST
        PlatformIfCreated?.Colors ?? default;
#else
        Platform.Colors;
#endif

    public static SystemColorMode SystemColorMode => HostColors.PrefersDark ? SystemColorMode.Dark : SystemColorMode.Classic;

    public static bool IsDarkModeEnabled { get; private set; }

    public static void SetColorMode(SystemColorMode systemColorMode)
    {
        if (!Enum.IsDefined(systemColorMode)) throw new ArgumentOutOfRangeException(nameof(systemColorMode));
        ColorMode = systemColorMode;
        RefreshColors();
    }

    internal static void RefreshColors()
    {
        var settings = HostColors;
        bool enabled = !settings.HighContrast && !settings.DarkUnsupported &&
            (ColorMode == SystemColorMode.Dark || (ColorMode == SystemColorMode.System && settings.PrefersDark));
#pragma warning disable SYSLIB5002 // .NET 10 exposes the same dark KnownColor table used by WinForms.
        System.Drawing.SystemColors.UseAlternativeColorSet = enabled;
#pragma warning restore SYSLIB5002
        if (IsDarkModeEnabled == enabled) return;
        IsDarkModeEnabled = enabled;
        foreach (var form in s_openForms.ToArray())
            if (!form.IsDisposed && form.PlatformWindow != null) form.RefreshColors();
    }

    public static ApartmentState OleRequired() => Thread.CurrentThread.GetApartmentState();

    public static void Exit(CancelEventArgs? e)
    {
        bool exited = TryExit();
        if (e != null) e.Cancel = !exited;
    }

    public static event EventHandler? EnterThreadModal;

    public static event EventHandler? LeaveThreadModal;

    internal static void RaiseEnterThreadModal() => EnterThreadModal?.Invoke(null, EventArgs.Empty);

    internal static void RaiseLeaveThreadModal() => LeaveThreadModal?.Invoke(null, EventArgs.Empty);
}

public enum UnhandledExceptionMode
{
    Automatic = 0,
    ThrowException = 1,
    CatchException = 2,
}

public enum SystemColorMode
{
    Classic = 0,
    System = 1,
    Dark = 2,
}

public interface IMessageFilter
{
    bool PreFilterMessage(ref Message m);
}

/// <summary>What a message loop runs for: a main form, or code that calls ExitThread.</summary>
public class ApplicationContext : IDisposable
{
    private Form? _mainForm;

    public ApplicationContext() : this(null) { }

    public ApplicationContext(Form? mainForm) => MainForm = mainForm;

    ~ApplicationContext() => Dispose(false);

    public Form? MainForm
    {
        get => _mainForm;
        set
        {
            if (_mainForm != null) _mainForm.HandleDestroyed -= OnMainFormDestroy;
            _mainForm = value;
            if (_mainForm != null) _mainForm.HandleDestroyed += OnMainFormDestroy;
        }
    }

    [Localizable(false)]
    [DefaultValue(null)]
    public object? Tag { get; set; }

    public event EventHandler? ThreadExit;

    public void ExitThread() => ExitThreadCore();

    protected virtual void ExitThreadCore() => ThreadExit?.Invoke(this, EventArgs.Empty);

    protected virtual void OnMainFormClosed(object? sender, EventArgs e) => ExitThreadCore();

    private void OnMainFormDestroy(object? sender, EventArgs e)
    {
        if (sender is Form form && !form.RecreatingHandle)
        {
            form.HandleDestroyed -= OnMainFormDestroy;
            OnMainFormClosed(sender, e);
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing && _mainForm != null)
        {
            if (!_mainForm.IsDisposed) _mainForm.Dispose();
            _mainForm = null;
        }
    }
}
