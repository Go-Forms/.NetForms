using System.ComponentModel;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Region
{
    // GDI's RGNDATAHEADER is four DWORDs and an enclosing RECT, then sorted,
    // non-overlapping RECTs. The snapshot never owns the caller's region handle.
    private const int RegionHeaderSize = 32;
    private const int RectangleSize = 16;

    private static void CheckGdi()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Native region handles require Windows.");
    }

    public static Region FromHrgn(IntPtr hrgn)
    {
        CheckGdi();
        uint length = GetRegionData(hrgn, 0, null);
        if (length < RegionHeaderSize || length > int.MaxValue || length % sizeof(int) != 0)
            throw new ArgumentException("The handle does not identify a region.");
        var data = new int[length / sizeof(int)];
        if (GetRegionData(hrgn, length, data) != length || data[0] != RegionHeaderSize || data[1] != 1
            || data[2] < 0 || data[2] > (length - RegionHeaderSize) / RectangleSize)
            throw new ArgumentException("Invalid region data.");
        var region = new SKRegion();
        for (int i = 0, index = 8; i < data[2]; i++, index += 4)
            region.Op(new SKRectI(data[index], data[index + 1], data[index + 2], data[index + 3]), SKRegionOperation.Union);
        return new Region(region, false);
    }

    /// <summary>Creates a region in the device coordinates of g. Release nonzero handles with ReleaseHrgn.</summary>
    public IntPtr GetHrgn(Graphics g)
    {
        ArgumentNullException.ThrowIfNull(g);
        CheckGdi();
        if (_isInfinite) return IntPtr.Zero;
        using var matrix = g.Transform;
        if (matrix.IsIdentity) return CreateNativeRegion();
        using var transformed = Clone();
        transformed.Transform(matrix);
        return transformed.CreateNativeRegion();
    }

    private IntPtr CreateNativeRegion()
    {
        var b = _region.Bounds;
        IntPtr result;
        if (_region.IsEmpty || _region.IsRect)
            result = CreateRectRgn(b.Left, b.Top, b.Right, b.Bottom);
        else
        {
            var data = new System.Collections.Generic.List<int> { RegionHeaderSize, 1, 0, 0, b.Left, b.Top, b.Right, b.Bottom };
            using var it = _region.CreateRectIterator();
            while (it.Next(out var r))
            {
                data.Add(r.Left);
                data.Add(r.Top);
                data.Add(r.Right);
                data.Add(r.Bottom);
            }
            data[2] = (data.Count - 8) / 4;
            data[3] = checked(data[2] * RectangleSize);
            result = ExtCreateRegion(IntPtr.Zero, checked(data.Count * sizeof(int)), data.ToArray());
        }
        if (result == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        return result;
    }

    public void ReleaseHrgn(IntPtr regionHandle)
    {
        if (regionHandle == IntPtr.Zero) throw new ArgumentNullException(nameof(regionHandle));
        CheckGdi();
        if (!WindowsBitmap.DeleteObject(regionHandle)) throw new ArgumentException("Invalid region handle.", nameof(regionHandle));
    }

    internal static bool ContainsNativePoint(IntPtr hrgn, Point point)
    {
        CheckGdi();
        return PtInRegion(hrgn, point.X, point.Y);
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr ExtCreateRegion(IntPtr transform, int count, [In] int[] data);

    [DllImport("gdi32.dll")]
    private static extern uint GetRegionData(IntPtr region, uint count, [Out] int[]? data);

    [DllImport("gdi32.dll")]
    private static extern bool PtInRegion(IntPtr region, int x, int y);
}
