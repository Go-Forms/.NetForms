using System;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using SkiaSharp;
using static System.Drawing.Imaging.MetafileRecords;

namespace System.Drawing.Imaging;

internal sealed partial class MetafilePlayer
{
    private void ReadObject(int flags, ReadOnlySpan<byte> d)
    {
        int id = flags & 255;
        if ((flags & 0x8000) != 0)
        {
            if (_chunks == null)
            {
                _chunkId = id;
                _chunks = new();
            }
            if (_chunkId != id || d.Length < 4 || _chunks.Length + d.Length > 256 * 1024 * 1024) throw Invalid();
            _chunks.Write(d[4..]);
            return;
        }
        if (_chunks != null)
        {
            if (_chunkId != id) throw Invalid();
            _chunks.Write(d);
            d = _chunks.GetBuffer().AsSpan(0, (int)_chunks.Length);
            _chunks.Dispose();
            _chunks = null;
        }
        _objects[id]?.Dispose();
        _objects[id] = ((flags >> 8) & 127) switch
        {
            1 when I32(d, 4) == 0 => new SolidBrush(Color.FromArgb(I32(d, 8))),
            2 => ReadPen(d),
            3 => ReadPath(d),
            5 => ReadImage(d),
            6 => ReadFont(d),
            _ => null
        };
    }

    private static Font ReadFont(ReadOnlySpan<byte> d)
    {
        int chars = Count(d, 20, 2, 24);
        if (chars > 1024 || F32(d, 4) is <= 0 or > 16384) throw Invalid();
        string family = Encoding.Unicode.GetString(d.Slice(24, chars * 2));
        return new Font(family, F32(d, 4), (FontStyle)I32(d, 12), (GraphicsUnit)I32(d, 8));
    }

    private static Pen? ReadPen(ReadOnlySpan<byte> d)
    {
        int flags = I32(d, 8);
        float width = F32(d, 16);
        int p = (flags & 1) != 0 ? 44 : 20;
        LineCap start = LineCap.Flat, end = LineCap.Flat;
        LineJoin join = LineJoin.Miter;
        DashStyle dash = DashStyle.Solid;
        float limit = 10, dashOffset = 0;
        if ((flags & 2) != 0) { start = (LineCap)I32(d, p); p += 4; }
        if ((flags & 4) != 0) { end = (LineCap)I32(d, p); p += 4; }
        if ((flags & 8) != 0) { join = (LineJoin)I32(d, p); p += 4; }
        if ((flags & 16) != 0) { limit = F32(d, p); p += 4; }
        if ((flags & 32) != 0) { dash = (DashStyle)I32(d, p); p += 4; }
        if ((flags & 64) != 0) p += 4;
        if ((flags & 128) != 0) { dashOffset = F32(d, p); p += 4; }
        if ((flags & 256) != 0) p += 4 + 4 * Count(d, p, 4, p + 4);
        if ((flags & 512) != 0) p += 4;
        if ((flags & 1024) != 0) p += 4 + 4 * Count(d, p, 4, p + 4);
        if ((flags & 2048) != 0) p += 4 + Count(d, p, 1, p + 4);
        if ((flags & 4096) != 0) p += 4 + Count(d, p, 1, p + 4);
        if (I32(d, p + 4) != 0) return null;
        return new Pen(Color.FromArgb(I32(d, p + 8)), width)
        {
            StartCap = start, EndCap = end, LineJoin = join, MiterLimit = limit,
            DashOffset = dashOffset, DashStyle = dash is >= DashStyle.Solid and < DashStyle.Custom ? dash : DashStyle.Solid
        };
    }

    private static GraphicsPath? ReadPath(ReadOnlySpan<byte> d)
    {
        int flags = I32(d, 8);
        if ((flags & 0x1800) != 0) return null; // compressed point types or relative coordinates
        bool compact = (flags & 0x4000) != 0;
        int stride = compact ? 4 : 8;
        var points = new PointF[Count(d, 4, stride + 1, 12)];
        for (int i = 0; i < points.Length; i++) points[i] = PointAt(d, 12 + stride * i, compact);
        return new GraphicsPath(points.AsSpan(), d.Slice(12 + stride * points.Length, points.Length));
    }

    private void CheckPixels(int width, int height)
    {
        _decodedPixels += (long)width * height;
        if (width <= 0 || height <= 0 || _decodedPixels > 64L * 1024 * 1024) throw Invalid();
    }

    private Bitmap? ReadImage(ReadOnlySpan<byte> d)
    {
        if (I32(d, 4) != 1) return null; // embedded metafiles may recurse
        if (I32(d, 24) == 1)
        {
            using var data = SKData.CreateCopy(d[28..]);
            using var codec = SKCodec.Create(data);
            if (codec == null) return null;
            CheckPixels(codec.Info.Width, codec.Info.Height);
            return new Bitmap(SKBitmap.Decode(codec) ?? throw Invalid());
        }

        int width = I32(d, 8), height = I32(d, 12), stride = I32(d, 16);
        var format = (PixelFormat)I32(d, 20);
        if (format is not (PixelFormat.Format32bppArgb or PixelFormat.Format32bppPArgb or
            PixelFormat.Format32bppRgb or PixelFormat.Format24bppRgb)) return null;
        CheckPixels(width, height);
        if ((long)stride * height > d.Length - 28 || stride < width * (Image.GetPixelFormatSize(format) / 8))
            throw Invalid();
        unsafe
        {
            fixed (byte* start = d) return new Bitmap(width, height, stride, format, (IntPtr)(start + 28));
        }
    }
}
