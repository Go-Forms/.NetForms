using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using NetForms.Platform;

namespace System.Windows.Forms;

public sealed partial class Application
{
    private Application() { }

    private static IPlatform? s_platform;
    private static readonly FormCollection s_openForms = new();
    private static Form? s_mainForm;
    private static int s_messageLoopDepth;
    private static bool s_exitRequested;
    private static bool s_exiting;
    private static int s_uiThreadId = -1;

    /// <summary>The platform layer in use. Avalonia by default; tests and other backends may replace it before the first form is created.</summary>
    internal static IPlatform Platform
    {
        get => s_platform ??= CreateDefaultPlatform();
        set => s_platform = value;
    }

    private static IPlatform CreateDefaultPlatform()
    {
#if NETFORMS_EXTERNAL_HOST
        throw new InvalidOperationException("Install an external platform with Application.UsePlatform before creating forms or timers.");
#else
        return new NetForms.Platform.Avalonia.AvaloniaPlatform();
#endif
    }

    /// <summary>Install a host on the UI thread before any forms or event loop exist.</summary>
    public static void UsePlatform(IPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        if (MessageLoop || s_openForms.Count != 0)
            throw new InvalidOperationException("The platform cannot be replaced while forms or a session are alive.");
        platform.Initialize();
        s_platform = platform;
        s_uiThreadId = Environment.CurrentManagedThreadId;
    }

    internal static void RequireMessageLoop(string operation)
    {
        if (!Platform.SupportsNestedMessageLoops)
            throw new PlatformNotSupportedException(operation + " cannot run a nested message loop in this host. Use Application.Start or ShowDialogAsync and asynchronous I/O.");
    }

    /// <summary>The platform if one was created or installed; null before first use (the designer installs its own).</summary>
    internal static IPlatform? PlatformIfCreated => s_platform;

    internal static bool IsUIThread => s_uiThreadId == -1 || s_uiThreadId == Environment.CurrentManagedThreadId;

    internal static void Post(Action action)
    {
        if (s_platform == null) action();
        else s_platform.Post(action);
    }

    public delegate bool MessageLoopCallback();
    [ThreadStatic] private static MessageLoopCallback? t_messageLoop;
    public static void RegisterMessageLoop(MessageLoopCallback? callback) => t_messageLoop = callback;
    public static void UnregisterMessageLoop() => t_messageLoop = null;
    public static bool MessageLoop => (IsUIThread && (s_messageLoopDepth > 0 || s_externalSession != null)) || t_messageLoop?.Invoke() == true;
    internal static bool OwnsMessageLoop => IsUIThread && s_messageLoopDepth > 0;

    public static InputLanguage CurrentInputLanguage
    {
        get => InputLanguage.CurrentInputLanguage;
        set => InputLanguage.CurrentInputLanguage = value;
    }

    private static ApplicationSession? s_externalSession;

    /// <summary>Start a form without taking over the host's event loop. Dispose the session when the view is destroyed.</summary>
    public static ApplicationSession Start(Form mainForm)
    {
        ArgumentNullException.ThrowIfNull(mainForm);
        if (MessageLoop) throw new InvalidOperationException("An application session is already running.");
        if (mainForm.IsDisposed || mainForm.Visible) throw new InvalidOperationException("Use a new, hidden main form.");
        Platform.Initialize();
        if (!Platform.IsUIThread) throw new InvalidOperationException("Start must be called on the host UI thread.");
        s_uiThreadId = Environment.CurrentManagedThreadId;
        var session = new ApplicationSession(mainForm);
        s_externalSession = session;
        s_mainForm = mainForm;
        try { mainForm.Show(); QueueIdle(); }
        catch { session.Dispose(); throw; }
        return session;
    }

    internal static void EndSession(ApplicationSession session)
    {
        if (!ReferenceEquals(s_externalSession, session)) return;
        s_externalSession = null;
        s_pendingIdle = null;
        s_mainForm = null;
        ThreadExit?.Invoke(null, EventArgs.Empty);
        ApplicationExit?.Invoke(null, EventArgs.Empty);
    }

    public static FormCollection OpenForms => s_openForms;

    private static EventHandler? s_idle;
    private static Action? s_pendingIdle;
    public static event EventHandler? Idle
    {
        add { s_idle += value; QueueIdle(); }
        remove { s_idle -= value; }
    }

    // One callback per busy period. Do not keep a dispatcher awake when
    // nothing changed, or deliver work from a previous embedding session.
    internal static void QueueIdle()
    {
        if (s_idle == null || s_pendingIdle != null || !IsUIThread || s_exitRequested ||
            (s_messageLoopDepth == 0 && s_externalSession == null)) return;
        Action? posted = null;
        posted = () =>
        {
            if (!ReferenceEquals(s_pendingIdle, posted)) return;
            try
            {
                if (!s_exitRequested) Dispatch(RaiseIdle);
            }
            finally
            {
                if (ReferenceEquals(s_pendingIdle, posted)) s_pendingIdle = null;
            }
        };
        s_pendingIdle = posted;
        try { Platform.PostIdle(posted); }
        catch { s_pendingIdle = null; throw; }
    }

    public static event EventHandler? ApplicationExit;
    public static event EventHandler? ThreadExit;

    internal static void RaiseIdle() => RaiseIdle(EventArgs.Empty);

    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Advanced)]
    public static void RaiseIdle(EventArgs e) => s_idle?.Invoke(null, e);

    internal static void RegisterForm(Form form)
    {
        if (s_openForms.Contains(form)) return;
        s_openForms.Add(form);
        if (UseWaitCursor) form.UseWaitCursor = true;
    }

    internal static void UnregisterForm(Form form)
    {
        s_openForms.Remove(form);
        if (!s_exiting && s_mainForm == form && s_messageLoopDepth > 0)
        {
            s_mainForm = null;
            ExitThread();
        }
    }

    internal static void NotifyFormDisposed(Form form)
    {
        if (!s_exiting && s_mainForm == form && s_externalSession is { } session) session.Complete();
    }

    // --- configuration (the ApplicationConfiguration.Initialize() trio) -------------

    public static void EnableVisualStyles() => UseVisualStyles = true;

    public static Font DefaultFont => Control.DefaultFont;

    // --- running ----------------------------------------------------------------------

    public static void Run() => RunLoop(null, null);

    public static void Run(Form mainForm)
    {
        ArgumentNullException.ThrowIfNull(mainForm);
        RunLoop(mainForm, null);
    }

    private static void RunLoop(Form? mainForm, ApplicationContext? context)
    {
        RequireMessageLoop(nameof(Run));
        if (s_messageLoopDepth != 0 || s_externalSession != null)
            throw new InvalidOperationException("An application message loop is already running.");
        var platform = Platform;
        platform.Initialize();
        s_uiThreadId = Environment.CurrentManagedThreadId;
        WindowsFormsSynchronizationContext.InstallIfNeeded();
        s_messageLoopDepth++;
        s_exitRequested = false;
        // An ApplicationContext controls its own lifetime, even when the
        // original MainForm is replaced or closes during Load.
        s_mainForm = context == null ? mainForm : null;
        if (context != null) context.ThreadExit += OnContextExit;
        try
        {
            mainForm?.Show();
            QueueIdle();
            if (!s_exitRequested) platform.RunMessageLoop();
        }
        finally
        {
            if (context != null) context.ThreadExit -= OnContextExit;
            s_mainForm = null;
            s_pendingIdle = null;
            s_exitRequested = false;
            s_messageLoopDepth--;
            try
            {
                context?.Dispose();
                if (context == null) mainForm?.Dispose();
                ThreadExit?.Invoke(null, EventArgs.Empty);
                ApplicationExit?.Invoke(null, EventArgs.Empty);
            }
            finally
            {
                WindowsFormsSynchronizationContext.Uninstall(turnOffAutoInstall: false);
            }
        }
    }

    public static void Exit() => Exit(null);

    private static bool TryExit()
    {
        if (s_exiting) return false;
        s_exiting = true;
        try
        {
            // Complete the cancellable pass before closing even one window.
            // Handlers can dispose other forms, hence the snapshot and membership checks.
            var forms = s_openForms.ToArray();
            Array.Reverse(forms);
            foreach (var form in forms)
                if (s_openForms.Contains(form) && form.CancelApplicationExit()) return false;

            // Forms opened by a handler also receive FormClosed. Unregister
            // each before its notification, so OpenForms inside it is current.
            var closing = new System.Collections.Generic.List<Form>();
            bool modal = false;
            while (s_openForms.Count > 0)
            {
                var form = s_openForms[s_openForms.Count - 1];
                s_openForms.Remove(form);
                closing.Add(form);
                modal |= form.Modal;
                form.NotifyApplicationExit();
            }
            foreach (var form in closing) form.Dispose();
            if (s_externalSession is { } session) session.Complete();
            else if (s_messageLoopDepth > 0 || modal)
            {
                if (s_messageLoopDepth > 0) s_exitRequested = true;
                Platform.ExitAllMessageLoops();
            }
            return true;
        }
        finally { s_exiting = false; }
    }

    public static void ExitThread()
    {
        if (s_exiting) return;
        if (s_externalSession != null) { Exit(); return; }
        if (s_messageLoopDepth > 0)
        {
            s_exitRequested = true;
            Platform.ExitAllMessageLoops();
        }
    }

    public static void DoEvents()
    {
        if (s_platform != null) s_platform.DoEvents();
    }

    public static void Restart()
    {
        if (s_exiting) return;
        var restart = Platform.PrepareRestart()
            ?? throw new PlatformNotSupportedException("The host owns the application lifetime.");
        if (TryExit()) restart();
    }

    // --- metadata ---------------------------------------------------------------------

    public static string ProductName
    {
        get
        {
            var asm = Assembly.GetEntryAssembly();
            return asm?.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? asm?.GetName().Name ?? "NetForms";
        }
    }

    public static string ProductVersion
    {
        get
        {
            var asm = Assembly.GetEntryAssembly();
            return asm?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? asm?.GetName().Version?.ToString() ?? "1.0.0.0";
        }
    }

    public static string CompanyName
    {
        get
        {
            var asm = Assembly.GetEntryAssembly();
            return asm?.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? ProductName;
        }
    }

    public static string ExecutablePath => Environment.ProcessPath ?? Assembly.GetEntryAssembly()?.Location ?? string.Empty;

    public static string StartupPath => AppContext.BaseDirectory;

    public static string UserAppDataPath
    {
        get
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), CompanyName, ProductName, ProductVersion);
            Directory.CreateDirectory(path);
            return path;
        }
    }

    public static string CommonAppDataPath
    {
        get
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), CompanyName, ProductName, ProductVersion);
            Directory.CreateDirectory(path);
            return path;
        }
    }

    public static string LocalUserAppDataPath
    {
        get
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), CompanyName, ProductName, ProductVersion);
            Directory.CreateDirectory(path);
            return path;
        }
    }

    public static System.Globalization.CultureInfo CurrentCulture
    {
        get => System.Globalization.CultureInfo.CurrentCulture;
        set => System.Threading.Thread.CurrentThread.CurrentCulture = value;
    }
}

/// <summary>Read-only view of the forms that currently have a window.</summary>
public class FormCollection : ReadOnlyCollectionBase, IReadOnlyList<Form>
{
    public FormCollection() { }

    internal void Add(Form form) => InnerList.Add(form);
    internal void Remove(Form form) => InnerList.Remove(form);
    internal bool Contains(Form form) => InnerList.Contains(form);
    internal Form[] ToArray() => (Form[])InnerList.ToArray(typeof(Form));

    public virtual Form this[int index] => (Form)InnerList[index]!;

    public virtual Form? this[string name]
    {
        get
        {
            foreach (Form f in InnerList)
            {
                if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) return f;
            }
            return null;
        }
    }

    IEnumerator<Form> IEnumerable<Form>.GetEnumerator()
    {
        foreach (Form form in InnerList) yield return form;
    }
}
