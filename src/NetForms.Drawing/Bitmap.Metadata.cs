using System;
using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace System.Drawing;

public sealed partial class Bitmap
{
    private void ReadPngMetadata(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 33) return;
        int depth = bytes[24], kind = bytes[25];
        bool indexed = kind == 3 && depth is 1 or 2 or 4 or 8;
        if (kind is 4 or 6)
        {
            PixelFormat = PixelFormat.Format32bppArgb;
            Flags |= (int)ImageFlags.HasAlpha;
        }
        var palette = Array.Empty<Color>();
        using var idat = indexed && bytes[28] == 0 ? new MemoryStream() : null;
        int offset = 8;
        while (bytes.Length - offset >= 12)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(bytes[offset..]);
            if (length < 0 || length > bytes.Length - offset - 12) break;
            var name = bytes.Slice(offset + 4, 4);
            var contents = bytes.Slice(offset + 8, length);
            offset += length + 12;
            if (name.SequenceEqual("IEND"u8)) break;
            if (name.SequenceEqual("IDAT"u8)) idat?.Write(contents);
            else if (name.SequenceEqual("eXIf"u8)) TiffDirectory.ReadExif(this, contents);
            else if (name.SequenceEqual("PLTE"u8) && length <= 768) palette = ReadRgbPalette(contents);
            else if (name.SequenceEqual("tRNS"u8) && indexed)
            {
                for (int i = 0; i < Math.Min(palette.Length, length); i++) palette[i] = Color.FromArgb(contents[i], palette[i]);
            }
            else if (name.SequenceEqual("sRGB"u8) && length == 1) AddMetadata(0x303, 1, contents.ToArray());
            else if (name.SequenceEqual("gAMA"u8) && length == 4)
            {
                uint gamma = BinaryPrimitives.ReadUInt32BigEndian(contents);
                AddMetadata(0x301, 5, [.. BitConverter.GetBytes(100000), .. BitConverter.GetBytes(gamma)]);
            }
            else if (name.SequenceEqual("pHYs"u8) && length == 9)
            {
                uint x = BinaryPrimitives.ReadUInt32BigEndian(contents);
                uint y = BinaryPrimitives.ReadUInt32BigEndian(contents[4..]);
                AddMetadata(0x5110, 1, [contents[8]]);
                AddMetadata(0x5111, 4, BitConverter.GetBytes(x));
                AddMetadata(0x5112, 4, BitConverter.GetBytes(y));
                if (contents[8] == 1 && x != 0 && y != 0)
                {
                    HorizontalResolution = x * .0254f;
                    VerticalResolution = y * .0254f;
                }
            }
            else if (name.SequenceEqual("tEXt"u8) && contents.IndexOf((byte)0) is > 0 and <= 79)
            {
                int split = contents.IndexOf((byte)0);
                int tag = Encoding.ASCII.GetString(contents[..split]) switch
                {
                    "Title" => 0x320, "Description" => 0x10E, "Author" => 0x13B,
                    "Copyright" => 0x8298, "Software" => 0x131, "Creation Time" => 0x132, _ => 0
                };
                if (tag != 0) AddMetadata(tag, 2, [.. contents[(split + 1)..], 0]);
            }
        }
        if (indexed && palette.Length != 0)
            RestorePalette(IndexedFormat(depth), palette, idat == null ? null : ReadPngIndices(idat, depth));
    }

    private byte[]? ReadPngIndices(MemoryStream idat, int bits)
    {
        // Retain distinct indices even when the palette contains duplicate colors.
        int stride = checked((int)(((long)Width * bits + 7) / 8));
        var indices = new byte[checked(Width * Height)];
        byte[] current = new byte[stride], above = new byte[stride];
        idat.Position = 0;
        using var inflater = new ZLibStream(idat, CompressionMode.Decompress);
        for (int y = 0; y < Height; y++)
        {
            int filter = inflater.ReadByte();
            if ((uint)filter > 4) return null;
            inflater.ReadExactly(current);
            for (int i = 0; i < current.Length; i++)
            {
                int a = i == 0 ? 0 : current[i - 1], b = above[i], c = i == 0 ? 0 : above[i - 1];
                int predictor = filter switch
                {
                    1 => a, 2 => b, 3 => (a + b) / 2, 4 => Paeth(a, b, c), _ => 0
                };
                current[i] = unchecked((byte)(current[i] + predictor));
            }
            for (int x = 0; x < Width; x++) indices[y * Width + x] = Unpack(current, x, bits);
            (current, above) = (above, current);
        }
        return indices;
    }

    private static int Paeth(int a, int b, int c)
    {
        int pa = Math.Abs(b - c), pb = Math.Abs(a - c), pc = Math.Abs(a + b - 2 * c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private void ReadJpegMetadata(ReadOnlySpan<byte> bytes)
    {
        int offset = 2;
        while (bytes.Length - offset >= 4 && bytes[offset] == 0xff)
        {
            while (offset < bytes.Length && bytes[offset] == 0xff) offset++;
            if (bytes.Length - offset < 3) break;
            int marker = bytes[offset++];
            if (marker is 0xd9 or 0xda) break;
            int length = BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]);
            if (length < 2 || length > bytes.Length - offset) break;
            var block = bytes.Slice(offset + 2, length - 2);
            offset += length;
            if (marker == 0xe0 && block.Length >= 12 && block.StartsWith("JFIF\0"u8) && block[7] is 1 or 2)
            {
                float unit = block[7] == 1 ? 1f : 2.54f;
                int dx = BinaryPrimitives.ReadUInt16BigEndian(block[8..]);
                int dy = BinaryPrimitives.ReadUInt16BigEndian(block[10..]);
                if (dx > 0 && dy > 0) { HorizontalResolution = unit * dx; VerticalResolution = unit * dy; }
            }
            else if (marker == 0xe1 && block.StartsWith("Exif\0\0"u8)) TiffDirectory.ReadExif(this, block[6..]);
            else if (marker == 0xdb)
            {
                while (block.Length >= 65)
                {
                    bool wide = (block[0] & 0x10) != 0;
                    int size = wide ? 128 : 64;
                    if (block.Length <= size) break;
                    byte[] table = new byte[128];
                    for (int i = 0; i < 64; i++)
                    {
                        ushort value = wide ? BinaryPrimitives.ReadUInt16BigEndian(block[(1 + 2 * i)..]) : block[1 + i];
                        BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(2 * i), value);
                    }
                    AddMetadata(0x5090 + (block[0] & 15), 3, table);
                    block = block[(1 + size)..];
                }
            }
        }
    }
}
