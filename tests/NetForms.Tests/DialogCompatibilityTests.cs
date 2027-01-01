using NetForms.Platform;
using NetForms.Platform.Avalonia;
using System.Runtime.ExceptionServices;
using Xunit;

namespace NetForms.Tests;

public sealed class DialogCompatibilityTests
{
    private static Form Shown => Application.OpenForms[Application.OpenForms.Count - 1]!;
    private static Button Button(string name) =>
        Shown.Controls.OfType<Button>().Single(b => b.Text == SystemStrings.Get(name));

    [Fact]
    public void FolderSelectionSurvivesCancellationAndReturnsSnapshots()
    {
        var host = TestPlatform.Install();
        using var picker = new FolderBrowserDialog
        {
            Multiselect = true, ClientGuid = Guid.NewGuid(), UseDescriptionForTitle = true,
            ShowHiddenFiles = true, AddToRecent = false, OkRequiresInteraction = true,
            ShowPinnedPlaces = false, AutoUpgradeEnabled = false
        };
        Assert.Empty(picker.SelectedPaths);
        host.FolderResults = new[] { "first", "second" };
        try
        {
            Assert.Equal(DialogResult.OK, picker.ShowDialog());
            var request = host.FolderDialogCalls[^1];
            Assert.True(request.Multiselect && request.ShowHiddenFiles && request.OkRequiresInteraction);
            Assert.False(request.AddToRecent || request.ShowPinnedPlaces);
            Assert.Equal(picker.ClientGuid, request.ClientGuid);
            host.FolderResults[0] = "changed";
            picker.SelectedPaths[1] = "changed";
            Assert.Equal("first", picker.SelectedPath);
            host.FolderResults = null;
            host.FolderResult = null;
            Assert.Equal(DialogResult.Cancel, picker.ShowDialog());
            Assert.Equal(new[] { "first", "second" }, picker.SelectedPaths);
            picker.SelectedPath = "";
            Assert.Equal("", Assert.Single(picker.SelectedPaths));
            picker.Reset();
            Assert.Empty(picker.SelectedPaths);
            Assert.Null(picker.ClientGuid);
            Assert.True(picker.UseDescriptionForTitle && picker.AddToRecent && picker.ShowPinnedPlaces);
            Assert.False(picker.AutoUpgradeEnabled || picker.Multiselect || picker.OkRequiresInteraction || picker.ShowHiddenFiles);
        }
        finally { host.FolderResults = null; }
    }

    [Fact]
    public void CustomPlacesAreExclusiveAndResetWithoutReplacingTheCollection()
    {
        var host = TestPlatform.Install();
        using var d = new OpenFileDialog
        {
            ClientGuid = Guid.NewGuid(), SelectReadOnly = false, ShowPreview = true,
            AutoUpgradeEnabled = false, ShowHelp = true, DereferenceLinks = false,
            SupportMultiDottedExtensions = true, ShowHiddenFiles = true, ReadOnlyChecked = true
        };
        var places = d.CustomPlaces;
        var id = Guid.NewGuid();
        places.Add("data");
        places.Add(id);
        places[0].KnownFolderGuid = id;
        Assert.Empty(places[0].Path);
        places[0].Path = "data";
        Assert.Equal(Guid.Empty, places[0].KnownFolderGuid);
        host.OpenFileResult = null;
        Assert.Equal(DialogResult.Cancel, d.ShowDialog());
        var request = host.FileDialogCalls[^1];
        Assert.Equal("data", request.CustomPlaces[0].Path);
        Assert.Equal(id, request.CustomPlaces[1].KnownFolderGuid);
        Assert.True(request.ShowPreview && request.ShowHiddenFiles && request.ReadOnlyChecked);
        Assert.False(request.SelectReadOnly || request.DereferenceLinks);
        d.Reset();
        Assert.Same(places, d.CustomPlaces);
        Assert.Empty(places);
        Assert.Null(d.ClientGuid);
        Assert.True(d.SelectReadOnly && d.DereferenceLinks);
        Assert.False(d.AutoUpgradeEnabled || d.ShowPreview || d.ShowHelp || d.ShowHiddenFiles || d.SupportMultiDottedExtensions);
        Assert.Equal(2, request.CustomPlaces.Count);
    }

    [Fact]
    public void FileOkSeesChosenFilterAndExtensionAndCanRevertTheSelection()
    {
        var host = TestPlatform.Install();
        using var save = new SaveFileDialog
        {
            FileName = "prior.txt", Filter = "Text|*.txt|Archive|*.tar.gz;*.zip",
            SupportMultiDottedExtensions = true, CheckWriteAccess = false, OverwritePrompt = false,
            ExpandedMode = false, CreatePrompt = true
        };
        bool veto = true;
        host.SaveFileResult = "new";
        host.ConfigureFileSelection = o => o.FilterIndex = 2;
        try
        {
            save.FileOk += (_, e) =>
            {
                Assert.Equal(2, save.FilterIndex);
                Assert.Equal("new.tar.gz", save.FileName);
                e.Cancel = veto;
            };
            Assert.Equal(DialogResult.Cancel, save.ShowDialog());
            Assert.Equal("prior.txt", Assert.Single(save.FileNames));
            Assert.Equal(1, save.FilterIndex);
            var options = host.FileDialogCalls[^1];
            Assert.False(options.CheckWriteAccess || options.OverwritePrompt || options.ExpandedMode);
            Assert.True(options.CreatePrompt);
            veto = false;
            Assert.Equal(DialogResult.OK, save.ShowDialog());
            Assert.Equal("new.tar.gz", Assert.Single(save.FileNames));
            save.Reset();
            Assert.True(save.CheckWriteAccess && save.OverwritePrompt && save.ExpandedMode);
            save.DefaultExt = "..gif";
            Assert.Equal(".gif", save.DefaultExt);
            save.FileName = "";
            Assert.Equal("", Assert.Single(save.FileNames));
            save.FileName = null;
            Assert.Empty(save.FileNames);
        }
        finally { host.ConfigureFileSelection = null; host.SaveFileResult = null; }
    }

    [Fact]
    public void PickerCanKeepTheDialogOpenAfterAVetoWithoutRaisingFileOkTwice()
    {
        var host = TestPlatform.Install();
        using var picker = new OpenFileDialog { FileName = "original", ShowHelp = true };
        var names = new List<string>();
        int help = 0;
        picker.HelpRequest += (_, _) => help++;
        picker.FileOk += (_, e) =>
        {
            names.Add(picker.FileName);
            e.Cancel = picker.FileName == "first";
        };
        host.ConfigureFileSelection = o =>
        {
            o.RequestHelp!();
            Assert.False(o.ConfirmSelection!(new[] { "first" }));
            Assert.Equal("original", picker.FileName);
            Assert.True(o.ConfirmSelection(new[] { "second" }));
        };
        host.OpenFileResult = new[] { "second" };
        try
        {
            Assert.Equal(DialogResult.OK, picker.ShowDialog());
            Assert.Equal(1, help);
            Assert.Equal(new[] { "first", "second" }, names);
            Assert.Equal("second", picker.FileName);
            Assert.Null(host.FileDialogCalls[^1].ConfirmSelection);
            Assert.Null(host.FileDialogCalls[^1].RequestHelp);
        }
        finally { host.ConfigureFileSelection = null; host.OpenFileResult = null; }
    }

    [Fact]
    public void WindowsShellAcceptsSettingsWithoutShowingTheDialogs()
    {
        if (!OperatingSystem.IsWindows()) return;
        ExceptionDispatchInfo? error = null;
        var sta = new Thread(() =>
        {
            if (!OperatingSystem.IsWindows() || !WindowsPicker.Available) return;
            try
            {
                var file = new FileDialogOptions
                {
                    Multiselect = true, ShowHiddenFiles = true, Filter = "Text|*.txt|Archives|*.zip", FilterIndex = 2,
                    ShowPreview = true, ShowReadOnly = true, ReadOnlyChecked = true, AddToRecent = false,
                    RequestHelp = () => { }, ConfirmSelection = _ => true, CheckWriteAccess = false,
                    CustomPlaces = new[] { new FileDialogPlace(Environment.SystemDirectory, Guid.Empty) }
                };
                using var open = new WindowsPicker(file, save: false);
                Assert.True(open.Flags.HasFlag(WindowsPicker.PickerFlags.AllowMultiSelect | WindowsPicker.PickerFlags.ForcePreviewPaneOn));
                Assert.True(open.Flags.HasFlag(WindowsPicker.PickerFlags.DontAddToRecent | WindowsPicker.PickerFlags.ForceShowHidden));
                Assert.True(open.ReadOnlyChecked);
                Assert.Equal(2, open.FilterIndex);
                using var save = new WindowsPicker(file, save: true);
                Assert.True(save.Flags.HasFlag(WindowsPicker.PickerFlags.NoTestFileCreate | WindowsPicker.PickerFlags.OverwritePrompt));
                Assert.False(save.Flags.HasFlag(WindowsPicker.PickerFlags.AllowMultiSelect));
                using var folder = new WindowsPicker(new FolderDialogOptions { Multiselect = true }, save: false);
                Assert.True(folder.Flags.HasFlag(WindowsPicker.PickerFlags.AllowMultiSelect | WindowsPicker.PickerFlags.PickFolders));
            }
            catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        error?.Throw();
    }

    [Fact]
    public void DialogSubclassOptionsMatchTheNativeBitMasks()
    {
        using var open = new OpenOptions();
        using var save = new SaveOptions();
        using var color = new ColorOptions();
        using var font = new FontOptions();
        Assert.Equal(0x804, open.Flags);
        Assert.Equal(0x20000804, save.Flags);
        Assert.Equal(0, color.Flags);
        Assert.Equal(0x40101, font.Flags);
        open.Multiselect = open.ShowHiddenFiles = open.ShowPreview = true;
        open.ShowPinnedPlaces = open.AddToRecent = false;
        Assert.Equal(0x52040A04, open.Flags);
        save.CheckWriteAccess = save.ExpandedMode = false;
        Assert.Equal(0x10804, save.Flags);
        color.ShowHelp = color.FullOpen = color.SolidColorOnly = true;
        Assert.Equal(0x8A, color.Flags);
        font.AllowVerticalFonts = false;
        font.FixedPitchOnly = font.ShowApply = true;
        Assert.Equal(0x1044301, font.Flags);
        font.Reset();
        Assert.Equal(0x40101, font.Flags);
    }

    [Fact]
    public void ColorPickerUsesColorrefCopiesAndShowsEveryRowOfSwatches()
    {
        var host = TestPlatform.Install();
        using var picker = new ColorOptions { ShowHelp = true };
        int[] colors = { 0x331122, 0xFFEEDD };
        picker.CustomColors = colors;
        colors[0] = 0;
        var values = picker.CustomColors;
        Assert.Equal(16, values.Length);
        Assert.Equal(0x331122, values[0]);
        Assert.Equal(0xFFFFFF, values[2]);
        values[0] = 0;
        int help = 0;
        picker.HelpRequest += (_, _) => help++;
        host.OnMessageLoop = () =>
        {
            Assert.Equal(1, picker.Initialized);
            var window = host.Windows[^1];
            Button("&Help").PerformClick();
            Assert.False(Button("&Add to Custom Colors").Visible);
            Button("&Define Custom Colors >>").PerformClick();
            Assert.True(Button("&Add to Custom Colors").Visible);
            using var image = window.Paint();
            Assert.Equal(Color.FromArgb(0x22, 0x11, 0x33).ToArgb(), image.GetPixel(22, 232).ToArgb());
            window.Click(new Point(22, 232));
            Button("OK").PerformClick();
        };
        Assert.Equal(DialogResult.OK, picker.ShowDialog());
        Assert.Equal(1, help);
        Assert.Equal(Color.FromArgb(0x22, 0x11, 0x33).ToArgb(), picker.Color.ToArgb());
        picker.Reset();
        Assert.All(picker.CustomColors, v => Assert.Equal(0xFFFFFF, v));
        Assert.False(picker.ShowHelp);
    }

    [Fact]
    public void TypedPointSizeCanBeAppliedWithoutClosingAndRemainsAfterCancel()
    {
        var host = TestPlatform.Install();
        using var original = new Font("Arial", 15);
        using var picker = new FontOptions { Font = original, ShowApply = true, MinSize = 20 };
        Assert.Equal(20, picker.Font.Size);
        picker.MaxSize = 12;
        Assert.Equal(12, picker.MinSize);
        picker.MinSize = 5;
        picker.MaxSize = 36;
        Assert.Same(original, picker.Font);
        int applied = 0;
        picker.Apply += (_, _) => { applied++; Assert.Equal(17, picker.Font.SizeInPoints); };
        host.OnMessageLoop = () =>
        {
            var size = Shown.Controls.OfType<TextBox>().OrderBy(x => x.Left).Last();
            size.Text = "40";
            Assert.False(Button("&Apply").Enabled);
            size.Text = "17";
            Button("&Apply").PerformClick();
            Assert.True(Shown.Visible);
            size.Text = "21";
            Button("Cancel").PerformClick();
        };
        Assert.Equal(DialogResult.Cancel, picker.ShowDialog());
        Assert.Equal(1, applied);
        Assert.Equal(17, picker.Font.SizeInPoints);
        picker.Font.Dispose();
    }

    [Fact]
    public void ToolTipStyleOverridesAffectThePopupAndTheTimerCanBeStopped()
    {
        var host = TestPlatform.Install();
        using var form = new Form();
        form.Show();
        using var tip = new Tip { ToolTipTitle = "Caption", ToolTipIcon = ToolTipIcon.Info };
        Assert.Equal("tooltips_class32", tip.Parameters.ClassName);
        Assert.Equal(2, tip.Parameters.Style);
        tip.UseAnimation = tip.UseFading = false;
        tip.ShowAlways = tip.StripAmpersands = tip.IsBalloon = true;
        Assert.Equal(0x71, tip.Parameters.Style);
        bool balloon = false;
        tip.Popup += (_, e) => balloon = e.IsBalloon;
        int count = host.Timers.Count(t => t.IsRunning);
        tip.Show("Body", form, Point.Empty, 1000);
        Assert.True(balloon);
        using var frame = host.Windows[^1].Paint();
        Assert.True(host.Timers.Count(t => t.IsRunning) > count);
        tip.Stop();
        Assert.Equal(count, host.Timers.Count(t => t.IsRunning));
        tip.Hide(form);
    }

    private sealed class Tip : ToolTip
    {
        public CreateParams Parameters => CreateParams;
        public void Stop() => StopTimer();
    }
    private sealed class OpenOptions : OpenFileDialog { public int Flags => Options; }
    private sealed class SaveOptions : SaveFileDialog { public int Flags => Options; }
    private sealed class FontOptions : FontDialog { public int Flags => Options; }
    private sealed class ColorOptions : ColorDialog
    {
        public int Flags => Options;
        public int Initialized { get; private set; }
        protected override IntPtr HookProc(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam)
        {
            if (msg == 0x110) Initialized++;
            return base.HookProc(hWnd, msg, wparam, lparam);
        }
    }
}
