using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;

namespace NetForms.Platform.Avalonia;

/// <summary>Native OLE transfer, including when a form has not been shown yet.</summary>
internal sealed class WindowsClipboard : IPlatformClipboard
{
    internal static readonly WindowsClipboard Instance = new();
    private WeakReference<IDataObject>? _delayed;

    internal static bool Available => OperatingSystem.IsWindows()
        && Thread.CurrentThread.GetApartmentState() == ApartmentState.STA;

    public void Write(PlatformClipboardData? data, bool copy)
    {
        if (data != null && data.Source is not IDataObject)
            throw new ArgumentException("Expected an OLE data object.", nameof(data));

        int initialized = Initialize();
        try
        {
            var source = (IDataObject?)data?.Source;
            Marshal.ThrowExceptionForHR(OleSetClipboard(source));
            _delayed = null;
            if (source == null) return;

            // When there was no OLE message loop before this call, delayed
            // rendering would outlive the apartment that provides the data.
            if (copy || initialized == 0)
            {
                if (OleIsCurrentClipboard(source) == 0) Marshal.ThrowExceptionForHR(OleFlushClipboard());
            }
            else _delayed = new(source);
        }
        finally { OleUninitialize(); }
    }

    public PlatformClipboardData? Read(string? format, bool formatsOnly)
    {
        Initialize();
        try
        {
            if (_delayed != null && _delayed.TryGetTarget(out var original) && OleIsCurrentClipboard(original) == 0)
                return new PlatformClipboardData { Source = original };
            _delayed = null;
            Marshal.ThrowExceptionForHR(OleGetClipboard(out var source));
            return source == null ? null : new PlatformClipboardData { Source = source };
        }
        finally { OleUninitialize(); }
    }

    private static int Initialize()
    {
        int result = OleInitialize(IntPtr.Zero);
        Marshal.ThrowExceptionForHR(result);
        return result;
    }

    [DllImport("ole32.dll")] private static extern int OleInitialize(IntPtr reserved);
    [DllImport("ole32.dll")] private static extern void OleUninitialize();
    [DllImport("ole32.dll")] private static extern int OleSetClipboard([MarshalAs(UnmanagedType.Interface)] IDataObject? source);
    [DllImport("ole32.dll")] private static extern int OleGetClipboard([MarshalAs(UnmanagedType.Interface)] out IDataObject? source);
    [DllImport("ole32.dll")] private static extern int OleFlushClipboard();
    [DllImport("ole32.dll")] private static extern int OleIsCurrentClipboard([MarshalAs(UnmanagedType.Interface)] IDataObject source);
}
