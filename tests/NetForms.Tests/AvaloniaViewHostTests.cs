using Size = System.Drawing.Size;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using NetForms.Platform.Avalonia;
using Xunit;
using Forms = System.Windows.Forms;

namespace NetForms.Tests;

public sealed class AvaloniaViewHostTests
{
    // One dispatcher/thread for this isolated headless host; no native window or browser is launched.
    [Fact]
    public async Task EmbeddedViewsResizeAndKeepModelessFormsBehindTheModalBarrier()
    {
        AppBuilder.Configure<Avalonia.Application>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
        foreach (var form in Forms.Application.OpenForms.ToArray()) form.Dispose();
        using var platform = new AvaloniaViewPlatform();
        Forms.Application.UsePlatform(platform);
        try
        {
            using var main = new Form();
            using var session = Forms.Application.Start(main);
            var view = (Avalonia.Controls.Grid)platform.View;
            view.Measure(new Avalonia.Size(360, 540));
            view.Arrange(new Rect(0, 0, 360, 540));
            Assert.Equal(new Size(360, 540), main.ClientSize);
            Assert.Single(view.Children);
            main.Opacity = 0.75;
            Assert.Equal(0.75, view.Children[0].Opacity);
            main.AllowTransparency = false;
            Assert.Equal(1d, view.Children[0].Opacity);
            Assert.Throws<PlatformNotSupportedException>(() => platform.RunMessageLoop());
            Assert.Throws<PlatformNotSupportedException>(() => platform.GetClipboardText());
            await CheckDownload();

            using var dialog = new Form { ClientSize = new Size(240, 140), StartPosition = FormStartPosition.CenterParent };
            var completion = dialog.ShowDialogAsync(main);
            using var behind = new Form();
            behind.Show();
            Assert.Equal(4, view.Children.Count); // main, modeless, blocker, modal
            var mainSurface = ((Avalonia.Controls.Border)view.Children[0]).Child!;
            var behindSurface = ((Avalonia.Controls.Border)view.Children[1]).Child!;
            var modalSurface = ((Avalonia.Controls.Border)view.Children[3]).Child!;
            Assert.False(mainSurface.IsEnabled);
            Assert.False(behindSurface.IsEnabled);
            Assert.True(modalSurface.IsEnabled);
            Assert.True(dialog.PlatformWindow!.IsActive);
            behind.Activate();
            Assert.True(dialog.PlatformWindow.IsActive);
            platform.Back();
            Assert.Equal(DialogResult.Cancel, await completion);
            Assert.True(main.Enabled);
            Assert.True(mainSurface.IsEnabled);
            behind.Close();
            CheckPopupInput(main, view);
            view.Measure(new Avalonia.Size(640, 360));
            view.Arrange(new Rect(0, 0, 640, 360));
            Assert.Equal(new Size(640, 360), main.ClientSize);
            main.Close();
            Assert.True(session.Completion.IsCompletedSuccessfully);
            Assert.Empty(view.Children);
        }
        finally { Forms.Application.Platform = new TestPlatform(); }
    }

    private static async Task CheckDownload()
    {
        var saved = new List<(string Name, byte[] Content)>();
        using var platform = new AvaloniaViewPlatform { DownloadFile = (name, data) => saved.Add((name, data)) };
        var options = new NetForms.Platform.FileDialogOptions
        {
            FileName = @"C:\folder\имя",
            Filter = "Archive|*.tar.gz",
            SupportMultiDottedExtensions = true
        };
        using var file = await platform.SaveFileAsync(null, options);
        Assert.NotNull(file);
        Assert.Equal("имя.tar.gz", file.Name);
        await Assert.ThrowsAsync<NotSupportedException>(() => file.OpenReadAsync());
        var stream = await file.OpenWriteAsync();
        await stream.WriteAsync(new byte[] { 0, 0x80, 0xff });
        await stream.FlushAsync();
        Assert.Empty(saved);
        await stream.DisposeAsync();
        stream.Dispose();
        var result = Assert.Single(saved);
        Assert.Equal(file.Name, result.Name);
        Assert.Equal(new byte[] { 0, 0x80, 0xff }, result.Content);
        file.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => file.OpenWriteAsync());
    }

    private static void CheckAutomation(Form form, Avalonia.Controls.Grid view, Avalonia.Controls.Window window)
    {
        using var panel = new Panel { Name = "options", Left = 10, Top = 32, Width = 260, Height = 200 };
        var button = new Button { Name = "open", Text = "&Open", Left = 15, Top = 28, Width = 90 };
        var input = new TextBox { Name = "title", AccessibleName = "Title", Top = 60 };
        var check = new CheckBox { Name = "enabled", Top = 94, Text = "Enabled" };
        var bar = new TrackBar { Name = "bar", Top = 124, Minimum = -10, Maximum = 8 };
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        panel.Controls.AddRange(button, input, check, bar);
        form.Controls.Add(panel);
        window.UpdateLayout();

        var surface = ControlAutomationPeer.CreatePeerForElement(((Avalonia.Controls.Border)view.Children[0]).Child!);
        var group = Assert.Single(surface.GetChildren());
        Assert.Equal("options", group.GetAutomationId());
        AutomationPeer Find(string id) => group.GetChildren().Single(p => p.GetAutomationId() == id);
        var open = Find("open");
        Assert.Same(group, open.GetParent());
        Assert.Equal("Open", open.GetName());
        Assert.Equal(AutomationControlType.Button, open.GetAutomationControlType());
        Assert.Equal(25, open.GetBoundingRectangle().X);
        Assert.Equal(60, open.GetBoundingRectangle().Y);
        open.GetProvider<IInvokeProvider>()!.Invoke();
        Assert.Equal(1, clicks);
        var changes = new List<object?>();
        open.PropertyChanged += (_, e) => changes.Add(e.NewValue);
        button.AccessibleName = "Choose";
        Assert.Contains("Choose", changes);

        var textPeer = Find("title");
        textPeer.SetFocus();
        Assert.True(input.Focused);
        var text = textPeer.GetProvider<IValueProvider>()!;
        text.SetValue("Пример");
        Assert.Equal("Пример", input.Text);
        input.UseSystemPasswordChar = true;
        Assert.Empty(text.Value!);
        Assert.Null(textPeer.GetProvider<IValueProvider>());
        var toggle = Find("enabled").GetProvider<IToggleProvider>()!;
        toggle.Toggle();
        Assert.True(check.Checked);
        Assert.Equal(ToggleState.On, toggle.ToggleState);
        var range = Find("bar").GetProvider<IRangeValueProvider>()!;
        Assert.Equal(-10, range.Minimum);
        Assert.Equal(8, range.Maximum);
        range.SetValue(-2);
        Assert.Equal(-2, bar.Value);
        check.Visible = false;
        Assert.DoesNotContain(group.GetChildren(), p => p.GetAutomationId() == "enabled");
        form.Controls.Remove(panel);
        Assert.Empty(surface.GetChildren());
    }

    private static void CheckPopupInput(Form main, Avalonia.Controls.Grid view)
    {
        var host = new Avalonia.Controls.Window { Width = 360, Height = 540, Content = view };
        try
        {
            host.Show();
            CheckAutomation(main, view, host);
            var input = new TextBox { Left = 10, Top = 10, Width = 260 };
            main.Controls.Add(input);
            var combo = new ComboBox { Left = 10, Top = 50, Width = 260, DropDownStyle = ComboBoxStyle.DropDownList };
            combo.Items.AddRange("First", "Second", "Third");
            combo.SelectedIndex = 0;
            main.Controls.Add(combo);
            int commits = 0;
            combo.SelectionChangeCommitted += (_, _) => commits++;
            void Click(double x, double y)
            {
                var location = new Avalonia.Point(x, y);
                host.UpdateLayout();
                host.MouseMove(location);
                host.MouseDown(location, Avalonia.Input.MouseButton.Left);
                host.MouseUp(location, Avalonia.Input.MouseButton.Left);
                host.UpdateLayout();
            }

            Click(20, 20);
            Assert.True(input.Focused);
            Click(24, 58);
            Assert.True(combo.DroppedDown);
            Assert.False(combo.Capture);
            Click(30, combo.Bottom + combo.ItemHeight + 5);
            Assert.False(combo.DroppedDown);
            Assert.Equal(1, combo.SelectedIndex);
            Assert.Equal(1, commits);
            Click(24, 58);
            Assert.True(combo.DroppedDown);
            Click(20, 20);
            Assert.False(combo.DroppedDown);
            Assert.True(input.Focused);
            Assert.Equal(1, commits);
        }
        finally
        {
            host.Content = null;
            host.Close();
        }
    }
}
