using Xunit;

namespace NetForms.Tests;

public sealed class ControlCreationTests
{
    private static bool RequiredOnWorker(Control c)
    {
        bool required = false;
        var worker = new Thread(() => required = c.InvokeRequired);
        worker.Start();
        worker.Join();
        return required;
    }

    [Fact]
    public void CreationFollowsVisibilityAndThreadOwnershipRatherThanApplicationStart()
    {
        TestPlatform.Install();
        using var panel = new Panel();
        using var visible = new Button();
        using var hidden = new Label { Visible = false };
        var order = new List<string>();
        panel.Controls.AddRange([visible, hidden]);
        panel.HandleCreated += (_, _) => order.Add("panel");
        visible.HandleCreated += (_, _) => order.Add("button");
        hidden.HandleCreated += (_, _) => order.Add("label");
        hidden.VisibleChanged += (_, _) => order.Add("visible");
        Assert.False(RequiredOnWorker(panel));
        Assert.False(RequiredOnWorker(hidden));
        panel.CreateControl();
        panel.CreateControl();
        Assert.Equal(new[] { "panel", "button" }, order);
        Assert.True(visible.Created);
        Assert.False(visible.CanFocus);
        Assert.False(hidden.IsHandleCreated);
        Assert.False(hidden.InvokeRequired);
        Assert.True(RequiredOnWorker(hidden));
        Assert.Equal(42, hidden.Invoke(() => 42));
        hidden.Visible = true;
        Assert.Equal(new[] { "panel", "button", "label", "visible" }, order);
        using var extra = new Button();
        panel.Controls.Add(extra);
        Assert.True(extra.Created);
        panel.Controls.Remove(extra);
        Assert.True(extra.IsHandleCreated);
        extra.Dispose();
        Assert.False(extra.Created);
        Assert.False(extra.IsHandleCreated);
        Assert.False(RequiredOnWorker(extra));
    }

    [Fact]
    public void RequestingTheWindowHandleDoesNotShowRegisterOrLoadTheForm()
    {
        TestPlatform.Install();
        using var form = new Form();
        using var child = new Button();
        form.Controls.Add(child);
        int loads = 0;
        form.Load += (_, _) => loads++;
        form.CreateControl();
        Assert.False(form.IsHandleCreated);
        form.CreateWindowIfNeeded();
        Assert.True(form.IsHandleCreated);
        Assert.False(form.Created);
        Assert.False(child.IsHandleCreated);
        Assert.True(RequiredOnWorker(child));
        Assert.DoesNotContain(form, Application.OpenForms);
        Assert.Equal(0, loads);
        form.Show();
        Assert.True(form.Created);
        Assert.True(child.CanFocus);
        Assert.Equal(1, loads);
        Assert.Contains(form, Application.OpenForms);
        form.Close();
        Assert.False(form.IsHandleCreated);
        Assert.False(child.IsHandleCreated);
    }

    [Fact]
    public void EndInvokeOnTheUiThreadDrainsInOrderAndPropagatesTheOriginalException()
    {
        var platform = TestPlatform.Install();
        using var c = new Control();
        Assert.Throws<InvalidOperationException>(() => c.Invoke(() => 1));
        Assert.Throws<InvalidOperationException>(() => c.BeginInvoke(() => 1));
        c.CreateControl();
        Assert.Throws<ArgumentNullException>(() => c.EndInvoke(null!));
        Assert.Throws<ArgumentException>(() => c.EndInvoke(Task.CompletedTask));
        Assert.Throws<ApplicationException>(() => c.Invoke<int>(() => throw new ApplicationException()));
        var pending = new Queue<Action>();
        var order = new List<int>();
        platform.OnPost = pending.Enqueue;
        try
        {
            EventHandler handler = (sender, e) =>
            {
                Assert.Same(c, sender);
                Assert.Same(EventArgs.Empty, e);
                order.Add(1);
            };
            var first = c.BeginInvoke(handler);
            var second = c.BeginInvoke(new Func<int>(() => { order.Add(2); return 42; }));
            Assert.False(second.IsCompleted);
            Assert.Null(second.AsyncState);
            Assert.Equal(42, c.EndInvoke(second));
            Assert.True(first.IsCompleted);
            Assert.Null(c.EndInvoke(first));
            Assert.Equal(42, c.EndInvoke(second));
            var error = c.BeginInvoke(new Action(() => throw new ApplicationException()));
            Assert.Throws<ApplicationException>(() => c.EndInvoke(error));
            var late = c.BeginInvoke(() => order.Add(3));
            c.Dispose();
            Assert.Throws<ObjectDisposedException>(() => c.EndInvoke(late));
            while (pending.TryDequeue(out var callback)) callback();
            Assert.Equal(new[] { 1, 2 }, order);
        }
        finally { platform.OnPost = null; }
    }

    [Fact]
    public async Task InvokeAsyncDistinguishesUncreatedControlsAndEarlyAndLateCancellation()
    {
        var platform = TestPlatform.Install();
        using var c = new Control();
        int calls = 0;
        var canceled = new CancellationToken(true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.InvokeAsync(() => ++calls, canceled));
        c.CreateControl();
        Assert.Equal(0, await c.InvokeAsync(() => ++calls, canceled));
        Assert.Equal(0, await c.InvokeAsync(_ => ValueTask.FromResult(++calls), canceled));
        var pending = new Queue<Action>();
        platform.OnPost = pending.Enqueue;
        try
        {
            using var source = new CancellationTokenSource();
            var late = c.InvokeAsync(() => ++calls, source.Token);
            source.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => late);
            var completed = c.InvokeAsync(_ => ValueTask.FromResult(++calls));
            var failure = c.InvokeAsync<int>(() => throw new ApplicationException());
            Assert.Equal(0, calls);
            while (pending.TryDequeue(out var callback)) callback();
            Assert.Equal(1, await completed);
            await Assert.ThrowsAsync<ApplicationException>(() => failure);
            Assert.Equal(1, calls);
        }
        finally { platform.OnPost = null; }
    }
}
