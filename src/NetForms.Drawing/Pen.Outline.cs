using System;
using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Pen
{
    internal bool NeedsOutline => _start != _end || _start >= LineCap.Triangle || _alignment != PenAlignment.Center ||
        _compound != null || _transform is { IsIdentity: false } || _dashCap == DashCap.Triangle && _dashPattern != null;

    // Painting, Widen and IsOutlineVisible must all operate on the same stroke geometry.
    internal SKPath Outline(SKPath source, SKPaint paint, float capOffset = 0)
    {
        if (!NeedsOutline) return paint.GetFillPath(source) ?? new SKPath();
        var matrix = _transform?.Skia ?? SKMatrix.Identity;
        // A pen transform changes its nib, not the coordinates of the path.
        matrix.TransX = matrix.TransY = 0;
        using var transformed = new SKPath(source);
        if (!matrix.IsIdentity && matrix.TryInvert(out var inverse)) transformed.Transform(inverse);
        float width = paint.StrokeWidth == 0 ? 1 : paint.StrokeWidth;
        var output = new SKPath();
        using var measure = new SKPathMeasure(transformed, false);
        do
        {
            float length = measure.Length;
            if (!(length > 0) || !float.IsFinite(length)) continue;
            bool closed = measure.IsClosed;
            float trimStart = closed ? 0 : Inset(_start, _startCap, width);
            float trimEnd = closed ? 0 : Inset(_end, _endCap, width);
            using var contour = new SKPath();
            if (trimStart < length - trimEnd)
            {
                measure.GetSegment(trimStart, length - trimEnd, contour, true);
                if (closed) contour.Close();
            }

            paint.StrokeCap = _dashPattern != null && _dashCap == DashCap.Round ? SKStrokeCap.Round : SKStrokeCap.Butt;
            paint.StrokeWidth = width;
            if (_compound != null) AddBands(output, contour, paint, width);
            else if (closed && _alignment is PenAlignment.Inset or PenAlignment.Outset)
            {
                paint.StrokeWidth = 2 * width;
                using var wide = paint.GetFillPath(contour);
                using var band = wide?.Op(contour, _alignment == PenAlignment.Inset ? SKPathOp.Intersect : SKPathOp.Difference);
                if (band != null) Merge(output, band);
            }
            else if (_dashCap == DashCap.Triangle && _dashPattern != null)
                AddTriangleDashes(output, contour, paint, width);
            else
            {
                using var stroke = paint.GetFillPath(contour);
                if (stroke != null) Merge(output, stroke);
            }
            if (!closed)
            {
                if (measure.GetPositionAndTangent(0, out var a, out var ta))
                    AddCap(output, a, new SKPoint(-ta.X, -ta.Y), width, _start, _startCap, capOffset);
                if (measure.GetPositionAndTangent(length, out var b, out var tb))
                    AddCap(output, b, tb, width, _end, _endCap, capOffset);
            }
        }
        while (measure.NextContour());
        if (!matrix.IsIdentity) output.Transform(matrix);
        return output;
    }

    private static float Inset(LineCap cap, CustomLineCap? custom, float width) => cap switch
    {
        LineCap.ArrowAnchor => width * .8660254f,
        LineCap.Custom when custom != null => Math.Max(0, custom.BaseInset * custom.WidthScale * width),
        _ => 0
    };

    private static void Merge(SKPath into, SKPath other)
    {
        if (other.IsEmpty) return;
        if (into.IsEmpty || !into.Op(other, SKPathOp.Union, into)) into.AddPath(other);
    }

    private void AddBands(SKPath output, SKPath path, SKPaint paint, float width)
    {
        using var measure = new SKPathMeasure(path, false);
        float length = measure.Length;
        if (length <= 0) return;
        // Sample an offset centreline for every inked fraction of the stroke. Single
        // segments need only their endpoints; curves use subpixel steps.
        int count = path.PointCount <= 2 ? 1 : (int)Math.Clamp(MathF.Ceiling(length * 2), 1, 8192);
        for (int i = 0; i < _compound!.Length; i += 2)
        {
            float a = _compound[i], b = _compound[i + 1];
            if (a == b) continue;
            float offset = width * ((a + b) * .5f - .5f);
            paint.StrokeWidth = width * (b - a);
            using var band = new SKPath();
            for (int j = 0; j <= count; j++)
            {
                if (!measure.GetPositionAndTangent(length * (j / (float)count), out var p, out var direction)) continue;
                p.X -= direction.Y * offset;
                p.Y += direction.X * offset;
                if (j == 0) band.MoveTo(p);
                else band.LineTo(p);
            }
            if (measure.IsClosed) band.Close();
            using var stroke = paint.GetFillPath(band);
            if (stroke != null) Merge(output, stroke);
        }
    }

    private void AddTriangleDashes(SKPath output, SKPath path, SKPaint paint, float width)
    {
        using var measure = new SKPathMeasure(path, false);
        int count = _dashPattern!.Length * (_dashPattern.Length % 2 + 1);
        float total = 0;
        for (int i = 0; i < count; i++) total += _dashPattern[i % _dashPattern.Length] * width;
        if (total <= 0 || !float.IsFinite(total) || measure.Length / total * count > 32768)
        {
            using var regular = paint.GetFillPath(path);
            if (regular != null) Merge(output, regular);
            return;
        }
        using var dashes = new SKPath();
        float start = -((_dashOffset * width % total + total) % total);
        int steps = (int)Math.Ceiling(measure.Length / total) + 1;
        for (int cycle = 0; cycle <= steps; cycle++)
        {
            float x = start + total * cycle;
            for (int i = 0; i < count && x < measure.Length; i++)
            {
                float next = x + _dashPattern[i % _dashPattern.Length] * width;
                if ((i & 1) == 0 && next > 0)
                    measure.GetSegment(Math.Max(0, x), Math.Min(next, measure.Length), dashes, true);
                x = next;
            }
        }
        using var dashPaint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeJoin = paint.StrokeJoin };
        using var shape = dashPaint.GetFillPath(dashes);
        if (shape != null) Merge(output, shape);
        AddCaps(output, dashes, width, LineCap.Triangle, LineCap.Triangle, null, null);
    }

    internal static void AddCaps(SKPath output, SKPath path, float width,
        LineCap start, LineCap end, CustomLineCap? startCap, CustomLineCap? endCap)
    {
        using var measure = new SKPathMeasure(path, false);
        do
        {
            if (measure.IsClosed || measure.Length == 0) continue;
            if (measure.GetPositionAndTangent(0, out var a, out var ta))
                AddCap(output, a, new SKPoint(-ta.X, -ta.Y), width, start, startCap);
            if (measure.GetPositionAndTangent(measure.Length, out var b, out var tb))
                AddCap(output, b, tb, width, end, endCap);
        }
        while (measure.NextContour());
    }

    private static void AddCap(SKPath output, SKPoint tip, SKPoint tangent, float width, LineCap style, CustomLineCap? custom,
        float offset = 0)
    {
        if (style is LineCap.Flat or LineCap.NoAnchor or LineCap.AnchorMask) return;
        if (style != LineCap.Square) tip.Offset(offset, offset);
        using var profile = custom?.Profile() ?? new SKPath();
        switch (style)
        {
            case LineCap.Round: profile.AddCircle(0, 0, .5f); break;
            case LineCap.Square: profile.AddRect(new SKRect(-.5f, 0, .5f, .5f)); break;
            case LineCap.Triangle:
                profile.MoveTo(-.5f, 0); profile.LineTo(0, .5f); profile.LineTo(.5f, 0); profile.Close();
                break;
            case LineCap.RoundAnchor: profile.AddCircle(0, 0, 1); break;
            case LineCap.SquareAnchor: profile.AddRect(new SKRect(-.7071f, -.7071f, .7071f, .7071f)); break;
            case LineCap.DiamondAnchor:
                profile.MoveTo(-1, 0); profile.LineTo(0, 1); profile.LineTo(1, 0); profile.LineTo(0, -1); profile.Close();
                break;
            case LineCap.ArrowAnchor:
                profile.MoveTo(-1, -1.73205f); profile.LineTo(0, 0); profile.LineTo(1, -1.73205f); profile.Close();
                break;
        }
        float scale = (custom?.WidthScale ?? 1) * width;
        var transform = new SKMatrix(tangent.Y * scale, tangent.X * scale, tip.X,
            -tangent.X * scale, tangent.Y * scale, tip.Y, 0, 0, 1);
        profile.Transform(transform);
        Merge(output, profile);
    }
}
