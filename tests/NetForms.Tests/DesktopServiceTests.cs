using System.Runtime.InteropServices;
using NetForms.Platform;
using NetForms.Platform.Avalonia;
using Xunit;

namespace NetForms.Tests;

public sealed class DesktopServiceTests : IDisposable
{
    private readonly IPlatform _original = Application.Platform;
    private readonly TestPlatform _host = new();

    public DesktopServiceTests() => Application.Platform = _host;
    public void Dispose() => Application.Platform = _original;

    [Fact]
    public void ScreenChoosesTheLargestOverlapOrTheNearestDisplayOutsideTheDesktop()
    {
        _host.Screens =
        [
            new("primary", new Rectangle(0, 0, 800, 600), new Rectangle(0, 0, 800, 580), true, 32),
            new("left", new Rectangle(-1024, 100, 1024, 720), new Rectangle(-1024, 100, 1024, 680), false, 32)
        ];
        Assert.Equal("left", Screen.FromPoint(new Point(-1, 200)).DeviceName);
        Assert.Equal("primary", Screen.FromPoint(new Point(0, 200)).DeviceName);
        Assert.Equal("left", Screen.FromRectangle(new Rectangle(-125, 125, 220, 100)).DeviceName);
        Assert.Equal("primary", Screen.FromRectangle(new Rectangle(-70, 125, 220, 100)).DeviceName);
        Assert.Equal("left", Screen.FromPoint(new Point(-2500, 300)).DeviceName);
        Assert.Equal("left", Screen.FromRectangle(new Rectangle(-950, -250, 60, 30)).DeviceName);
        Assert.Equal("left", Screen.FromPoint(new Point(int.MinValue, 200)).DeviceName);
        Assert.Equal("primary", Screen.FromPoint(new Point(int.MaxValue, 200)).DeviceName);
        Assert.Equal(_host.Screens[1].WorkingArea, Screen.GetWorkingArea(new Point(-1200, 200)));
        Assert.Equal(new Rectangle(-1024, 0, 1824, 820), Cursor.Clip);
        _host.Desktop = new Desktop();
        Assert.Equal("left", Screen.FromHandle(new IntPtr(123456)).DeviceName);
    }

    private sealed class Desktop : IPlatformDesktop
    {
        public Point CursorPosition { get; set; }
        public Rectangle CursorClip { get; set; }
        internal (ReversibleShape Shape, Point Start, Point End, Color Background)? Drawn;
        public bool TryDrawReversible(ReversibleShape shape, Point start, Point end, Color background)
        {
            Drawn = (shape, start, end, background);
            return true;
        }

        public bool TryGetWindowBounds(IntPtr h, out Rectangle bounds)
        {
            bounds = new Rectangle(-1000, 220, 200, 150);
            return h == new IntPtr(123456);
        }
    }

    [Fact]
    public void TheHostOwnsTheCursorAndDrawingWhenDesktopServicesAreAvailable()
    {
        var desktop = new Desktop();
        _host.Desktop = desktop;
        var position = new Point(-60, 55);
        var bounds = new Rectangle(-90, 20, 200, 200);
        Cursor.Position = position;
        Cursor.Clip = bounds;
        Assert.Equal(position, desktop.CursorPosition);
        Assert.Equal(bounds, desktop.CursorClip);
        desktop.CursorPosition = new Point(-40, 100);
        Assert.Equal(desktop.CursorPosition, Control.MousePosition);
        Assert.Equal(desktop.CursorPosition, Cursor.Position);
        ControlPaint.DrawReversibleFrame(bounds, Color.Gray, FrameStyle.Thick);
        Assert.Equal((ReversibleShape.ThickFrame, bounds.Location, new Point(bounds.Right, bounds.Bottom), Color.Gray), desktop.Drawn!.Value);
        Cursor.Clip = Rectangle.Empty;
        Assert.True(desktop.CursorClip.IsEmpty);
    }

    [Fact]
    public void HostedPointerClipsAllMouseMessagesInScreenCoordinates()
    {
        using var form = new Form { Location = new Point(50, 90), StartPosition = FormStartPosition.Manual };
        form.Show();
        var input = _host.Windows.Last().Host;
        var points = new List<Point>();
        form.MouseMove += (_, e) => points.Add(e.Location);
        form.MouseDown += (_, e) => points.Add(e.Location);
        form.MouseUp += (_, e) => points.Add(e.Location);
        form.MouseWheel += (_, e) => points.Add(e.Location);
        Cursor.Position = new Point(10, 300);
        Cursor.Clip = new Rectangle(60, 100, 20, 30);
        Assert.Equal(new Point(60, 129), Control.MousePosition);
        Cursor.Position = new Point(80, 10);
        Assert.Equal(new Point(79, 100), Cursor.Position);
        input.MouseMove(Point.Empty, MouseButton.None, InputModifiers.None);
        input.MouseDown(MouseButton.Left, new Point(90, 0), 1, InputModifiers.None);
        input.MouseUp(MouseButton.Left, new Point(90, 90), InputModifiers.None);
        input.MouseWheel(new Point(0, 90), 120, InputModifiers.None);
        Assert.Equal(new[] { new Point(10, 10), new Point(29, 10), new Point(29, 39), new Point(10, 39) }, points);
        Assert.Equal(new Point(60, 129), Control.MousePosition);
        Cursor.Clip = Rectangle.Empty;
        input.MouseMove(Point.Empty, MouseButton.None, InputModifiers.None);
        Assert.Equal(Point.Empty, points.Last());
        Assert.Equal(new Point(50, 90), Control.MousePosition);
    }

    [Theory]
    [InlineData(ReversibleShape.Line)]
    [InlineData(ReversibleShape.ThickFrame)]
    [InlineData(ReversibleShape.DashedFrame)]
    [InlineData(ReversibleShape.Fill)]
    public void AnIdenticalCallErasesTheOverlayWithoutRestoringStalePixels(ReversibleShape shape)
    {
        using var form = new Form
        {
            ClientSize = new Size(80, 60), Location = new Point(70, 40),
            StartPosition = FormStartPosition.Manual, BackColor = Color.White
        };
        form.Show();
        var window = _host.Windows.Last();
        var rect = new Rectangle(80, 50, 37, 28);
        void Draw()
        {
            if (shape == ReversibleShape.Line) ControlPaint.DrawReversibleLine(rect.Location, new Point(rect.Right, rect.Bottom), Color.White);
            else if (shape == ReversibleShape.Fill) ControlPaint.FillReversibleRectangle(rect, Color.White);
            else ControlPaint.DrawReversibleFrame(rect, Color.White, shape == ReversibleShape.ThickFrame ? FrameStyle.Thick : FrameStyle.Dashed);
        }
        Draw();
        using var marked = window.Paint();
        Assert.Contains(Enumerable.Range(0, 37), x => marked.GetPixel(10 + x, 10).ToArgb() != Color.White.ToArgb());
        Assert.Equal(Color.White.ToArgb(), marked.GetPixel(2, 2).ToArgb());
        if (shape == ReversibleShape.Fill) Assert.Equal(Color.Black.ToArgb(), marked.GetPixel(20, 20).ToArgb());
        form.BackColor = Color.Navy;
        Draw();
        using var restored = window.Paint();
        for (int y = 0; y < restored.Height; y++)
            for (int x = 0; x < restored.Width; x++)
                Assert.Equal(Color.Navy.ToArgb(), restored.GetPixel(x, y).ToArgb());
    }

    [Fact]
    public void NativeReversibleDrawingIsAnInvolutionOnAPrivateMemoryDc()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var image = new Bitmap(32, 24);
        using var g = Graphics.FromImage(image);
        IntPtr dc = g.GetHdc();
        Assert.NotEqual(IntPtr.Zero, dc);
        try
        {
            uint[] Pixels() => Enumerable.Range(0, 32 * 24).Select(i => GetPixel(dc, i % 32, i / 32)).ToArray();
            uint[] plain = Pixels();
            Assert.DoesNotContain(uint.MaxValue, plain);
            foreach (var shape in Enum.GetValues<ReversibleShape>())
            foreach (var color in new[] { Color.White, Color.Black, Color.DarkOliveGreen, Color.Wheat })
            {
                bool Apply() => WindowsDesktop.DrawReversible(dc, shape, new Point(3, 5), new Point(24, 19), color);
                Assert.True(Apply());
                Assert.False(plain.SequenceEqual(Pixels()));
                Assert.True(Apply());
                Assert.Equal(plain, Pixels());
            }
        }
        finally { g.ReleaseHdc(dc); }
    }

    [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr dc, int x, int y);
}
