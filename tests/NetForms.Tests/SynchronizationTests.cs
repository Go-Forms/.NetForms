using System.Collections.Concurrent;
using System.ComponentModel;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public sealed class SynchronizationTests : IDisposable
{
    private readonly IPlatform _original = Application.Platform;
    private readonly TestPlatform _host = new();
    private readonly ConcurrentQueue<Action> _pending = new();

    public SynchronizationTests()
    {
        Application.Platform = _host;
        _host.OnPost = _pending.Enqueue;
    }

    public void Dispose()
    {
        _host.OnPost = null;
        Application.Platform = _original;
    }

    [Fact]
    public void MixedInvocationsRunInPostingOrderAndWithTheirOwnExecutionContext()
    {
        using var c = new Control();
        c.CreateControl();
        var events = new List<string>();
        var context = new AsyncLocal<string>();
        void Step(string tag) => events.Add(tag + " " + context.Value);
        context.Value = "A";
        var first = c.BeginInvoke(() => Step("first"));
        context.Value = "B";
        var asyncCall = c.InvokeAsync(() => Step("async"));
        context.Value = "C";
        var second = c.BeginInvoke(() => Step("second"));
        context.Value = "D";
        c.Invoke(() => Step("now"));
        Assert.Equal(new[] { "first A", "async B", "second C", "now D" }, events);
        Assert.True(first.IsCompleted && second.IsCompleted && asyncCall.IsCompletedSuccessfully);
        events.Clear();
        var outer = c.BeginInvoke(() =>
        {
            Step("outer");
            c.BeginInvoke(() => Step("inner"));
            c.Invoke(() => Step("synchronous"));
            Step("finished");
        });
        context.Value = "E";
        c.BeginInvoke(() => Step("other"));
        c.EndInvoke(outer);
        while (_pending.TryDequeue(out var callback)) callback();
        Assert.Equal(new[] { "outer D", "other E", "inner D", "synchronous D", "finished D" }, events);
        Assert.Equal("E", context.Value);
    }

    [Fact]
    public async Task DisposalRejectsPendingTasksWithoutNeedingAnotherMessage()
    {
        using var c = new Control();
        c.CreateControl();
        int calls = 0;
        var first = c.InvokeAsync(() => ++calls);
        using var source = new CancellationTokenSource();
        var canceled = c.InvokeAsync(_ => ValueTask.FromResult(++calls), source.Token);
        var last = c.InvokeAsync(_ => ValueTask.FromResult(++calls));
        source.Cancel();
        c.Dispose();
        Assert.True(first.IsFaulted && canceled.IsCanceled && last.IsFaulted);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => first);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => last);
        while (_pending.TryDequeue(out var callback)) callback();
        Assert.Equal(0, calls);
    }

    private sealed class CustomContext : SynchronizationContext { }

    [Fact]
    public void AutoInstallPreservesCustomContextsAndRestoresTheOriginalOnUninstall()
    {
        InThread(() =>
        {
            var original = new SynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(original);
            using var c = new Control();
            using var context = Assert.IsType<WindowsFormsSynchronizationContext>(SynchronizationContext.Current);
            WindowsFormsSynchronizationContext.Uninstall();
            Assert.Same(original, SynchronizationContext.Current);
            Assert.False(WindowsFormsSynchronizationContext.AutoInstall);
            using var other = new Button();
            Assert.Same(original, SynchronizationContext.Current);
            WindowsFormsSynchronizationContext.AutoInstall = true;
            var custom = new CustomContext();
            SynchronizationContext.SetSynchronizationContext(custom);
            using var third = new Control();
            Assert.Same(custom, SynchronizationContext.Current);
        });
    }

    [Fact]
    public void SendDrainsEarlierPostsRethrowsTheOriginalExceptionAndStopsAfterDispose()
    {
        InThread(() =>
        {
            using var context = new WindowsFormsSynchronizationContext();
            var copy = context.CreateCopy();
            int number = 0;
            context.Post(_ => number = 1, null);
            copy.Send(_ => number *= 2, null);
            Assert.Equal(2, number);
            Assert.Throws<ApplicationException>(() => context.Send(_ => throw new ApplicationException(), null));
            context.Dispose();
            context.Send(_ => number++, null);
            context.Post(_ => number++, null);
            while (_pending.TryDequeue(out var callback)) callback();
            Assert.Equal(2, number);
            Assert.Throws<InvalidOperationException>(() => copy.Post(_ => number++, null));
        });
    }

    [Fact]
    public void SendingToAnExitedUiThreadDoesNotWaitForever()
    {
        WindowsFormsSynchronizationContext? context = null;
        InThread(() => context = new WindowsFormsSynchronizationContext());
        using (context!)
            Assert.Throws<InvalidAsynchronousStateException>(() => context!.Send(_ => { }, null));
    }

    private static void InThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        }) { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(5)));
        Assert.Null(error);
    }
}
