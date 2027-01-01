#if !NETFORMS_EXTERNAL_HOST
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;

namespace System.Windows.Forms;

public abstract partial class AxHost
{
    private sealed partial class OleSite
    {
        int IOleClientSite.SaveObject() { _host.MakeDirty(); return 0; }
        int IOleClientSite.GetMoniker(int assign, int kind, out IntPtr moniker) { moniker = IntPtr.Zero; return NotImplemented; }
        int IOleClientSite.GetContainer(out IntPtr container) { container = IntPtr.Zero; return NoInterface; }
        int IOleClientSite.ShowObject() { _host.Invalidate(); return 0; }
        int IOleClientSite.OnShowWindow(int show) => 0;
        int IOleClientSite.RequestNewObjectLayout() => NotImplemented;

        public int GetWindow(out IntPtr window)
        {
            window = _disposed ? IntPtr.Zero : _host.Handle;
            return window == IntPtr.Zero ? unchecked((int)0x80004005) : 0;
        }

        public int ContextSensitiveHelp(int enter) => NotImplemented;
        public int CanInPlaceActivate() => _disposed ? 1 : 0;

        public int OnInPlaceActivate()
        {
            if (!_inPlace)
            {
                _inPlace = true;
                _host.OnInPlaceActive();
            }
            return 0;
        }

        public int OnUIActivate() { _uiActive = true; return 0; }
        public int OnUIDeactivate(int undoable) { _uiActive = _host._editing = false; return 0; }
        public int OnInPlaceDeactivate() { _uiActive = _inPlace = _host._editing = false; return 0; }

        public int GetWindowContext(out IOleInPlaceFrame frame, out IntPtr document,
            out Rect position, out Rect clip, ref FrameInfo info)
        {
            frame = this;
            document = IntPtr.Zero;
            position = _position;
            clip = _clip;
            info = new FrameInfo { Size = Marshal.SizeOf<FrameInfo>(), Window = _host.OuterWindow };
            return 0;
        }

        public int Scroll(Size amount) => NotImplemented;
        public int DiscardUndoState() => 0;
        public int DeactivateAndUndo() { DeactivateUi(); return 0; }

        public int OnPosRectChange(ref Rect position)
        {
            if (_syncing || _disposed) return 0;
            int width = position.Right - position.Left;
            int height = position.Bottom - position.Top;
            if (width < 0 || height < 0) return InvalidArgument;
            _host.Size = new Size((int)Math.Round(width * 96d / _host.DeviceDpi),
                (int)Math.Round(height * 96d / _host.DeviceDpi));
            return 0;
        }

        int IOleInPlaceFrame.GetWindow(out IntPtr window)
        {
            window = _host.OuterWindow;
            if (window == IntPtr.Zero) return GetWindow(out window);
            return 0;
        }

        public int GetBorder(out Rect bounds) { bounds = default; return NotImplemented; }
        public int RequestBorderSpace(IntPtr borders) => unchecked((int)0x800401A1); // INPLACE_E_NOTOOLSPACE
        public int SetBorderSpace(IntPtr borders) => 0;
        public int SetActiveObject(IntPtr active, IntPtr name) => 0;
        public int InsertMenus(IntPtr menu, IntPtr widths) => NotImplemented;
        public int SetMenu(IntPtr menu, IntPtr holemenu, IntPtr active) => 0;
        public int RemoveMenus(IntPtr menu) => 0;
        public int SetStatusText(IntPtr text) => 0;
        public int EnableModeless(int enable) => 0;
        public int TranslateAccelerator(ref OleMessage message, ushort id) => 1;

        public int OnControlInfoChanged() => 0;
        public int LockInPlaceActive(int lockIt) => 0;
        public int GetExtendedControl(out IntPtr value) { value = IntPtr.Zero; return NotImplemented; }

        public int TransformCoords(ref Point hiMetric, ref PointF container, int flags)
        {
            if ((flags & 3) == 0) return InvalidArgument;
            if ((flags & 4) != 0)
                container = new PointF(hiMetric.X * (_host.DeviceDpi / 2540f), hiMetric.Y * (_host.DeviceDpi / 2540f));
            else if ((flags & 8) != 0)
                hiMetric = new Point(ToHiMetric(container.X), ToHiMetric(container.Y));
            else return InvalidArgument;
            return 0;
        }

        public int TranslateAccelerator(ref OleMessage message, int modifiers) => 1;
        public int OnFocus(int focus)
        {
            if (focus != 0 && !_disposed && !_host.Focused) _host.Focus();
            return 0;
        }

        public int ShowPropertyFrame()
        {
            if (!HasPages) return NotImplemented;
            _host.ShowPropertyPages();
            return 0;
        }

        // ActiveX controls obtain the container's ambient properties through IDispatch.
        public int GetTypeInfoCount(out int count) { count = 0; return 0; }
        public int GetTypeInfo(int index, int lcid, out IntPtr info) { info = IntPtr.Zero; return NotImplemented; }
        public int GetIdsOfNames(ref Guid iid, IntPtr names, int count, int lcid, IntPtr ids) => unchecked((int)0x80020006);

        public int Invoke(int id, ref Guid iid, int lcid, ushort flags, IntPtr args, IntPtr result,
            IntPtr exception, IntPtr errorArg)
        {
            const int Missing = unchecked((int)0x80020003); // DISP_E_MEMBERNOTFOUND
            if (result == IntPtr.Zero || (flags & 2) == 0 || _disposed) return Missing;
            object? value = id switch
            {
                -701 => unchecked((int)GetOleColorFromColor(_host.BackColor)),
                -702 => _host.Name,
                -703 => GetIFontDispFromFont(_host.Font),
                -704 => unchecked((int)GetOleColorFromColor(_host.ForeColor)),
                -705 => System.Globalization.CultureInfo.CurrentCulture.LCID,
                -706 or -711 or -712 or -713 or -733 => false,
                -709 or -714 or -715 => true,
                -710 => !_host.Enabled,
                -716 => (short)1,
                -732 => _host.RightToLeft,
                _ => null
            };
            if (value == null) return Missing;
            Marshal.GetNativeVariantForObject(value, result);
            return 0;
        }
    }
}
#endif
