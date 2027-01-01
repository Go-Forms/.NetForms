using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace NetForms.Platform.Avalonia;

internal sealed partial class WindowsDesktop : IPlatformDesktop
{
    internal static readonly WindowsDesktop Instance = new();
    private WindowsDesktop() { }

    public Point CursorPosition
    {
        get => GetCursorPos(out var p) ? ToLogical(p) : Point.Empty;
        set
        {
            var p = ToPhysical(value);
            SetCursorPos(p.X, p.Y);
        }
    }

    public Rectangle CursorClip
    {
        get => GetClipCursor(out var region) ? ToLogical(region) : Rectangle.Empty;
        set
        {
            if (value.IsEmpty)
            {
                ClipCursor(IntPtr.Zero);
                return;
            }
            var p = ToPhysical(value.Location);
            var q = ToPhysical(new Point(value.Right, value.Bottom));
            var bounds = new Rect { Left = p.X, Top = p.Y, Right = q.X, Bottom = q.Y };
            ClipCursor(in bounds);
        }
    }

    public bool TryGetWindowBounds(IntPtr handle, out Rectangle bounds)
    {
        if (GetWindowRect(handle, out var rect))
        {
            bounds = ToLogical(rect);
            return true;
        }
        bounds = default;
        return false;
    }

    // AvaloniaWindow expresses both positions and sizes in DIPs. Convert
    // through the monitor containing the point, including negative origins.
    private sealed record Display(ScreenInfo Info, Rectangle Pixels, double Scale);
    private Display[] _displays = [];
    private long _expire;

    internal ScreenInfo[] GetScreens() =>
        Array.ConvertAll(Displays(refresh: true), static monitor => monitor.Info);

    private Display[] Displays(bool refresh = false)
    {
        lock (this)
        {
            long now = Environment.TickCount64;
            if (!refresh && _displays.Length != 0 && now < _expire) return _displays;
            var result = new List<Display>();
            if (global::Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
                && Dispatcher.UIThread.CheckAccess())
            {
                foreach (var window in lifetime.Windows)
                {
                    foreach (var s in window.Screens.All)
                    {
                        var bounds = new Rectangle(s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height);
                        var work = new Rectangle(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height);
                        Add(s.DisplayName ?? "screen", bounds, work, s.IsPrimary, s.Scaling);
                    }
                    if (result.Count > 0) break;
                }
            }

            // Screen and Cursor also work before the first top-level window.
            if (result.Count == 0)
            {
                double scale = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393) ? GetDpiForSystem() / 96d : 1;
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (handle, _, _, _) =>
                {
                    var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), Device = string.Empty };
                    if (GetMonitorInfoW(handle, ref info))
                        Add(info.Device, info.Monitor.Bounds, info.Work.Bounds, (info.Flags & 1) != 0, scale);
                    return true;
                }, IntPtr.Zero);
            }
            result.Sort(static (a, b) => b.Info.Primary.CompareTo(a.Info.Primary));
            _expire = now + 1000;
            return _displays = result.ToArray();

            void Add(string name, Rectangle bounds, Rectangle work, bool primary, double scale)
            {
                if (scale <= 0) scale = 1;
                Rectangle Dip(Rectangle r) => new(ScalePoint(r.Location, 1 / scale),
                    new Size((int)Math.Round(r.Width / scale), (int)Math.Round(r.Height / scale)));
                result.Add(new Display(new ScreenInfo(name, Dip(bounds), Dip(work), primary, 32), bounds, scale));
            }
        }
    }

    private static Point ScalePoint(Point p, double scale) => new(
        (int)Math.Clamp(Math.Round(p.X * scale), int.MinValue, int.MaxValue),
        (int)Math.Clamp(Math.Round(p.Y * scale), int.MinValue, int.MaxValue));

    private double Scaling(Point p, bool physical)
    {
        var screens = Displays();
        foreach (var screen in screens)
            if ((physical ? screen.Pixels : screen.Info.Bounds).Contains(p)) return screen.Scale;
        return screens.Length == 0 ? 1 : screens[0].Scale;
    }

    private Point ToLogical(Point p) => ScalePoint(p, 1 / Scaling(p, physical: true));
    private Point ToPhysical(Point p) => ScalePoint(p, Scaling(p, physical: false));
    private Rectangle ToLogical(Rect rect)
    {
        var p = ToLogical(new Point(rect.Left, rect.Top));
        var q = ToLogical(new Point(rect.Right, rect.Bottom));
        return Rectangle.FromLTRB(p.X, p.Y, q.X, q.Y);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
        internal readonly Rectangle Bounds => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool GetClipCursor(out Rect clip);
    [DllImport("user32.dll")] private static extern bool ClipCursor(in Rect clip);
    [DllImport("user32.dll")] private static extern bool ClipCursor(IntPtr empty);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect bounds);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
}
