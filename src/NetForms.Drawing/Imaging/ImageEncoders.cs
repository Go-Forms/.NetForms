using System.Collections.Generic;
using System.Buffers.Binary;
using System.IO;
using SkiaSharp;

namespace System.Drawing.Imaging;

/// <summary>
/// The encoders GDI+ has and Skia does not: indexed and true-color BMP, and GIF
/// (8 bpp with a local palette, transparent index and LZW).
/// </summary>
internal static class ImageEncoders
{
    internal static void WriteBmp(Image image, Stream stream)
    {
        int w = image.Width, h = image.Height;
        int horizontal = (int)Math.Round(image.HorizontalResolution / .0254);
        int vertical = (int)Math.Round(image.VerticalResolution / .0254);
        if (image.IsIndexed)
        {
            int bits = Image.GetPixelFormatSize(image.PixelFormat);
            var colors = image.Palette.Entries;
            int count = 1 << bits;
            int stride = checked((int)(((long)w * bits + 31) / 32 * 4));
            int start = 54 + count * 4;
            using var bw = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true);
            bw.Write("BM"u8); bw.Write(checked(start + stride * h)); bw.Write(0); bw.Write(start);
            bw.Write(40); bw.Write(w); bw.Write(h); bw.Write((short)1); bw.Write((short)bits);
            bw.Write(0); bw.Write(stride * h); bw.Write(horizontal); bw.Write(vertical); bw.Write(count); bw.Write(0);
            for (int i = 0; i < count; i++) bw.Write(i < colors.Length ? colors[i].ToArgb() & 0xFFFFFF : 0);
            var row = new byte[stride];
            for (int y = h - 1; y >= 0; y--)
            {
                Array.Clear(row);
                for (int x = 0; x < w; x++)
                    row[x * bits >> 3] |= (byte)(image.Indices![y * w + x] << (8 - bits - (x * bits & 7)));
                bw.Write(row);
            }
            return;
        }
        using var rgba = ToRgba(image.SkBitmap!);
        WriteBmp(rgba.GetPixelSpan(), w, h, stream, horizontal, vertical);
    }

    internal static void WriteJpeg(Image image, ReadOnlySpan<byte> encoded, Stream stream)
    {
        // Preserve the codec bitstream and express resolution in the JFIF
        // header. Store EXIF tags separately so JPEG quantization stays intact.
        int pos = 2;
        stream.Write(encoded[..2]);
        if (encoded.Length >= 18 && encoded[2] == 0xFF && encoded[3] == 0xE0 && encoded[6..].StartsWith("JFIF\0"u8))
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(encoded[4..]);
            if (length >= 16 && length <= encoded.Length - 4)
            {
                Span<byte> header = stackalloc byte[16];
                encoded.Slice(2, 16).CopyTo(header);
                header[11] = 1;
                BinaryPrimitives.WriteUInt16BigEndian(header[12..], (ushort)Math.Clamp(Math.Round(image.HorizontalResolution), 1, 65535));
                BinaryPrimitives.WriteUInt16BigEndian(header[14..], (ushort)Math.Clamp(Math.Round(image.VerticalResolution), 1, 65535));
                stream.Write(header);
                pos = length + 4;
                stream.Write(encoded[18..pos]);
            }
        }
        if (TiffDirectory.EncodeExif(image) is { } exif)
        {
            Span<byte> prefix = stackalloc byte[4];
            prefix[0] = 255;
            prefix[1] = 225;
            BinaryPrimitives.WriteUInt16BigEndian(prefix[2..], checked((ushort)(exif.Length + 8)));
            stream.Write(prefix);
            stream.Write("Exif\0\0"u8);
            stream.Write(exif);
        }
        stream.Write(encoded[pos..]);
    }

    private static SKBitmap ToRgba(SKBitmap source)
    {
        var info = new SKImageInfo(source.Width, source.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var copy = new SKBitmap(info);
        using var canvas = new SKCanvas(copy);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawBitmap(source, 0, 0);
        return copy;
    }

    private static bool HasAlpha(ReadOnlySpan<byte> rgba)
    {
        for (int i = 3; i < rgba.Length; i += 4) if (rgba[i] != 255) return true;
        return false;
    }

    // --- BMP -------------------------------------------------------------------------------------------------

    private static void WriteBmp(ReadOnlySpan<byte> rgba, int w, int h, Stream stream, int horizontal, int vertical)
    {
        bool alpha = HasAlpha(rgba);
        int bpp = alpha ? 32 : 24;
        int stride = (w * bpp / 8 + 3) & ~3;
        int headerSize = alpha ? 108 : 40; // BITMAPV4HEADER keeps the alpha mask
        int offset = 14 + headerSize;
        int size = offset + stride * h;
        using var bw = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true);
        bw.Write((byte)'B'); bw.Write((byte)'M'); bw.Write(size); bw.Write(0); bw.Write(offset);
        bw.Write(headerSize); bw.Write(w); bw.Write(h); bw.Write((short)1); bw.Write((short)bpp);
        bw.Write(alpha ? 3 : 0); // BI_BITFIELDS : BI_RGB
        bw.Write(stride * h); bw.Write(horizontal); bw.Write(vertical); bw.Write(0); bw.Write(0);
        if (alpha)
        {
            bw.Write(0x00FF0000); bw.Write(0x0000FF00); bw.Write(0x000000FF); bw.Write(unchecked((int)0xFF000000));
            bw.Write(0x73524742); // LCS_sRGB
            for (int i = 0; i < 12; i++) bw.Write(0); // endpoints and gamma
        }
        var row = new byte[stride];
        for (int y = h - 1; y >= 0; y--)
        {
            Array.Clear(row);
            for (int x = 0; x < w; x++)
            {
                int s = (y * w + x) * 4, d = x * (bpp / 8);
                row[d] = rgba[s + 2]; row[d + 1] = rgba[s + 1]; row[d + 2] = rgba[s];
                if (alpha) row[d + 3] = rgba[s + 3];
            }
            bw.Write(row);
        }
    }

    internal static void WriteGifFrame(Stream stream, Image image, bool first, bool multi, int delay)
    {
        if (image.Width > ushort.MaxValue || image.Height > ushort.MaxValue)
            throw new ArgumentException("GIF dimensions cannot exceed 65535.");
        using var rendered = image is Bitmap ? null : new Bitmap(image);
        var source = rendered ?? (Bitmap)image;
        int w = source.Width, h = source.Height;
        bool alpha = false;
        for (int y = 0; y < h && !alpha; y++)
            for (int x = 0; x < w; x++)
                if (source.GetPixel(x, y).A < 128) { alpha = true; break; }
        ColorPalette colors;
        byte[] indices;
        if (source.Indices != null && source.Palette.Entries.Length is > 0 and <= 256)
        {
            colors = source.Palette;
            indices = source.Indices;
        }
        else
        {
            colors = ColorPalette.CreateOptimalPalette(256, alpha, source);
            indices = new PaletteMapper(colors, DitherType.ErrorDiffusion, 50).Map(source);
        }
        byte[] palette = new byte[768];
        for (int i = 0; i < colors.Entries.Length; i++)
        {
            var c = colors.Entries[i];
            palette[i * 3] = c.R;
            palette[i * 3 + 1] = c.G;
            palette[i * 3 + 2] = c.B;
        }
        int transparent = alpha ? Array.FindIndex(colors.Entries, static c => c.A < 128) : -1;
        using var bw = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true);
        if (first)
        {
            bw.Write("GIF89a"u8);
            bw.Write((ushort)w); bw.Write((ushort)h);
            bw.Write((byte)0xF7); bw.Write((byte)0); bw.Write((byte)0);
            bw.Write(palette);
            if (multi)
            {
                bw.Write(new byte[] { 0x21, 0xFF, 11 });
                bw.Write("NETSCAPE2.0"u8);
                bw.Write((byte)3); bw.Write((byte)1); bw.Write((ushort)(image.LoopCount ?? 0)); bw.Write((byte)0);
            }
        }
        if (alpha || multi || delay > 0)
        {
            bw.Write(new byte[] { 0x21, 0xF9, 4, (byte)((multi ? 8 : 0) | (transparent >= 0 ? 1 : 0)) });
            bw.Write((ushort)Math.Clamp(delay, 0, ushort.MaxValue));
            bw.Write((byte)Math.Max(0, transparent)); bw.Write((byte)0);
        }
        bw.Write((byte)0x2C); bw.Write((short)0); bw.Write((short)0); bw.Write((ushort)w); bw.Write((ushort)h);
        bw.Write((byte)(first ? 0 : 0x87));
        if (!first) bw.Write(palette);
        const int minCodeSize = 8;
        bw.Write((byte)minCodeSize);
        var lzw = Lzw(indices, minCodeSize);
        for (int i = 0; i < lzw.Length; i += 255)
        {
            int len = Math.Min(255, lzw.Length - i);
            bw.Write((byte)len);
            bw.Write(lzw, i, len);
        }
        bw.Write((byte)0);
    }

    private static byte[] Lzw(byte[] data, int minCodeSize)
    {
        int clear = 1 << minCodeSize, end = clear + 1;
        var output = new MemoryStream();
        int bitBuffer = 0, bitCount = 0, codeSize = minCodeSize + 1;
        void Emit(int code)
        {
            bitBuffer |= code << bitCount;
            bitCount += codeSize;
            while (bitCount >= 8)
            {
                output.WriteByte((byte)bitBuffer);
                bitBuffer >>= 8;
                bitCount -= 8;
            }
        }

        var table = new Dictionary<int, int>();
        int next = end + 1;
        Emit(clear);
        if (data.Length == 0)
        {
            Emit(end);
            if (bitCount > 0) output.WriteByte((byte)bitBuffer);
            return output.ToArray();
        }
        int prefix = data[0];
        for (int i = 1; i < data.Length; i++)
        {
            int c = data[i];
            int key = (prefix << 8) | c;
            if (table.TryGetValue(key, out int code))
            {
                prefix = code;
                continue;
            }
            Emit(prefix);
            if (next < 4096)
            {
                table[key] = next++;
                if (next > (1 << codeSize) && codeSize < 12) codeSize++;
            }
            else
            {
                Emit(clear);
                table.Clear();
                next = end + 1;
                codeSize = minCodeSize + 1;
            }
            prefix = c;
        }
        Emit(prefix);
        Emit(end);
        if (bitCount > 0) output.WriteByte((byte)bitBuffer);
        return output.ToArray();
    }
}
