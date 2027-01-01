using System;
using System.Collections.Generic;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

public enum PathPointType
{
    Start = 0,
    Line = 1,
    Bezier = 3,
    Bezier3 = 3,
    PathTypeMask = 0x07,
    DashMode = 0x10,
    PathMarker = 0x20,
    CloseSubpath = 0x80,
}

/// <summary>
/// A sequence of figures (lines, curves, shapes) over <see cref="SKPath"/>, with GDI+'s
/// figure semantics: AddLine/AddArc/AddBezier/AddCurve continue the open figure, the
/// shape adders (rectangle, ellipse, polygon) each add a closed figure of their own.
/// </summary>
public sealed partial class GraphicsPath : MarshalByRefObject, ICloneable, IDisposable
{
    private SKPath _path;
    private bool _figureOpen;

    public GraphicsPath() : this(FillMode.Alternate) { }

    public GraphicsPath(FillMode fillMode)
    {
        _path = new SKPath { FillType = ToSK(fillMode) };
    }

    public GraphicsPath(PointF[] pts, byte[] types) : this(pts, types, FillMode.Alternate) { }

    public GraphicsPath(Point[] pts, byte[] types) : this(pts, types, FillMode.Alternate) { }

    public GraphicsPath(Point[] pts, byte[] types, FillMode fillMode)
        : this(ToPointF(pts), types, fillMode) { }

    public GraphicsPath(PointF[] pts, byte[] types, FillMode fillMode)
        : this((pts ?? throw new ArgumentNullException(nameof(pts))).AsSpan(),
            (types ?? throw new ArgumentNullException(nameof(types))).AsSpan(), fillMode) { }

    public GraphicsPath(ReadOnlySpan<Point> pts, ReadOnlySpan<byte> types, FillMode fillMode = FillMode.Alternate)
        : this(ToPointF(pts).AsSpan(), types, fillMode) { }

    public GraphicsPath(ReadOnlySpan<PointF> pts, ReadOnlySpan<byte> types, FillMode fillMode = FillMode.Alternate)
        : this(fillMode)
    {
        if (pts.Length != types.Length || pts.IsEmpty)
            throw new ArgumentException("Point and type sequences must have the same nonzero length.");
        LoadData(pts, types);
    }

    internal void LoadData(ReadOnlySpan<PointF> pts, ReadOnlySpan<byte> types)
    {
        var mode = FillMode;
        Reset();
        FillMode = mode;
        if (pts.IsEmpty) return;
        for (int j = 0; j < types.Length; j++)
        {
            byte flags = (byte)(types[j] & 0x30);
            if (j == 0) flags |= (byte)(types[j] & 7);
            if (flags != 0) (_tags ??= new())[j] = flags;
        }
        int i = 0;
        while (i < pts.Length)
        {
            var t = i == 0 ? PathPointType.Start : (PathPointType)(types[i] & (byte)PathPointType.PathTypeMask);
            bool close = (types[i] & (byte)PathPointType.CloseSubpath) != 0;
            switch (t)
            {
                case PathPointType.Start:
                    if (i > 0 && (types[i - 1] & 7) == 0) { Reset(); FillMode = mode; return; }
                    _path.MoveTo(pts[i].X, pts[i].Y);
                    i++;
                    break;
                case PathPointType.Line:
                    _path.LineTo(pts[i].X, pts[i].Y);
                    i++;
                    break;
                case PathPointType.Bezier:
                    if (i + 2 < pts.Length)
                    {
                        _path.CubicTo(pts[i].X, pts[i].Y, pts[i + 1].X, pts[i + 1].Y, pts[i + 2].X, pts[i + 2].Y);
                        close = (types[i + 2] & (byte)PathPointType.CloseSubpath) != 0;
                    }
                    else { Reset(); FillMode = mode; return; }
                    i += 3;
                    break;
                default:
                    i++;
                    break;
            }
            if (close) _path.Close();
        }
        _figureOpen = pts.Length > 0 && (types[^1] & (byte)PathPointType.CloseSubpath) == 0;
    }

    private GraphicsPath(SKPath path, bool figureOpen)
    {
        _path = path;
        _figureOpen = figureOpen;
    }

    internal SKPath Skia => _path;

    private static SKPathFillType ToSK(FillMode m) => m == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd;

    public FillMode FillMode
    {
        get => _path.FillType == SKPathFillType.Winding ? FillMode.Winding : FillMode.Alternate;
        set { InvalidateHitPath(); _path.FillType = ToSK(value); }
    }

    public int PointCount => (_path.SegmentMasks & (SKPathSegmentMask.Quad | SKPathSegmentMask.Conic)) == 0
        ? _path.PointCount : GetData().points.Count;

    public PointF[] PathPoints => GetData().points.ToArray();

    public byte[] PathTypes => GetData().types.ToArray();

    public PathData PathData
    {
        get
        {
            var (points, types) = GetData();
            return new PathData { Points = points.ToArray(), Types = types.ToArray() };
        }
    }

    // --- figures -------------------------------------------------------------------

    /// <summary>Move to <paramref name="p"/>, or continue the current figure with a line if one is open.</summary>
    private void Begin(PointF p)
    {
        InvalidateHitPath();
        if (_figureOpen && !_path.IsEmpty)
        {
            var last = _path.LastPoint;
            if (last.X != p.X || last.Y != p.Y) _path.LineTo(p.X, p.Y);
        }
        else
        {
            _path.MoveTo(p.X, p.Y);
            _figureOpen = true;
        }
    }

    public void StartFigure() => _figureOpen = false;

    public void CloseFigure()
    {
        InvalidateHitPath();
        if (_figureOpen)
        {
            _path.Close();
            _figureOpen = false;
        }
    }

    public void CloseAllFigures()
    {
        InvalidateHitPath();
        // Close every open contour by rebuilding the path.
        var rebuilt = new SKPath { FillType = _path.FillType };
        using var it = _path.CreateRawIterator();
        var pts = new SKPoint[4];
        bool open = false;
        SKPathVerb verb;
        while ((verb = it.Next(pts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    if (open) rebuilt.Close();
                    rebuilt.MoveTo(pts[0]);
                    open = true;
                    break;
                case SKPathVerb.Line: rebuilt.LineTo(pts[1]); break;
                case SKPathVerb.Quad: rebuilt.QuadTo(pts[1], pts[2]); break;
                case SKPathVerb.Conic: rebuilt.ConicTo(pts[1], pts[2], it.ConicWeight()); break;
                case SKPathVerb.Cubic: rebuilt.CubicTo(pts[1], pts[2], pts[3]); break;
                case SKPathVerb.Close: rebuilt.Close(); open = false; break;
            }
        }
        if (open) rebuilt.Close();
        _path.Dispose();
        _path = rebuilt;
        _figureOpen = false;
    }

    public void Reset()
    {
        _path.Reset();
        FillMode = FillMode.Alternate;
        _tags = null;
        _figureOpen = false;
    }

    public PointF GetLastPoint()
    {
        if (_path.IsEmpty) return PointF.Empty;
        var p = _path.LastPoint;
        return new PointF(p.X, p.Y);
    }

    // --- lines ---------------------------------------------------------------------

    public void AddLine(Point pt1, Point pt2) => AddLine((PointF)pt1, (PointF)pt2);

    public void AddLine(int x1, int y1, int x2, int y2) => AddLine(new PointF(x1, y1), new PointF(x2, y2));

    public void AddLine(float x1, float y1, float x2, float y2) => AddLine(new PointF(x1, y1), new PointF(x2, y2));

    public void AddLine(PointF pt1, PointF pt2)
    {
        Begin(pt1);
        _path.LineTo(pt2.X, pt2.Y);
    }

    public void AddLines(params Point[] points) => AddLines(Required(points));
    public void AddLines(params PointF[] points) => AddLines(Required(points));

    public void AddLines(params ReadOnlySpan<Point> points)
    {
        if (points.IsEmpty) throw new ArgumentException("At least one point is required.", nameof(points));
        Begin(points[0]);
        for (int i = 1; i < points.Length; i++) _path.LineTo(points[i].X, points[i].Y);
    }

    public void AddLines(params ReadOnlySpan<PointF> points)
    {
        if (points.IsEmpty) throw new ArgumentException("At least one point is required.", nameof(points));
        Begin(points[0]);
        for (int i = 1; i < points.Length; i++) _path.LineTo(points[i].X, points[i].Y);
    }

    // --- curves --------------------------------------------------------------------

    public void AddArc(Rectangle rect, float startAngle, float sweepAngle) => AddArc((RectangleF)rect, startAngle, sweepAngle);

    public void AddArc(int x, int y, int width, int height, float startAngle, float sweepAngle) => AddArc(new RectangleF(x, y, width, height), startAngle, sweepAngle);

    public void AddArc(float x, float y, float width, float height, float startAngle, float sweepAngle) => AddArc(new RectangleF(x, y, width, height), startAngle, sweepAngle);

    public void AddArc(RectangleF rect, float startAngle, float sweepAngle) =>
        AppendArc(rect, startAngle, sweepAngle, pie: false);

    public void AddBezier(Point pt1, Point pt2, Point pt3, Point pt4) => AddBezier((PointF)pt1, pt2, pt3, pt4);

    public void AddBezier(int x1, int y1, int x2, int y2, int x3, int y3, int x4, int y4) =>
        AddBezier(new PointF(x1, y1), new PointF(x2, y2), new PointF(x3, y3), new PointF(x4, y4));

    public void AddBezier(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4) =>
        AddBezier(new PointF(x1, y1), new PointF(x2, y2), new PointF(x3, y3), new PointF(x4, y4));

    public void AddBezier(PointF pt1, PointF pt2, PointF pt3, PointF pt4)
    {
        Begin(pt1);
        _path.CubicTo(pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);
    }

    public void AddBeziers(params Point[] points) => AddBeziers(Required(points));
    public void AddBeziers(params PointF[] points) => AddBeziers(Required(points));
    public void AddBeziers(params ReadOnlySpan<Point> points) => AddBeziers(ToPointF(points));

    public void AddBeziers(params ReadOnlySpan<PointF> points)
    {
        if (points.Length < 4 || (points.Length - 1) % 3 != 0)
            throw new ArgumentException("A chain of cubic curves requires 3n + 1 points.");
        Begin(points[0]);
        for (int i = 1; i + 2 < points.Length; i += 3)
        {
            _path.CubicTo(points[i].X, points[i].Y, points[i + 1].X, points[i + 1].Y, points[i + 2].X, points[i + 2].Y);
        }
    }

    public void AddCurve(params Point[] points) => AddCurve(Required(points), .5f);
    public void AddCurve(params PointF[] points) => AddCurve(Required(points), .5f);
    public void AddCurve(Point[] points, float tension) => AddCurve(Required(points), tension);
    public void AddCurve(PointF[] points, float tension) => AddCurve(Required(points), tension);
    public void AddCurve(ReadOnlySpan<Point> points) => AddCurve(points, .5f);
    public void AddCurve(params ReadOnlySpan<PointF> points) => AddCurve(points, .5f);
    public void AddCurve(ReadOnlySpan<Point> points, float tension) => AddCurve(ToPointF(points), tension);

    public void AddCurve(ReadOnlySpan<PointF> points, float tension) =>
        AddCurveCore(points, 0, points.Length - 1, tension);

    public void AddCurve(Point[] points, int offset, int numberOfSegments, float tension) =>
        AddCurveCore(ToPointF(points), offset, numberOfSegments, tension);

    public void AddCurve(PointF[] points, int offset, int numberOfSegments, float tension) =>
        AddCurveCore(Required(points), offset, numberOfSegments, tension);

    internal void AddCurveCore(ReadOnlySpan<PointF> points, int offset, int numberOfSegments, float tension)
    {
        if (points.Length < 2) throw new ArgumentException("At least two points are required.", nameof(points));
        AddBeziers(CardinalSpline.ToBeziers(points, offset, numberOfSegments, tension, closed: false));
    }

    public void AddClosedCurve(params Point[] points) => AddClosedCurve(Required(points), .5f);
    public void AddClosedCurve(params PointF[] points) => AddClosedCurve(Required(points), .5f);
    public void AddClosedCurve(Point[] points, float tension) => AddClosedCurve(Required(points), tension);
    public void AddClosedCurve(PointF[] points, float tension) => AddClosedCurve(Required(points), tension);
    public void AddClosedCurve(params ReadOnlySpan<Point> points) => AddClosedCurve(points, .5f);
    public void AddClosedCurve(params ReadOnlySpan<PointF> points) => AddClosedCurve(points, .5f);
    public void AddClosedCurve(ReadOnlySpan<Point> points, float tension) => AddClosedCurve(ToPointF(points), tension);

    public void AddClosedCurve(ReadOnlySpan<PointF> points, float tension)
    {
        if (points.Length < 3) throw new ArgumentException("At least three points are required.", nameof(points));
        var beziers = CardinalSpline.ToBeziers(points, 0, points.Length, tension, closed: true);
        StartFigure();
        AddBeziers(beziers);
        CloseFigure();
    }

    // --- shapes (each a closed figure of its own) ----------------------------------

    public void AddRectangle(Rectangle rect) => AddRectangle((RectangleF)rect);

    public void AddRectangle(RectangleF rect)
    {
        InvalidateHitPath();
        if (rect.Width <= 0 || rect.Height <= 0) return;
        _path.AddRect(SkiaConvert.ToSK(rect));
        _figureOpen = false;
    }

    public void AddRectangles(params Rectangle[] rects) => AddRectangles(Required(rects));

    public void AddRectangles(params ReadOnlySpan<Rectangle> rects)
    {
        if (rects.IsEmpty) throw new ArgumentException("At least one rectangle is required.", nameof(rects));
        foreach (var r in rects) AddRectangle(r);
    }

    public void AddRectangles(params RectangleF[] rects) => AddRectangles(Required(rects));

    public void AddRectangles(params ReadOnlySpan<RectangleF> rects)
    {
        if (rects.IsEmpty) throw new ArgumentException("At least one rectangle is required.", nameof(rects));
        foreach (var r in rects) AddRectangle(r);
    }

    public void AddEllipse(Rectangle rect) => AddEllipse((RectangleF)rect);

    public void AddEllipse(int x, int y, int width, int height) => AddEllipse(new RectangleF(x, y, width, height));

    public void AddEllipse(float x, float y, float width, float height) => AddEllipse(new RectangleF(x, y, width, height));

    public void AddEllipse(RectangleF rect)
    {
        InvalidateHitPath();
        // GDI+ exposes four cubic segments (13 points), starting at the right
        // extremity. Preserve those control points in PathData and RegionData.
        const float k = .5522847f;
        float rx = rect.Width / 2f, ry = rect.Height / 2f;
        float x = rect.Left + rx, y = rect.Top + ry;
        float dx = rx * k, dy = ry * k;
        _path.MoveTo(rect.Right, y);
        _path.CubicTo(rect.Right, y + dy, x + dx, rect.Bottom, x, rect.Bottom);
        _path.CubicTo(x - dx, rect.Bottom, rect.Left, y + dy, rect.Left, y);
        _path.CubicTo(rect.Left, y - dy, x - dx, rect.Top, x, rect.Top);
        _path.CubicTo(x + dx, rect.Top, rect.Right, y - dy, rect.Right, y);
        _path.Close();
        _figureOpen = false;
    }

    public void AddPie(Rectangle rect, float startAngle, float sweepAngle) => AddPie((float)rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void AddPie(int x, int y, int width, int height, float startAngle, float sweepAngle) => AddPie((float)x, y, width, height, startAngle, sweepAngle);

    public void AddPie(float x, float y, float width, float height, float startAngle, float sweepAngle) =>
        AppendArc(new RectangleF(x, y, width, height), startAngle, sweepAngle, pie: true);

    public void AddPolygon(params Point[] points) => AddPolygon(Required(points));
    public void AddPolygon(params PointF[] points) => AddPolygon(Required(points));

    public void AddPolygon(params ReadOnlySpan<Point> points)
    {
        if (points.Length < 3) throw new ArgumentException("At least three points are required.", nameof(points));
        StartFigure();
        AddLines(points[0] == points[^1] ? points[..^1] : points);
        CloseFigure();
    }

    public void AddPolygon(params ReadOnlySpan<PointF> points)
    {
        if (points.Length < 3) throw new ArgumentException("At least three points are required.", nameof(points));
        StartFigure();
        AddLines(points[0] == points[^1] ? points[..^1] : points);
        CloseFigure();
    }

    public void AddPath(GraphicsPath addingPath, bool connect)
    {
        InvalidateHitPath();
        ArgumentNullException.ThrowIfNull(addingPath);
        if (ReferenceEquals(this, addingPath)) throw new InvalidOperationException("The path is already in use.");
        if (addingPath._path.IsEmpty) return;
        int n = addingPath._tags == null ? 0 : addingPath.PointCount;
        _path.AddPath(addingPath._path, connect && _figureOpen ? SKPathAddMode.Extend : SKPathAddMode.Append);
        _figureOpen = addingPath._figureOpen;
        if (addingPath._tags != null)
        {
            int offset = PointCount - n;
            foreach (var (index, flags) in addingPath._tags) AddTag(offset + index, flags);
        }
    }

    // --- text ----------------------------------------------------------------------

    public void AddString(string s, FontFamily family, int style, float emSize, Point origin, StringFormat? format) =>
        AddString(s, family, style, emSize, new RectangleF(origin.X, origin.Y, 0, 0), format);

    public void AddString(string s, FontFamily family, int style, float emSize, PointF origin, StringFormat? format) =>
        AddString(s, family, style, emSize, new RectangleF(origin.X, origin.Y, 0, 0), format);

    public void AddString(string s, FontFamily family, int style, float emSize, Rectangle layoutRect, StringFormat? format) =>
        AddString(s, family, style, emSize, (RectangleF)layoutRect, format);

    public void AddString(string s, FontFamily family, int style, float emSize, RectangleF layoutRect, StringFormat? format)
    {
        InvalidateHitPath();
        ArgumentNullException.ThrowIfNull(family);
        if (string.IsNullOrEmpty(s)) return;
        // emSize is in world units (pixels here).
        using var font = new Font(family, emSize, (FontStyle)style, GraphicsUnit.Pixel);
        var skFont = font.SKFont;
        float lineHeight = TextLayout.LineHeight(font);
        var lines = TextLayout.Break(s, font, layoutRect.Width > 0 ? layoutRect.Width : 0, layoutRect.Width > 0);
        var fmt = format ?? StringFormat.GenericDefault;
        float totalHeight = lines.Count * lineHeight;
        float y = layoutRect.Height > 0
            ? fmt.LineAlignment switch
            {
                StringAlignment.Center => layoutRect.Top + (layoutRect.Height - totalHeight) / 2f,
                StringAlignment.Far => layoutRect.Bottom - totalHeight,
                _ => layoutRect.Top,
            }
            : layoutRect.Top;
        foreach (var line in lines)
        {
            float x = layoutRect.Width > 0
                ? fmt.Alignment switch
                {
                    StringAlignment.Center => layoutRect.Left + (layoutRect.Width - line.Width) / 2f,
                    StringAlignment.Far => layoutRect.Right - line.Width,
                    _ => layoutRect.Left,
                }
                : layoutRect.Left;
            using var textPath = skFont.GetTextPath(line.Text, new SKPoint(x, y - skFont.Metrics.Ascent));
            _path.AddPath(textPath, SKPathAddMode.Append);
            y += lineHeight;
        }
        _figureOpen = false;
    }

    // --- queries and transforms ----------------------------------------------------

    public RectangleF GetBounds() => GetBounds(null, null);

    public RectangleF GetBounds(Matrix? matrix) => GetBounds(matrix, null);

    public RectangleF GetBounds(Matrix? matrix, Pen? pen)
    {
        SKRect r;
        if (matrix != null)
        {
            using var copy = new SKPath(_path);
            copy.Transform(matrix.Skia);
            r = copy.TightBounds;
        }
        else
        {
            r = _path.TightBounds;
        }
        if (pen != null)
        {
            float w = pen.Width / 2f;
            r.Inflate(w, w);
        }
        return new RectangleF(r.Left, r.Top, r.Width, r.Height);
    }

    public bool IsVisible(Point point) => IsVisible((PointF)point);

    public bool IsVisible(int x, int y) => IsVisible(new PointF(x, y));

    public bool IsVisible(float x, float y) => IsVisible(new PointF(x, y));

    public bool IsVisible(PointF point) => Contains(HitPath, point, null);

    public bool IsVisible(Point pt, Graphics? graphics) => IsVisible((PointF)pt, graphics);

    public bool IsVisible(PointF pt, Graphics? graphics) => Contains(HitPath, pt, graphics);

    public bool IsOutlineVisible(Point point, Pen pen) => IsOutlineVisible((PointF)point, pen);

    public bool IsOutlineVisible(PointF point, Pen pen) => IsOutlineVisible(point, pen, null);

    public bool IsOutlineVisible(PointF pt, Pen pen, Graphics? graphics)
    {
        ArgumentNullException.ThrowIfNull(pen);
        using var paint = new SKPaint();
        pen.ApplyTo(paint);
        using var stroke = pen.Outline(_path, paint);
        return Contains(stroke, pt, graphics);
    }

    public void Transform(Matrix matrix)
    {
        InvalidateHitPath();
        ArgumentNullException.ThrowIfNull(matrix);
        _path.Transform(matrix.Skia);
    }

    public void Flatten() => Flatten(null, 0.25f);

    public void Flatten(Matrix? matrix) => Flatten(matrix, 0.25f);

    public void Flatten(Matrix? matrix, float flatness)
    {
        InvalidateHitPath();
        if (matrix != null) Transform(matrix);
        if ((_path.SegmentMasks & ~SKPathSegmentMask.Line) == 0) return;
        _tags = null;
        flatness = float.IsFinite(flatness) && flatness > 0 ? Math.Max(.01f, flatness) : .25f;
        var flat = new SKPath { FillType = _path.FillType };
        using var it = _path.CreateRawIterator();
        var pts = new SKPoint[4];
        SKPathVerb verb;
        SKPoint last = default;
        while ((verb = it.Next(pts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move: flat.MoveTo(pts[0]); last = pts[0]; break;
                case SKPathVerb.Line: flat.LineTo(pts[1]); last = pts[1]; break;
                case SKPathVerb.Quad:
                    FlattenCubic(flat, last, Lerp(last, pts[1], 2f / 3f), Lerp(pts[2], pts[1], 2f / 3f), pts[2], flatness);
                    last = pts[2];
                    break;
                case SKPathVerb.Conic:
                    {
                        var quads = SKPath.ConvertConicToQuads(pts[0], pts[1], pts[2], it.ConicWeight(), 3);
                        for (int i = 0; i + 2 < quads.Length; i += 2)
                            FlattenCubic(flat, quads[i], Lerp(quads[i], quads[i + 1], 2f / 3f), Lerp(quads[i + 2], quads[i + 1], 2f / 3f), quads[i + 2], flatness);
                        last = pts[2];
                        break;
                    }
                case SKPathVerb.Cubic: FlattenCubic(flat, last, pts[1], pts[2], pts[3], flatness); last = pts[3]; break;
                case SKPathVerb.Close: flat.Close(); break;
            }
        }
        _path.Dispose();
        _path = flat;
    }

    private static SKPoint Lerp(SKPoint a, SKPoint b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static void FlattenCubic(SKPath into, SKPoint p0, SKPoint p1, SKPoint p2, SKPoint p3, float flatness, int depth = 0)
    {
        // Bisect only where the control polygon departs from its chord. Check
        // projections too so that a collinear curve that doubles back is preserved.
        float x = p3.X - p0.X, y = p3.Y - p0.Y, length2 = x * x + y * y;
        bool NearChord(SKPoint p)
        {
            float dx = p.X - p0.X, dy = p.Y - p0.Y;
            float t = length2 == 0 ? 0 : Math.Clamp((dx * x + dy * y) / length2, 0, 1);
            dx -= t * x;
            dy -= t * y;
            return dx * dx + dy * dy <= flatness * flatness;
        }
        if (depth >= 15 || !float.IsFinite(length2) || (NearChord(p1) && NearChord(p2)))
        {
            into.LineTo(MathF.Floor(p3.X * 16 + .5f) / 16, MathF.Floor(p3.Y * 16 + .5f) / 16);
            return;
        }
        var a = Lerp(p0, p1, .5f);
        var b = Lerp(p1, p2, .5f);
        var c = Lerp(p2, p3, .5f);
        var d = Lerp(a, b, .5f);
        var e = Lerp(b, c, .5f);
        var mid = Lerp(d, e, .5f);
        FlattenCubic(into, p0, a, d, mid, flatness, depth + 1);
        FlattenCubic(into, mid, e, c, p3, flatness, depth + 1);
    }

    public void Widen(Pen pen) => Widen(pen, null, 0.25f);

    public void Widen(Pen pen, Matrix? matrix) => Widen(pen, matrix, 0.25f);

    public void Widen(Pen pen, Matrix? matrix, float flatness)
    {
        InvalidateHitPath();
        ArgumentNullException.ThrowIfNull(pen);
        using var paint = new SKPaint();
        pen.ApplyTo(paint);
        var widened = pen.Outline(_path, paint);
        if (matrix != null) widened.Transform(matrix.Skia);
        _path.Dispose();
        _tags = null;
        _path = widened;
        _figureOpen = false;
    }

    public void Reverse()
    {
        InvalidateHitPath();
        if (_tags != null)
        {
            int n = PointCount;
            var old = _tags;
            _tags = null;
            foreach (var (index, flags) in old)
                if (index + 2 <= n) AddTag(n - index - 2, (byte)(flags & 0x30));
        }
        var reversed = new SKPath { FillType = _path.FillType };
        reversed.AddPathReverse(_path);
        _path.Dispose();
        _path = reversed;
        _figureOpen = !_path.IsEmpty && (PathTypes[^1] & (byte)PathPointType.CloseSubpath) == 0;
    }

    public object Clone() => new GraphicsPath(new SKPath(_path), _figureOpen)
    {
        _tags = _tags == null ? null : new(_tags)
    };

    public void Dispose()
    {
        InvalidateHitPath();
        _path.Dispose();
        GC.SuppressFinalize(this);
    }

    private (List<PointF> points, List<byte> types) GetData()
    {
        var points = new List<PointF>();
        var types = new List<byte>();
        using var it = _path.CreateRawIterator();
        var pts = new SKPoint[4];
        SKPathVerb verb;
        SKPoint last = default;
        while ((verb = it.Next(pts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    points.Add(new PointF(pts[0].X, pts[0].Y));
                    types.Add((byte)PathPointType.Start);
                    last = pts[0];
                    break;
                case SKPathVerb.Line:
                    points.Add(new PointF(pts[1].X, pts[1].Y));
                    types.Add((byte)PathPointType.Line);
                    last = pts[1];
                    break;
                case SKPathVerb.Quad:
                    AddCubic(points, types, Lerp(last, pts[1], 2f / 3f), Lerp(pts[2], pts[1], 2f / 3f), pts[2]);
                    last = pts[2];
                    break;
                case SKPathVerb.Conic:
                    {
                        var quads = SKPath.ConvertConicToQuads(pts[0], pts[1], pts[2], it.ConicWeight(), 1);
                        for (int i = 0; i + 2 < quads.Length; i += 2)
                            AddCubic(points, types, Lerp(quads[i], quads[i + 1], 2f / 3f), Lerp(quads[i + 2], quads[i + 1], 2f / 3f), quads[i + 2]);
                        last = pts[2];
                        break;
                    }
                case SKPathVerb.Cubic:
                    AddCubic(points, types, pts[1], pts[2], pts[3]);
                    last = pts[3];
                    break;
                case SKPathVerb.Close:
                    if (types.Count > 0) types[^1] |= (byte)PathPointType.CloseSubpath;
                    break;
            }
        }
        if (_tags != null)
            foreach (var (i, flags) in _tags)
                if ((uint)i < (uint)types.Count) types[i] |= flags;
        return (points, types);
    }

    private static void AddCubic(List<PointF> points, List<byte> types, SKPoint c1, SKPoint c2, SKPoint end)
    {
        points.Add(new PointF(c1.X, c1.Y));
        points.Add(new PointF(c2.X, c2.Y));
        points.Add(new PointF(end.X, end.Y));
        types.Add((byte)PathPointType.Bezier);
        types.Add((byte)PathPointType.Bezier);
        types.Add((byte)PathPointType.Bezier);
    }

    internal static PointF[] ToPointF(Point[] pts)
    {
        return ToPointF(Required(pts));
    }

    internal static PointF[] ToPointF(ReadOnlySpan<Point> pts)
    {
        var r = new PointF[pts.Length];
        for (int i = 0; i < pts.Length; i++) r[i] = pts[i];
        return r;
    }
}

public sealed class PathData
{
    public PointF[]? Points { get; set; }
    public byte[]? Types { get; set; }
}

/// <summary>GDI+ cardinal splines (DrawCurve/AddCurve) as cubic Béziers.</summary>
internal static class CardinalSpline
{
    public static PointF[] ToBeziers(ReadOnlySpan<PointF> points, int offset, int segments, float tension, bool closed)
    {
        if (offset < 0 || offset >= points.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        if (!closed && (segments <= 0 || segments >= points.Length - offset)) throw new ArgumentOutOfRangeException(nameof(segments));
        int count = closed ? points.Length : segments + 1;
        if (count < 2) return Array.Empty<PointF>();

        // tension 0 = straight lines, 0.5 = GDI+ default, 1 = very loose.
        float k = tension / 3f;
        var result = new List<PointF> { points[offset] };
        int n = closed ? count : count - 1;
        for (int i = 0; i < n; i++)
        {
            var p0 = Pt(points, offset, count, i - 1, closed);
            var p1 = Pt(points, offset, count, i, closed);
            var p2 = Pt(points, offset, count, i + 1, closed);
            var p3 = Pt(points, offset, count, i + 2, closed);
            result.Add(new PointF(p1.X + k * (p2.X - p0.X), p1.Y + k * (p2.Y - p0.Y)));
            result.Add(new PointF(p2.X - k * (p3.X - p1.X), p2.Y - k * (p3.Y - p1.Y)));
            result.Add(p2);
        }
        return result.ToArray();
    }

    private static PointF Pt(ReadOnlySpan<PointF> points, int offset, int count, int i, bool closed)
    {
        if (closed)
        {
            i = ((i % count) + count) % count;
        }
        else
        {
            i = Math.Clamp(i, 0, count - 1);
        }
        return points[offset + i];
    }
}
