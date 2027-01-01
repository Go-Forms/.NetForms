using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public delegate void DpiChangedEventHandler(object? sender, DpiChangedEventArgs e);

public sealed class DpiChangedEventArgs : CancelEventArgs
{
    internal DpiChangedEventArgs(int oldDpi, int newDpi, Rectangle suggested)
    {
        DeviceDpiOld = oldDpi;
        DeviceDpiNew = newDpi;
        SuggestedRectangle = suggested;
    }

    public int DeviceDpiOld { get; }
    public int DeviceDpiNew { get; }
    public Rectangle SuggestedRectangle { get; }
    public override string ToString() => $"was: {DeviceDpiOld}, now: {DeviceDpiNew}";
}

public partial class Form
{
    internal int SurfaceDpi { get; private set; } = 96;

    [Category("Layout")]
    [Description("Occurs when the resolution of the form's display changes.")]
    public event DpiChangedEventHandler? DpiChanged;

    protected virtual void OnDpiChanged(DpiChangedEventArgs e) => DpiChanged?.Invoke(this, e);

    protected virtual bool OnGetDpiScaledSize(int deviceDpiOld, int deviceDpiNew, ref Size desiredSize)
    {
        if (AutoScaleMode == AutoScaleMode.Dpi) return false;
        desiredSize = Size;
        return true;
    }

    private static int DpiForScale(double scale) =>
        double.IsFinite(scale) && scale > 0 ? Math.Max(1, (int)Math.Round(96d * scale)) : 96;

    private void InitializeSurfaceDpi(double scaling)
    {
        int initial = DpiForScale(scaling);
        if (initial == SurfaceDpi) return;
        int previous = SurfaceDpi;
        SurfaceDpi = initial;
        InitializeDpiTree(previous, initial);
    }

    private void ChangeSurfaceDpi(double scaling)
    {
        int oldDpi = SurfaceDpi;
        int newDpi = DpiForScale(scaling);
        if (_window == null || IsDisposed || oldDpi == newDpi) return;

        // Both the window host and form bounds are in DIPs, including the suggested
        // rectangle. Only an explicit override needs a new logical client size.
        var desired = Size;
        if (!OnGetDpiScaledSize(oldDpi, newDpi, ref desired)) desired = Size;
        bool resize = desired != Size;
        var args = new DpiChangedEventArgs(oldDpi, newDpi, new Rectangle(Location, desired));
        SurfaceDpi = newDpi;
        UpdateDpiBeforeParent(oldDpi, newDpi, root: true);
        try
        {
            OnDpiChanged(args);
            if (resize && !args.Cancel && !IsDisposed && Size != desired) Size = desired;
        }
        finally
        {
            if (!IsDisposed)
            {
                UpdateDpiAfterParent(root: true);
                Invalidate();
            }
        }
    }
}
