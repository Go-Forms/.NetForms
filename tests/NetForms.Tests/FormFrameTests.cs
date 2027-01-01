using NetForms.Platform;
using NetForms.Platform.Avalonia;
using SkiaSharp;
using Xunit;

namespace NetForms.Tests;

public sealed class FormFrameTests
{
    [Fact]
    public void ColorKeyEnablesTransparencyAndDisablingItClearsOpacityAndKey()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { TransparencyKey = Color.Gold, BackColor = Color.Gold };
        Assert.True(form.AllowTransparency);
        form.Controls.Add(new Panel { BackColor = Color.Navy, Bounds = new Rectangle(24, 27, 40, 30) });
        form.Show();
        var window = platform.Windows.Last();
        Assert.Equal(Color.Gold, window.Appearance.TransparencyKey);
        using var image = window.Paint();
        FormSurface.ApplyColorKey(image.Skia, new SKRectI(0, 0, image.Width, image.Height), window.Appearance.TransparencyKey);
        Assert.Equal(0, image.GetPixel(12, 12).A);
        Assert.Equal(Color.Navy.ToArgb(), image.GetPixel(37, 39).ToArgb());
        form.TransparencyKey = Color.Empty;
        Assert.True(form.AllowTransparency);
        Assert.True(window.Appearance.TransparencyKey.IsEmpty);
        form.Opacity = .5;
        form.TransparencyKey = Color.Coral;
        Assert.Equal(Color.Coral, window.Appearance.TransparencyKey);
        form.AllowTransparency = false;
        Assert.True(window.Appearance.TransparencyKey.IsEmpty);
        Assert.True(form.TransparencyKey.IsEmpty);
        Assert.Equal(1d, window.Opacity);
        Assert.False(form.AllowTransparency);
        form.IsMdiContainer = true;
        form.TransparencyKey = Color.Green;
        Assert.False(form.AllowTransparency);
        Assert.True(window.Appearance.TransparencyKey.IsEmpty);
    }

    [Theory]
    [InlineData(SKColorType.Bgra8888)]
    [InlineData(SKColorType.Rgba8888)]
    public void ColorKeyOnlyChangesTheDirtyDevicePixels(SKColorType format)
    {
        using var pixels = new SKBitmap(new SKImageInfo(10, 4, format, SKAlphaType.Premul), 56);
        pixels.Erase(new SKColor(5, 6, 9));
        pixels.SetPixel(4, 1, new SKColor(5, 6, 10));
        FormSurface.ApplyColorKey(pixels, new SKRectI(2, 1, 8, 3), Color.FromArgb(5, 6, 9));
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 10; x++)
            {
                bool hole = x is >= 2 and < 8 && y is 1 or 2 && !(x == 4 && y == 1);
                Assert.Equal(hole ? 0 : 255, pixels.GetPixel(x, y).Alpha);
            }
    }

    [Fact]
    public void CaptionHelpHonorsCancellationAndRoutesTheNextClickAsAHelpRequest()
    {
        var platform = TestPlatform.Install();
        using var form = new Form
        {
            HelpButton = true, MinimizeBox = false, MaximizeBox = false,
            StartPosition = FormStartPosition.Manual, Location = new Point(32, 60)
        };
        var button = new Button { Location = new Point(10, 10) };
        form.Controls.Add(button);
        form.Show();
        var window = platform.Windows.Last();
        Assert.True(window.Appearance.HelpButton);
        var point = new Point(18, 19);
        int requested = 0, pressed = 0;
        bool cancel = true;
        button.Click += (_, _) => ++pressed;
        button.HelpRequested += (_, e) =>
        {
            Assert.Equal(form.PointToScreen(point), e.MousePos);
            Assert.Equal(MouseButtons.Left, Control.MouseButtons);
            e.Handled = true;
            requested++;
        };
        form.HelpButtonClicked += (_, e) => e.Cancel = cancel;
        void EnterHelp()
        {
            var message = Message.Create(IntPtr.Zero, 0x0112, 0xF180, 0);
            form.WindowTarget.OnMessage(ref message);
        }
        EnterHelp();
        window.Click(point);
        Assert.Equal(1, pressed);
        Assert.Equal(0, requested);
        cancel = false;
        EnterHelp();
        Assert.Equal("Help", window.CursorName);
        window.Click(point);
        Assert.Equal(1, requested);
        Assert.Equal(1, pressed);
        Assert.NotEqual("Help", window.CursorName);
        EnterHelp();
        Assert.True(window.Host.KeyDown((int)Keys.Escape, InputModifiers.None));
        window.Click(point);
        Assert.Equal(2, pressed);
        Assert.Equal(1, requested);
        form.MinimizeBox = true;
        Assert.False(window.Appearance.HelpButton);
        form.MinimizeBox = false;
        form.ControlBox = false;
        Assert.True(window.Appearance.HideControlBox);
        Assert.False(window.Appearance.HelpButton);
    }

    [Fact]
    public void CaptionIconUpdatesWithoutRecreatingTheWindow()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { Icon = SystemIcons.Information };
        form.Show();
        var window = platform.Windows.Last();
        Assert.NotNull(window.IconImage);
        using var stream = new System.IO.MemoryStream(window.IconImage);
        using var image = new Bitmap(stream);
        Assert.Equal(form.Icon.Size, image.Size);
        form.ShowIcon = false;
        Assert.True(window.Appearance.HideIcon);
        Assert.Null(window.IconImage);
        form.ShowIcon = true;
        Assert.NotNull(window.IconImage);
        form.Icon = null;
        Assert.Null(window.IconImage);
        Assert.Same(window, form.PlatformWindow);
    }
}
