using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using NetForms.Platform.Avalonia;
using Forms = System.Windows.Forms;

namespace PortableSample;

public sealed class DemoApp : Application
{
    public System.Action<string, byte[]>? DownloadFile { get; init; }
    public AvaloniaViewPlatform? Platform { get; private set; }
    private Forms.ApplicationSession? _session;
    private MainForm? _form;
    public DemoState? SavedState { get; set; }
    public int Generation { get; private set; }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = CreateView;
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
            single.MainView = CreateView();
        base.OnFrameworkInitializationCompleted();
    }
    public DemoState? CaptureState() => _form?.CaptureState() ?? SavedState;
    private Control CreateView()
    {
        ReleaseView(Generation);
        Generation++;
        Platform = new AvaloniaViewPlatform { DownloadFile = DownloadFile };
        Forms.Application.UsePlatform(Platform);
        DemoFonts.Initialize();
        _form = new MainForm();
        if (SavedState != null) _form.RestoreState(SavedState);
        _session = Forms.Application.Start(_form);
        return Platform.View;
    }
    public void ReleaseView(int generation)
    {
        if (generation != Generation) return;
        SavedState = CaptureState();
        _session?.Dispose(); _session = null; _form = null;
        Platform?.Dispose(); Platform = null;
    }
}
