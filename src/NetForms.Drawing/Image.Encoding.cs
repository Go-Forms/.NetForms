using System;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing;

public abstract partial class Image
{
    private MultiFrameWriter? _writer;

    public EncoderParameters GetEncoderParameterList(Guid encoder)
    {
        ImageFormat format = ImageCodecInfo.EncoderFormat(encoder);
        static EncoderParameter Items() => new(Encoder.ImageItems, 0, EncoderParameterValueType.ValueTypePointer, IntPtr.Zero);
        static EncoderParameter Mode() => new(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
        EncoderParameter[] parameters;
        if (format.Equals(ImageFormat.Jpeg))
            parameters =
            [
                new(Encoder.Transformation, new long[] { 13, 14, 15, 16, 17 }),
                new(Encoder.Quality, 0L, 100L),
                new(Encoder.LuminanceTable, Array.Empty<short>()),
                new(Encoder.ChrominanceTable, Array.Empty<short>()),
                Items()
            ];
        else if (format.Equals(ImageFormat.Tiff))
            parameters =
            [
                new(Encoder.Compression, new long[] { 2, 3, 4, 5, 6 }),
                new(Encoder.ColorDepth, new long[] { 1, 4, 8, 24, 32 }),
                Mode(), new(Encoder.SaveAsCmyk, 0L)
            ];
        else if (format.Equals(ImageFormat.Png)) parameters = [Items()];
        else if (format.Equals(ImageFormat.Gif)) parameters = [Items(), Mode()];
        else parameters = [];
        return new EncoderParameters(0) { Param = parameters };
    }

    public void Save(string filename, ImageCodecInfo encoder, EncoderParameters? encoderParams)
    {
        ArgumentNullException.ThrowIfNull(filename);
        ArgumentNullException.ThrowIfNull(encoder);
        var format = ImageCodecInfo.EncoderFormat(encoder.Clsid);
        var stream = File.Create(WindowsPath.ForWriting(filename));
        bool retained = false;
        try { retained = WriteImage(stream, format, encoderParams, ownsStream: true); }
        finally { if (!retained) stream.Dispose(); }
    }

    public void Save(Stream stream, ImageCodecInfo encoder, EncoderParameters? encoderParams)
    {
        ArgumentNullException.ThrowIfNull(encoder);
        WriteImage(stream, ImageCodecInfo.EncoderFormat(encoder.Clsid), encoderParams, ownsStream: false);
    }

    public void Save(Stream stream, ImageFormat format) => WriteImage(stream, format, null, ownsStream: false);

    private bool WriteImage(Stream stream, ImageFormat format, EncoderParameters? parameters, bool ownsStream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(format);
        if (this is Metafile metafile && format.Equals(RawFormat))
        {
            stream.Write(metafile.Encoded);
            return false;
        }
        if (SkBitmap == null) throw new ObjectDisposedException(nameof(Image));
        if (parameters?.Value(Encoder.SaveFlag) == (int)EncoderValue.MultiFrame &&
            (format.Equals(ImageFormat.Gif) || format.Equals(ImageFormat.Tiff)))
        {
            if (_writer != null) throw new InvalidOperationException("A multiframe save is already active.");
            var writer = new MultiFrameWriter(stream, format, ownsStream, parameters);
            try { writer.Append(this, parameters); }
            catch { writer.Dispose(); throw; }
            _writer = writer;
            return true;
        }

        if (parameters == null && OriginalAnimation is { } animation && format.Equals(animation.Format))
        {
            stream.Write(animation.Bytes);
            return false;
        }
        if (parameters?.Value(Encoder.Transformation) is int transform && transform is >= 13 and <= 17)
        {
            using var transformed = (Image)Clone();
            transformed.RotateFlip((EncoderValue)transform switch
            {
                EncoderValue.TransformRotate90 => RotateFlipType.Rotate90FlipNone,
                EncoderValue.TransformRotate180 => RotateFlipType.Rotate180FlipNone,
                EncoderValue.TransformRotate270 => RotateFlipType.Rotate270FlipNone,
                EncoderValue.TransformFlipHorizontal => RotateFlipType.RotateNoneFlipX,
                _ => RotateFlipType.RotateNoneFlipY
            });
            transformed.Encode(stream, format, parameters);
        }
        else Encode(stream, format, parameters);
        return false;
    }

    private void Encode(Stream stream, ImageFormat format, EncoderParameters? parameters)
    {
        if (format.Equals(ImageFormat.Tiff) || format.Equals(ImageFormat.Gif))
        {
            using var writer = new MultiFrameWriter(stream, format, false, parameters, single: true);
            writer.Append(this, parameters);
            writer.Finish();
            return;
        }
        if (format.OwnEncoder)
        {
            ImageEncoders.WriteBmp(this, stream);
            return;
        }
        int quality = Math.Clamp(parameters?.Value(Encoder.Quality) ?? format.Quality, 0, 100);
        if (format.SkFormat == SKEncodedImageFormat.Png && IsIndexed)
        {
            PngEncoder.WriteIndexed(this, stream);
            return;
        }
        using var image = SKImage.FromBitmap(SkBitmap!);
        using var data = image.Encode(format.SkFormat, quality)
            ?? throw new NotSupportedException($"Cannot encode {format}.");
        if (format.SkFormat == SKEncodedImageFormat.Png && NeedsMetadata)
            PngEncoder.WriteMetadata(this, data.AsSpan(), stream);
        else if (format.SkFormat == SKEncodedImageFormat.Jpeg && NeedsMetadata)
            ImageEncoders.WriteJpeg(this, data.AsSpan(), stream);
        else data.SaveTo(stream);
    }

    internal bool NeedsMetadata => HorizontalResolution != 96 || VerticalResolution != 96 || _properties?.Count > 0;
    internal int[]? FrameDelays()
    {
        if (_properties == null || !_properties.TryGetValue(0x5100, out var item) || item.Value == null) return null;
        return MemoryMarshal.Cast<byte, int>(item.Value).ToArray();
    }

    internal int? LoopCount => _properties?.TryGetValue(0x5101, out var item) == true &&
        item.Value is { Length: >= 2 } ? BitConverter.ToUInt16(item.Value) : null;

    public void SaveAdd(EncoderParameters encoderParams)
    {
        ArgumentNullException.ThrowIfNull(encoderParams);
        var writer = _writer ?? throw new ExternalException("No multiframe save is active.");
        if (encoderParams.Value(Encoder.SaveFlag) is not ((int)EncoderValue.Flush or (int)EncoderValue.LastFrame))
            throw new ExternalException("A final save flag is required.");
        _writer = null;
        try { writer.Finish(); }
        finally { writer.Dispose(); }
    }

    public void SaveAdd(Image image, EncoderParameters encoderParams)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(encoderParams);
        var writer = _writer ?? throw new ExternalException("No multiframe save is active.");
        if (encoderParams.Value(Encoder.SaveFlag) != (int)writer.AddFlag)
            throw new ExternalException("The selected frame dimension is not valid for this encoder.");
        writer.Append(image, encoderParams);
    }
}
