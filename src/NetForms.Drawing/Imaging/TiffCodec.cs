using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace System.Drawing.Imaging;

internal sealed class TiffCodec : Image.FrameSource
{
    private readonly List<int> _directories = new();
    internal override byte[] Encoded { get; }
    internal override int Count => _directories.Count;
    internal override FrameDimension Dimension => FrameDimension.Page;

    internal TiffCodec(byte[] encoded)
    {
        Encoded = encoded;
        bool little = encoded[0] == 'I';
        var seen = new HashSet<int>();
        int offset = TiffDirectory.ReadOffset(encoded, 4, little);
        while (offset != 0)
        {
            if (!seen.Add(offset)) throw new InvalidDataException("Cyclic TIFF directory.");
            int count = TiffDirectory.ReadCount(encoded, offset);
            _directories.Add(offset);
            offset = TiffDirectory.ReadOffset(encoded, offset + 2 + count * 12, little);
        }
        if (Count == 0) throw new InvalidDataException("TIFF contains no pages.");
    }

    internal static long WritePage(Stream stream, long start, Image image, int compression, int depth)
    {
        using var rendered = image is Bitmap ? null : new Bitmap(image);
        var source = rendered ?? (Bitmap)image;
        if (depth == 0) depth = source.IsIndexed ? Image.GetPixelFormatSize(source.PixelFormat) :
            Image.IsAlphaPixelFormat(source.PixelFormat) ? 32 : 24;
        if (depth is not (1 or 4 or 8 or 24 or 32)) throw new ArgumentException("Unsupported TIFF color depth.");
        using var quantized = depth <= 8 && Image.GetPixelFormatSize(source.PixelFormat) != depth ? (Bitmap)source.Clone() : null;
        if (quantized != null)
        {
            quantized.ConvertFormat(Bitmap.IndexedFormat(depth));
            source = quantized;
        }
        int width = source.Width, height = source.Height;
        int stride = checked((int)(((long)width * depth + 7) / 8));
        int samples = depth > 8 ? depth / 8 : 1;
        var pixels = new byte[checked(stride * height)];
        for (int y = 0; y < height; y++)
        {
            var row = pixels.AsSpan(stride * y, stride);
            for (int x = 0; x < width; x++)
            {
                if (depth <= 8)
                {
                    row[x * depth >> 3] |= (byte)(source.Indices![y * width + x] << (8 - depth - (x * depth & 7)));
                    continue;
                }
                var c = source.GetPixel(x, y);
                int p = x * samples;
                row[p] = c.R;
                row[p + 1] = c.G;
                row[p + 2] = c.B;
                if (samples == 4) row[p + 3] = c.A;
            }
        }
        var tags = TiffDirectory.UserTags(source);
        tags.SetInt(256, width);
        tags.SetInt(257, height);
        if (depth <= 8)
        {
            tags.SetShort(258, depth);
            int n = 1 << depth;
            byte[] data = new byte[6 * n];
            var colors = source.Palette.Entries;
            for (int i = 0; i < Math.Min(n, colors.Length); i++)
            {
                var c = colors[i];
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2 * i), (ushort)(c.R * 257));
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2 * (n + i)), (ushort)(c.G * 257));
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2 * (2 * n + i)), (ushort)(c.B * 257));
            }
            tags[320] = new(320, 3, data);
        }
        else tags[258] = new(258, 3, samples == 4 ? [8, 0, 8, 0, 8, 0, 8, 0] : [8, 0, 8, 0, 8, 0]);

        int method = (EncoderValue)compression switch
        {
            EncoderValue.CompressionLZW => 5,
            EncoderValue.CompressionRle => 32773,
            EncoderValue.CompressionNone => 1,
            _ => throw new NotSupportedException("The selected TIFF compression is unavailable for this image.")
        };
        if (method == 5) pixels = TiffCompression.EncodeLzw(pixels);
        else if (method == 32773) pixels = TiffCompression.EncodeRuns(pixels, stride);

        tags.SetShort(259, method);
        tags.SetShort(262, depth <= 8 ? 3 : 2);
        tags.SetInt(273, 0);
        tags.SetShort(277, samples);
        tags.SetInt(278, height);
        tags.SetInt(279, pixels.Length);
        tags.SetDpi(282, source.HorizontalResolution);
        tags.SetDpi(283, source.VerticalResolution);
        tags.SetShort(284, 1);
        tags.SetShort(296, 2);
        if (samples == 4) tags.SetShort(338, 2);
        tags.SetInt(273, checked((int)(stream.Position - start + tags.ByteCount)));
        long next = tags.Write(stream, start);
        stream.Write(pixels);
        return next;
    }

    internal override Bitmap Decode(int index)
    {
        var tags = TiffDirectory.Read(Encoded, _directories[index]);
        int width = tags.Int(256), height = tags.Int(257);
        int bits = tags.Int(258, 1), samples = tags.Int(277, 1);
        int method = tags.Int(259, 1), photometric = tags.Int(262);
        bool indexed = samples == 1 && bits is 1 or 2 or 4 or 8 && photometric is 0 or 1 or 3;
        bool rgb = bits is 8 or 16 && samples is 3 or 4 && photometric == 2;
        bool gray = bits is 8 or 16 && samples is 1 or 2 && photometric is 0 or 1;
        bool cmyk = bits == 8 && samples == 4 && photometric == 5;
        if (!(indexed || rgb || gray || cmyk) || tags.Int(284, 1) != 1)
            throw new NotSupportedException("Unsupported TIFF sample layout.");
        if (width <= 0 || height <= 0 || (long)width * height > Array.MaxLength / 4)
            throw new InvalidDataException("Invalid TIFF dimensions.");
        int stride = checked((int)(((long)width * samples * bits + 7) / 8));
        int rowsPerStrip = tags.Int(278, height);
        if (rowsPerStrip < 0 || rowsPerStrip > height) rowsPerStrip = height;
        if (rowsPerStrip == 0) throw new InvalidDataException("Invalid TIFF strip height.");
        int predictor = tags.Int(317, 1);
        if (predictor != 1 && !(predictor == 2 && bits is 8 or 16))
            throw new NotSupportedException("Unsupported TIFF predictor.");
        bool little = Encoded[0] == 'I';
        bool alpha = (rgb && samples == 4) || (gray && samples == 2);
        bool associated = alpha && tags.Int(338) == 1;
        var format = indexed ? Bitmap.IndexedFormat(bits) : alpha ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb;
        var result = new Bitmap(width, height, format);
        try
        {
            var pixels = MemoryMarshal.Cast<byte, uint>(result.Skia.GetPixelSpan());
            int startY = 0;
            for (int strip = 0; startY < height; strip++)
            {
                int offset = tags.Int(273, -1, strip);
                int rows = Math.Min(rowsPerStrip, height - startY);
                int size = checked(rows * stride);
                int count = tags.Int(279, method == 1 ? size : -1, strip);
                if (offset < 0 || count < 0 || count > Encoded.Length - offset)
                    throw new InvalidDataException("Invalid TIFF strip.");
                var src = Encoded.AsSpan(offset, count);
                var decoded = new byte[size];
                switch (method)
                {
                    case 1:
                        if (count < size) throw new InvalidDataException("Truncated TIFF strip.");
                        src[..size].CopyTo(decoded);
                        break;
                    case 5: TiffCompression.DecodeLzw(src, decoded); break;
                    case 32773: TiffCompression.DecodeRuns(src, decoded); break;
                    case 8:
                    case 32946:
                        using (var buffer = new MemoryStream(Encoded, offset, count, writable: false))
                        using (var inflate = new ZLibStream(buffer, CompressionMode.Decompress))
                            inflate.ReadExactly(decoded);
                        break;
                    default: throw new NotSupportedException($"Unsupported TIFF compression method {method}.");
                }
                for (int line = 0; line < rows; line++)
                {
                    var row = decoded.AsSpan(line * stride, stride);
                    if (bits == 16 && !little)
                        for (int i = 0; i < row.Length; i += 2) (row[i], row[i + 1]) = (row[i + 1], row[i]);
                    if (predictor == 2)
                    {
                        if (bits == 8)
                            for (int i = samples; i < row.Length; i++) row[i] += row[i - samples];
                        else
                        {
                            var words = MemoryMarshal.Cast<byte, ushort>(row);
                            for (int i = samples; i < words.Length; i++) words[i] += words[i - samples];
                        }
                    }
                    int pos = (startY + line) * width;
                    for (int x = 0; x < width; x++)
                    {
                        if (indexed)
                        {
                            int shift = 8 - bits - (x * bits & 7);
                            result.Indices![pos + x] = (byte)((row[x * bits >> 3] >> shift) & ((1 << bits) - 1));
                            continue;
                        }
                        int step = bits / 8, p = x * samples * step + step - 1;
                        int r = row[p], g = gray ? r : row[p + step], b = gray ? r : row[p + 2 * step];
                        int a = alpha ? row[p + (samples - 1) * step] : 255;
                        if (gray && photometric == 0) r = g = b = 255 - r;
                        if (cmyk)
                        {
                            int white = 255 - row[p + 3];
                            r = (255 - r) * white / 255; g = (255 - g) * white / 255; b = (255 - b) * white / 255;
                        }
                        pixels[pos + x] = associated ? (uint)(a << 24 | r << 16 | g << 8 | b) :
                            Bitmap.Premultiply(Color.FromArgb(a, r, g, b));
                    }
                }
                startY += rows;
            }
            if (indexed)
            {
                int n = 1 << bits;
                var colors = new Color[n];
                for (int i = 0; i < n; i++)
                {
                    int v = (photometric == 0 ? n - 1 - i : i) * 255 / (n - 1);
                    colors[i] = photometric == 3 ? Color.FromArgb(tags.Int(320, 0, i) >> 8,
                        tags.Int(320, 0, i + n) >> 8, tags.Int(320, 0, i + 2 * n) >> 8) : Color.FromArgb(v, v, v);
                }
                result.Palette = new ColorPalette(colors);
            }
            else result.Skia.NotifyPixelsChanged();
            result.RawFormat = ImageFormat.Tiff;
            result.Flags = (int)(ImageFlags.ReadOnly | ImageFlags.HasRealDpi | ImageFlags.HasRealPixelSize |
                (cmyk ? ImageFlags.ColorSpaceCmyk : gray ? ImageFlags.ColorSpaceGray : ImageFlags.ColorSpaceRgb) |
                (alpha ? ImageFlags.HasAlpha : 0));
            tags.ApplyMetadata(result);
            if (Count > 1) result.Frames = this;
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }
}
