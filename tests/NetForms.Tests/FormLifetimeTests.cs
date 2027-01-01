using System.ComponentModel;
using Xunit;

namespace NetForms.Tests;

public sealed class FormLifetimeTests
{
    [Fact]
    public void MdiChildJoinsOpenFormsWhenShownAndLeavesEvenWhenDisposedDirectly()
    {
        TestPlatform.Install();
        using var parent = new Form { IsMdiContainer = true };
        using var child = new Form { MdiParent = parent };
        var events = new List<string>();
        child.Load += (_, _) => { Assert.Contains(child, Application.OpenForms); events.Add("load"); };
        child.Shown += (_, _) => events.Add("shown");
        Assert.DoesNotContain(child, Application.OpenForms);
        child.Show();
        Assert.DoesNotContain(child, Application.OpenForms);
        parent.Show();
        Assert.Contains(child, Application.OpenForms);
        child.Hide();
        Assert.DoesNotContain(child, Application.OpenForms);
        child.Show();
        Assert.Equal(new[] { "load", "shown" }, events);
        Assert.Contains(child, Application.OpenForms);
        child.Dispose();
        Assert.DoesNotContain(child, Application.OpenForms);
        Assert.Empty(parent.MdiChildren);
        Assert.Null(parent.ActiveMdiChild);
    }

    [Fact]
    public void ClosingAnUnshownFormSkipsClosingAndClosedAndCannotBeCancelled()
    {
        TestPlatform.Install();
        using var form = new Form();
        int calls = 0;
        form.FormClosing += (_, e) => { calls++; e.Cancel = true; };
        form.FormClosed += (_, _) => calls++;
        form.Close();
        Assert.Equal(0, calls);
        Assert.True(form.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => form.Show());
    }

    [Fact]
    public void OwnershipCannotCycleAndDisposalReleasesEveryOwnedForm()
    {
        TestPlatform.Install();
        using var owner = new Form();
        using var first = new Form { Owner = owner };
        using var second = new Form { Owner = owner };
        using var nested = new Form { Owner = first };
        Assert.Throws<ArgumentException>(() => owner.Owner = nested);
        owner.Show();
        first.Show();
        nested.Show();
        owner.Dispose();
        Assert.Empty(owner.OwnedForms);
        foreach (var form in new[] { first, second, nested })
        {
            Assert.True(form.IsDisposed);
            Assert.Null(form.Owner);
            Assert.DoesNotContain(form, Application.OpenForms);
        }
    }

    [Fact]
    public async Task ShowAsyncIsModelessAndSurvivesHideAndCancelledClose()
    {
        TestPlatform.Install();
        using var owner = new Form();
        owner.Show();
        using var form = new Form();
        var completion = form.ShowAsync(owner);
        Assert.Same(owner, form.Owner);
        Assert.True(owner.Enabled);
        Assert.False(form.Modal);
        form.Hide();
        Assert.False(completion.IsCompleted);
        form.Show();
        FormClosingEventHandler cancel = (_, e) => e.Cancel = true;
        form.FormClosing += cancel;
        form.Close();
        Assert.False(completion.IsCompleted);
        form.FormClosing -= cancel;
        form.Close();
        await completion.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Empty(owner.OwnedForms);
        using var other = new Form();
        var disposed = other.ShowAsync();
        other.Dispose();
        await disposed.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void DesktopBoundsRoundTripAndInvalidResultsAreRejected()
    {
        TestPlatform.Install();
        using var form = new Form();
        form.DesktopBounds = new Rectangle(5, 6, 320, 240);
        Assert.Equal(form.Bounds, form.DesktopBounds);
        Assert.Equal(new Point(5, 6), form.DesktopLocation);
        Assert.Throws<InvalidEnumArgumentException>(() => form.DialogResult = (DialogResult)8);
        Assert.Equal(DialogResult.None, form.DialogResult);
    }
}
