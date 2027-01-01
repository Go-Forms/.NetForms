using System.Drawing;
using System;
using NetForms.Platform;

namespace System.Windows.Forms;

public class Screen
{
    private readonly ScreenInfo _info;

    private Screen(ScreenInfo info) => _info = info;

    public static Screen[] AllScreens
    {
        get
        {
            var infos = Application.Platform.GetScreens();
            var result = new Screen[infos.Length];
            for (int i = 0; i < infos.Length; i++) result[i] = new Screen(infos[i]);
            return result;
        }
    }

    public static Screen PrimaryScreen
    {
        get
        {
            var screens = AllScreens;
            foreach (var s in screens)
                if (s.Primary) return s;
            return screens[0];
        }
    }

    public Rectangle Bounds => _info.Bounds;
    public Rectangle WorkingArea => _info.WorkingArea;
    public string DeviceName => _info.DeviceName;
    public bool Primary => _info.Primary;
    public int BitsPerPixel => _info.BitsPerPixel;

    public static Screen FromPoint(Point point) => FromRectangle(new Rectangle(point, new Size(1, 1)));

    public static Screen FromRectangle(Rectangle rect)
    {
        // A rectangle outside the virtual desktop still belongs to the
        // nearest monitor. Use wide coordinates for negative screen origins
        // and for a point at int.MaxValue.
        long left = rect.X, top = rect.Y;
        long right = left + Math.Max(1, rect.Width), bottom = top + Math.Max(1, rect.Height);
        Screen? best = null;
        long bestArea = -1;
        double bestDistance = double.PositiveInfinity;
        foreach (var s in AllScreens)
        {
            var bounds = s.Bounds;
            long x = Math.Min((long)bounds.X + bounds.Width, right) - Math.Max(bounds.X, left);
            long y = Math.Min((long)bounds.Y + bounds.Height, bottom) - Math.Max(bounds.Y, top);
            long area = Math.Max(0, x) * Math.Max(0, y);
            double dx = Math.Min(0, x), dy = Math.Min(0, y);
            double distance = dx * dx + dy * dy;
            if (area > bestArea || (area == bestArea && distance < bestDistance))
            {
                best = s;
                bestArea = area;
                bestDistance = distance;
            }
        }
        return best ?? PrimaryScreen;
    }

    public static Screen FromControl(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return FromRectangle(control.RectangleToScreen(control.ClientRectangle));
    }

    public static Screen FromHandle(IntPtr hwnd)
    {
        if (Control.FromChildHandle(hwnd) is { } control) return FromControl(control);
        if (hwnd != IntPtr.Zero && Application.Platform.Desktop is { } desktop &&
            desktop.TryGetWindowBounds(hwnd, out var bounds)) return FromRectangle(bounds);
        return PrimaryScreen;
    }

    public static Rectangle GetBounds(Point pt) => FromPoint(pt).Bounds;
    public static Rectangle GetBounds(Rectangle rect) => FromRectangle(rect).Bounds;
    public static Rectangle GetBounds(Control ctl) => FromControl(ctl).Bounds;
    public static Rectangle GetWorkingArea(Point pt) => FromPoint(pt).WorkingArea;
    public static Rectangle GetWorkingArea(Rectangle rect) => FromRectangle(rect).WorkingArea;
    public static Rectangle GetWorkingArea(Control ctl) => FromControl(ctl).WorkingArea;

    public override bool Equals(object? obj) => obj is Screen s && s._info == _info;

    public override int GetHashCode() => _info.GetHashCode();

    public override string ToString() => $"Screen[Bounds={Bounds} WorkingArea={WorkingArea} Primary={Primary} DeviceName={DeviceName}]";
}
