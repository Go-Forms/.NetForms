using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;

namespace System.Drawing.Imaging;

/// <summary>Append GIF frames or TIFF directories without retaining decoded pages.</summary>
internal sealed class MultiFrameWriter : IDisposable
{
    private readonly Stream _destination, _output;
    private readonly bool _ownsStream, _single, _gif;
    private readonly int _compression, _depth;
    private readonly long _start;
    private long _nextDirectory;
    private int _count;
    private Size _size;
    private int[]? _delays;

    internal MultiFrameWriter(Stream stream, ImageFormat format, bool ownsStream, EncoderParameters? parameters,
        bool single = false)
    {
        _destination = stream;
        _gif = format.Equals(ImageFormat.Gif);
        _output = _gif || stream.CanSeek ? stream : new MemoryStream();
        _ownsStream = ownsStream;
        _single = single;
        _start = _output.CanSeek ? _output.Position : 0;
        _compression = parameters?.Value(Encoder.Compression) ?? (int)EncoderValue.CompressionNone;
        _depth = parameters?.Value(Encoder.ColorDepth) ?? 0;
    }

    internal EncoderValue AddFlag => _gif ? EncoderValue.FrameDimensionTime : EncoderValue.FrameDimensionPage;

    internal void Append(Image image, EncoderParameters? options)
    {
        if (image.SkBitmap == null) throw new ObjectDisposedException(nameof(image));
        if (_gif)
        {
            if (_count == 0)
            {
                _size = image.Size;
                _delays = image.FrameDelays();
            }
            if (image.Width > _size.Width || image.Height > _size.Height)
                throw new ExternalException("The frame is larger than the GIF canvas.");
            int delay = _delays != null && _count < _delays.Length ? _delays[_count] :
                image.FrameDelays() is { Length: > 0 } delays ? delays[0] : _single ? 0 : 10;
            ImageEncoders.WriteGifFrame(_output, image, _count == 0, !_single, delay);
        }
        else
        {
            if (_count == 0)
            {
                _output.Write("II*\0"u8);
                _nextDirectory = _output.Position;
                _output.Write([0, 0, 0, 0]);
            }
            if (((_output.Position - _start) & 1) != 0) _output.WriteByte(0);
            uint offset = checked((uint)(_output.Position - _start));
            long next = TiffCodec.WritePage(_output, _start, image, options?.Value(Encoder.Compression) ?? _compression,
                options?.Value(Encoder.ColorDepth) ?? _depth);
            // Link the page only after its complete directory and data exist.
            long end = _output.Position;
            _output.Position = _nextDirectory;
            Span<byte> link = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(link, offset);
            _output.Write(link);
            _output.Position = end;
            _nextDirectory = next;
        }
        _count++;
    }

    internal void Finish()
    {
        if (_gif) _output.WriteByte(0x3B);
        if (!ReferenceEquals(_output, _destination))
        {
            _output.Position = 0;
            _output.CopyTo(_destination);
        }
        _destination.Flush();
    }

    public void Dispose()
    {
        if (!ReferenceEquals(_output, _destination)) _output.Dispose();
        if (_ownsStream) _destination.Dispose();
    }
}
