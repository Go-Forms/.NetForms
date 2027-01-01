using System;
using System.Drawing.Imaging;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Graphics
{
    private MetafileWriter? _recording;

    public delegate bool EnumerateMetafileProc(EmfPlusRecordType recordType, int flags, int dataSize, IntPtr data,
        PlayRecordCallback? callbackData);

    internal static Graphics Record(SKCanvas canvas, MetafileWriter writer) =>
        new(canvas, ownsCanvas: false) { _recording = writer, _dpiX = writer.DpiX, _dpiY = writer.DpiY };

    public void AddMetafileComment(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        CheckAvailable();
        if (_recording == null) throw new ArgumentException("The graphics context is not recording a metafile.");
        _recording.Comment(data);
    }

    private void EnumerateCore(Metafile metafile, RectangleF dest, PointF[]? points, RectangleF? source, GraphicsUnit unit,
        EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? attributes)
    {
        ArgumentNullException.ThrowIfNull(metafile);
        ArgumentNullException.ThrowIfNull(callback);
        if (points != null && points.Length != 3)
            throw new ArgumentException("Three points are required.", "destPoints");
        var bounds = metafile.GetMetafileHeader().Bounds;
        var src = source.HasValue ? SourcePixels(metafile, source.Value, unit) : new RectangleF(PointF.Empty, bounds.Size);
        if (src.Width == 0 || src.Height == 0) return;
        if (dest.Size.IsEmpty && points == null)
            dest.Size = new(src.Width * DpiX / (metafile.HorizontalResolution * PageFactor(DpiX)),
                src.Height * DpiY / (metafile.VerticalResolution * PageFactor(DpiY)));
        points ??= [dest.Location, new(dest.Right, dest.Top), new(dest.Left, dest.Bottom)];

        if (attributes != null)
        {
            using var layer = new Bitmap(bounds.Width, bounds.Height);
            using (var g = FromImage(layer))
            {
                g.Canvas.Translate(-bounds.X, -bounds.Y);
                using var replay = FromCanvas(g.Canvas);
                metafile.Play(replay, callback, callbackData);
            }
            DrawImage(layer, points, src, GraphicsUnit.Pixel, attributes);
            return;
        }

        src.Offset(bounds.Location);
        using var mapping = new Drawing2D.Matrix(src, points);
        int state = Canvas.Save();
        try
        {
            Canvas.Concat(mapping.Skia);
            Canvas.ClipRect(SkiaConvert.ToSK(src));
            using var replay = FromCanvas(Canvas);
            metafile.Play(replay, callback, callbackData);
        }
        finally { Canvas.RestoreToCount(state); }
    }

    private void DrawMetafile(Metafile metafile, RectangleF dest, RectangleF source)
    {
        var picture = metafile.Picture ?? throw new InvalidOperationException("The recording is not complete.");
        var bounds = metafile.Bounds;
        int state = Canvas.Save();
        try
        {
            Canvas.Translate(dest.X, dest.Y);
            Canvas.Scale(dest.Width / source.Width, dest.Height / source.Height);
            Canvas.Translate(-source.X, -source.Y);
            Canvas.ClipRect(new(Math.Min(source.Left, source.Right), Math.Min(source.Top, source.Bottom),
                Math.Max(source.Left, source.Right), Math.Max(source.Top, source.Bottom)));
            Canvas.ClipRect(SKRect.Create(bounds.Width, bounds.Height));
            Canvas.Translate(-bounds.X, -bounds.Y);
            Canvas.DrawPicture(picture);
        }
        finally { Canvas.RestoreToCount(state); }
    }
}
