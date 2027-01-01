using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

public sealed partial class GraphicsPath
{
    // Skia keeps the segment verbs, but has no storage for GDI+ markers and dash bits.
    // Allocate the extra data only when the path actually has those flags.
    private Dictionary<int, byte>? _tags;
    internal int MarkerVersion { get; private set; }

    internal void UpdateMarkers(Span<byte> types)
    {
        for (int i = 0; i < types.Length; i++)
            types[i] = (byte)((types[i] & ~(int)PathPointType.PathMarker) |
                ((_tags?.GetValueOrDefault(i) ?? 0) & (int)PathPointType.PathMarker));
    }

    internal static ReadOnlySpan<T> Required<T>(T[] points, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(points))] string? name = null)
        => points ?? throw new ArgumentNullException(name);

    private void AddTag(int index, byte value)
    {
        if (value == 0) return;
        _tags ??= new();
        _tags[index] = (byte)(_tags.GetValueOrDefault(index) | value);
    }

    public void SetMarkers()
    {
        int count = PointCount;
        if (count > 1)
        {
            AddTag(count - 1, (byte)PathPointType.PathMarker);
            MarkerVersion++;
        }
    }

    public void ClearMarkers()
    {
        if (_tags == null) return;
        MarkerVersion++;
        var old = _tags;
        _tags = null;
        foreach (var (i, flags) in old) AddTag(i, (byte)(flags & ~(int)PathPointType.PathMarker));
    }

    public int GetPathPoints(Span<PointF> destination)
    {
        if (destination.IsEmpty) return 0;
        var points = GetData().points;
        if (destination.Length < points.Count) throw new OutOfMemoryException("The destination is too small for the path.");
        CollectionsMarshal.AsSpan(points).CopyTo(destination);
        return points.Count;
    }

    public int GetPathTypes(Span<byte> destination)
    {
        if (destination.IsEmpty) return 0;
        var types = GetData().types;
        if (destination.Length < types.Count) throw new OutOfMemoryException("The destination is too small for the path.");
        CollectionsMarshal.AsSpan(types).CopyTo(destination);
        return types.Count;
    }

    public void AddRoundedRectangle(Rectangle rect, Size radius) => AddRoundedRectangle((RectangleF)rect, radius);

    public void AddRoundedRectangle(RectangleF rect, SizeF radius)
    {
        if (radius.Width <= 0 || radius.Height <= 0) throw new ArgumentException("Corner dimensions must be positive.");
        // System.Drawing uses the size of the bounding ellipse for each quarter-arc.
        StartFigure();
        AddArc(rect.Right - radius.Width, rect.Top, radius.Width, radius.Height, 270, 90);
        AddArc(rect.Right - radius.Width, rect.Bottom - radius.Height, radius.Width, radius.Height, 0, 90);
        AddArc(rect.Left, rect.Bottom - radius.Height, radius.Width, radius.Height, 90, 90);
        AddArc(rect.Left, rect.Top, radius.Width, radius.Height, 180, 90);
        CloseFigure();
    }

    private void AppendArc(RectangleF rect, float startAngle, float sweepAngle, bool pie)
    {
        if (!(rect.Width > 0 && rect.Height > 0 && float.IsFinite(startAngle) && float.IsFinite(sweepAngle)))
            throw new ArgumentException("Invalid arc.");
        InvalidateHitPath();
        double rx = rect.Width / 2d, ry = rect.Height / 2d;
        double cx = rect.Left + rx, cy = rect.Top + ry;
        if (pie)
        {
            StartFigure();
            Begin(new PointF((float)cx, (float)cy));
        }
        if (sweepAngle == 0)
        {
            if (pie) CloseFigure();
            return;
        }

        // Public angles are bearings of a ray from the centre. The ellipse's parametric
        // angle differs from that bearing whenever the two radii are unequal.
        double Parameter(double degrees)
        {
            var (sin, cos) = Math.SinCos(degrees * (Math.PI / 180));
            return Math.Atan2(rx * sin, ry * cos);
        }

        bool full = Math.Abs(sweepAngle) >= 360;
        double bearing = startAngle % 360;
        double first = Parameter(bearing);
        double sweep = Parameter(bearing + sweepAngle) - first;
        if (full) sweep = Math.CopySign(Math.Tau, sweepAngle);
        else if (sweep * sweepAngle < 0) sweep += Math.CopySign(Math.Tau, sweepAngle);
        var (s, c) = Math.SinCos(first);
        float x = (float)(cx + rx * c), y = (float)(cy + ry * s);
        if (_figureOpen) _path.LineTo(x, y);
        else Begin(new PointF(x, y));

        const double quadrant = Math.PI / 2;
        int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / quadrant - 1e-10));
        double t = first;
        for (int i = 1; i <= n; i++)
        {
            double next = i == n ? first + sweep : first + Math.CopySign(quadrant * i, sweep);
            var (sn, cn) = Math.SinCos(next);
            double k = 4d / 3 * Math.Tan((next - t) / 4);
            _path.CubicTo((float)(cx + rx * (c - k * s)), (float)(cy + ry * (s + k * c)),
                (float)(cx + rx * (cn + k * sn)), (float)(cy + ry * (sn - k * cn)),
                (float)(cx + rx * cn), (float)(cy + ry * sn));
            (s, c, t) = (sn, cn, next);
        }
        // GDI+ emits a final zero-length cubic at the positive X axis. This also
        // occurs at the opposite axis for a noncircular bounding ellipse.
        if (!full && Math.Abs(Math.Abs(sweep) - n * quadrant) < 1e-10 &&
            ((Math.Abs(s) < 1e-10 && (c > 0 || rx != ry || sweep < 0)) ||
             (Math.Abs(c) < 1e-10 && sweep < 0)))
        {
            var end = _path.LastPoint;
            _path.CubicTo(end, end, end);
        }
        if (pie || full) CloseFigure();
    }

    public bool IsVisible(int x, int y, Graphics? graphics) => IsVisible(new PointF(x, y), graphics);
    public bool IsVisible(float x, float y, Graphics? graphics) => IsVisible(new PointF(x, y), graphics);
    public bool IsOutlineVisible(int x, int y, Pen pen) => IsOutlineVisible(new PointF(x, y), pen);
    public bool IsOutlineVisible(float x, float y, Pen pen) => IsOutlineVisible(new PointF(x, y), pen);
    public bool IsOutlineVisible(int x, int y, Pen pen, Graphics? graphics) => IsOutlineVisible(new PointF(x, y), pen, graphics);
    public bool IsOutlineVisible(float x, float y, Pen pen, Graphics? graphics) => IsOutlineVisible(new PointF(x, y), pen, graphics);
    public bool IsOutlineVisible(Point pt, Pen pen, Graphics? graphics) => IsOutlineVisible((PointF)pt, pen, graphics);

    private GraphicsPath? _hitPath;

    // GDI+ tests a flattened boundary. Reuse it across successive pointer moves.
    private SKPath HitPath
    {
        get
        {
            if ((_path.SegmentMasks & ~SKPathSegmentMask.Line) == 0) return _path;
            if (_hitPath == null)
            {
                _hitPath = (GraphicsPath)Clone();
                _hitPath.Flatten();
            }
            return _hitPath._path;
        }
    }

    private void InvalidateHitPath()
    {
        _hitPath?.Dispose();
        _hitPath = null;
    }

    private static bool Contains(SKPath path, PointF point, Graphics? graphics)
    {
        // GDI+ rounds the query to device pixels. The graphics clip itself is irrelevant.
        var transform = graphics?.DeviceMatrix ?? SKMatrix.Identity;
        var p = transform.MapPoint(point.X, point.Y);
        if (!transform.TryInvert(out var inverse)) return false;
        p = inverse.MapPoint(MathF.Floor(p.X + .5f) + .001f, MathF.Floor(p.Y + .5f) + .00001f);
        return path.Contains(p.X, p.Y);
    }
}
