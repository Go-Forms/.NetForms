using System;
using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using NetForms.Platform;

namespace System.Windows.Forms;

public sealed partial class Cursor
{
    private readonly byte[]? _source;
    private readonly bool _borrowed;
    private WindowsBitmap.IconHandle? _handle;
    private Point _hotSpot;
    private byte[]? _png;
    private bool _disposed;

    private string Identity => Name == "Arrow" ? "Default" : Name;
    internal bool IsCustom => _source != null || _borrowed;

    internal byte[] Source => _source != null ? (byte[])_source.Clone()
        : throw new FormatException("Only a cursor loaded from a stream or file has cursor data.");

    // A CUR directory has the same layout as ICO, except that two fields hold the
    // hot spot instead of the planes and bit depth. Select the image closest to 32×32.
    private static (Bitmap Image, Point HotSpot) Decode(byte[] source)
    {
        static ArgumentException Invalid() => new("Invalid cursor data.", "stream");
        static int Dimension(byte b) => b == 0 ? 256 : b;
        var data = source.AsSpan();
        if (data.Length < 22 || data[0] != 0 || data[1] != 0 || data[2] is not (1 or 2) || data[3] != 0)
            throw Invalid();
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
        if (count < 1 || data.Length < 6 + count * 16) throw Invalid();
        int best = 6, distance = int.MaxValue;
        for (int i = 0; i < count; i++)
        {
            int index = 6 + 16 * i;
            int delta = Math.Abs(Dimension(data[index]) - 32) + Math.Abs(Dimension(data[index + 1]) - 32);
            if (delta < distance) (best, distance) = (index, delta);
        }
        var entry = data.Slice(best, 16);
        int size = BinaryPrimitives.ReadInt32LittleEndian(entry[8..]);
        int offset = BinaryPrimitives.ReadInt32LittleEndian(entry[12..]);
        if (offset < 6 + count * 16 || size <= 0 || offset > data.Length - size) throw Invalid();
        var hotSpot = Point.Empty;
        var icon = new byte[22 + size];
        icon[2] = icon[4] = 1;
        entry.CopyTo(icon.AsSpan(6));
        BinaryPrimitives.WriteInt32LittleEndian(icon.AsSpan(18), 22);
        if (data[2] == 2)
        {
            hotSpot = new Point(BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]),
                BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]));
            BinaryPrimitives.WriteUInt16LittleEndian(icon.AsSpan(10), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(icon.AsSpan(12), 32);
        }

        data.Slice(offset, size).CopyTo(icon.AsSpan(22));
        using var buffer = new MemoryStream(icon, writable: false);
        try
        {
            using var decoded = new Icon(buffer);
            return (decoded.ToBitmap(), hotSpot);
        }
        catch (ArgumentException) { throw Invalid(); }
    }

    private void LoadSystemImage()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_image == null && OperatingSystem.IsWindows() && Handle is var handle && handle != IntPtr.Zero)
            _image = WindowsBitmap.ReadIcon(handle, out _hotSpot);
    }

    public IntPtr Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_handle != null) return _handle.DangerousGetHandle();
#if !NETFORMS_EXTERNAL_HOST
            if (OperatingSystem.IsWindows())
            {
                if (IsCustom && _image != null)
                    _handle = new WindowsBitmap.IconHandle(WindowsBitmap.CreateIcon(_image, _hotSpot), true);
                else
                {
                    int id = Name switch
                    {
                        "IBeam" => 32513, "Wait" => 32514, "Cross" => 32515, "UpArrow" => 32516,
                        "SizeNWSE" or "PanNW" or "PanSE" => 32642,
                        "SizeNESW" or "PanNE" or "PanSW" => 32643,
                        "SizeWE" or "VSplit" or "PanEast" or "PanWest" or "NoMoveHoriz" => 32644,
                        "SizeNS" or "HSplit" or "PanNorth" or "PanSouth" or "NoMoveVert" => 32645,
                        "SizeAll" or "NoMove2D" => 32646, "No" => 32648, "Hand" => 32649,
                        "AppStarting" => 32650, "Help" => 32651, _ => 32512
                    };
                    _handle = new WindowsBitmap.IconHandle(LoadCursorW(IntPtr.Zero, (IntPtr)id), false);
                }
                return _handle.DangerousGetHandle();
            }
#endif
            return IntPtr.Zero;
        }
    }

    public IntPtr CopyHandle()
    {
#if !NETFORMS_EXTERNAL_HOST
        if (OperatingSystem.IsWindows()) return CopyIcon(Handle);
#endif
        return IntPtr.Zero;
    }

    internal void Apply(IPlatformWindow? window)
    {
        if (window == null) return;
        if (IsCustom && _image != null && !_disposed)
        {
            if (_png == null)
            {
                using var buffer = new MemoryStream();
                _image.Save(buffer, ImageFormat.Png);
                _png = buffer.ToArray();
            }
            window.SetCursor(_png, _hotSpot);
        }
        else window.SetCursor(_disposed ? "Default" : Name);
    }

#if !NETFORMS_EXTERNAL_HOST
    [DllImport("user32.dll")] private static extern IntPtr LoadCursorW(IntPtr instance, IntPtr resource);
    [DllImport("user32.dll")] private static extern IntPtr CopyIcon(IntPtr handle);
#endif
}
