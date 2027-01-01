using System;
using System.IO;
using System.Runtime.InteropServices;

namespace System.Drawing.Imaging;

public sealed partial class Metafile
{
    public Metafile(IntPtr henhmetafile, bool deleteEmf) : this(ReadHandle(henhmetafile, null))
    {
        if (deleteEmf) DeleteEnhMetaFile(henhmetafile);
    }

    public Metafile(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader) : this(hmetafile, wmfHeader, false) { }

    public Metafile(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader, bool deleteWmf)
        : this(ReadHandle(hmetafile, wmfHeader ?? throw new ArgumentNullException(nameof(wmfHeader))))
    {
        if (deleteWmf) DeleteMetaFile(hmetafile);
    }

    public static MetafileHeader GetMetafileHeader(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader) =>
        MetafileRecords.Read(ReadHandle(hmetafile, wmfHeader ?? throw new ArgumentNullException(nameof(wmfHeader))), []);

    public static MetafileHeader GetMetafileHeader(IntPtr henhmetafile) =>
        MetafileRecords.Read(ReadHandle(henhmetafile, null), []);

    private static byte[] ReadHandle(IntPtr handle, WmfPlaceableFileHeader? place)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        uint count = place == null ? GetEnhMetaFileBits(handle, 0, null) : GetMetaFileBitsEx(handle, 0, null);
        if (count == 0 || count > Array.MaxLength - 22) throw new ArgumentException("Invalid metafile handle.");
        var data = new byte[count];
        if (place == null)
        {
            if (GetEnhMetaFileBits(handle, count, data) != count) throw MetafileRecords.Invalid();
            return data;
        }
        if (GetMetaFileBitsEx(handle, count, data) != count) throw MetafileRecords.Invalid();
        using var buffer = new MemoryStream(22 + data.Length);
        using var writer = new BinaryWriter(buffer);
        writer.Write(place.Key);
        writer.Write(place.Hmf);
        writer.Write(place.BboxLeft);
        writer.Write(place.BboxTop);
        writer.Write(place.BboxRight);
        writer.Write(place.BboxBottom);
        writer.Write(place.Inch);
        writer.Write(place.Reserved);
        writer.Write(place.Checksum);
        writer.Write(data);
        return buffer.ToArray();
    }

    /// <summary>The caller owns the returned handle and releases it with DeleteEnhMetaFile.</summary>
    public IntPtr GetHenhmetafile()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var header = GetMetafileHeader();
        if (_data == null) throw new InvalidOperationException("The recording is not complete.");
        IntPtr handle;
        if (header.IsWmf())
        {
            int prefix = header.IsWmfPlaceable() ? 22 : 0;
            unsafe
            {
                fixed (byte* p = _data)
                    handle = SetWinMetaFileBits((uint)(_data.Length - prefix), (IntPtr)(p + prefix), IntPtr.Zero, IntPtr.Zero);
            }
        }
        else handle = SetEnhMetaFileBits((uint)_data.Length, _data);
        return handle != IntPtr.Zero ? handle : throw new ExternalException("Could not create an enhanced metafile.");
    }

    [DllImport("gdi32.dll")] private static extern uint GetEnhMetaFileBits(IntPtr handle, uint size, [Out] byte[]? data);
    [DllImport("gdi32.dll")] private static extern uint GetMetaFileBitsEx(IntPtr handle, uint size, [Out] byte[]? data);
    [DllImport("gdi32.dll")] private static extern IntPtr SetEnhMetaFileBits(uint size, byte[] data);
    [DllImport("gdi32.dll")] private static extern IntPtr SetWinMetaFileBits(uint size, IntPtr data, IntPtr hdc, IntPtr picture);
    [DllImport("gdi32.dll")] private static extern bool DeleteEnhMetaFile(IntPtr handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteMetaFile(IntPtr handle);
}
