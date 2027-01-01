#if !NETFORMS_EXTERNAL_HOST
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;

namespace System.Windows.Forms;

public abstract partial class AxHost
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        internal int Left, Top, Right, Bottom;
        internal Rect(Rectangle bounds) =>
            (Left, Top, Right, Bottom) = (bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FrameInfo
    {
        internal int Size, Mdi;
        internal IntPtr Window, Accelerator;
        internal int Accelerators;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OleMessage
    {
        internal IntPtr Window;
        internal int Id;
        internal IntPtr WParam, LParam;
        internal int Time;
        internal Point Point;
        internal int Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ControlInfo
    {
        internal int Size;
        internal IntPtr Accelerator;
        internal ushort Count;
        internal int Flags;
    }

    // Only the called prefix of each OLE vtable is declared. Keep inherited slots in order.
    [ComImport, Guid("00000112-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleObject
    {
        void SetClientSite(IOleClientSite? site);
        void GetClientSite(out IntPtr site);
        void SetHostNames([MarshalAs(UnmanagedType.LPWStr)] string app, [MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int Close(int options);
        void SetMoniker(int kind, IntPtr moniker);
        void GetMoniker(int assign, int kind, out IntPtr moniker);
        void InitFromData(IntPtr data, int create, int reserved);
        void GetClipboardData(int reserved, out IntPtr data);
        [PreserveSig] int DoVerb(int verb, IntPtr message, IOleClientSite site, int index, IntPtr parent, ref Rect position);
        void EnumVerbs(out IntPtr enumerator);
        void Update();
        void IsUpToDate();
        void GetUserClassID(out Guid id);
        void GetUserType(int form, out IntPtr text);
        [PreserveSig] int SetExtent(int aspect, ref Size size);
        [PreserveSig] int GetExtent(int aspect, out Size size);
        void Advise(IntPtr sink, out int connection);
        void Unadvise(int connection);
        void EnumAdvise(out IntPtr enumerator);
        [PreserveSig] int GetMiscStatus(int aspect, out int flags);
    }

    [ComImport, Guid("00000113-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleInPlaceObject
    {
        [PreserveSig] int GetWindow(out IntPtr window);
        [PreserveSig] int ContextSensitiveHelp(int enter);
        [PreserveSig] int InPlaceDeactivate();
        [PreserveSig] int UIDeactivate();
        [PreserveSig] int SetObjectRects(ref Rect position, ref Rect clip);
    }

    [ComImport, Guid("00000117-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleInPlaceActiveObject
    {
        [PreserveSig] int GetWindow(out IntPtr window);
        [PreserveSig] int ContextSensitiveHelp(int enter);
        [PreserveSig] int TranslateAccelerator(ref OleMessage message);
    }

    [ComImport, Guid("B196B288-BAB4-101A-B69C-00AA00341D07"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleControl
    {
        [PreserveSig] int GetControlInfo(ref ControlInfo info);
        [PreserveSig] int OnMnemonic(ref OleMessage message);
        [PreserveSig] int OnAmbientPropertyChange(int id);
        [PreserveSig] int FreezeEvents(int freeze);
    }

    [ComImport, Guid("B196B28B-BAB4-101A-B69C-00AA00341D07"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpecifyPropertyPages
    {
        [PreserveSig] int GetPages(out Pages pages);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Pages
    {
        internal uint Count;
        internal IntPtr Values;
    }

    [ComImport, Guid("0000010D-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IViewObject
    {
        [PreserveSig] int Draw(int aspect, int index, IntPtr aspectInfo, IntPtr target, IntPtr targetDC,
            IntPtr dc, ref Rect bounds, IntPtr windowBounds, IntPtr proceed, IntPtr state);
    }

    [ComImport, Guid("B196B28F-BAB4-101A-B69C-00AA00341D07"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IClassFactory2
    {
        void CreateInstance(IntPtr outer, ref Guid iid, out IntPtr result);
        void LockServer(int locked);
        void GetLicInfo(IntPtr info);
        void RequestLicKey(int reserved, out IntPtr key);
        void CreateInstanceLic(IntPtr outer, IntPtr reserved, ref Guid iid,
            [MarshalAs(UnmanagedType.BStr)] string key, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistStream
    {
        void GetClassID(out Guid id);
        [PreserveSig] int IsDirty();
        void Load(IStream stream);
        void Save(IStream stream, int clearDirty);
    }

    [ComImport, Guid("7FD52380-4E07-101B-AE2D-08002B2EC713"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistStreamInit
    {
        void GetClassID(out Guid id);
        [PreserveSig] int IsDirty();
        void Load(IStream stream);
        void Save(IStream stream, int clearDirty);
        void GetSizeMax(out long size);
        void InitNew();
    }

    [ComImport, Guid("0000010A-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistStorage
    {
        void GetClassID(out Guid id);
        [PreserveSig] int IsDirty();
        void InitNew(IntPtr storage);
        void Load(IntPtr storage);
        void Save(IntPtr storage, int sameAsLoad);
        void SaveCompleted(IntPtr storage);
        [PreserveSig] int HandsOffStorage();
    }

    [ComImport, Guid("00000118-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleClientSite
    {
        [PreserveSig] int SaveObject();
        [PreserveSig] int GetMoniker(int assign, int kind, out IntPtr moniker);
        [PreserveSig] int GetContainer(out IntPtr container);
        [PreserveSig] int ShowObject();
        [PreserveSig] int OnShowWindow(int show);
        [PreserveSig] int RequestNewObjectLayout();
    }

    [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleWindow
    {
        [PreserveSig] int GetWindow(out IntPtr window);
        [PreserveSig] int ContextSensitiveHelp(int enter);
    }

    [ComImport, Guid("00000119-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleInPlaceSite
    {
        [PreserveSig] int GetWindow(out IntPtr window);
        [PreserveSig] int ContextSensitiveHelp(int enter);
        [PreserveSig] int CanInPlaceActivate();
        [PreserveSig] int OnInPlaceActivate();
        [PreserveSig] int OnUIActivate();
        [PreserveSig] int GetWindowContext(out IOleInPlaceFrame frame, out IntPtr document,
            out Rect position, out Rect clip, ref FrameInfo info);
        [PreserveSig] int Scroll(Size amount);
        [PreserveSig] int OnUIDeactivate(int undoable);
        [PreserveSig] int OnInPlaceDeactivate();
        [PreserveSig] int DiscardUndoState();
        [PreserveSig] int DeactivateAndUndo();
        [PreserveSig] int OnPosRectChange(ref Rect position);
    }

    [ComImport, Guid("00000116-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleInPlaceFrame
    {
        [PreserveSig] int GetWindow(out IntPtr window);
        [PreserveSig] int ContextSensitiveHelp(int enter);
        [PreserveSig] int GetBorder(out Rect bounds);
        [PreserveSig] int RequestBorderSpace(IntPtr borders);
        [PreserveSig] int SetBorderSpace(IntPtr borders);
        [PreserveSig] int SetActiveObject(IntPtr active, IntPtr name);
        [PreserveSig] int InsertMenus(IntPtr menu, IntPtr widths);
        [PreserveSig] int SetMenu(IntPtr menu, IntPtr holemenu, IntPtr active);
        [PreserveSig] int RemoveMenus(IntPtr menu);
        [PreserveSig] int SetStatusText(IntPtr text);
        [PreserveSig] int EnableModeless(int enable);
        [PreserveSig] int TranslateAccelerator(ref OleMessage message, ushort id);
    }

    [ComImport, Guid("B196B289-BAB4-101A-B69C-00AA00341D07"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleControlSite
    {
        [PreserveSig] int OnControlInfoChanged();
        [PreserveSig] int LockInPlaceActive(int lockIt);
        [PreserveSig] int GetExtendedControl(out IntPtr value);
        [PreserveSig] int TransformCoords(ref Point hiMetric, ref PointF container, int flags);
        [PreserveSig] int TranslateAccelerator(ref OleMessage message, int modifiers);
        [PreserveSig] int OnFocus(int focus);
        [PreserveSig] int ShowPropertyFrame();
    }

    [ComImport, Guid("00020400-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAmbientDispatch
    {
        [PreserveSig] int GetTypeInfoCount(out int count);
        [PreserveSig] int GetTypeInfo(int index, int lcid, out IntPtr info);
        [PreserveSig] int GetIdsOfNames(ref Guid iid, IntPtr names, int count, int lcid, IntPtr ids);
        [PreserveSig] int Invoke(int id, ref Guid iid, int lcid, ushort flags, IntPtr args, IntPtr result,
            IntPtr exception, IntPtr errorArg);
    }
}
#endif
