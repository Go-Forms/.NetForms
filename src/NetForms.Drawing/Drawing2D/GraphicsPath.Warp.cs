using System;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

public sealed partial class GraphicsPath
{
    public void Warp(PointF[] destPoints, RectangleF srcRect) =>
        Warp(Required(destPoints), srcRect);

    public void Warp(PointF[] destPoints, RectangleF srcRect, Matrix? matrix) =>
        Warp(Required(destPoints), srcRect, matrix);

    public void Warp(PointF[] destPoints, RectangleF srcRect, Matrix? matrix, WarpMode warpMode) =>
        Warp(Required(destPoints), srcRect, matrix, warpMode);

    public void Warp(PointF[] destPoints, RectangleF srcRect, Matrix? matrix, WarpMode warpMode, float flatness) =>
        Warp(Required(destPoints), srcRect, matrix, warpMode, flatness);

    public void Warp(ReadOnlySpan<PointF> destPoints, RectangleF srcRect, Matrix? matrix = null,
        WarpMode warpMode = WarpMode.Perspective, float flatness = .25f)
    {
        if (destPoints.Length is not (3 or 4))
            throw new ArgumentException("Supply three or four corners.", nameof(destPoints));
        if (srcRect.Width == 0 || srcRect.Height == 0) throw new ArgumentException("The source rectangle is empty.");
        if (warpMode is not (WarpMode.Bilinear or WarpMode.Perspective)) { Reset(); return; }
        if (_path.IsEmpty) return;

        PointF a = destPoints[0], b = destPoints[1], c = destPoints[2];
        double kx = 0, ky = 0, gx = 0, gy = 0;
        if (destPoints.Length == 4)
        {
            var d = destPoints[3];
            kx = (double)d.X - b.X - c.X + a.X;
            ky = (double)d.Y - b.Y - c.Y + a.Y;
            if (warpMode == WarpMode.Perspective && (kx != 0 || ky != 0))
            {
                // Solve for the two projective coefficients in 1 + gx*u + gy*v.
                double bx = b.X - d.X, by = b.Y - d.Y, cx = c.X - d.X, cy = c.Y - d.Y;
                double det = bx * cy - by * cx;
                if (det == 0) throw new ArgumentException("The destination corners are collinear.");
                gx = (kx * cy - ky * cx) / det;
                gy = (ky * bx - kx * by) / det;
                kx = ky = 0;
            }
        }

        SKPoint Map(PointF p)
        {
            double u = (p.X - srcRect.Left) / (double)srcRect.Width;
            double v = (p.Y - srcRect.Top) / (double)srcRect.Height;
            double w = 1 + gx * u + gy * v;
            double x = (a.X * (1 - u - v) + (1 + gx) * u * b.X + (1 + gy) * v * c.X + kx * u * v) / w;
            double y = (a.Y * (1 - u - v) + (1 + gx) * u * b.Y + (1 + gy) * v * c.Y + ky * u * v) / w;
            if (!float.IsFinite((float)x) || !float.IsFinite((float)y))
                throw new ArgumentException("A point lies outside the finite projection.");
            return new SKPoint((float)x, (float)y);
        }

        using var source = (GraphicsPath)Clone();
        source.Flatten(null, flatness);
        var (points, types) = source.GetData();
        bool bilinear = kx != 0 || ky != 0;
        var target = new SKPath { FillType = _path.FillType };
        // A bilinear map sends an oblique line to a parabola. Subdivide only until
        // the mapped midpoint is sufficiently close to the mapped segment.
        void Segment(PointF p, PointF q, SKPoint start, SKPoint end, int depth = 0, bool closing = false)
        {
            if (bilinear && depth < 12)
            {
                var mid = new PointF(p.X * .5f + q.X * .5f, p.Y * .5f + q.Y * .5f);
                var mapped = Map(mid);
                double dx = end.X - start.X, dy = end.Y - start.Y;
                double offset = dx * (mapped.Y - start.Y) - dy * (mapped.X - start.X);
                // Distance to the chord, rounded to the nearest sixteenth of a pixel.
                const double threshold = .5 + 1d / 32;
                if (offset * offset > threshold * threshold * (dx * dx + dy * dy))
                {
                    Segment(p, mid, start, mapped, depth + 1);
                    Segment(mid, q, mapped, end, depth + 1, closing);
                    return;
                }
            }
            if (!closing) target.LineTo(end);
        }
        try
        {
            int first = 0;
            SKPoint start = default, previous = default;
            for (int i = 0; i < points.Count; i++)
            {
                var mapped = Map(points[i]);
                if (i == 0 || (types[i] & 7) == 0)
                {
                    first = i;
                    start = mapped;
                    target.MoveTo(mapped);
                }
                else Segment(points[i - 1], points[i], previous, mapped);
                if ((types[i] & (byte)PathPointType.CloseSubpath) != 0)
                {
                    if (bilinear) Segment(points[i], points[first], mapped, start, closing: true);
                    target.Close();
                }
                previous = mapped;
            }
            if (matrix != null) target.Transform(matrix.Skia);
        }
        catch { target.Dispose(); throw; }
        InvalidateHitPath();
        _path.Dispose();
        _path = target;
        _tags = null;
    }
}
