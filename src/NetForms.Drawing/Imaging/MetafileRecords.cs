using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Record = System.Drawing.Imaging.EmfPlusRecordType;

namespace System.Drawing.Imaging;

/// <summary>Offsets refer to the immutable file. No pointers from a metafile are dereferenced.</summary>
internal readonly record struct MetafileRecord(Record Type, int Flags, int Start, int Length);

internal static class MetafileRecords
{
    internal const int EmfSignature = 0x464D4520;
    internal const int PlusSignature = 0x2B464D45;
    internal const int PlusVersion = unchecked((int)0xDBC01002);

    internal static ArgumentException Invalid() => new("Invalid metafile record.");

    internal static bool Recognizes(ReadOnlySpan<byte> data) =>
        (data.Length >= 44 && I32(data, 0) == 1 && I32(data, 40) == EmfSignature) ||
        (data.Length >= 18 && (I32(data, 0) == WmfPlaceableFileHeader.Signature ||
            (I16(data, 0) is 1 or 2 && I16(data, 2) == 9 && I16(data, 4) is 0x100 or 0x300)));

    internal static int I32(ReadOnlySpan<byte> buffer, int offset)
    {
        if (offset < 0 || offset > buffer.Length - 4) throw Invalid();
        return BinaryPrimitives.ReadInt32LittleEndian(buffer[offset..]);
    }

    internal static short I16(ReadOnlySpan<byte> buffer, int offset)
    {
        if (offset < 0 || offset > buffer.Length - 2) throw Invalid();
        return BinaryPrimitives.ReadInt16LittleEndian(buffer[offset..]);
    }

    internal static float F32(ReadOnlySpan<byte> buffer, int offset)
    {
        float value = BitConverter.Int32BitsToSingle(I32(buffer, offset));
        return float.IsFinite(value) ? value : throw Invalid();
    }

    private static void Add(List<MetafileRecord> records, Record type, int flags, int start, int length)
    {
        if (records.Count >= 1_000_000) throw Invalid();
        records.Add(new(type, flags, start, length));
    }

    internal static MetafileHeader Read(ReadOnlySpan<byte> file, List<MetafileRecord> records)
    {
        if (!Recognizes(file)) throw Invalid();
        if (I32(file, 0) != 1) return ReadWmf(file, records);

        int length = I32(file, 48);
        if (length > file.Length || length < 88 || I32(file, 4) < 88) throw Invalid();
        float dx = Dpi(I32(file, 72), I32(file, 80)), dy = Dpi(I32(file, 76), I32(file, 84));
        double left = I32(file, 24), top = I32(file, 28);
        var frame = new RectangleF(
            (float)(left * dx / 2540), (float)(top * dy / 2540),
            (float)((I32(file, 32) - left) * dx / 2540 + 1), (float)((I32(file, 36) - top) * dy / 2540 + 1));
        if (frame.Width < 1 || frame.Height < 1)
            frame = new RectangleF(I32(file, 8), I32(file, 12),
                I32(file, 16) - (float)I32(file, 8) + 1, I32(file, 20) - (float)I32(file, 12) + 1);

        int version = I32(file, 44), logicalX = 0, logicalY = 0, plusSize = 0;
        var kind = MetafileType.Emf;
        bool display = false, inGdi = true;
        for (int p = 0; p < length;)
        {
            var type = (Record)I32(file, p);
            int size = I32(file, p + 4);
            if (size < 8 || size > length - p || (size & 3) != 0) throw Invalid();

            if (type == Record.EmfGdiComment && size >= 16 && I32(file, p + 12) == PlusSignature)
            {
                // In dual files the GDI fallback copies must not be drawn over the EMF+ data.
                int count = I32(file, p + 8);
                if (count < 4 || count > size - 12) throw Invalid();
                int end = p + 12 + count;
                for (int q = p + 16; q < end;)
                {
                    if (end - q < 12) throw Invalid();
                    var plus = (Record)(ushort)I16(file, q);
                    int flags = (ushort)I16(file, q + 2);
                    int bytes = I32(file, q + 4), dataSize = I32(file, q + 8);
                    if (bytes < 12 || bytes > end - q || (bytes & 3) != 0 || (uint)dataSize > bytes - 12)
                        throw Invalid();
                    if (plus == Record.Header)
                    {
                        if (dataSize < 16 || plusSize != 0) throw Invalid();
                        kind = (flags & 1) != 0 ? MetafileType.EmfPlusDual : MetafileType.EmfPlusOnly;
                        version = I32(file, q + 12);
                        display = (I32(file, q + 16) & 1) != 0;
                        logicalX = I32(file, q + 20);
                        logicalY = I32(file, q + 24);
                        plusSize = bytes;
                    }
                    inGdi = plus == Record.GetDC;
                    Add(records, plus, flags, q + 12, dataSize);
                    q += bytes;
                }
            }
            else if (inGdi || type == Record.EmfEof)
                Add(records, type, 0, p + 8, size - 8);
            p += size;
        }
        if (records.Count < 2 || records[^1].Type != Record.EmfEof) throw Invalid();
        return new()
        {
            Type = kind, Frame = frame, MetafileSize = length, Version = version, DpiX = dx, DpiY = dy,
            EmfPlusHeaderSize = plusSize, LogicalDpiX = logicalX, LogicalDpiY = logicalY, Display = display
        };

        static float Dpi(int pixels, int mm) => pixels > 0 && mm > 0 ? pixels * 25.4f / mm : 96;
    }

    private static MetafileHeader ReadWmf(ReadOnlySpan<byte> file, List<MetafileRecord> records)
    {
        bool placeable = I32(file, 0) == WmfPlaceableFileHeader.Signature;
        int offset = placeable ? 22 : 0;
        var wm = new MetaHeader
        {
            Type = I16(file, offset), HeaderSize = I16(file, offset + 2), Version = I16(file, offset + 4),
            Size = I32(file, offset + 6), NoObjects = I16(file, offset + 10),
            MaxRecord = I32(file, offset + 12), NoParameters = I16(file, offset + 16)
        };
        if (wm.HeaderSize != 9 || wm.Size < 12 || wm.Size > (file.Length - offset) / 2) throw Invalid();
        float dpi = placeable ? (ushort)I16(file, 14) : 96;
        Rectangle bounds = placeable
            ? Rectangle.FromLTRB(I16(file, 6), I16(file, 8), I16(file, 10), I16(file, 12))
            : Rectangle.Empty;
        int end = offset + wm.Size * 2;
        for (int p = offset + 18; p < end;)
        {
            int words = I32(file, p);
            if (words < 3 || words > (end - p) / 2) throw Invalid();
            var type = (Record)(0x10000 | (ushort)I16(file, p + 4));
            if (type == Record.WmfRecordBase) break;
            if (!placeable && words >= 5)
            {
                if (type == Record.WmfSetWindowExt)
                    bounds.Size = new(Math.Abs((int)I16(file, p + 8)), Math.Abs((int)I16(file, p + 6)));
                if (type == Record.WmfSetWindowOrg)
                    bounds.Location = new(I16(file, p + 8), I16(file, p + 6));
            }
            Add(records, type, 0, p + 6, words * 2 - 6);
            p += words * 2;
        }
        if (dpi == 0) dpi = 96;
        return new()
        {
            Type = placeable ? MetafileType.WmfPlaceable : MetafileType.Wmf,
            MetafileSize = wm.Size * 2, Version = (ushort)wm.Version, DpiX = dpi, DpiY = dpi,
            Wmf = wm, Frame = bounds
        };
    }
}
