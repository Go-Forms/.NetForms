using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using SkiaSharp;

namespace System.Drawing.Imaging;

[Serializable]
public sealed partial class Metafile : Image
{
    private byte[]? _data;
    private MetafileHeader? _header;
    private readonly List<MetafileRecord> _records = [];
    private MetafileWriter? _writer;
    private MetafilePlayer? _player;
    private bool _disposed;

    public Metafile(string filename) : this(File.ReadAllBytes(WindowsPath.ForReading(filename))) { }
    public Metafile(Stream stream) : this(Bitmap.ReadRemaining(stream)) { }
    private Metafile(SerializationInfo info, StreamingContext context) : this((byte[])info.GetValue("Data", typeof(byte[]))!) { }

    internal Metafile(byte[] data)
    {
        SetData(data);
        using var recorder = new SKPictureRecorder();
        var bounds = GetMetafileHeader().Bounds;
        var canvas = recorder.BeginRecording(SKRect.Create(bounds.X, bounds.Y, bounds.Width, bounds.Height), true);
        using (var graphics = Graphics.FromCanvas(canvas))
            Play(graphics, null, IntPtr.Zero);
        Picture = recorder.EndRecording();
    }

    private void SetData(byte[] data)
    {
        _records.Clear();
        _header = MetafileRecords.Read(data, _records);
        if (_header.Bounds.Width < 1 || _header.Bounds.Height < 1) throw MetafileRecords.Invalid();
        _data = data;
        SetFormat(_header);
    }

    private void SetFormat(MetafileHeader header)
    {
        RawFormat = header.IsWmf() ? ImageFormat.Wmf : ImageFormat.Emf;
        PixelFormat = PixelFormat.Format32bppRgb;
        HorizontalResolution = header.DpiX;
        VerticalResolution = header.DpiY;
        Flags = 0x50003;
    }

    internal Rectangle Bounds => _header?.Bounds ?? Rectangle.Empty;
    internal ReadOnlySpan<byte> Encoded => _data ?? throw new InvalidOperationException("The recording is not complete.");

    internal SKBitmap? Rasterize()
    {
        if (Picture == null) return null;
        return Raster(Picture, Bounds);
    }

    internal static SKBitmap Raster(SKPicture picture, Rectangle bounds)
    {
        if (bounds.Width < 1 || bounds.Height < 1 || (long)bounds.Width * bounds.Height > 64L * 1024 * 1024)
            throw new ArgumentException("The metafile frame is too large to rasterize.");
        var bitmap = new SKBitmap(bounds.Width, bounds.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        try
        {
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Transparent);
            canvas.Translate(-bounds.X, -bounds.Y);
            canvas.DrawPicture(picture);
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    public override object Clone() => new Metafile(Encoded.ToArray());
    public MetafileHeader GetMetafileHeader() => _header ?? throw new ObjectDisposedException(nameof(Metafile));
    public static MetafileHeader GetMetafileHeader(string fileName) =>
        MetafileRecords.Read(File.ReadAllBytes(WindowsPath.ForReading(fileName)), []);
    public static MetafileHeader GetMetafileHeader(Stream stream) =>
        MetafileRecords.Read(Bitmap.ReadRemaining(stream), []);

    private Metafile(string? fileName, Stream? stream, IntPtr referenceHdc, RectangleF frame, MetafileFrameUnit unit,
        EmfType type, string? description)
    {
        _writer = new(fileName, stream, referenceHdc, frame, unit, type, description);
        _header = _writer.Header;
        SetFormat(_header);
    }

    internal Graphics StartRecording()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_writer == null) throw new ExternalException("Only a new metafile can be recorded.");
        return _writer.Begin(this);
    }

    internal void Complete(byte[] data, SKPicture picture)
    {
        _writer = null;
        if (_disposed) { picture.Dispose(); return; }
        SetData(data);
        Picture = picture;
    }

    public void PlayRecord(EmfPlusRecordType recordType, int flags, int dataSize, byte[]? data)
    {
        if ((uint)dataSize > (data?.Length ?? 0)) throw new ArgumentOutOfRangeException(nameof(dataSize));
        var player = _player ?? throw new ArgumentException("PlayRecord requires an active enumeration.");
        player.Play(recordType, flags, data.AsSpan(0, dataSize));
    }

    internal unsafe void Play(Graphics graphics, Graphics.EnumerateMetafileProc? callback, IntPtr callbackData)
    {
        var data = _data ?? throw new InvalidOperationException("The recording is not complete.");
        using var player = new MetafilePlayer(graphics);
        var previous = _player;
        _player = player;
        try
        {
            var client = callbackData == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<PlayRecordCallback>(callbackData);
            fixed (byte* start = data)
            {
                foreach (var record in _records)
                {
                    if (callback == null)
                        player.Play(record.Type, record.Flags, data.AsSpan(record.Start, record.Length));
                    else if (!callback(record.Type, record.Flags, record.Length,
                        record.Length == 0 ? IntPtr.Zero : (IntPtr)(start + record.Start), client))
                        break;
                }
            }
        }
        finally { _player = previous; }
    }

    protected override void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            _disposed = true;
            _data = null;
            _header = null;
            try
            {
                if (disposing) _writer?.CloseEmpty();
            }
            finally
            {
                _writer = null;
                base.Dispose(disposing);
            }
        }
    }
}
