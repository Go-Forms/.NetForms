using Xunit;

namespace NetForms.Tests;

public sealed class ExternalHostTests : IDisposable
{
    private readonly TestPlatform _platform = new() { SupportsNestedMessageLoops = false };
    public ExternalHostTests()
    {
        foreach (var form in Application.OpenForms.ToArray()) form.Dispose();
        Application.UsePlatform(_platform);
    }
    public void Dispose()
    {
        foreach (var form in Application.OpenForms.ToArray()) form.Dispose();
        Application.Platform = new TestPlatform();
    }
    [Fact]
    public async Task TaskDialogAsyncDoesNotStartANestedMessageLoopAndDetachesThePage()
    {
        using var owner = new Form();
        using var session = Application.Start(owner);
        _platform.OnMessageLoop = () => throw new InvalidOperationException("Nested loop");
        var page = new TaskDialogPage { Heading = "Save?", Buttons = { TaskDialogButton.Yes, TaskDialogButton.No } };
        int created = 0, destroyed = 0;
        page.Created += (_, _) => created++;
        page.Destroyed += (_, _) => destroyed++;
        var result = TaskDialog.ShowDialogAsync(page);
        Assert.False(result.IsCompleted);
        Assert.False(owner.Enabled);
        Assert.NotNull(page.BoundDialog);
        Assert.Equal(FormStartPosition.CenterScreen, Application.OpenForms.Cast<Form>().Last().StartPosition);
        page.Buttons[0].PerformClick();
        Assert.Same(page.Buttons[0], await result.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(owner.Enabled);
        Assert.Null(page.BoundDialog);
        var second = TaskDialog.ShowDialogAsync(owner, page);
        Assert.Equal(FormStartPosition.CenterParent, Application.OpenForms.Cast<Form>().Last().StartPosition);
        page.Buttons[1].PerformClick();
        Assert.Same(page.Buttons[1], await second.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(2, created);
        Assert.Equal(2, destroyed);
        Assert.Null(page.BoundDialog);
        Assert.Same(owner, Assert.Single(Application.OpenForms.Cast<Form>()));
    }

    [Fact]
    public void MainFormCloseCompletesAfterFormClosedAndRaisesExitOnce()
    {
        var events = new List<string>();
        EventHandler thread = (_, _) => events.Add("thread");
        EventHandler exit = (_, _) => events.Add("exit");
        Application.ThreadExit += thread;
        Application.ApplicationExit += exit;
        try
        {
            using var main = new Form();
            main.FormClosed += (_, _) => events.Add("closed");
            using var session = Application.Start(main);
            Assert.True(Application.MessageLoop);
            Assert.False(session.Completion.IsCompleted);
            main.Close();
            Assert.True(session.Completion.IsCompletedSuccessfully);
            Assert.False(Application.MessageLoop);
            session.Dispose();
            Assert.Equal(new[] { "closed", "thread", "exit" }, events);
        }
        finally { Application.ThreadExit -= thread; Application.ApplicationExit -= exit; }
    }
    [Fact]
    public void CancelledMainCloseKeepsSessionAlive()
    {
        using var main = new Form();
        bool cancel = true;
        main.FormClosing += (_, e) => e.Cancel = cancel;
        using var session = Application.Start(main);
        Application.Exit();
        Assert.False(session.Completion.IsCompleted);
        Assert.True(main.Visible);
        cancel = false;
        main.Close();
        Assert.True(session.Completion.IsCompletedSuccessfully);
    }
    [Fact]
    public async Task AsyncModalBlocksOwnerUntilAnAcceptedCloseAndCanBeReused()
    {
        using var main = new Form();
        using var session = Application.Start(main);
        using var dialog = new Form();
        bool cancel = true;
        dialog.FormClosing += (_, e) => e.Cancel = cancel;
        var result = dialog.ShowDialogAsync(main);
        Assert.False(main.Enabled);
        Assert.True(dialog.Modal);
        dialog.DialogResult = DialogResult.OK;
        Assert.False(result.IsCompleted);
        Assert.False(main.Enabled);
        cancel = false;
        dialog.Close();
        Assert.Equal(DialogResult.OK, await result);
        Assert.True(main.Enabled);
        Assert.False(dialog.IsDisposed);
        Assert.False(session.Completion.IsCompleted);
        var second = dialog.ShowDialogAsync(main);
        dialog.Close();
        Assert.Equal(DialogResult.Cancel, await second);
    }
    [Fact]
    public async Task HostDestructionCompletesNestedDialogs()
    {
        using var main = new Form();
        using var session = Application.Start(main);
        using var first = new Form();
        using var second = new Form();
        var a = first.ShowDialogAsync(main);
        var b = second.ShowDialogAsync(first);
        session.Dispose();
        Assert.True(main.IsDisposed);
        Assert.True(first.IsDisposed);
        Assert.True(second.IsDisposed);
        Assert.Equal(DialogResult.Cancel, await a);
        Assert.Equal(DialogResult.Cancel, await b);
        Assert.True(session.Completion.IsCompletedSuccessfully);
        Assert.Empty(Application.OpenForms);
    }
    [Fact]
    public void CloseDuringLoadDoesNotShowADeadWindow()
    {
        using var main = new Form();
        main.Load += (_, _) => main.Close();
        using var session = Application.Start(main);
        Assert.True(session.Completion.IsCompletedSuccessfully);
        Assert.False(_platform.Windows.Single().IsVisible);
    }
    [Fact]
    public void SyncOperationsFailBeforeShowingFormsOrEnteringDragState()
    {
        using var main = new Form();
        Assert.Throws<PlatformNotSupportedException>(() => Application.Run(main));
        Assert.Throws<PlatformNotSupportedException>(() => main.ShowDialog());
        Assert.Throws<PlatformNotSupportedException>(() => main.DoDragDrop("data", DragDropEffects.Copy));
        Assert.Empty(_platform.Windows);
        Assert.False(DragDropManager.IsDragging);
        Assert.False(main.Modal);
    }
    [Fact]
    public void ActiveSessionPreventsPlatformReplacement()
    {
        using var main = new Form();
        using var session = Application.Start(main);
        Assert.Throws<InvalidOperationException>(() => Application.UsePlatform(new TestPlatform()));
    }
    [Fact]
    public async Task DisposingDialogRestoresAnAlreadyDisabledOwnerToDisabled()
    {
        using var main = new Form { Enabled = false };
        using var session = Application.Start(main);
        var dialog = new Form();
        var task = dialog.ShowDialogAsync(main);
        dialog.Dispose();
        Assert.Equal(DialogResult.Cancel, await task);
        Assert.False(main.Enabled);
    }

    [Fact]
    public async Task ClosingModelessOwnerCancelsItsAsyncDialog()
    {
        using var main = new Form();
        using var session = Application.Start(main);
        using var owner = new Form();
        owner.Show();
        using var dialog = new Form();
        var result = dialog.ShowDialogAsync(owner);
        owner.Close();
        Assert.Equal(DialogResult.Cancel, await result);
        Assert.True(dialog.IsDisposed);
        Assert.False(session.Completion.IsCompleted);
    }
}
