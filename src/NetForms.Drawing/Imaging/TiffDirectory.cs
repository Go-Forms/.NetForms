using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace System.Drawing.Imaging;

/// <summary>Classic TIFF image directories, also used by JPEG and PNG EXIF data.
/// Numeric property values exposed to .NET callers are always little endian.</summary>
internal sealed class TiffDirectory : SortedDictionary<int, PropertyItem>
{
    internal static bool IsTiff(ReadOnlySpan<byte> data) =>
        data.StartsWith("II*\0"u8) || data.StartsWith("MM\0*"u8);

    private static int ElementSize(int type) => type switch
    {
        1 or 2 or 6 or 7 => 1,
        3 or 8 => 2,
        4 or 9 or 11 or 13 => 4,
        5 or 10 or 12 => 8,
        _ => 0
    };

    internal static int ReadOffset(ReadOnlySpan<byte> data, int index, bool littleEndian)
    {
        if (index < 0 || data.Length - index < 4) throw new InvalidDataException("Invalid TIFF offset.");
        return littleEndian ? BinaryPrimitives.ReadInt32LittleEndian(data[index..]) :
            BinaryPrimitives.ReadInt32BigEndian(data[index..]);
    }

    private static ushort Short(ReadOnlySpan<byte> buffer, bool little) =>
        little ? BinaryPrimitives.ReadUInt16LittleEndian(buffer) : BinaryPrimitives.ReadUInt16BigEndian(buffer);

    internal static int ReadCount(ReadOnlySpan<byte> data, int offset)
    {
        if (offset < 8 || data.Length - offset < 6) throw new InvalidDataException("Invalid TIFF directory.");
        int n = Short(data[offset..], data[0] == 'I');
        if (n > (data.Length - offset - 6) / 12) throw new InvalidDataException("Truncated TIFF directory.");
        return n;
    }

    internal static TiffDirectory Read(ReadOnlySpan<byte> data, int offset)
    {
        int count = ReadCount(data, offset);
        bool little = data[0] == 'I';
        var result = new TiffDirectory();
        long bytesLeft = data.Length;
        for (int i = 0; i < count; i++)
        {
            int p = offset + 2 + i * 12;
            int id = Short(data[p..], little);
            short type = (short)Short(data[(p + 2)..], little);
            int size = ElementSize(type);
            int elements = ReadOffset(data, p + 4, little);
            if (size == 0 || elements <= 0 || elements > bytesLeft / size) continue;
            int length = elements * size;
            int start = length <= 4 ? p + 8 : ReadOffset(data, p + 8, little);
            if (start < 0 || length > data.Length - start) continue;
            bytesLeft -= length;
            byte[] value = data.Slice(start, length).ToArray();
            if (!little && size > 1)
            {
                int unit = type is 5 or 10 ? 4 : size;
                for (int j = 0; j < length; j += unit) Array.Reverse(value, j, unit);
            }
            result[id] = new PropertyItem(id, type, value);
        }
        return result;
    }

    internal int Int(int id, int fallback = 0, int index = 0)
    {
        if (!TryGetValue(id, out var item) || item.Value == null) return fallback;
        var data = item.Value.AsSpan();
        return item.Type switch
        {
            1 when (uint)index < data.Length => data[index],
            3 when (uint)index < data.Length / 2 => BinaryPrimitives.ReadUInt16LittleEndian(data[(index * 2)..]),
            4 or 9 or 13 when (uint)index < data.Length / 4 => BinaryPrimitives.ReadInt32LittleEndian(data[(index * 4)..]),
            _ => fallback
        };
    }

    private float Resolution(int id, float fallback)
    {
        if (!TryGetValue(id, out var tag) || tag.Type != 5 || tag.Value is not { Length: >= 8 } value) return fallback;
        uint a = BinaryPrimitives.ReadUInt32LittleEndian(value);
        uint b = BinaryPrimitives.ReadUInt32LittleEndian(value.AsSpan(4));
        if (a == 0 || b == 0) return fallback;
        return a / (float)b * (Int(296, 2) == 3 ? 2.54f : 1);
    }

    internal void ApplyMetadata(Image image)
    {
        foreach (var tag in Values) image.AddMetadata(tag.Id, tag.Type, tag.Value!);
        image.HorizontalResolution = Resolution(282, image.HorizontalResolution);
        image.VerticalResolution = Resolution(283, image.VerticalResolution);
    }

    internal static void ReadExif(Image image, ReadOnlySpan<byte> bytes)
    {
        if (!IsTiff(bytes) || bytes.Length < 8) return;
        try
        {
            var main = Read(bytes, ReadOffset(bytes, 4, bytes[0] == 'I'));
            main.ApplyMetadata(image);
            if (main.Int(0x8769) is > 0 and var sub) Read(bytes, sub).ApplyMetadata(image);
        }
        catch (InvalidDataException)
        {
            // Metadata in a damaged EXIF block is optional for JPEG and PNG.
        }
    }

    internal static TiffDirectory UserTags(Image image)
    {
        var tags = new TiffDirectory();
        foreach (var tag in image.PropertyItems)
        {
            // Skip structural fields, codec-specific pseudo-tags and pointers
            // into the old stream. All offsets are rebuilt for this image.
            if (tag.Id is < 1 or > 65535 or 0xFE or 0xFF or >= 256 and <= 266 or 273 or >= 277 and <= 285
                or 296 or 317 or 320 or >= 322 and <= 325 or 338 or 339 or 513 or 514 or 0x301 or 0x303
                or >= 0x5000 and <= 0x51FF or 0x8769 or 0x8825 or 0xA005) continue;
            int size = ElementSize(tag.Type);
            if (size != 0 && tag.Len > 0 && tag.Len % size == 0) tags[tag.Id] = tag;
        }
        return tags;
    }

    internal static byte[]? EncodeExif(Image image)
    {
        var tags = UserTags(image);
        if (tags.Count == 0) return null;
        using var buffer = new MemoryStream();
        buffer.Write("II*\0\x08\0\0\0"u8);
        tags.Write(buffer, 0);
        return buffer.ToArray();
    }

    internal void SetShort(int id, int n) => this[id] = new(id, 3, BitConverter.GetBytes(checked((ushort)n)));
    internal void SetInt(int id, int n) => this[id] = new(id, 4, BitConverter.GetBytes(n));
    internal void SetDpi(int id, float dpi) => this[id] = new(id, 5,
        [.. BitConverter.GetBytes(checked((uint)Math.Round(dpi * 1000))), .. BitConverter.GetBytes(1000)]);

    internal int ByteCount
    {
        get
        {
            int size = 6 + Count * 12;
            foreach (var item in Values)
                if (item.Len > 4) size = checked(size + item.Len + (item.Len & 1));
            return size;
        }
    }

    internal long Write(Stream stream, long start)
    {
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        long address = stream.Position - start + 6 + Count * 12;
        writer.Write(checked((ushort)Count));
        foreach (var item in Values)
        {
            writer.Write(checked((ushort)item.Id));
            writer.Write(item.Type);
            writer.Write(item.Len / ElementSize(item.Type));
            if (item.Len > 4)
            {
                writer.Write(checked((uint)address));
                address += item.Len + (item.Len & 1);
            }
            else
            {
                writer.Write(item.Value!);
                for (int i = item.Len; i < 4; i++) writer.Write((byte)0);
            }
        }
        long next = stream.Position;
        writer.Write(0);
        foreach (var item in Values)
        {
            if (item.Len <= 4) continue;
            writer.Write(item.Value!);
            if ((item.Len & 1) != 0) writer.Write((byte)0);
        }
        return next;
    }
}
