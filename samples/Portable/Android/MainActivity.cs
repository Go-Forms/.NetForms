using System;
using Android.App;
using Android.OS;
using Android.Runtime;
using Avalonia.Android;
using PortableSample;

namespace PortableAndroid;

[Application]
public sealed class AndroidApp : AvaloniaAndroidApplication<DemoApp>
{
    public AndroidApp(IntPtr handle, JniHandleOwnership ownership) : base(handle, ownership) { }
}

[Activity(Label = "NetForms Experimental", MainLauncher = true, Exported = true,
    Theme = "@android:style/Theme.Material.Light.NoActionBar", WindowSoftInputMode = Android.Views.SoftInput.AdjustResize)]
public sealed class MainActivity : AvaloniaMainActivity
{
    private int _generation;
    private static DemoApp? App => Avalonia.Application.Current as DemoApp;
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        if (App is { } app && savedInstanceState?.GetString("text") is { } text)
            app.SavedState = new DemoState(text, savedInstanceState.GetBoolean("checked"),
                savedInstanceState.GetInt("choice"), savedInstanceState.GetInt("clicks"), savedInstanceState.GetInt("ticks"));
        base.OnCreate(savedInstanceState);
        _generation = App?.Generation ?? 0;
    }
    protected override void OnSaveInstanceState(Bundle outState)
    {
        if (App?.CaptureState() is { } state)
        {
            outState.PutString("text", state.Text); outState.PutBoolean("checked", state.Checked);
            outState.PutInt("choice", state.Choice); outState.PutInt("clicks", state.Clicks); outState.PutInt("ticks", state.Ticks);
        }
        base.OnSaveInstanceState(outState);
    }
    public override void OnBackPressed()
    {
        App?.Platform?.Back();
        if (System.Windows.Forms.Application.OpenForms.Count == 0) Finish();
    }
    protected override void OnDestroy()
    {
        App?.ReleaseView(_generation);
        base.OnDestroy();
    }
}
