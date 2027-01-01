using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Xunit;

namespace NetForms.Tests;

public sealed class AxHostTests
{
    private sealed class ComponentStub : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    private sealed class Wrapper : AxHost
    {
        public Wrapper() : base("758F5DED-7930-4E7F-8585-56A13A8D7D19") { }

        public readonly List<string> Calls = [];
        public bool Ready => PropsValid();
        public bool RejectSink { get; set; }
        public void AddAbout() => SetAboutBoxDelegate(() => Calls.Add("about"));
        public void Mouse()
        {
            RaiseOnMouseDown((short)3, 0, 1440f, 2540f);
            RaiseOnMouseUp((short)4, 0, 1440, 2540);
            RaiseOnMouseMove(new short[] { 1 }, new short[] { 0 }, new float[] { 720 }, new float[] { 150 });
        }
        protected override object CreateInstanceCore(Guid clsid)
        {
            Calls.Add(clsid.ToString("N"));
            return new ComponentStub();
        }

        protected override void AttachInterfaces() => Calls.Add(GetOcx() is ComponentStub ? "attach" : "missing");
        protected override void CreateSink()
        {
            Calls.Add("sink");
            if (RejectSink) throw new InvalidOperationException();
        }
        protected override void DetachSink() => Calls.Add(GetOcx() != null ? "detach" : "lost");
        protected override void OnInPlaceActive() => Calls.Add("active");

        public static uint OleColor(Color color) => GetOleColorFromColor(color);
        public static Color ColorValue(uint color) => GetColorFromOleColor(color);
        public static DateTime DateValue(DateTime time) => GetTimeFromOADate(GetOADateFromTime(time));
        public static Image? Picture(Bitmap bitmap, bool dispatch) => dispatch
            ? GetPictureFromIPictureDisp(GetIPictureDispFromPicture(bitmap))
            : GetPictureFromIPicture(GetIPictureFromPicture(bitmap));
        public static Font? Typeface(Font font, bool dispatch) => dispatch
            ? GetFontFromIFontDisp(GetIFontDispFromFont(font))
            : GetFontFromIFont(GetIFontFromFont(font));
    }

    [Fact]
    public void InitializationAndDisposalRunExactlyOnceInWrapperOrder()
    {
        TestPlatform.Install();
        using var parent = new UserControl();
        using var host = new Wrapper();
        host.BeginInit();
        parent.Controls.Add(host);
        Assert.Same(parent, host.ContainingControl);
        var descriptor = (ICustomTypeDescriptor)host;
        Assert.Equal("Text", descriptor.GetDefaultProperty()?.Name);
        Assert.Equal("Enter", descriptor.GetDefaultEvent()?.Name);
        Assert.False(descriptor.GetProperties()["Enabled"]!.IsBrowsable);
        Assert.Null(host.GetOcx());
        Assert.False(host.Ready);
        Assert.False(host.HasAboutBox);
        host.EndInit();
        host.CreateControl();
        host.CreateControl();
        Assert.True(host.Ready);
        var instance = Assert.IsType<ComponentStub>(host.GetOcx());
        host.AddAbout();
        Assert.True(host.HasAboutBox);
        host.ShowAboutBox();
        host.InvokeEditMode();
        Assert.True(host.EditMode);
        host.Dispose();
        host.Dispose();
        Assert.True(instance.Disposed);
        Assert.Null(host.GetOcx());
        Assert.False(host.Ready);
        Assert.Equal(new[] { "758f5ded79304e7f858556a13a8d7d19", "attach", "sink", "active", "about", "detach" }, host.Calls);
    }

    [Fact]
    public void PreviewAndFailedActivationDoNotKeepALiveObject()
    {
        TestPlatform.Install();
        using var preview = new Wrapper { IsPreview = true };
        preview.BeginInit();
        preview.CreateControl();
        preview.EndInit();
        Assert.Empty(preview.Calls);
        using var failure = new Wrapper { RejectSink = true };
        Assert.Throws<InvalidOperationException>(failure.CreateControl);
        Assert.False(failure.Ready);
        Assert.Null(failure.GetOcx());
        Assert.Equal("detach", failure.Calls[^1]);
    }

    [Fact]
    public void MouseSinkUsesTwipsForFloatingPointAndPixelsForIntegerCoordinates()
    {
        TestPlatform.Install();
        using var host = new Wrapper();
        var mouse = new List<MouseEventArgs>();
        ((Control)host).MouseDown += (_, e) => mouse.Add(e);
        ((Control)host).MouseMove += (_, e) => mouse.Add(e);
        ((Control)host).MouseUp += (_, e) => mouse.Add(e);
        Assert.Throws<NotSupportedException>(() => host.MouseDown += (_, _) => { });
        host.Mouse();
        Assert.Equal(MouseButtons.Left | MouseButtons.Right, mouse[0].Button);
        Assert.Equal(new Point(96, 169), mouse[0].Location);
        Assert.Equal(MouseButtons.Middle, mouse[1].Button);
        Assert.Equal(new Point(1440, 2540), mouse[1].Location);
        Assert.Equal(new Point(48, 10), mouse[2].Location);
        Assert.All(mouse, e => Assert.Equal(1, e.Clicks));
    }

    [Fact]
    public void SerializedStateMatchesWinFormsResourcesIncludingUnicodeLicense()
    {
        byte[] expected = Convert.FromHexString("01000000010000000103000000D0BBD0B8D1860000000003000000181122");
        var converter = new AxHost.StateConverter();
        using var input = new MemoryStream([3, 0, 0, 0, 24, 17, 34]);
        using var state = new AxHost.State(input, 1, true, "лиц");
        Assert.False(input.CanRead);
        Assert.Equal(expected, (byte[])converter.ConvertTo(state, typeof(byte[]))!);
        using var restored = Assert.IsType<AxHost.State>(converter.ConvertFrom(expected));
        Assert.Equal(expected, (byte[])converter.ConvertTo(restored, typeof(byte[]))!);
        Assert.Empty((byte[])converter.ConvertTo(null, typeof(byte[]))!);
        Assert.Throws<EndOfStreamException>(() => converter.ConvertFrom(expected[..10]));
        var oversized = (byte[])expected.Clone();
        BitConverter.GetBytes(int.MaxValue).CopyTo(oversized, 9);
        Assert.Throws<EndOfStreamException>(() => converter.ConvertFrom(oversized));
    }

    [Fact]
    public void OcxStateIsReadableAsAPreserializedFormResource()
    {
        using var input = new MemoryStream([3, 0, 0, 0, 24, 17, 34]);
        using var state = new AxHost.State(input, 1, true, "лиц");
        const string key = "widget.OcxState";
        var text = NetForms.Design.Serialization.ResxWriter.Update(null,
            new Dictionary<string, object> { [key] = state }, Array.Empty<string>());
        var manager = NetForms.Design.Serialization.ResxResources.Parse(text!, "MainForm.resx", _ => null);
        using var copy = Assert.IsType<AxHost.State>(manager.GetObject(key));
        Assert.Equal(state.Serialize(), copy.Serialize());
    }

    [Fact]
    public void OleValuesRoundTripThroughTheAutomationInterfaces()
    {
        Assert.Equal(0x00ff0000u, Wrapper.OleColor(Color.Blue));
        Assert.Equal(0x80000005u, Wrapper.OleColor(SystemColors.Window));
        Assert.Equal(SystemColors.Window, Wrapper.ColorValue(0x80000005));
        var date = new DateTime(2026, 9, 20, 10, 15, 47, 150);
        Assert.Equal(date, Wrapper.DateValue(date));
        using var bitmap = new Bitmap(4, 5);
        bitmap.SetPixel(1, 2, Color.Red);
        using var font = new Font("Arial", 12, FontStyle.Bold | FontStyle.Italic | FontStyle.Underline);
        foreach (bool dispatch in new[] { false, true })
        {
            using var picture = Assert.IsType<Bitmap>(Wrapper.Picture(bitmap, dispatch));
            Assert.Equal(bitmap.Size, picture.Size);
            Assert.Equal(Color.Red.ToArgb(), picture.GetPixel(1, 2).ToArgb());
            using var copy = Assert.IsType<Font>(Wrapper.Typeface(font, dispatch));
            Assert.Equal(font.Style, copy.Style);
            Assert.Equal(font.SizeInPoints, copy.SizeInPoints);
        }
    }

    [Guid("1B907CE2-47B0-4498-BC6A-D8133A1A207E")]
    private interface IChanged { void Changed(); }

    private sealed class EventSink : IChanged
    {
        internal int Calls { get; private set; }
        public void Changed() => Calls++;
    }

    private sealed class EventSource : IConnectionPointContainer, IConnectionPoint
    {
        private IChanged? _sink;
        public int Unsubscribed { get; private set; }
        public void Fire() => _sink?.Changed();
        public void EnumConnectionPoints(out IEnumConnectionPoints ppEnum) => throw new NotSupportedException();
        public void FindConnectionPoint(ref Guid riid, out IConnectionPoint? ppCP) =>
            ppCP = riid == typeof(IChanged).GUID ? this : null;
        public void GetConnectionInterface(out Guid pIID) => pIID = typeof(IChanged).GUID;
        public void GetConnectionPointContainer(out IConnectionPointContainer ppCPC) => ppCPC = this;
        public void Advise(object pUnkSink, out int pdwCookie) { _sink = (IChanged)pUnkSink; pdwCookie = 9; }
        public void Unadvise(int dwCookie)
        {
            Assert.Equal(9, dwCookie);
            _sink = null;
            Unsubscribed++;
        }
        public void EnumConnections(out IEnumConnections ppEnum) => throw new NotSupportedException();
    }

    [Fact]
    public void ConnectionPointUsesTheInterfaceIdAndDisconnectsOnlyOnce()
    {
        var source = new EventSource();
        var sink = new EventSink();
        var cookie = new AxHost.ConnectionPointCookie(source, sink, typeof(IChanged));
        source.Fire();
        cookie.Disconnect();
        cookie.Disconnect();
        source.Fire();
        Assert.Equal(1, sink.Calls);
        Assert.Equal(1, source.Unsubscribed);
        Assert.Throws<InvalidCastException>(() => new AxHost.ConnectionPointCookie(source, new object(), typeof(IChanged)));
    }
}
