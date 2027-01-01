using System;
using System.ComponentModel;
using System.Threading;

namespace System.Windows.Forms;

/// <summary>Marshals continuations back onto the thread that owns the UI.</summary>
public sealed class WindowsFormsSynchronizationContext : SynchronizationContext, IDisposable
{
    [ThreadStatic] private static bool t_optedOut;
    [ThreadStatic] private static Control? t_marshaler;
    [ThreadStatic] private static SynchronizationContext? t_previous;
    [ThreadStatic] private static WindowsFormsSynchronizationContext? t_installed;
    private Control? _marshaler;
    private readonly WeakReference<Thread> _destination;

    public WindowsFormsSynchronizationContext()
    {
        // Copies and explicit contexts in the same thread share one queue.
        // The logical handle needs no top-level window or native HWND.
        if (t_marshaler is not { IsHandleCreated: true })
        {
            var control = new Control(string.Empty, autoInstall: false);
            control.EnsureControlHandle();
            t_marshaler = control;
        }
        _marshaler = t_marshaler;
        _destination = new WeakReference<Thread>(Thread.CurrentThread);
    }

    private WindowsFormsSynchronizationContext(Control? marshaler, WeakReference<Thread> destination)
    {
        _marshaler = marshaler;
        _destination = destination;
    }

    public static bool AutoInstall
    {
        get => !t_optedOut;
        set => t_optedOut = !value;
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        if (_marshaler is not { } target) return;
        ArgumentNullException.ThrowIfNull(d);
        target.BeginInvoke(() => Application.Dispatch(() => d(state)));
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (_marshaler is not { } target) return;
        if (!_destination.TryGetTarget(out var thread) || !thread.IsAlive)
            throw new InvalidAsynchronousStateException("The destination thread has exited.");
        ArgumentNullException.ThrowIfNull(d);
        target.Invoke(d, state);
    }

    public override SynchronizationContext CreateCopy() =>
        new WindowsFormsSynchronizationContext(_marshaler, _destination);

    public void Dispose()
    {
        var control = Interlocked.Exchange(ref _marshaler, null);
        if (control == null) return;
        if (ReferenceEquals(control, t_marshaler))
        {
            t_marshaler = null;
            if (Current is WindowsFormsSynchronizationContext) Uninstall(false);
        }
        control.Dispose();
    }

    public static void Uninstall() => Uninstall(true);

    public static void Uninstall(bool turnOffAutoInstall)
    {
        if (Current is WindowsFormsSynchronizationContext)
        {
            SetSynchronizationContext(t_previous ?? new SynchronizationContext());
            t_previous = null;
            t_installed = null;
        }
        if (turnOffAutoInstall) AutoInstall = false;
    }

    internal static void InstallIfNeeded()
    {
        // Respect a host's dispatcher, including an embedding Avalonia view.
        if (!AutoInstall || Current != null && Current.GetType() != typeof(SynchronizationContext)) return;
        t_previous = Current;
        t_installed = new WindowsFormsSynchronizationContext();
        SetSynchronizationContext(t_installed);
    }

    // Only the desktop adapter wraps our jobs in a different context.
    // Restore the toolkit's context before returning control to it.
    internal static DispatchScope EnterDispatch()
    {
#if !NETFORMS_EXTERNAL_HOST
        if (t_installed != null && Application.PlatformIfCreated is
            NetForms.Platform.Avalonia.AvaloniaPlatform { IsDispatcherContext: true })
        {
            var scope = new DispatchScope(Current);
            SetSynchronizationContext(t_installed);
            return scope;
        }
#endif
        return default;
    }

    internal readonly struct DispatchScope(SynchronizationContext? previous) : IDisposable
    {
        public void Dispose()
        {
            if (previous != null) SetSynchronizationContext(previous);
        }
    }
}
