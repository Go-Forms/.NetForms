using System;
using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.IO;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Bitmap
{
    // A multi-frame image retains the compressed input, not a decoded bitmap
    // per frame. The stream supplied by the caller can be closed immediately.
    private sealed class AnimationFrames(byte[] encoded, int count, bool useIcm, bool composite = false) : FrameSource
    {
        internal override int Count => composite ? 1 : count;
        internal override int SelectableCount => count;
        internal override FrameDimension Dimension => FrameDimension.Time;
        internal override byte[] Encoded => encoded;

        internal override Bitmap Decode(int index)
        {
            using var data = SKData.CreateCopy(encoded);
            using var codec = SKCodec.Create(data) ?? throw new ArgumentException("Cannot reopen the image.");
            var bitmap = new Bitmap(DecodeRaster(codec, composite ? count - 1 : index, useIcm, true));
            bitmap.SetDecodedFormat(codec, count, encoded);
            return bitmap;
        }
    }

    internal static byte[] ReadRemaining(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (stream.CanSeek)
        {
            long length = stream.Length - stream.Position;
            if (length <= 0 || length > Array.MaxLength) throw new ArgumentException("Invalid image length.");
            byte[] data = new byte[(int)length];
            stream.ReadExactly(data);
            return data;
        }
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private void Decode(byte[] encoded, bool useIcm = false, bool validate = true)
    {
        if (MetafileRecords.Recognizes(encoded))
        {
            using var metafile = new Metafile(encoded);
            SkBitmap = metafile.Rasterize();
            return;
        }
        if (TiffDirectory.IsTiff(encoded))
        {
            try
            {
                var decoder = new TiffCodec(encoded);
                using var first = decoder.Decode(0);
                TakeRaster(first);
                first.CopyImageState(this);
                return;
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or OverflowException)
            {
                throw new ArgumentException("Cannot decode TIFF image.", ex);
            }
        }
        using var data = SKData.CreateCopy(encoded);
        using var codec = SKCodec.Create(data) ?? throw new ArgumentException("Cannot decode image stream.");
        int count = Math.Max(1, codec.FrameCount);
        SkBitmap = DecodeRaster(codec, 0, useIcm, validate);
        SetDecodedFormat(codec, count, encoded);
        bool gif = RawFormat.Equals(ImageFormat.Gif);
        if (gif) ReadGifMetadata(encoded, count);
        if (count > 1)
        {
            var delays = new byte[checked(4 * count)];
            for (int i = 0; i < count; i++)
                if (codec.GetFrameInfo(i, out var info))
                    BinaryPrimitives.WriteInt32LittleEndian(delays.AsSpan(i * 4), info.Duration / 10);
            AddMetadata(0x5100, 4, delays);
            if (gif && LoopCount == null)
            {
                AddMetadata(0x5101, 3, [1, 0]);
                // Without either a delay or a repeat extension, the image
                // descriptors form a single still picture in GDI+.
                if (!delays.AsSpan().ContainsAnyExcept((byte)0))
                {
                    var composite = DecodeRaster(codec, count - 1, useIcm, validate);
                    SkBitmap.Dispose();
                    SkBitmap = composite;
                    Frames = new AnimationFrames(encoded, count, useIcm, composite: true);
                    return;
                }
            }
            else if (!gif)
            {
                int repeat = codec.RepetitionCount;
                AddMetadata(0x5101, 3, BitConverter.GetBytes((ushort)(repeat < 0 ? 0 : Math.Min(65535, repeat + 1))));
            }
            Frames = new AnimationFrames(encoded, count, useIcm);
            OriginalAnimation = (RawFormat, encoded);
        }
        if (RawFormat.Equals(ImageFormat.Bmp)) ReadBmpMetadata(encoded);
        else if (RawFormat.Equals(ImageFormat.Png)) ReadPngMetadata(encoded);
        else if (RawFormat.Equals(ImageFormat.Jpeg)) ReadJpegMetadata(encoded);
    }

    private static SKBitmap DecodeRaster(SKCodec codec, int frame, bool useIcm, bool validate)
    {
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > Array.MaxLength / 4)
            throw new ArgumentException("Invalid image dimensions.");
        using var colorSpace = useIcm ? SKColorSpace.CreateSrgb() : null;
        var target = new SKImageInfo(info.Width, info.Height, SKColorType.Bgra8888, SKAlphaType.Premul, colorSpace);
        var bitmap = new SKBitmap(target);
        var result = codec.GetPixels(target, bitmap.GetPixels(), bitmap.RowBytes, new SKCodecOptions(frame));
        if (result != SKCodecResult.Success && (validate || result != SKCodecResult.IncompleteInput))
        {
            bitmap.Dispose();
            throw new ArgumentException($"Cannot decode image frame ({result}).");
        }
        bitmap.NotifyPixelsChanged();
        return bitmap;
    }

    private void SetDecodedFormat(SKCodec codec, int frames, byte[] encoded)
    {
        RawFormat = codec.EncodedFormat switch
        {
            SKEncodedImageFormat.Bmp => ImageFormat.Bmp,
            SKEncodedImageFormat.Gif => ImageFormat.Gif,
            SKEncodedImageFormat.Ico => ImageFormat.Icon,
            SKEncodedImageFormat.Jpeg => ImageFormat.Jpeg,
            SKEncodedImageFormat.Webp => ImageFormat.Webp,
            SKEncodedImageFormat.Heif or SKEncodedImageFormat.Avif => ImageFormat.Heif,
            _ => ImageFormat.Png
        };
        bool alpha = codec.Info.AlphaType != SKAlphaType.Opaque;
        PixelFormat = alpha || frames > 1 ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb;
        if (RawFormat.Equals(ImageFormat.Bmp) && !alpha && encoded.Length >= 30 && encoded[28] == 32)
            PixelFormat = PixelFormat.Format32bppRgb;
        Flags = (int)(ImageFlags.ReadOnly | ImageFlags.HasRealPixelSize | ImageFlags.HasRealDpi | ImageFlags.ColorSpaceRgb);
        if (alpha) Flags |= (int)ImageFlags.HasAlpha;
    }

    private void RestorePalette(PixelFormat format, Color[] colors, byte[]? indices = null)
    {
        if (colors.Length == 0 || colors.Length > (1 << GetPixelFormatSize(format))) return;
        bool alpha = Array.Exists(colors, c => c.A < 255);
        var palette = new ColorPalette(alpha ? (int)PaletteFlags.HasAlpha : 0, colors);
        if (indices == null)
        {
            var mapper = new PaletteMapper(palette, DitherType.Solid, alpha ? 50 : 0);
            indices = mapper.Map(this);
        }
        SetIndexData(format, palette, indices);
        if (alpha) Flags |= (int)ImageFlags.HasAlpha;
    }

    private static Color[] ReadRgbPalette(ReadOnlySpan<byte> table)
    {
        var colors = new Color[table.Length / 3];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = Color.FromArgb(table[3 * i], table[3 * i + 1], table[3 * i + 2]);
        return colors;
    }

    private void ReadGifMetadata(ReadOnlySpan<byte> bytes, int count)
    {
        if (bytes.Length < 13) return;
        int tableSize = (bytes[10] & 128) == 0 ? 0 : 3 << ((bytes[10] & 7) + 1);
        if (tableSize > bytes.Length - 13) return;
        ReadOnlySpan<byte> table = bytes.Slice(13, tableSize);
        if (count == 1)
        {
            AddMetadata(0x5100, 4, new byte[4]);
            AddMetadata(0x5101, 3, [1, 0]);
        }
        if (!table.IsEmpty) AddMetadata(0x5102, 1, table.ToArray());
        AddMetadata(0x5103, 1, [bytes[11]]);
        int transparent = -1;
        int offset = 13 + tableSize;
        while (offset + 2 <= bytes.Length && bytes[offset] == 0x21)
        {
            byte tag = bytes[offset + 1];
            offset += 2;
            if (tag == 0xFF && bytes.Length - offset >= 17 && bytes[offset] == 11 &&
                (bytes.Slice(offset + 1, 11).SequenceEqual("NETSCAPE2.0"u8) ||
                 bytes.Slice(offset + 1, 11).SequenceEqual("ANIMEXTS1.0"u8)) &&
                bytes[offset + 12] == 3 && bytes[offset + 13] == 1)
            {
                // Skia normalizes repeat counts. The property stores the
                // two bytes from the file, including an explicit zero.
                AddMetadata(0x5101, 3, [bytes[offset + 14], bytes[offset + 15]]);
            }
            if (tag == 0xF9 && bytes.Length - offset >= 6 && bytes[offset] == 4)
            {
                if ((bytes[offset + 1] & 1) != 0)
                {
                    transparent = bytes[offset + 4];
                    AddMetadata(0x5104, 1, [(byte)transparent]);
                }
                if (count == 1) AddMetadata(0x5100, 4, [bytes[offset + 2], bytes[offset + 3], 0, 0]);
            }
            // Skip the length-prefixed extension sub-blocks and terminator.
            while (offset < bytes.Length)
            {
                int size = bytes[offset++];
                if (size == 0) break;
                if (size > bytes.Length - offset) return;
                offset += size;
            }
        }
        if (count != 1) return;
        if (bytes.Length - offset >= 10 && bytes[offset] == 0x2C && (bytes[offset + 9] & 128) != 0)
        {
            int length = 3 << ((bytes[offset + 9] & 7) + 1);
            if (length <= bytes.Length - offset - 10) table = bytes.Slice(offset + 10, length);
        }
        Color[] colors = ReadRgbPalette(table);
        if (transparent >= 0 && transparent < colors.Length) colors[transparent] = Color.FromArgb(0, colors[transparent]);
        RestorePalette(PixelFormat.Format8bppIndexed, colors);
    }

    private void ReadBmpMetadata(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 54) return;
        int header = BinaryPrimitives.ReadInt32LittleEndian(bytes[14..]);
        if (header < 40 || header > bytes.Length - 14) return;
        int horizontal = BinaryPrimitives.ReadInt32LittleEndian(bytes[38..]);
        int vertical = BinaryPrimitives.ReadInt32LittleEndian(bytes[42..]);
        if (horizontal > 0) HorizontalResolution = horizontal * .0254f;
        if (vertical > 0) VerticalResolution = vertical * .0254f;
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(bytes[28..]);
        if (bits is not (1 or 4 or 8)) return;
        int length = BinaryPrimitives.ReadInt32LittleEndian(bytes[46..]);
        if (length == 0) length = 1 << bits;
        if (length <= 0 || length > (1 << bits) || length * 4 > bytes.Length - 14 - header) return;
        var colors = new Color[length];
        for (int i = 0; i < length; i++)
        {
            int pos = 14 + header + 4 * i;
            colors[i] = Color.FromArgb(bytes[pos + 2], bytes[pos + 1], bytes[pos]);
        }
        int start = BinaryPrimitives.ReadInt32LittleEndian(bytes[10..]);
        int stride = ((Width * bits + 31) / 32) * 4;
        bool topDown = BinaryPrimitives.ReadInt32LittleEndian(bytes[22..]) < 0;
        byte[]? indices = null;
        if (bytes[30] == 0 && start >= 0 && start + (long)stride * Height <= bytes.Length)
        {
            indices = new byte[checked(Width * Height)];
            for (int y = 0; y < Height; y++)
            {
                var row = bytes.Slice(start + (topDown ? y : Height - 1 - y) * stride, stride);
                for (int x = 0; x < Width; x++) indices[y * Width + x] = Unpack(row, x, bits);
            }
        }
        RestorePalette(IndexedFormat(bits), colors, indices);
    }

    internal static PixelFormat IndexedFormat(int bits) => bits switch
    {
        1 => PixelFormat.Format1bppIndexed,
        2 or 4 => PixelFormat.Format4bppIndexed,
        _ => PixelFormat.Format8bppIndexed
    };
}
