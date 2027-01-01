using System;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Text;
using Record = System.Drawing.Imaging.EmfPlusRecordType;
using static System.Drawing.Imaging.MetafileRecords;

namespace System.Drawing.Imaging;

internal sealed partial class MetafilePlayer
{
    private readonly record struct Tool(bool IsPen, Color Color, int Style = 0, float Width = 1);
    private sealed record Device(GraphicsState Graphics, Tool Pen, Tool Brush, PointF Position, Color Text, FillMode Fill);
    private readonly Dictionary<int, Tool> _tools = [];
    private readonly List<Device> _devices = [];
    private Tool _pen = new(true, Color.Black), _brush = new(false, Color.White);
    private PointF _position;
    private Color _text = Color.Black;
    private GraphicsPath? _path;
    private FillMode _fill;
    private bool _inPath;

    private static Color Rgb(int rgb) => Color.FromArgb(rgb & 255, (rgb >> 8) & 255, (rgb >> 16) & 255);

    private int FreeSlot()
    {
        int slot = 0;
        while (_tools.ContainsKey(slot)) slot++;
        return slot;
    }

    private void Select(int id)
    {
        if (!_tools.TryGetValue(id, out var tool))
        {
            if ((id & unchecked((int)0x80000000)) == 0) return;
            tool = (id & int.MaxValue) switch
            {
                0 => new(false, Color.White),
                1 => new(false, Color.LightGray),
                2 => new(false, Color.Gray),
                3 => new(false, Color.DarkGray),
                4 => new(false, Color.Black),
                5 => new(false, Color.Empty),
                6 => new(true, Color.White),
                7 => new(true, Color.Black),
                8 => new(true, Color.Empty),
                _ => default
            };
            if (tool == default) return;
        }
        if (tool.IsPen) _pen = tool;
        else _brush = tool;
    }

    private void PaintPath(GraphicsPath path, bool fill, bool stroke)
    {
        if (fill && !_brush.Color.IsEmpty)
        {
            using var brush = new SolidBrush(_brush.Color);
            _g.FillPath(brush, path);
        }
        if (stroke && !_pen.Color.IsEmpty)
        {
            using var pen = new Pen(_pen.Color, Math.Max(1, _pen.Width));
            if (_pen.Style is >= 1 and <= 4) pen.DashStyle = (DashStyle)_pen.Style;
            _g.DrawPath(pen, path);
        }
    }

    private static RectangleF Box(ReadOnlySpan<byte> d, bool wmf) => wmf
        ? RectangleF.FromLTRB(I16(d, 6), I16(d, 4), I16(d, 2), I16(d, 0))
        : RectangleF.FromLTRB(I32(d, 0), I32(d, 4), I32(d, 8), I32(d, 12));

    private static PointF Position(ReadOnlySpan<byte> d, bool wmf) =>
        wmf ? new(I16(d, 2), I16(d, 0)) : new(I32(d, 0), I32(d, 4));

    private void PlayLegacy(Record type, ReadOnlySpan<byte> d)
    {
        bool wmf = type >= Record.WmfRecordBase;
        switch (type)
        {
            case Record.EmfSaveDC:
            case Record.WmfSaveDC:
                if (_devices.Count > 4096) throw Invalid();
                _devices.Add(new(_g.Save(), _pen, _brush, _position, _text, _fill));
                break;
            case Record.EmfRestoreDC:
            case Record.WmfRestoreDC:
            {
                int level = wmf ? I16(d, 0) : I32(d, 0);
                int i = level < 0 ? _devices.Count + level : level - 1;
                if ((uint)i >= _devices.Count) break;
                var device = _devices[i];
                _devices.RemoveRange(i, _devices.Count - i);
                _g.Restore(device.Graphics);
                (_pen, _brush, _position, _text, _fill) = (device.Pen, device.Brush, device.Position, device.Text, device.Fill);
                break;
            }
            case Record.EmfSetWorldTransform:
            case Record.EmfModifyWorldTransform:
                int mode = type == Record.EmfSetWorldTransform ? 4 : I32(d, 24);
                using (var matrix = Transform(d))
                {
                    if (mode == 1) _g.ResetTransform();
                    else if (mode == 4) _g.Transform = matrix;
                    else _g.MultiplyTransform(matrix, mode == 2 ? MatrixOrder.Prepend : MatrixOrder.Append);
                }
                break;
            case Record.EmfSetPolyFillMode:
            case Record.WmfSetPolyFillMode:
                _fill = I16(d, 0) == 2 ? FillMode.Winding : FillMode.Alternate;
                break;
            case Record.EmfCreateBrushIndirect:
            case Record.WmfCreateBrushIndirect:
            {
                int style = wmf ? (ushort)I16(d, 0) : I32(d, 4);
                _tools[wmf ? FreeSlot() : I32(d, 0)] = new(false, style == 1 ? Color.Empty : Rgb(I32(d, wmf ? 2 : 8)));
                break;
            }
            case Record.EmfExtCreatePen:
            case Record.EmfCreatePen:
            case Record.WmfCreatePenIndirect:
            {
                int pos = wmf ? 0 : type == Record.EmfCreatePen ? 4 : 20;
                int style = I16(d, pos) & 15;
                int width = wmf ? I16(d, 2) : I32(d, pos + 4);
                _tools[wmf ? FreeSlot() : I32(d, 0)] = new(true,
                    style == 5 ? Color.Empty : Rgb(I32(d, wmf ? 6 : pos + 12)), style, width);
                break;
            }
            case Record.WmfSelectObject:
                int id = (ushort)I16(d, 0);
                Select((id & 0x8000) == 0 ? id : (id & 0x7fff) | int.MinValue);
                break;
            case Record.EmfSelectObject: Select(I32(d, 0)); break;
            case Record.WmfDeleteObject:
            case Record.EmfDeleteObject: _tools.Remove(wmf ? (ushort)I16(d, 0) : I32(d, 0)); break;
            case Record.EmfBeginPath:
                _path?.Dispose();
                _path = new(_fill);
                _inPath = true;
                break;
            case Record.EmfEndPath: _inPath = false; break;
            case Record.EmfCloseFigure: _path?.CloseFigure(); break;
            case Record.EmfFillPath:
            case Record.EmfStrokePath:
            case Record.EmfStrokeAndFillPath:
            case Record.EmfAbortPath:
                if (_path != null && type != Record.EmfAbortPath)
                    PaintPath(_path, type != Record.EmfStrokePath, type != Record.EmfFillPath);
                _path?.Dispose();
                _path = null;
                _inPath = false;
                break;
            case Record.WmfMoveTo:
            case Record.EmfMoveToEx:
                _position = Position(d, wmf);
                if (_inPath) _path?.StartFigure();
                break;
            case Record.WmfLineTo:
            case Record.EmfLineTo:
            {
                var to = Position(d, wmf);
                if (_inPath) _path!.AddLine(_position, to);
                else
                {
                    using var line = new GraphicsPath();
                    line.AddLine(_position, to);
                    PaintPath(line, false, true);
                }
                _position = to;
                break;
            }
            case Record.WmfRectangle:
            case Record.EmfRectangle:
            case Record.WmfEllipse:
            case Record.EmfEllipse:
            {
                var bounds = Box(d, wmf);
                using var temp = _inPath ? null : new GraphicsPath(_fill);
                var shape = temp ?? _path!;
                if (type is Record.WmfRectangle or Record.EmfRectangle) shape.AddRectangle(bounds);
                else shape.AddEllipse(bounds);
                if (!_inPath) PaintPath(shape, true, true);
                break;
            }
            case Record.WmfIntersectClipRect:
            case Record.EmfIntersectClipRect: _g.IntersectClip(Box(d, wmf)); break;
            case Record.WmfExcludeClipRect:
            case Record.EmfExcludeClipRect: _g.SetClip(Box(d, wmf), CombineMode.Exclude); break;
            case Record.WmfPolygon:
            case Record.WmfPolyline:
            case Record.EmfPolyline:
            case Record.EmfPolyline16:
            case Record.EmfPolyLineTo:
            case Record.EmfPolylineTo16:
            case Record.EmfPolygon:
            case Record.EmfPolygon16:
            case Record.EmfPolyBezier:
            case Record.EmfPolyBezierTo:
            case Record.EmfPolyBezier16:
            case Record.EmfPolyBezierTo16: Poly(type, d, wmf); break;
            case Record.EmfStretchDIBits: StretchDib(d); break;
            case Record.EmfSetTextColor:
            case Record.WmfSetTextColor: _text = Rgb(I32(d, 0)); break;
            case Record.EmfExtTextOutW:
            {
                int offset = I32(d, 40) - 8;
                if (offset < 0) throw Invalid();
                int length = Count(d, 36, 2, offset);
                if (offset > d.Length) throw Invalid();
                using var ink = new SolidBrush(_text);
                _g.DrawString(Encoding.Unicode.GetString(d.Slice(offset, length * 2)), SystemFonts.DefaultFont, ink, I32(d, 28), I32(d, 32));
                break;
            }
        }
    }

    private void Poly(Record type, ReadOnlySpan<byte> d, bool wmf)
    {
        bool relative = type is Record.EmfPolyLineTo or Record.EmfPolylineTo16 or Record.EmfPolyBezierTo or Record.EmfPolyBezierTo16;
        bool polygon = type is Record.WmfPolygon or Record.EmfPolygon or Record.EmfPolygon16;
        int stride = wmf || type >= Record.EmfPolyBezier16 ? 4 : 8;
        int n = wmf ? (ushort)I16(d, 0) : Count(d, 16, stride, 20);
        if (wmf && n > (d.Length - 2) / 4) throw Invalid();
        var points = new PointF[n + (relative ? 1 : 0)];
        if (relative) points[0] = _position;
        for (int i = 0; i < n; i++)
        {
            int p = (wmf ? 2 : 20) + i * stride;
            points[i + (relative ? 1 : 0)] = stride == 4
                ? new(I16(d, p), I16(d, p + 2)) : new(I32(d, p), I32(d, p + 4));
        }
        if (points.Length < 2) return;
        using var temp = _inPath ? null : new GraphicsPath(_fill);
        var path = temp ?? _path!;
        if (!relative) path.StartFigure();
        if (polygon) path.AddPolygon(points);
        else if (type is Record.EmfPolyBezier or Record.EmfPolyBezier16 or Record.EmfPolyBezierTo or Record.EmfPolyBezierTo16)
            path.AddBeziers(points);
        else path.AddLines(points);
        if (!_inPath) PaintPath(path, polygon, true);
        if (relative) _position = points[^1];
    }

    private unsafe void StretchDib(ReadOnlySpan<byte> d)
    {
        int info = I32(d, 40) - 8, bits = I32(d, 48) - 8;
        if (info < 0 || info > d.Length - 40 || bits < 0 || bits > d.Length) throw Invalid();
        if (I32(d, info + 16) != 0 || I16(d, info + 14) is not (24 or 32)) return;
        int width = I32(d, info + 4), signedHeight = I32(d, info + 8);
        if (signedHeight == int.MinValue) throw Invalid();
        int height = Math.Abs(signedHeight);
        CheckPixels(width, height);
        bool rgb = I16(d, info + 14) == 24;
        int stride = (width * (rgb ? 3 : 4) + 3) & ~3;
        if ((long)stride * height > d.Length - bits) throw Invalid();
        if (signedHeight > 0) { bits += (height - 1) * stride; stride = -stride; }
        fixed (byte* p = d)
        {
            using var image = new Bitmap(width, height, stride, rgb ? PixelFormat.Format24bppRgb : PixelFormat.Format32bppRgb,
                (IntPtr)(p + bits));
            _g.DrawImage(image, new Rectangle(I32(d, 16), I32(d, 20), I32(d, 64), I32(d, 68)),
                new Rectangle(I32(d, 24), I32(d, 28), I32(d, 32), I32(d, 36)), GraphicsUnit.Pixel);
        }
    }
}
