using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace System.Drawing.Imaging;

internal static class PngEncoder
{
    internal static void WriteIndexed(Image image, Stream stream)
    {
        stream.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        int bits = Image.GetPixelFormatSize(image.PixelFormat);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, image.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], image.Height);
        header[8] = (byte)bits;
        header[9] = 3; // indexed colour
        WriteChunk(stream, "IHDR"u8, header);
        Metadata(image, stream);
        Color[] colors = image.Palette.Entries;
        int n = 1 << bits;
        var rgb = new byte[3 * n];
        var alpha = new byte[n];
        int transparent = -1;
        for (int i = 0; i < n; i++)
        {
            Color c = i < colors.Length ? colors[i] : Color.FromArgb(0);
            rgb[i * 3] = c.R;
            rgb[i * 3 + 1] = c.G;
            rgb[i * 3 + 2] = c.B;
            alpha[i] = c.A;
            if (c.A < 255) transparent = i;
        }
        WriteChunk(stream, "PLTE"u8, rgb);
        if (transparent >= 0) WriteChunk(stream, "tRNS"u8, alpha.AsSpan(0, transparent + 1));

        using var buffer = new MemoryStream();
        using (var z = new ZLibStream(buffer, CompressionLevel.Fastest, true))
        {
            byte[] line = new byte[checked((int)(((long)image.Width * bits + 7) / 8))];
            for (int y = 0; y < image.Height; y++)
            {
                Array.Clear(line);
                for (int x = 0; x < image.Width; x++)
                    line[x * bits >> 3] |= (byte)(image.Indices![y * image.Width + x] << (8 - bits - (x * bits & 7)));
                z.WriteByte(0); // no PNG predictor
                z.Write(line);
            }
        }
        WriteChunk(stream, "IDAT"u8, buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
        WriteChunk(stream, "IEND"u8, []);
    }

    internal static void WriteMetadata(Image image, ReadOnlySpan<byte> encoded, Stream stream)
    {
        // Keep the original IHDR, colour-space and compressed image chunks.
        stream.Write(encoded[..33]);
        Metadata(image, stream);
        stream.Write(encoded[33..]);
    }

    private static void Metadata(Image image, Stream stream)
    {
        Span<byte> dimensions = stackalloc byte[9];
        BinaryPrimitives.WriteUInt32BigEndian(dimensions, (uint)Math.Round(image.HorizontalResolution / .0254));
        BinaryPrimitives.WriteUInt32BigEndian(dimensions[4..], (uint)Math.Round(image.VerticalResolution / .0254));
        dimensions[8] = 1;
        WriteChunk(stream, "pHYs"u8, dimensions);
        if (TiffDirectory.EncodeExif(image) is { } exif) WriteChunk(stream, "eXIf"u8, exif);
        foreach (var tag in image.PropertyItems)
        {
            if (tag.Type != 2 || tag.Value == null) continue;
            ReadOnlySpan<byte> name = tag.Id switch
            {
                0x320 => "Title"u8, 0x10E => "Description"u8, 0x13B => "Author"u8,
                0x8298 => "Copyright"u8, 0x131 => "Software"u8, 0x132 => "Creation Time"u8, _ => []
            };
            if (!name.IsEmpty) WriteChunk(stream, "tEXt"u8, [.. name, 0, .. tag.Value.AsSpan().TrimEnd((byte)0)]);
        }
    }

    private static void WriteChunk(Stream stream, ReadOnlySpan<byte> name, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        stream.Write(word);
        stream.Write(name);
        stream.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~Crc(Crc(uint.MaxValue, name), data));
        stream.Write(word);
    }

    private static uint Crc(uint value, ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            value ^= b;
            for (int i = 0; i < 8; i++) value = (value >> 1) ^ ((value & 1) == 0 ? 0u : 0xEDB88320u);
        }
        return value;
    }
}
