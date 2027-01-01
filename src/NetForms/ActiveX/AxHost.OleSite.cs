#if !NETFORMS_EXTERNAL_HOST
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;

namespace System.Windows.Forms;

public abstract partial class AxHost
{
    [SupportedOSPlatform("windows")]
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed partial class OleSite : IObjectSite, IOleClientSite, IOleWindow, IOleInPlaceSite,
        IOleInPlaceFrame, IOleControlSite, IAmbientDispatch
    {
        private const int NotImplemented = unchecked((int)0x80004001);
        private const int NoInterface = unchecked((int)0x80004002);
        private const int InvalidArgument = unchecked((int)0x80070057);
        private const int Content = 1;
        private readonly AxHost _host;
        private object? _instance;
        private IOleObject? _ole;
        private IntPtr _parent;
        private Rect _position, _clip;
        private Size _size;
        private bool _initialized, _sited, _inPlace, _uiActive, _syncing, _disposed;

        internal OleSite(AxHost host)
        {
            _host = host;
            int result = OleInitialize(IntPtr.Zero);
            if (result == unchecked((int)0x80010106))
                throw new System.Threading.ThreadStateException("ActiveX controls require an STA thread.");
            Marshal.ThrowExceptionForHR(result);
        }

        internal object Create(Guid classId, string? license)
        {
            if (string.IsNullOrEmpty(license))
                return _instance = Activator.CreateInstance(Type.GetTypeFromCLSID(classId, throwOnError: true)!)!;

            var iid = typeof(IClassFactory2).GUID;
            Marshal.ThrowExceptionForHR(CoGetClassObject(ref classId, 5, IntPtr.Zero, ref iid, out var factory));
            try
            {
                var unknown = new Guid("00000000-0000-0000-C000-000000000046");
                factory.CreateInstanceLic(IntPtr.Zero, IntPtr.Zero, ref unknown, license, out var instance);
                return _instance = instance;
            }
            finally { Marshal.ReleaseComObject(factory); }
        }

        public void Initialize(object instance, State? state)
        {
            _instance = instance;
            _ole = (IOleObject)instance;
            bool first = _ole.GetMiscStatus(Content, out int flags) >= 0 && (flags & 0x20000) != 0;
            if (first) SetSite();
            if (state == null) InitNew();
            else Load(state);
            if (!first) SetSite();
            _ole.SetHostNames(AppDomain.CurrentDomain.FriendlyName, _host.Name);
            Marshal.ThrowExceptionForHR(OleSetContainedObject(instance, true));
            _initialized = true;
        }

        private void SetSite()
        {
            _ole!.SetClientSite(this);
            _sited = true;
        }

        public void SetBounds(IntPtr parent, Rectangle bounds, Rectangle clip, bool show, bool enabled)
        {
            if (!_initialized || _syncing || _disposed) return;
            _syncing = true;
            try
            {
                var window = _host.Handle;
                if (window == IntPtr.Zero) return;
                _position = new Rect(new Rectangle(Point.Empty, bounds.Size));
                _clip = new Rect(clip);
                bool visible = parent != IntPtr.Zero && show && clip.Width > 0 && clip.Height > 0;
                if (_parent != parent)
                {
                    if (_inPlace) Deactivate();
                    if (GetParent(window) != parent)
                        SetParent(window, parent == IntPtr.Zero ? (IntPtr)(-3) : parent);
                    _parent = parent;
                }

                EnableWindow(window, enabled);
                SetWindowPos(window, IntPtr.Zero, bounds.Left, bounds.Top, bounds.Width, bounds.Height,
                    0x14 | (visible ? 0x40 : 0x80)); // NOZORDER | NOACTIVATE | SHOWWINDOW/HIDEWINDOW
                if (_size != bounds.Size)
                {
                    _size = bounds.Size;
                    var size = new Size(ToHiMetric(bounds.Width), ToHiMetric(bounds.Height));
                    _ole!.SetExtent(Content, ref size);
                }
                if (visible && !_inPlace) DoVerb(-5); // OLEIVERB_INPLACEACTIVATE
                if (_inPlace && _instance is IOleInPlaceObject inPlace)
                    inPlace.SetObjectRects(ref _position, ref _clip);
            }
            finally { _syncing = false; }
        }

        private int ToHiMetric(float pixels) => (int)Math.Round(pixels * 2540.0 / _host.DeviceDpi);

        public void DoVerb(int verb)
        {
            var position = _position;
            Marshal.ThrowExceptionForHR(_ole!.DoVerb(verb, IntPtr.Zero, this, 0, _host.Handle, ref position));
        }

        public void AmbientChanged(int id)
        {
            if (_instance is IOleControl control) control.OnAmbientPropertyChange(id);
        }

        public bool Translate(ref Message msg)
        {
            if (!_inPlace || _instance is not IOleInPlaceActiveObject active) return false;
            var native = new OleMessage { Window = msg.HWnd, Id = msg.Msg, WParam = msg.WParam, LParam = msg.LParam };
            return active.TranslateAccelerator(ref native) == 0;
        }

        public bool Mnemonic(char key)
        {
            if (!_inPlace || _instance is not IOleControl control) return false;
            var info = new ControlInfo { Size = Marshal.SizeOf<ControlInfo>() };
            if (control.GetControlInfo(ref info) < 0 || info.Count == 0) return false;
            var msg = new OleMessage { Id = 0x0106, WParam = key, Window = _host.Handle };
            if (!IsAccelerator(info.Accelerator, info.Count, ref msg, out _)) return false;
            return control.OnMnemonic(ref msg) == 0;
        }

        public void Focus()
        {
            if (_inPlace && !_uiActive) DoVerb(-4);
        }

        public void DeactivateUi()
        {
            if (!_uiActive) return;
            _uiActive = false;
            (_instance as IOleInPlaceObject)?.UIDeactivate();
        }

        private void Deactivate()
        {
            DeactivateUi();
            if (!_inPlace) return;
            _inPlace = false;
            (_instance as IOleInPlaceObject)?.InPlaceDeactivate();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                Deactivate();
                _ole?.Close(1); // OLECLOSE_NOSAVE
                if (_sited) _ole?.SetClientSite(null);
            }
            catch (Exception ex) when (ex is COMException or InvalidComObjectException) { }
            finally
            {
                _ole = null;
                try
                {
                    if (_instance != null && Marshal.IsComObject(_instance)) Marshal.ReleaseComObject(_instance);
                    _instance = null;
                    ReleaseStorage();
                }
                finally { OleUninitialize(); }
            }
        }

        [DllImport("ole32.dll")] private static extern int OleInitialize(IntPtr reserved);
        [DllImport("ole32.dll")] private static extern void OleUninitialize();
        [DllImport("ole32.dll")] private static extern int OleSetContainedObject([MarshalAs(UnmanagedType.IUnknown)] object obj, bool contained);
        [DllImport("ole32.dll")] private static extern int CoGetClassObject(ref Guid id, int context, IntPtr reserved, ref Guid iid, out IClassFactory2 factory);
        [DllImport("ole32.dll")] private static extern bool IsAccelerator(IntPtr table, int count, ref OleMessage message, out ushort cmd);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr SetParent(IntPtr window, IntPtr parent);
        [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr window, bool enabled);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);
    }
}
#endif
