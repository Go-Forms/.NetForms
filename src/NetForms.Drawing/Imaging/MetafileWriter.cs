using System;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;
using Record = System.Drawing.Imaging.EmfPlusRecordType;

namespace System.Drawing.Imaging;

/// <summary>Retain the vector picture for display and write an interoperable EMF stream on Graphics.Dispose.</summary>
internal sealed class MetafileWriter
{
    private readonly string? _file, _description;
    private readonly Stream? _stream;
    private readonly int _pxX, _pxY, _mmX, _mmY;
    private readonly List<Command> _commands = [];
    private readonly record struct Command(Record Type, Color Color, RectangleF Values, float Width, byte[]? Data);
    private int _drawCount;
    private Metafile? _owner;
    private SKPictureRecorder? _recorder;
    internal MetafileHeader Header { get; }
    internal int DpiX { get; }
    internal int DpiY { get; }

    internal MetafileWriter(string? file, Stream? stream, IntPtr hdc, RectangleF frame, MetafileFrameUnit unit,
        EmfType type, string? description)
    {
        if (type is < EmfType.EmfOnly or > EmfType.EmfPlusDual) throw new ArgumentException("Invalid metafile type.");
        if (unit is < MetafileFrameUnit.Pixel or > MetafileFrameUnit.GdiCompatible) throw new ArgumentException("Invalid frame unit.");
        if (stream is { CanWrite: false }) throw new ArgumentException("A writable stream is required.", nameof(stream));
        if (OperatingSystem.IsWindows() && hdc == IntPtr.Zero) throw new ArgumentException("Invalid reference device context.");
        _file = file == null ? null : WindowsPath.ForWriting(file);
        _stream = stream;
        _description = description;
        _pxX = Cap(8, 960);
        _pxY = Cap(10, 960);
        _mmX = Cap(4, 254);
        _mmY = Cap(6, 254);
        DpiX = Cap(88, 96);
        DpiY = Cap(90, 96);
        float dx = _pxX * 25.4f / _mmX, dy = _pxY * 25.4f / _mmY;
        float Scale(float dpi) => unit == MetafileFrameUnit.GdiCompatible ? dpi / 2540f :
            Graphics.PixelsPerUnit((GraphicsUnit)unit, dpi);
        float sx = Scale(dx), sy = Scale(dy);
        if (!frame.IsEmpty)
        {
            if (!(frame.Width > 0) || !(frame.Height > 0) || !float.IsFinite(frame.Right) || !float.IsFinite(frame.Bottom))
                throw new ArgumentException("Invalid frame.");
            frame = new(frame.X * sx, frame.Y * sy, 1 + (frame.Width - 1) * sx, 1 + (frame.Height - 1) * sy);
        }
        bool plus = type != EmfType.EmfOnly;
        Header = new()
        {
            Type = (MetafileType)type, Frame = frame, Version = plus ? MetafileRecords.PlusVersion : 0x10000,
            LogicalDpiX = plus ? DpiX : 0, LogicalDpiY = plus ? DpiY : 0, DpiX = dx, DpiY = dy,
            EmfPlusHeaderSize = plus ? 28 : 0, Display = plus
        };

        int Cap(int index, int fallback) =>
            OperatingSystem.IsWindows() && GetDeviceCaps(hdc, index) is > 0 and var v ? v : fallback;
    }

    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr device, int index);

    internal Graphics Begin(Metafile owner)
    {
        if (_recorder != null) throw new InvalidOperationException("The metafile is being recorded.");
        _owner = owner;
        _recorder = new SKPictureRecorder();
        var canvas = _recorder.BeginRecording(new SKRect(-4194304, -4194304, 4194304, 4194304), true);
        return Graphics.Record(canvas, this);
    }

    internal void Comment(byte[] data) =>
        _commands.Add(new(Record.Comment, default, default, 0, (byte[])data.Clone()));

    internal void Clear(Color color)
    {
        _commands.Add(new(Record.Clear, color, default, 0, null));
        _drawCount++;
    }

    internal void Fill(Brush brush, bool ellipse, RectangleF bounds)
    {
        if (brush is not SolidBrush solid) return;
        _commands.Add(new(ellipse ? Record.FillEllipse : Record.FillRects, solid.Color, bounds, 0, null));
        _drawCount++;
    }

    internal void Stroke(Pen pen, Record type, RectangleF values)
    {
        if (pen.NeedsOutline || pen.PenType != PenType.SolidColor || pen.DashStyle != DashStyle.Solid) return;
        _commands.Add(new(type, pen.Color, values, pen.Width, null));
        _drawCount++;
    }

    internal void CloseEmpty()
    {
        if (_recorder != null || (_stream == null && _file == null)) return;
        using var recorder = new SKPictureRecorder();
        recorder.BeginRecording(SKRect.Create(1, 1));
        using var picture = recorder.EndRecording();
        Write(picture);
    }

    internal void Finish()
    {
        if (_recorder == null) return;
        using var recorder = _recorder;
        _recorder = null;
        var picture = recorder.EndRecording();
        try { _owner!.Complete(Write(picture), picture); }
        catch { picture.Dispose(); throw; }
        finally { _owner = null; }
    }

    private byte[] Write(SKPicture picture)
    {
        var frame = Header.Bounds;
        if (frame.IsEmpty)
        {
            SKRect content = picture.CullRect;
            frame = content.IsEmpty || content.Width >= 8388608 || content.Height >= 8388608
                ? new Rectangle(0, 0, 1, 1)
                : Rectangle.FromLTRB((int)MathF.Floor(content.Left), (int)MathF.Floor(content.Top),
                    (int)MathF.Ceiling(content.Right) + 1, (int)MathF.Ceiling(content.Bottom) + 1);
        }

        // Skia retains clips, transforms, glyphs and arbitrary shaders. If any drawing could not
        // be represented by the vector commands, preserve it in an EMF+ image object instead.
        bool vector = picture.ApproximateOperationCount == _drawCount;
        using var pixels = !vector || !Header.IsEmfPlusOnly() ? Metafile.Raster(picture, frame) : null;
        using var emf = new EnhancedMetafile(frame, Header, _pxX, _pxY, _mmX, _mmY, _description);
        if (Header.IsEmfPlus())
        {
            emf.Plus(Record.Header, Header.IsEmfPlusDual() ? 1 : 0, writer =>
            {
                writer.Write(MetafileRecords.PlusVersion);
                writer.Write(1);
                writer.Write(DpiX);
                writer.Write(DpiY);
            });
            if (!vector) emf.Image(pixels!, frame);
            foreach (var command in _commands)
            {
                if (command.Type == Record.Comment) emf.Comment(command.Data!, true);
                else if (vector) Draw(emf, command);
            }
        }
        if (!Header.IsEmfPlusOnly())
        {
            emf.Dib(pixels!, frame);
            if (Header.IsEmf())
                foreach (var command in _commands)
                    if (command.Type == Record.Comment) emf.Comment(command.Data!, false);
        }
        if (Header.IsEmfPlus()) emf.Plus(Record.EndOfFile, 0, null);
        byte[] file = emf.Finish();
        if (_file != null) File.WriteAllBytes(_file, file);
        _stream?.Write(file);
        return file;
    }

    private static void Draw(EnhancedMetafile emf, Command command)
    {
        bool fill = command.Type is Record.FillRects or Record.FillEllipse;
        if (!fill && command.Type != Record.Clear)
            emf.Plus(Record.Object, 0x200, writer =>
            {
                writer.Write(MetafileRecords.PlusVersion);
                writer.Write(0); // pen, default caps, solid style, world units
                writer.Write(0);
                writer.Write(0);
                writer.Write(command.Width);
                writer.Write(MetafileRecords.PlusVersion);
                writer.Write(0); // solid brush
                writer.Write(command.Color.ToArgb());
            });
        emf.Plus(command.Type, fill ? 0x8000 : 0, writer =>
        {
            if (fill || command.Type == Record.Clear) writer.Write(command.Color.ToArgb());
            if (command.Type == Record.Clear) return;
            if (command.Type is Record.FillRects or Record.DrawRects) writer.Write(1);
            if (command.Type == Record.DrawLines) writer.Write(2);
            writer.Write(command.Values.X);
            writer.Write(command.Values.Y);
            writer.Write(command.Values.Width);
            writer.Write(command.Values.Height);
        });
    }
}
