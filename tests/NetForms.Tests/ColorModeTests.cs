using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public sealed class ColorModeTests : IDisposable
{
    private readonly TestPlatform _host = new();
    private readonly SystemColorMode _savedMode = Application.ColorMode;

    public ColorModeTests()
    {
        foreach (var form in Application.OpenForms.ToArray()) form.Dispose();
        Application.UsePlatform(_host);
        Application.SetColorMode(SystemColorMode.Classic);
    }

    public void Dispose()
    {
        foreach (var form in Application.OpenForms.ToArray()) form.Dispose();
        Application.Platform = new TestPlatform();
        Application.SetColorMode(_savedMode);
    }

    [Fact]
    public void SystemModeUpdatesExistingWindowsAndTheirChildrenOnPreferenceChanges()
    {
        Application.SetColorMode(SystemColorMode.System);
        Assert.Equal(SystemColorMode.Classic, Application.SystemColorMode);
        using var form = new Form { ClientSize = new Size(240, 128) };
        var text = new TextBox { Location = new Point(10, 10) };
        var button = new Button { Location = new Point(10, 52) };
        var fixedColor = new Panel { BackColor = Color.Gold, Bounds = new Rectangle(165, 12, 50, 50) };
        form.Controls.AddRange(text, button, fixedColor);
        form.Show();
        var window = Assert.Single(_host.Windows);
        int changes = 0;
        text.SystemColorsChanged += (_, _) => ++changes;
        using var light = window.Paint();
        _host.Colors = new PlatformColors(true, false);
        window.Host.SystemColorsChanged();
        Assert.Equal(SystemColorMode.System, Application.ColorMode);
        Assert.Equal(SystemColorMode.Dark, Application.SystemColorMode);
        Assert.True(Application.IsDarkModeEnabled);
        Assert.True(window.Appearance.Dark);
        Assert.Equal(1, changes);
        Assert.Equal(0xFF202020u, unchecked((uint)SystemColors.Control.ToArgb()));
        Assert.Equal(0xFF323232u, unchecked((uint)SystemColors.Window.ToArgb()));
        Assert.Equal(0xFFF0F0F0u, unchecked((uint)SystemColors.WindowText.ToArgb()));
        using var dark = window.Paint();
        Assert.Equal(SystemColors.Control.ToArgb(), dark.GetPixel(128, 100).ToArgb());
        Assert.Equal(SystemColors.Window.ToArgb(), dark.GetPixel(60, 18).ToArgb());
        Assert.Equal(Color.Gold.ToArgb(), dark.GetPixel(177, 24).ToArgb());
        Assert.True(dark.GetPixel(40, 60).GetBrightness() < 0.4f);
        Assert.NotEqual(light.GetPixel(40, 60), dark.GetPixel(40, 60));
        window.Host.SystemColorsChanged();
        Assert.Equal(1, changes);
        _host.Colors = default;
        window.Host.SystemColorsChanged();
        Assert.False(Application.IsDarkModeEnabled);
        Assert.False(window.Appearance.Dark);
        Assert.Equal(2, changes);
        using var restored = window.Paint();
        Assert.Equal(light.GetPixel(128, 100), restored.GetPixel(128, 100));
        Assert.Equal(light.GetPixel(40, 60), restored.GetPixel(40, 60));
    }

    [Fact]
    public void ExplicitModeOverridesPreferenceAndIsAppliedOnWindowCreation()
    {
        using var form = new Form();
        form.CreateWindowIfNeeded();
        Assert.False(Assert.Single(_host.Windows).Appearance.Dark);
        Application.SetColorMode(SystemColorMode.Dark);
        Assert.True(Application.IsDarkModeEnabled);
        Assert.Equal(SystemColorMode.Classic, Application.SystemColorMode);
        form.Show();
        var window = Assert.Single(_host.Windows);
        Assert.True(window.Appearance.Dark);
        Assert.Throws<ArgumentOutOfRangeException>("systemColorMode", () => Application.SetColorMode((SystemColorMode)9));
        Assert.Equal(SystemColorMode.Dark, Application.ColorMode);
        _host.Colors = new PlatformColors(true, false);
        Application.SetColorMode(SystemColorMode.Classic);
        Assert.False(Application.IsDarkModeEnabled);
        Assert.False(window.Appearance.Dark);
        Assert.Equal(SystemColorMode.Dark, Application.SystemColorMode);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void HighContrastOrUnavailableDarkPaletteTakesPrecedence(bool highContrast, bool darkUnsupported)
    {
        _host.Colors = new PlatformColors(true, highContrast, darkUnsupported);
        Application.SetColorMode(SystemColorMode.System);
        Assert.Equal(highContrast, SystemInformation.HighContrast);
        Assert.False(Application.IsDarkModeEnabled);
        Application.SetColorMode(SystemColorMode.Dark);
        Assert.False(Application.IsDarkModeEnabled);
    }
}
