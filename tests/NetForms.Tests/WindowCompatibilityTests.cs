using System.ComponentModel;
using System.Globalization;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public class WindowCompatibilityTests
{
    [Fact]
    public void PointerMessagesRefreshPositionAndModifiersWithoutAPrecedingMove()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { Location = new Point(43, 61), StartPosition = FormStartPosition.Manual };
        form.Show();
        var host = platform.Windows.Last().Host;
        host.Activated();
        var down = new Point(10, 12);
        var wheel = new Point(27, 21);
        host.MouseDown(MouseButton.Left, down, 1, InputModifiers.Shift);
        Assert.Equal(form.PointToScreen(down), Control.MousePosition);
        Assert.Equal(Keys.Shift, Control.ModifierKeys);
        host.MouseUp(MouseButton.Left, down, InputModifiers.None);
        host.MouseWheel(wheel, 120, InputModifiers.Control);
        Assert.Equal(form.PointToScreen(wheel), Control.MousePosition);
        Assert.Equal(Keys.Control, Control.ModifierKeys);
        host.Deactivated();
        Assert.Equal(Keys.None, Control.ModifierKeys);
    }

    private sealed class Layouts : IPlatformInputLanguages
    {
        public Layouts() => Current = Default;
        public PlatformInputLanguage Current { get; set; }
        public PlatformInputLanguage Default => Installed[0];
        public IReadOnlyList<PlatformInputLanguage> Installed { get; } =
        [
            new(1, CultureInfo.GetCultureInfo("en-US"), "English"),
            new(2, CultureInfo.GetCultureInfo("ru-RU"), "Russian")
        ];
    }

    [Fact]
    public void InputLanguagesAreProvidedByTheHostAndChangesAreCancellable()
    {
        var platform = TestPlatform.Install();
        var layouts = new Layouts();
        platform.InputLanguages = layouts;
        try
        {
            using var form = new Form();
            form.Show();
            var host = platform.Windows.Last().Host;
            var languages = InputLanguage.InstalledInputLanguages;
            Assert.Equal(InputLanguage.DefaultInputLanguage, Application.CurrentInputLanguage);
            Assert.True(languages.Contains(InputLanguage.CurrentInputLanguage));
            Assert.Equal(languages[1], InputLanguage.FromCulture(layouts.Installed[1].Culture));
            Assert.Throws<ArgumentException>(() => new InputLanguageChangingEventArgs(CultureInfo.GetCultureInfo("zh-CN"), true));
            form.InputLanguageChanging += (_, e) => e.Cancel = e.SysCharSet;
            byte changed = 0;
            form.InputLanguageChanged += (_, e) =>
            {
                Assert.Equal(languages[1], e.InputLanguage);
                changed = e.CharSet;
            };
            Assert.True(host.InputLanguageChanging(layouts.Installed[1], true));
            Assert.False(host.InputLanguageChanging(layouts.Installed[1], false));
            Application.CurrentInputLanguage = languages[1];
            host.InputLanguageChanged(layouts.Current, 204);
            Assert.Equal(204, changed);
            Assert.Equal("Russian", InputLanguage.CurrentInputLanguage.LayoutName);
            InputLanguage.CurrentInputLanguage = null;
            Assert.Equal(layouts.Default, layouts.Current);
        }
        finally { platform.InputLanguages = null; }
    }

    [Fact]
    public void HostMessageLoopCallbackIsReplacedAndUnregistered()
    {
        bool before = Application.MessageLoop;
        try
        {
            Application.RegisterMessageLoop(() => true);
            Assert.True(Application.MessageLoop);
            Application.RegisterMessageLoop(() => false);
            Assert.Equal(before, Application.MessageLoop);
        }
        finally { Application.UnregisterMessageLoop(); }
        Assert.Equal(before, Application.MessageLoop);
    }

    private sealed class SizedForm : Form
    {
        public Size? Desired { get; set; }
        protected override bool OnGetDpiScaledSize(int deviceDpiOld, int deviceDpiNew, ref Size desiredSize)
        {
            if (Desired is not Size size) return base.OnGetDpiScaledSize(deviceDpiOld, deviceDpiNew, ref desiredSize);
            desiredSize = size;
            return true;
        }
    }

    [Fact]
    public void DpiChangesNotifyTheTreeAndScaleBitmapsWithoutApplyingLayoutTwice()
    {
        var platform = TestPlatform.Install();
        using var form = new SizedForm { AutoScaleMode = AutoScaleMode.Dpi, ClientSize = new Size(440, 300) };
        var panel = new Panel { Bounds = new Rectangle(10, 10, 240, 150) };
        var button = new Button { Bounds = new Rectangle(15, 25, 100, 25) };
        panel.Controls.Add(button);
        form.Controls.Add(panel);
        form.Show();
        var host = platform.Windows.Last().Host;
        var order = new List<string>();
        button.DpiChangedBeforeParent += (_, _) => order.Add("button-before");
        panel.DpiChangedBeforeParent += (_, _) => order.Add("panel-before");
        panel.DpiChangedAfterParent += (_, _) => order.Add("panel-after");
        button.DpiChangedAfterParent += (_, _) => order.Add("button-after");
        DpiChangedEventArgs? change = null;
        form.DpiChanged += (_, e) => { change = e; order.Add("form"); };
        var bounds = button.Bounds;
        host.ScalingChanged(1.5);
        host.ScalingChanged(1.5);
        Assert.Equal(new[] { "button-before", "panel-before", "form", "panel-after", "button-after" }, order);
        Assert.Equal(96, change!.DeviceDpiOld);
        Assert.Equal(144, change.DeviceDpiNew);
        Assert.Equal("was: 96, now: 144", change.ToString());
        Assert.Equal(form.Bounds, change.SuggestedRectangle);
        Assert.Equal(144, button.DeviceDpi);
        Assert.Equal(new SizeF(144, 144), form.CurrentAutoScaleDimensions);
        form.PerformAutoScale();
        Assert.Equal(bounds, button.Bounds);
        Assert.Equal(new Size(24, 18), button.LogicalToDeviceUnits(new Size(16, 12)));
        var image = new Bitmap(16, 12);
        button.ScaleBitmapLogicalToDevice(ref image);
        using (image) Assert.Equal(new Size(24, 18), image.Size);

        form.Desired = new Size(550, 360);
        form.DpiChanged += (_, e) => e.Cancel = e.DeviceDpiNew == 192;
        host.ScalingChanged(2);
        Assert.Equal(form.Desired, change!.SuggestedRectangle.Size);
        Assert.Equal(new Size(440, 300), form.Size);
        host.ScalingChanged(1);
        Assert.Equal(form.Desired, form.Size);
    }

    [Fact]
    public void NativeAppearanceTracksOverridesAndDoesNotClaimUnsupportedCaptureProtection()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { FormBorderColor = Color.Gold, FormCornerPreference = FormCornerPreference.Round };
        form.Show();
        var window = platform.Windows.Last();
        Assert.Equal(Color.Gold, window.Appearance.Border);
        Assert.Equal(2, window.Appearance.CornerPreference);
        int changes = 0;
        form.FormCaptionBackColorChanged += (_, _) => changes++;
        form.FormCaptionBackColor = Color.Coral;
        form.FormCaptionBackColor = Color.Coral;
        form.FormCaptionTextColor = Color.Indigo;
        Assert.Equal(1, changes);
        Assert.Equal(Color.Coral, window.Appearance.Caption);
        Assert.Equal(Color.Indigo, window.Appearance.CaptionText);
        Assert.Throws<ArgumentOutOfRangeException>(() => form.FormCornerPreference = (FormCornerPreference)10);
        Assert.Throws<InvalidEnumArgumentException>(() => form.FormScreenCaptureMode = (ScreenCaptureMode)10);
        Assert.Throws<PlatformNotSupportedException>(() => form.FormScreenCaptureMode = ScreenCaptureMode.HideWindow);
        Assert.Equal(ScreenCaptureMode.Allow, form.FormScreenCaptureMode);
        window.SupportsCaptureMode = true;
        form.FormScreenCaptureMode = ScreenCaptureMode.HideWindow;
        Assert.Equal(WindowCaptureMode.HideWindow, window.CaptureMode);

        window.NativeHandle = (IntPtr)731;
        Assert.Same(form, Control.FromHandle(window.NativeHandle));
        Assert.Same(form, Control.FromChildHandle(window.NativeHandle));
        Assert.Equal(Screen.FromControl(form), Screen.FromHandle(window.NativeHandle));
        form.Close();
        Assert.Null(Control.FromHandle(window.NativeHandle));
        Assert.Null(Control.FromHandle(IntPtr.Zero));
    }

    [Fact]
    public void MdiIconsFollowTheBottomEdgeAndLeaveNormalChildrenAlone()
    {
        TestPlatform.Install();
        using var parent = new Form { IsMdiContainer = true, ClientSize = new Size(720, 420) };
        parent.Show();
        var client = parent.MdiClientArea!;
        using var a = new Form { MdiParent = parent, Bounds = new Rectangle(30, 45, 270, 210) };
        using var b = new Form { MdiParent = parent, Bounds = new Rectangle(125, 68, 305, 190) };
        a.Show();
        b.Show();
        var initial = a.Bounds;
        var normal = b.Bounds;
        a.WindowState = FormWindowState.Minimized;
        parent.LayoutMdi(MdiLayout.ArrangeIcons);
        Assert.Equal(normal, b.Bounds);
        Assert.Equal(FormWindowState.Minimized, a.WindowState);
        Assert.Equal(client.Height, a.Bottom);
        parent.Height += 50;
        Assert.Equal(client.Height, a.Bottom);
        parent.MdiChildrenMinimizedAnchorBottom = false;
        int previous = a.Top;
        parent.Height += 80;
        Assert.Equal(previous, a.Top);
        a.WindowState = FormWindowState.Normal;
        Assert.Equal(initial, a.Bounds);
        a.WindowState = FormWindowState.Maximized;
        Assert.Equal(client.ClientRectangle, a.Bounds);
        a.WindowState = FormWindowState.Normal;
        Assert.Equal(initial, a.Bounds);
    }

    [Fact]
    public void SpecializedCollectionsMaintainMdiOwnershipAndRejectNestedPages()
    {
        TestPlatform.Install();
        using var parent = new Form();
        using var client = new MdiClient();
        using var child = new Form();
        using var page = new TabPage();
        using var second = new TabPage();
        using var button = new Button();
        Assert.IsType<Form.ControlCollection>(parent.Controls);
        Assert.IsType<MdiClient.ControlCollection>(client.Controls);
        Assert.IsType<TabPage.TabPageControlCollection>(page.Controls);
        Assert.Throws<ArgumentException>(() => page.Controls.Add(second));
        Assert.Throws<ArgumentException>(() => client.Controls.Add(button));
        parent.Controls.Add(client);
        Assert.True(parent.IsMdiContainer);
        child.MdiParent = parent;
        Assert.Same(child, Assert.Single(client.MdiChildren));
        Assert.Throws<ArgumentException>(() => child.IsMdiContainer = true);
        client.Controls.Remove(child);
        Assert.False(child.IsMdiChild);
        Assert.Empty(parent.MdiChildren);
        parent.Controls.Remove(client);
        Assert.False(parent.IsMdiContainer);
    }
}
