using System.Buffers.Binary;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.IO;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Region
{
    // GDI+ RegionData is a prefix tree of boolean operations and shape nodes.
    // It is distinct from the native GDI RGNDATA used by GetHrgn / FromHrgn.
    private const uint Version = 0xdbc01002;
    private const int RectangleNode = 0x10000000;
    private const int PathNode = 0x10000001;
    private const int EmptyNode = 0x10000002;
    private const int InfiniteNode = 0x10000003;

    public Region(RegionData rgnData)
    {
        ArgumentNullException.ThrowIfNull(rgnData);
        var data = rgnData.Data;
        if (data == null || data.Length < 20 || BinaryPrimitives.ReadInt32LittleEndian(data) != data.Length - 8
            || BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)) != RegionChecksum(data.AsSpan(8)))
            throw BadRegion();

        using var stream = new MemoryStream(data, writable: false);
        using var reader = new BinaryReader(stream);
        stream.Position = 8;
        try
        {
            ValidateVersion(reader.ReadUInt32());
            int others = reader.ReadInt32();
            if (others < 0 || others % 2 != 0 || others > (stream.Length - 20) / 4) throw BadRegion();
            using var decoded = Assemble(others + 1, () => ReadNode(reader));
            if (stream.Position != stream.Length) throw BadRegion();
            _region = new SKRegion(decoded._region);
            _isInfinite = decoded._isInfinite;
            _rectangle = decoded._rectangle;
            _combined = decoded._combined;
            _outline = (GraphicsPath?)decoded._outline?.Clone();
        }
        catch (EndOfStreamException ex) { throw new ArgumentException("Incomplete region data.", ex); }
    }

    private static ArgumentException BadRegion() => new("Invalid GDI+ region data.");

    private static void ValidateVersion(uint version)
    {
        if ((version & 0xfffff000) != (Version & 0xfffff000)) throw BadRegion();
    }

    private static (CombineMode Mode, Region? Value) ReadNode(BinaryReader reader)
    {
        int type = reader.ReadInt32();
        if (type is >= 1 and <= 5) return ((CombineMode)type, null);
        return (CombineMode.Replace, type switch
        {
            RectangleNode => new Region(new RectangleF(Number(reader), Number(reader), Number(reader), Number(reader))),
            InfiniteNode => new Region(),
            EmptyNode => new Region(new SKRegion(), false),
            PathNode => ReadPath(reader),
            _ => throw BadRegion(),
        });
    }

    // Iterate rather than recurse, since real regions can contain a long chain
    // of successive Exclude or Union operations.
    private static Region Assemble(int count, Func<(CombineMode Mode, Region? Value)> next)
    {
        var stack = new Stack<(CombineMode Operation, Region? Left)>();
        Region? completed = null;
        try
        {
            for (int i = 0; i < count; i++)
            {
                if (completed != null) throw BadRegion();
                var (mode, leaf) = next();
                if (leaf == null)
                {
                    stack.Push((mode, null));
                    continue;
                }

                completed = leaf;
                while (stack.TryPop(out var branch))
                {
                    if (branch.Left == null)
                    {
                        stack.Push((branch.Operation, completed));
                        completed = null;
                        break;
                    }
                    using var right = completed;
                    completed = branch.Left;
                    completed.Apply(right, branch.Operation);
                }
            }
            if (stack.Count != 0 || completed == null) throw BadRegion();
            var result = completed;
            completed = null;
            return result;
        }
        finally
        {
            completed?.Dispose();
            foreach (var branch in stack) branch.Left?.Dispose();
        }
    }

    private static float Number(BinaryReader reader)
    {
        float value = reader.ReadSingle();
        if (!float.IsFinite(value)) throw BadRegion();
        return value;
    }

    private static Region ReadPath(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        long end = reader.BaseStream.Position + length;
        if (length < 12 || end > reader.BaseStream.Length) throw BadRegion();
        ValidateVersion(reader.ReadUInt32());
        int count = reader.ReadInt32(), flags = reader.ReadInt32();
        bool compact = (flags & 0x4000) != 0;
        if (count < 0 || count > (length - 12) / (compact ? 5 : 9)) throw BadRegion();
        var points = new PointF[count];
        for (int i = 0; i < points.Length; i++)
            points[i] = compact ? new PointF(reader.ReadInt16(), reader.ReadInt16()) : new PointF(Number(reader), Number(reader));
        var types = reader.ReadBytes(count);
        if (end - reader.BaseStream.Position > 3) throw BadRegion();
        reader.BaseStream.Position = end;
        using var path = new GraphicsPath(points, types, (flags & 0x2000) != 0 ? FillMode.Winding : FillMode.Alternate);
        return new Region(path);
    }

    public RegionData GetRegionData()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        var shape = Capture();
        writer.Write(0L);
        writer.Write(Version);
        writer.Write(shape.Count - 1);
        foreach (var node in shape.Prefix())
        {
            writer.Write(node.Kind);
            if (node.Kind == RectangleNode)
            {
                writer.Write(node.Rect.X);
                writer.Write(node.Rect.Y);
                writer.Write(node.Rect.Width);
                writer.Write(node.Rect.Height);
            }
            else if (node.Kind == PathNode)
                WritePath(writer, node.Data!, node.FillMode);
        }
        var bytes = stream.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes, bytes.Length - 8);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), RegionChecksum(bytes.AsSpan(8)));
        return new RegionData(bytes);
    }

    private static void WritePath(BinaryWriter writer, PathData data, FillMode fillMode)
    {
        var points = data.Points!;
        var types = data.Types!;
        bool compact = points.Length > 0 && Array.TrueForAll(points, p => p.X == (short)p.X && p.Y == (short)p.Y);
        int pad = (-points.Length) & 3;
        writer.Write(checked(12 + points.Length * (compact ? 5 : 9) + pad));
        writer.Write(Version);
        writer.Write(points.Length);
        writer.Write((compact ? 0x4000 : 0) | (fillMode == FillMode.Winding ? 0x2000 : 0));
        foreach (var p in points)
        {
            if (compact) { writer.Write((short)p.X); writer.Write((short)p.Y); }
            else { writer.Write(p.X); writer.Write(p.Y); }
        }
        writer.Write(types);
        for (int i = 0; i < pad; i++) writer.Write((byte)0);
    }

    // The GDI+ file format uses reflected CRC-32 with a zero initial value and no final XOR.
    private static uint RegionChecksum(ReadOnlySpan<byte> bytes)
    {
        uint crc = 0;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0u);
        }
        return crc;
    }
}
