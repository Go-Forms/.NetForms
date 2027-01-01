using System.ComponentModel;
using NetForms.Platform.Avalonia;
using Xunit;

namespace NetForms.Tests;

public sealed class ApplicationLifetimeTests : IDisposable
{
    private readonly TestPlatform _host = new();

    public ApplicationLifetimeTests()
    {
        foreach (var form in Application.OpenForms.ToArray()) form.Dispose();
        Application.UsePlatform(_host);
    }

    public void Dispose()
    {
        foreach (var form in Application.OpenForms.ToArray()) form.Dispose();
        Application.Platform = new TestPlatform();
    }

    [Fact]
    public void ExitIsCancellableBeforeAnyFormClosesAndNotifiesInReverseOrder()
    {
        using var a = new Form { Name = "A" };
        using var b = new Form { Name = "B" };
        using var c = new Form { Name = "C" };
        var events = new List<string>();
        bool cancel = true;
        foreach (var form in new[] { a, b, c })
        {
            form.FormClosing += (_, e) =>
            {
                events.Add(form.Name + " closing");
                Assert.Equal(CloseReason.ApplicationExitCall, e.CloseReason);
                Assert.False(e.Cancel);
                if (form == b) e.Cancel = cancel;
            };
            form.FormClosed += (_, e) =>
            {
                events.Add($"{form.Name} closed {Application.OpenForms.Count}");
                Assert.Equal(CloseReason.ApplicationExitCall, e.CloseReason);
                Assert.DoesNotContain(form, Application.OpenForms);
            };
#pragma warning disable WFDEV004
            form.Closing += (_, _) => events.Add("obsolete Closing");
            form.Closed += (_, _) => events.Add("obsolete Closed");
#pragma warning restore WFDEV004
            form.Show();
        }
        var result = new CancelEventArgs();
        Application.Exit(result);
        Assert.True(result.Cancel);
        Assert.Equal(new[] { "C closing", "B closing" }, events);
        Assert.Equal(3, Application.OpenForms.Count);
        Assert.All(Application.OpenForms, f => Assert.True(f.Visible));
        events.Clear();
        cancel = false;
        Application.Exit(result);
        Assert.False(result.Cancel);
        Assert.Equal(new[] { "C closing", "B closing", "A closing", "C closed 2", "B closed 1", "A closed 0" }, events);
        Assert.Empty(Application.OpenForms);
        Assert.True(a.IsDisposed && b.IsDisposed && c.IsDisposed);
    }

    [Fact]
    public void ExitDuringLoadDoesNotEnterAnEmptyLoop()
    {
        using var main = new Form();
        bool visited = false;
        main.Load += (_, _) =>
        {
            visited = true;
            Assert.True(Application.MessageLoop && Application.AllowQuit);
            Assert.Throws<InvalidOperationException>(Application.Run);
            Application.Exit();
        };
        _host.OnMessageLoop = () => Assert.Fail("Load already requested shutdown.");
        Assert.False(Application.AllowQuit);
        Application.Run(main);
        Assert.True(visited);
        Assert.False(Application.MessageLoop || Application.AllowQuit);
        Assert.True(main.IsDisposed);
    }

    [Fact]
    public void CancellationKeepsTheMessageLoopAndOtherWindowsAlive()
    {
        using var main = new Form();
        using var tool = new Form();
        bool cancel = true;
        main.FormClosing += (_, e) => e.Cancel = cancel;
        _host.OnMessageLoop = () =>
        {
            tool.Show(main);
            Application.Exit();
            Assert.True(main.Visible && tool.Visible && Application.AllowQuit);
            cancel = false;
            Application.Exit();
        };
        Application.Run(main);
        Assert.True(main.IsDisposed && tool.IsDisposed);
    }

    [Fact]
    public void IdleRunsAfterPendingInputAndStaleCallbacksDoNotLeakAcrossSessions()
    {
        var queue = new Queue<Action>();
        _host.OnPost = queue.Enqueue;
        int calls = 0;
        EventHandler idle = (_, _) => ++calls;
        Application.Idle += idle;
        try
        {
            using var main = new Form();
            using (var session = Application.Start(main))
            {
                Assert.Single(queue);
                _host.Windows.Last().Click(new Point(10, 10));
                Assert.Single(queue);
                queue.Dequeue()();
                Assert.Empty(queue);
                Assert.Equal(1, calls);
                _host.Windows.Last().Click(new Point(5, 6));
                Assert.Single(queue);
            }
            using var next = new Form();
            using var second = Application.Start(next);
            queue.Dequeue()();
            Assert.Equal(1, calls);
            queue.Dequeue()();
            Assert.Equal(2, calls);
            Assert.Empty(queue);
        }
        finally { Application.Idle -= idle; }
    }

    [Fact]
    public void RestartPreservesArgumentsAndHonorsCancellationWithoutStartingAnotherProcess()
    {
        using var main = new Form();
        main.Show();
        Assert.Throws<PlatformNotSupportedException>(Application.Restart);
        Assert.True(main.Visible);
        bool cancel = true;
        main.FormClosing += (_, e) => e.Cancel = cancel;
        int calls = 0;
        _host.RestartHandler = () => { Assert.True(main.IsDisposed); ++calls; };
        Application.Restart();
        Assert.True(main.Visible);
        Assert.Equal(0, calls);
        cancel = false;
        Application.Restart();
        Assert.Equal(1, calls);
        string[] args = ["App folder/Example.dll", "--open", "Имя файла.txt", "", "a\"b", "trailing\\"];
        var hosted = AvaloniaPlatform.RestartInfo("dotnet", args, "App folder");
        Assert.Equal(args, hosted.ArgumentList);
        Assert.Equal("App folder", hosted.WorkingDirectory);
        Assert.False(hosted.UseShellExecute);
        var appHost = AvaloniaPlatform.RestartInfo("Example.exe", args, "App folder");
        Assert.Equal(args.Skip(1), appHost.ArgumentList);
    }
}
