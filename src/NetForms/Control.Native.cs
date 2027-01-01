using System;

namespace System.Windows.Forms;

public partial class Control
{
    private ControlNativeWindow? _nativeWindow;
#if !NETFORMS_EXTERNAL_HOST
    private bool _creatingHandle;
#endif
    private bool _recreatingHandle;

    private sealed class ControlNativeWindow(Control owner, bool messageOnly) : NativeWindow
    {
        internal Control Owner => owner;
        internal bool MessageOnly => messageOnly;

        protected override void WndProc(ref Message m)
        {
            if (owner.GetStyle(ControlStyles.EnableNotifyMessage)) owner.OnNotifyMessage(m);
            owner.WindowTarget.OnMessage(ref m);
        }

        protected override void OnHandleChange()
        {
            if (!messageOnly) return;
            owner._windowTarget?.OnHandleChange(Handle);
            if (Handle == IntPtr.Zero) owner.ReleaseControlHandle();
        }
    }

    private bool HasMessageHandle => _nativeWindow is { MessageOnly: true } window && window.Handle != IntPtr.Zero;

    private IntPtr GetWindowHandle()
    {
        if (CheckForIllegalCrossThreadCalls && InvokeRequired)
            throw new InvalidOperationException($"Cross-thread operation not valid for control '{Name}'.");
        if (this is Form { PlatformWindow: { } platform }) return platform.NativeHandle;
        if (_nativeWindow is { } window && window.Handle != IntPtr.Zero) return window.Handle;
#if !NETFORMS_EXTERNAL_HOST
        if (!OperatingSystem.IsWindows() || DesignMode || _creatingHandle || Disposing) return IntPtr.Zero;
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        _creatingHandle = true;
        try { CreateHandle(); }
        finally { _creatingHandle = false; }
        if (this is Form { PlatformWindow: { } created }) return created.NativeHandle;
        return _nativeWindow?.Handle ?? IntPtr.Zero;
#else
        return IntPtr.Zero;
#endif
    }

    // Managed children draw into the form's surface and receive a message-only HWND on demand.
    // A windowed ActiveX server needs an actual child as its in-place parent.
    private void CreateControlWindow()
    {
#if !NETFORMS_EXTERNAL_HOST
        if (!OperatingSystem.IsWindows() || HasMessageHandle || DesignMode) return;
        if (this is Form form && GetTopLevel())
        {
            form.CreateWindowIfNeeded();
            return;
        }
        var cp = CreateParams;
        cp.Width = Math.Max(0, cp.Width);
        cp.Height = Math.Max(0, cp.Height);
        if (this is not AxHost || cp.Parent == IntPtr.Zero) cp.Parent = (IntPtr)(-3); // HWND_MESSAGE
        cp.Style &= ~0x10000000;  // WS_VISIBLE
        var window = _nativeWindow ??= new ControlNativeWindow(this, messageOnly: true);
        window.CreateHandle(cp);
        EnsureControlHandle();
        if (!RecreatingHandle) CreateControl();
#endif
    }

    private void DestroyControlWindow()
    {
        if (_nativeWindow is { MessageOnly: true } window) window.DestroyHandle();
    }

    private void RecreateControlWindow()
    {
        if (_recreatingHandle || !HasMessageHandle) return;
        _recreatingHandle = true;
        try
        {
            DestroyHandle();
            CreateHandle();
        }
        finally { _recreatingHandle = false; }
    }

    internal void NotifyNativeHandleChanged(IntPtr handle)
    {
        if (_nativeWindow is { MessageOnly: false } previous)
        {
            previous.ReleaseHandle();
            _nativeWindow = null;
        }
        if (NativeWindow.IsOwnedByCurrentThread(handle))
        {
            _nativeWindow = new ControlNativeWindow(this, messageOnly: false);
            _nativeWindow.AssignHandle(handle);
        }
        _windowTarget?.OnHandleChange(handle);
    }
}
