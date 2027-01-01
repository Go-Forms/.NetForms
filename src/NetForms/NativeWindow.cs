using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace System.Windows.Forms;

/// <summary>Creates a native Windows window or observes an existing window on its owning UI thread.</summary>
public partial class NativeWindow : MarshalByRefObject, IWin32Window
{
    private const int WmNcCreate = 0x0081;
    private const int WmNcDestroy = 0x0082;
    private const int WmDpiChangedBeforeParentMessage = 0x02e2;
    private const int WmDpiChangedAfterParentMessage = 0x02e3;

    // A window can have several observers. Comctl32 maintains their native call order. The
    // lookup keeps only weak references so that subclassing a longer-lived HWND cannot root us.
    private sealed class Registration(NativeWindow window, bool subclass, bool ownsHandle)
    {
        internal readonly WeakReference<NativeWindow> Window = new(window);
        internal readonly nuint Id = (nuint)Interlocked.Increment(ref s_nextId);
        internal readonly bool Subclass = subclass;
        internal readonly bool OwnsHandle = ownsHandle;
    }

    private static long s_nextId;
    private static readonly Dictionary<IntPtr, List<Registration>> s_windows = new();
    private Registration? _registration;
    [ThreadStatic] private static NativeWindow? t_creating;

    public NativeWindow() { }

    ~NativeWindow()
    {
        // Removing a subclass and destroying the HWND are both UI-thread operations. The
        // registration id protects against HWND reuse before the posted message is dispatched.
        if (_registration is { } entry && Handle != IntPtr.Zero && OperatingSystem.IsWindows())
            Win32.PostMessageW(Handle, Win32.CleanupMessage, (IntPtr)entry.Id, IntPtr.Zero);
    }

    public IntPtr Handle { get; private set; }

    public static NativeWindow? FromHandle(IntPtr handle) => Find<NativeWindow>(handle);

    internal static T? Find<T>(IntPtr handle) where T : NativeWindow
    {
        lock (s_windows)
        {
            if (s_windows.TryGetValue(handle, out var entries))
                for (int i = entries.Count - 1; i >= 0; i--)
                    if (entries[i].Window.TryGetTarget(out var window) && window is T typed) return typed;
        }
        return null;
    }

    private static Registration? Lookup(IntPtr handle, nuint id)
    {
        lock (s_windows)
        {
            if (s_windows.TryGetValue(handle, out var entries))
                foreach (var entry in entries)
                    if (id == 0 ? !entry.Subclass : entry.Id == id) return entry;
        }
        return null;
    }

    public void AssignHandle(IntPtr handle)
    {
        CheckUnassigned();
        if (handle == IntPtr.Zero) { OnHandleChange(); return; }
        RequireWindows();
        CheckThread(handle);
        Attach(handle, subclass: true, ownsHandle: false);
    }

    private void CheckUnassigned()
    {
        if (Handle != IntPtr.Zero) throw new InvalidOperationException("The window already has a handle.");
    }

    private static void RequireWindows()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Native windows require Windows.");
    }

    internal static bool IsOwnedByCurrentThread(IntPtr handle) =>
        OperatingSystem.IsWindows() && handle != IntPtr.Zero &&
        Win32.GetWindowThreadProcessId(handle, out _) == Win32.GetCurrentThreadId();

    internal static bool IsKeyLocked(Keys key) =>
        OperatingSystem.IsWindows() && (Win32.GetKeyState((int)key) & 1) != 0;

    private static void CheckThread(IntPtr handle)
    {
        if (!IsOwnedByCurrentThread(handle))
            throw new InvalidOperationException("The handle must belong to a window on the current thread.");
    }

    private void Attach(IntPtr handle, bool subclass, bool ownsHandle)
    {
        var entry = new Registration(this, subclass, ownsHandle);
        if (subclass && !Win32.SetWindowSubclass(handle, Win32.Subclass, entry.Id, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        _registration = entry;
        Handle = handle;
        lock (s_windows)
        {
            if (!s_windows.TryGetValue(handle, out var entries)) s_windows[handle] = entries = new();
            entries.Add(entry);
        }
        try { OnHandleChange(); }
        catch
        {
            if (entry == _registration) Detach(notify: false);
            throw;
        }
    }

    public virtual void CreateHandle(CreateParams cp)
    {
        ArgumentNullException.ThrowIfNull(cp);
        CheckUnassigned();
        RequireWindows();
        bool useOwnClass = string.IsNullOrEmpty(cp.ClassName);
        string name = useOwnClass ? Win32.WindowClass(cp.ClassStyle) : cp.ClassName!;
        var previous = t_creating;
        GCHandle param = default;
        try
        {
            IntPtr pointer = IntPtr.Zero;
            if (cp.Param is IntPtr raw) pointer = raw;
            else if (cp.Param != null)
            {
                param = GCHandle.Alloc(cp.Param);
                pointer = GCHandle.ToIntPtr(param);
            }
            t_creating = useOwnClass ? this : null;
            var handle = Win32.CreateWindowExW(cp.ExStyle, name, cp.Caption, cp.Style, cp.X, cp.Y, cp.Width,
                cp.Height, cp.Parent, IntPtr.Zero, Win32.Module, pointer);
            if (handle == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                Detach();
                throw new Win32Exception(error);
            }
            if (!useOwnClass)
            {
                try { Attach(handle, subclass: true, ownsHandle: true); }
                catch { Win32.DestroyWindow(handle); throw; }
            }
        }
        finally
        {
            t_creating = previous;
            if (param.IsAllocated) param.Free();
        }
    }

    public virtual void ReleaseHandle()
    {
        if (Handle == IntPtr.Zero) return;
        CheckThread(Handle);
        Detach();
    }

    public virtual void DestroyHandle()
    {
        var handle = Handle;
        if (handle == IntPtr.Zero) return;
        CheckThread(handle);
        if (!Win32.DestroyWindow(handle)) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (Handle == handle) Detach();
    }

    private static void Remove(IntPtr handle, Registration entry)
    {
        if (entry.Subclass) Win32.RemoveWindowSubclass(handle, Win32.Subclass, entry.Id);
        lock (s_windows)
        {
            if (!s_windows.TryGetValue(handle, out var entries)) return;
            entries.Remove(entry);
            if (entries.Count == 0) s_windows.Remove(handle);
        }
    }

    private void Detach(bool notify = true)
    {
        if (_registration is not { } entry) return;
        Remove(Handle, entry);
        _registration = null;
        Handle = IntPtr.Zero;
        if (notify) OnHandleChange();
    }

    protected virtual void OnHandleChange() { }
    protected virtual void OnThreadException(Exception e) => Application.OnThreadException(e);

    public void DefWndProc(ref Message m)
    {
        if (!OperatingSystem.IsWindows() || m.HWnd == IntPtr.Zero) return;
        m.Result = _registration?.Subclass == true
            ? Win32.DefSubclassProc(m.HWnd, m.Msg, m.WParam, m.LParam)
            : Win32.DefWindowProcW(m.HWnd, m.Msg, m.WParam, m.LParam);
    }

    protected virtual void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WmDpiChangedBeforeParentMessage: WmDpiChangedBeforeParent(ref m); break;
            case WmDpiChangedAfterParentMessage: WmDpiChangedAfterParent(ref m); break;
            default: DefWndProc(ref m); break;
        }
    }

    protected virtual void WmDpiChangedBeforeParent(ref Message m) => DefWndProc(ref m);
    protected virtual void WmDpiChangedAfterParent(ref Message m) => DefWndProc(ref m);

    // A subclass can consume WM_NCDESTROY or throw before calling DefSubclassProc.
    // Only the registrations below this callback may have missed the message. Callbacks
    // further up the stack must keep their handles until their own WndProc returns.
    private static Registration[] DestroyingChain(IntPtr handle, nuint id)
    {
        lock (s_windows)
        {
            if (!s_windows.TryGetValue(handle, out var entries)) return [];
            int index = entries.FindIndex(e => id == 0 ? !e.Subclass : e.Id == id);
            return index < 0 ? [] : entries.GetRange(0, index + 1).ToArray();
        }
    }

    private static void DetachDestroyed(IntPtr handle, Registration[] chain)
    {
        foreach (var registration in chain)
        {
            if (!registration.Window.TryGetTarget(out var target))
            {
                Remove(handle, registration);
                continue;
            }
            if (target._registration != registration) continue;
            try { target.Detach(); }
            catch (Exception ex) { ReportException(target, ex); }
        }
    }

    // Neither WndProc nor OnHandleChange may unwind through the native window procedure.
    private static void ReportException(NativeWindow? window, Exception ex)
    {
        try
        {
            if (window != null) window.OnThreadException(ex);
            else Debug.WriteLine(ex);
        }
        catch (Exception nested) { Debug.WriteLine(nested); }
    }

    private static IntPtr Dispatch(IntPtr handle, int msg, IntPtr wParam, IntPtr lParam, nuint id)
    {
        NativeWindow? window = null;
        var destroying = msg == WmNcDestroy ? DestroyingChain(handle, id) : null;
        try
        {
            if (id == 0 && msg == WmNcCreate && t_creating is { } creating)
            {
                t_creating = null;
                creating.Attach(handle, subclass: false, ownsHandle: true);
            }

            var entry = Lookup(handle, id);
            if (entry != null && !entry.Window.TryGetTarget(out window))
            {
                // An owned window may receive other messages between collection and finalization.
                // Keep its registration until the owner-thread cleanup can destroy it.
                bool cleanup = msg == Win32.CleanupMessage && (nuint)wParam == entry.Id;
                if (!entry.OwnsHandle || cleanup || msg == WmNcDestroy) Remove(handle, entry);
                if (entry.OwnsHandle && cleanup)
                {
                    Win32.DestroyWindow(handle);
                    return IntPtr.Zero;
                }
            }
            if (window == null || (msg != 0 && msg == Win32.CleanupMessage))
                return id == 0 ? Win32.DefWindowProcW(handle, msg, wParam, lParam)
                    : Win32.DefSubclassProc(handle, msg, wParam, lParam);

            var message = Message.Create(handle, msg, wParam, lParam);
            window.WndProc(ref message);
            return message.Result;
        }
        catch (Exception ex)
        {
            ReportException(window, ex);
            return IntPtr.Zero;
        }
        finally
        {
            if (destroying != null) DetachDestroyed(handle, destroying);
        }
    }
}
