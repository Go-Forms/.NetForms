using System.Runtime.InteropServices;
using Xunit;

namespace NetForms.Tests;

public class NativeWindowTests
{
    private const int Probe = 0x8061;

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr SendMessageW(IntPtr hwnd, int message, IntPtr wp, IntPtr lp);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    private sealed class Window(string name, List<string> log) : NativeWindow
    {
        protected override void OnHandleChange() => log.Add(name + (Handle == 0 ? "-" : "+"));
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Probe) log.Add(name);
            if (m.Msg == Probe + 1) throw new InvalidOperationException("test");
            if (m.Msg == 1) log.Add(name + " create");
            base.WndProc(ref m);
            if (m.Msg == Probe) m.Result += 1;
        }
        protected override void WmDpiChangedBeforeParent(ref Message m)
        {
            log.Add(name + " before");
            base.WmDpiChangedBeforeParent(ref m);
        }
        protected override void WmDpiChangedAfterParent(ref Message m)
        {
            log.Add(name + " after");
            base.WmDpiChangedAfterParent(ref m);
        }
        protected override void OnThreadException(Exception e) => log.Add(name + " " + e.Message);
    }

    [Fact]
    public void SubclassesForwardToExistingProceduresAndDetachWhenTheWindowIsDestroyed()
    {
        Assert.Null(NativeWindow.FromHandle(IntPtr.Zero));
        var log = new List<string>();
        var first = new Window("a", log);
        var second = new Window("b", log);
        var cp = new CreateParams { Caption = "Test", Parent = (IntPtr)(-3) };
        if (!OperatingSystem.IsWindows())
        {
            Assert.Throws<PlatformNotSupportedException>(() => first.CreateHandle(cp));
            return;
        }

        try
        {
            first.CreateHandle(cp);
            var handle = first.Handle;
            Assert.True(IsWindow(handle));
            Assert.False(IsWindowVisible(handle));
            Assert.Same(first, NativeWindow.FromHandle(handle));
            Assert.Throws<InvalidOperationException>(() => first.AssignHandle(handle));
            Assert.Throws<InvalidOperationException>(() => first.CreateHandle(cp));
            second.AssignHandle(handle);
            Assert.Same(second, NativeWindow.FromHandle(handle));
            Assert.Equal(2, (long)SendMessageW(handle, Probe, 1, 2));
            SendMessageW(handle, 0x2e2, 0, 0);
            SendMessageW(handle, 0x2e3, 0, 0);
            SendMessageW(handle, Probe + 1, 0, 0);
            second.ReleaseHandle();
            Assert.Same(first, NativeWindow.FromHandle(handle));
            Assert.Equal(1, (long)SendMessageW(handle, Probe, 1, 2));
            second.AssignHandle(handle);
            first.DestroyHandle();
            Assert.False(IsWindow(handle));
            Assert.Null(NativeWindow.FromHandle(handle));
            Assert.Equal(0, second.Handle);
            Assert.Equal(new[]
            {
                "a+", "a create", "b+", "b", "a", "b before", "a before", "b after", "a after",
                "b test", "b-", "a", "b+", "a-", "b-"
            }, log);
        }
        finally
        {
            second.ReleaseHandle();
            first.DestroyHandle();
        }
    }

    private sealed class ConsumingWindow : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            if (m.Msg != 0x0082) base.WndProc(ref m);
        }
    }

    [Fact]
    public void DestroyAlsoReleasesObserversWhenAnOuterSubclassConsumesTheMessage()
    {
        if (!OperatingSystem.IsWindows()) return;
        var log = new List<string>();
        var owner = new Window("owner", log);
        var observer = new Window("observer", log);
        var outer = new ConsumingWindow();
        owner.CreateHandle(new CreateParams { Parent = (IntPtr)(-3) });
        var handle = owner.Handle;
        try
        {
            observer.AssignHandle(handle);
            outer.AssignHandle(handle);
            outer.DestroyHandle();
            Assert.False(IsWindow(handle));
            Assert.Null(NativeWindow.FromHandle(handle));
            Assert.Equal(IntPtr.Zero, observer.Handle);
            Assert.Equal(IntPtr.Zero, owner.Handle);
            Assert.Equal(new[] { "owner+", "owner create", "observer+", "owner-", "observer-" }, log);
        }
        finally
        {
            if (IsWindow(handle)) owner.DestroyHandle();
        }
    }

    private sealed class Receiver : Control
    {
        public Receiver() => SetStyle(ControlStyles.EnableNotifyMessage, true);
        public int Notifications { get; private set; }
        public void Recreate() => RecreateHandle();
        public static bool Reflect(IntPtr hwnd, ref Message message) => ReflectMessage(hwnd, ref message);

        protected override void OnNotifyMessage(Message m)
        {
            if (m.Msg == Probe) Notifications++;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg is Probe or (Probe + 0x2000)) m.Result = 42;
            else base.WndProc(ref m);
        }
    }

    private sealed class Target(IWindowTarget inner) : IWindowTarget
    {
        public List<IntPtr> Handles { get; } = new();
        public int Count { get; private set; }
        public void OnHandleChange(IntPtr handle) => Handles.Add(handle);
        public void OnMessage(ref Message m)
        {
            if (m.Msg == Probe) Count++;
            inner.OnMessage(ref m);
        }
    }

    [Fact]
    public void ARequestedControlHandleReceivesMessagesWithoutAddingAVisibleWidget()
    {
        TestPlatform.Install();
        using var receiver = new Receiver();
        Assert.False(receiver.IsHandleCreated);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(IntPtr.Zero, receiver.Handle);
            return;
        }
        var target = new Target(receiver.WindowTarget);
        receiver.WindowTarget = target;
        var events = new List<string>();
        receiver.HandleCreated += (_, _) => events.Add("+" + receiver.RecreatingHandle);
        receiver.HandleDestroyed += (_, _) => events.Add("-" + receiver.RecreatingHandle);
        var h = receiver.Handle;
        Assert.True(IsWindow(h));
        Assert.False(IsWindowVisible(h));
        Assert.Same(receiver, Control.FromChildHandle(h));
        Assert.Same(receiver, Control.FromHandle(h));
        Assert.Equal(42, (long)SendMessageW(h, Probe, 0, 0));
        Assert.Equal(1, target.Count);
        Assert.Equal(1, receiver.Notifications);
        var reflected = Message.Create(h, Probe, 0, 0);
        Assert.True(Receiver.Reflect(h, ref reflected));
        Assert.Equal(42, (long)reflected.Result);

        receiver.Recreate();
        var replacement = receiver.Handle;
        Assert.False(IsWindow(h));
        Assert.Null(Control.FromHandle(h));
        Assert.True(IsWindow(replacement));
        Assert.Equal(42, (long)SendMessageW(replacement, Probe, 0, 0));
        receiver.Dispose();
        Assert.False(IsWindow(replacement));
        Assert.Null(NativeWindow.FromHandle(replacement));
        Assert.Equal(new IntPtr[] { h, 0, replacement, 0 }, target.Handles);
        Assert.Equal(new[] { "+False", "-True", "+True", "-False" }, events);
    }
}
