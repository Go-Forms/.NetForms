using System;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using SkiaSharp;
using Record = System.Drawing.Imaging.EmfPlusRecordType;
using static System.Drawing.Imaging.MetafileRecords;

namespace System.Drawing.Imaging;

/// <summary>State for one playback. The same interpreter is used by DrawImage and an explicit PlayRecord callback.</summary>
internal sealed partial class MetafilePlayer(Graphics graphics) : IDisposable
{
    private readonly Graphics _g = graphics;
    private readonly IDisposable?[] _objects = new IDisposable?[256];
    private readonly List<(int Id, GraphicsState State)> _states = [];
    private MemoryStream? _chunks;
    private int _chunkId;
    private long _decodedPixels;

    public void Dispose()
    {
        foreach (var obj in _objects) obj?.Dispose();
        _chunks?.Dispose();
        _path?.Dispose();
    }

    private static PointF PointAt(ReadOnlySpan<byte> d, int at, bool compact) =>
        compact ? new(I16(d, at), I16(d, at + 2)) : new(F32(d, at), F32(d, at + 4));

    private static RectangleF Rect(ReadOnlySpan<byte> d, int at, bool compact = false)
    {
        var p = PointAt(d, at, compact);
        var size = PointAt(d, at + (compact ? 4 : 8), compact);
        return new(p.X, p.Y, size.X, size.Y);
    }

    private static Matrix Transform(ReadOnlySpan<byte> d) =>
        new(F32(d, 0), F32(d, 4), F32(d, 8), F32(d, 12), F32(d, 16), F32(d, 20));

    private static int Count(ReadOnlySpan<byte> d, int pos, int stride, int start)
    {
        int n = I32(d, pos);
        if (n is < 0 or > 1_000_000 || n > (d.Length - start) / stride) throw Invalid();
        return n;
    }

    private static PointF[] Points(ReadOnlySpan<byte> d, int at, bool compact)
    {
        int stride = compact ? 4 : 8;
        var points = new PointF[Count(d, at, stride, at + 4)];
        for (int i = 0; i < points.Length; i++) points[i] = PointAt(d, at + 4 + i * stride, compact);
        return points;
    }

    private SolidBrush? BrushAt(int flags, ReadOnlySpan<byte> d)
    {
        if ((flags & 0x8000) != 0) return new(Color.FromArgb(I32(d, 0)));
        return (_objects[I32(d, 0) & 255] as SolidBrush)?.Clone() as SolidBrush;
    }

    internal void Play(Record type, int flags, ReadOnlySpan<byte> d)
    {
        if (type is < Record.Header or >= Record.WmfRecordBase)
        {
            PlayLegacy(type, d);
            return;
        }
        int id = flags & 255;
        bool compact = (flags & 0x4000) != 0;
        var order = (flags & 0x2000) != 0 ? MatrixOrder.Append : MatrixOrder.Prepend;
        var pen = _objects[id] as Pen;
        var path = _objects[id] as GraphicsPath;
        switch (type)
        {
            case Record.Object: ReadObject(flags, d); break;
            case Record.Clear: _g.Clear(Color.FromArgb(I32(d, 0))); break;
            case Record.FillRects:
            case Record.DrawRects:
            {
                bool fill = type == Record.FillRects;
                int at = fill ? 4 : 0, stride = compact ? 8 : 16;
                using var brush = fill ? BrushAt(flags, d) : null;
                int n = Count(d, at, stride, at + 4);
                for (int i = 0; i < n; i++)
                {
                    var r = Rect(d, at + 4 + stride * i, compact);
                    if (brush != null) _g.FillRectangle(brush, r);
                    if (!fill && pen != null) _g.DrawRectangle(pen, r);
                }
                break;
            }
            case Record.FillEllipse:
            case Record.FillPie:
            {
                using var brush = BrushAt(flags, d);
                if (brush == null) break;
                if (type == Record.FillEllipse) _g.FillEllipse(brush, Rect(d, 4, compact));
                else _g.FillPie(brush, Rect(d, 12, compact), F32(d, 4), F32(d, 8));
                break;
            }
            case Record.DrawEllipse when pen != null: _g.DrawEllipse(pen, Rect(d, 0, compact)); break;
            case Record.DrawPie when pen != null: _g.DrawPie(pen, Rect(d, 8, compact), F32(d, 0), F32(d, 4)); break;
            case Record.DrawArc when pen != null: _g.DrawArc(pen, Rect(d, 8, compact), F32(d, 0), F32(d, 4)); break;
            case Record.FillPolygon when (flags & 0x800) == 0:
            {
                using var brush = BrushAt(flags, d);
                if (brush != null) _g.FillPolygon(brush, Points(d, 4, compact));
                break;
            }
            case Record.DrawLines when pen != null && (flags & 0x800) == 0:
            {
                var points = Points(d, 0, compact);
                if ((flags & 0x2000) != 0) _g.DrawPolygon(pen, points);
                else _g.DrawLines(pen, points);
                break;
            }
            case Record.DrawBeziers when pen != null && (flags & 0x800) == 0:
                _g.DrawBeziers(pen, Points(d, 0, compact));
                break;
            case Record.DrawPath when path != null:
                if (_objects[I32(d, 0) & 255] is Pen outline) _g.DrawPath(outline, path);
                break;
            case Record.FillPath when path != null:
            {
                using var brush = BrushAt(flags, d);
                if (brush != null) _g.FillPath(brush, path);
                break;
            }
            case Record.DrawImage:
            case Record.DrawImagePoints:
            {
                if (_objects[id] is not Image image || (flags & 0x800) != 0) break;
                var src = Rect(d, 8);
                var unit = (GraphicsUnit)I32(d, 4);
                if (type == Record.DrawImage) _g.DrawImage(image, Rect(d, 24, compact), src, unit);
                else _g.DrawImage(image, Points(d, 24, compact), src, unit);
                break;
            }
            case Record.DrawString when _objects[id] is Font font:
            {
                int count = Count(d, 8, 2, 28);
                using var brush = BrushAt(flags, d);
                if (brush != null) _g.DrawString(Encoding.Unicode.GetString(d.Slice(28, count * 2)), font, brush, Rect(d, 12));
                break;
            }
            case Record.SetAntiAliasMode: _g.SmoothingMode = (flags & 1) != 0 ? SmoothingMode.AntiAlias : SmoothingMode.None; break;
            case Record.SetInterpolationMode: _g.InterpolationMode = (InterpolationMode)id; break;
            case Record.SetCompositingMode: _g.CompositingMode = (CompositingMode)id; break;
            case Record.SetPixelOffsetMode: _g.PixelOffsetMode = (PixelOffsetMode)id; break;
            case Record.SetCompositingQuality: _g.CompositingQuality = (CompositingQuality)id; break;
            case Record.SetTextRenderingHint: _g.TextRenderingHint = (Text.TextRenderingHint)id; break;
            case Record.SetRenderingOrigin: _g.RenderingOrigin = new(I32(d, 0), I32(d, 4)); break;
            case Record.Save:
            case Record.BeginContainerNoParams:
                if (_states.Count > 4096) throw Invalid();
                _states.Add((I32(d, 0), _g.Save()));
                break;
            case Record.Restore:
            case Record.EndContainer:
                int index = I32(d, 0);
                for (int j = _states.Count - 1; j >= 0; j--)
                    if (_states[j].Id == index)
                    {
                        _g.Restore(_states[j].State);
                        _states.RemoveRange(j, _states.Count - j);
                        break;
                    }
                break;
            case Record.SetWorldTransform:
            case Record.MultiplyWorldTransform:
                using (var matrix = Transform(d))
                {
                    if (type == Record.SetWorldTransform) _g.Transform = matrix;
                    else _g.MultiplyTransform(matrix, order);
                }
                break;
            case Record.ResetWorldTransform: _g.ResetTransform(); break;
            case Record.TranslateWorldTransform: _g.TranslateTransform(F32(d, 0), F32(d, 4), order); break;
            case Record.ScaleWorldTransform: _g.ScaleTransform(F32(d, 0), F32(d, 4), order); break;
            case Record.RotateWorldTransform: _g.RotateTransform(F32(d, 0), order); break;
            case Record.SetPageTransform: _g.PageUnit = (GraphicsUnit)id; _g.PageScale = F32(d, 0); break;
            case Record.ResetClip: _g.ResetClip(); break;
            case Record.SetClipRect: _g.SetClip(Rect(d, 0), (CombineMode)((flags >> 8) & 15)); break;
            case Record.SetClipPath when path != null: _g.SetClip(path, (CombineMode)((flags >> 8) & 15)); break;
            case Record.OffsetClip: _g.TranslateClip(F32(d, 0), F32(d, 4)); break;
        }
    }
}
