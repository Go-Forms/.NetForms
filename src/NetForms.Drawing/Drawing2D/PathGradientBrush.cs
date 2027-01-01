using System;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

/// <summary>Interpolates colour from a focal point to a polygon or a flattened path.</summary>
public sealed class PathGradientBrush : Brush
{
    private readonly GraphicsPath _path;
    private Matrix _transform = new();
    private WrapMode _wrap;
    private GradientStops _stops = new();
    private Color _centerColor;
    private Color[] _surround = [Color.FromArgb(-1)];
    private PointF _center, _focus;
    private SKBitmap? _tile;

    public PathGradientBrush(params Point[] points) : this(points, WrapMode.Clamp) { }
    public PathGradientBrush(params PointF[] points) : this(points, WrapMode.Clamp) { }
    public PathGradientBrush(params ReadOnlySpan<Point> points) : this(WrapMode.Clamp, points) { }
    public PathGradientBrush(params ReadOnlySpan<PointF> points) : this(WrapMode.Clamp, points) { }
    public PathGradientBrush(Point[] points, WrapMode wrapMode)
        : this(wrapMode, (points ?? throw new ArgumentNullException(nameof(points))).AsSpan()) { }
    public PathGradientBrush(PointF[] points, WrapMode wrapMode)
        : this(wrapMode, (points ?? throw new ArgumentNullException(nameof(points))).AsSpan()) { }
    public PathGradientBrush(WrapMode wrapMode, params ReadOnlySpan<Point> points)
        : this(wrapMode, GraphicsPath.ToPointF(points).AsSpan()) { }
    public PathGradientBrush(WrapMode wrapMode, params ReadOnlySpan<PointF> points)
        : this(Polygon(points), wrapMode, Color.Black) { }

    public PathGradientBrush(GraphicsPath path)
        : this((GraphicsPath)(path ?? throw new ArgumentNullException(nameof(path))).Clone(), WrapMode.Clamp, Color.White) { }

    private static GraphicsPath Polygon(ReadOnlySpan<PointF> points)
    {
        if (points.Length < 2) throw new ArgumentException("At least two points are required.", nameof(points));
        if (points.Length < 3) throw new ExternalException("The gradient polygon has no interior.");
        var path = new GraphicsPath();
        path.AddPolygon(points);
        return path;
    }

    private PathGradientBrush(GraphicsPath path, WrapMode wrap, Color color)
    {
        _path = path;
        WrapMode = wrap;
        Rectangle = path.GetBounds();
        var points = path.PathPoints;
        if (points.Length == 0 || Rectangle.Width <= 0 || Rectangle.Height <= 0)
        {
            _path.Dispose();
            throw new ExternalException("The gradient path has no interior.");
        }
        foreach (var p in points) { _center.X += p.X; _center.Y += p.Y; }
        _center.X /= points.Length;
        _center.Y /= points.Length;
        _centerColor = Color.FromArgb(color.ToArgb());
    }

    public RectangleF Rectangle { get; }
    public WrapMode WrapMode { get => _wrap; set => _wrap = GradientStops.CheckWrap(value); }
    public Color CenterColor { get => _centerColor; set { _centerColor = Color.FromArgb(value.ToArgb()); Invalidate(); } }
    public PointF CenterPoint { get => _center; set { _center = value; Invalidate(); } }
    public PointF FocusScales { get => _focus; set { _focus = value; Invalidate(); } }
    public Color[] SurroundColors
    {
        get => (Color[])_surround.Clone();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Length == 0 || value.Length > _path.PointCount)
                throw new ArgumentException("Supply at least one colour and at most one per path point.");
            _surround = Array.ConvertAll(value, static c => Color.FromArgb(c.ToArgb()));
            Invalidate();
        }
    }

    public Blend? Blend { get => _stops.Blend; set { _stops.Blend = value; Invalidate(); } }
    public ColorBlend InterpolationColors { get => _stops.Colors; set { _stops.Colors = value; Invalidate(); } }
    public void SetSigmaBellShape(float focus) => SetSigmaBellShape(focus, 1);
    public void SetSigmaBellShape(float focus, float scale) { _stops.Shape(focus, scale, true); Invalidate(); }
    public void SetBlendTriangularShape(float focus) => SetBlendTriangularShape(focus, 1);
    public void SetBlendTriangularShape(float focus, float scale) { _stops.Shape(focus, scale, false); Invalidate(); }

    public Matrix Transform
    {
        get => _transform.Clone();
        set => _transform = GradientStops.CopyTransform(value);
    }

    public void ResetTransform() => _transform.Reset();
    public void MultiplyTransform(Matrix matrix) => MultiplyTransform(matrix, MatrixOrder.Prepend);
    public void MultiplyTransform(Matrix matrix, MatrixOrder order) => _transform.Multiply(matrix, order);
    public void TranslateTransform(float dx, float dy) => TranslateTransform(dx, dy, MatrixOrder.Prepend);
    public void TranslateTransform(float dx, float dy, MatrixOrder order) => _transform.Translate(dx, dy, order);
    public void ScaleTransform(float sx, float sy) => ScaleTransform(sx, sy, MatrixOrder.Prepend);
    public void ScaleTransform(float sx, float sy, MatrixOrder order) => _transform.Scale(sx, sy, order);
    public void RotateTransform(float angle) => RotateTransform(angle, MatrixOrder.Prepend);
    public void RotateTransform(float angle, MatrixOrder order) => _transform.Rotate(angle, order);

    public override object Clone() => new PathGradientBrush((GraphicsPath)_path.Clone(), _wrap, _centerColor)
    {
        _center = _center,
        _focus = _focus,
        _surround = (Color[])_surround.Clone(),
        _stops = _stops.Copy(),
        _transform = _transform.Clone()
    };

    private void Invalidate()
    {
        _tile?.Dispose();
        _tile = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Invalidate();
            _path.Dispose();
        }
        base.Dispose(disposing);
    }

    internal override void ApplyTo(SKPaint paint)
    {
        paint.Style = SKPaintStyle.Fill;
        paint.Color = SKColors.Black;
        _tile ??= RenderTile();
        var (tx, ty) = TextureBrush.TileModes(WrapMode);
        var map = SKMatrix.CreateScaleTranslation(Rectangle.Width / _tile.Width, Rectangle.Height / _tile.Height,
            Rectangle.Left, Rectangle.Top);
        using var shader = SKShader.CreateBitmap(_tile, tx, ty, SKMatrix.Concat(_transform.Skia, map));
        paint.Shader = shader;
    }

    private SKBitmap RenderTile()
    {
        // Keep the cache independent of the destination size. Larger gradients are sampled
        // down to a bounded texture so coordinates in a printing transform cannot exhaust memory.
        int width = (int)Math.Clamp(MathF.Ceiling(Rectangle.Width), 1, 2048);
        int height = (int)Math.Clamp(MathF.Ceiling(Rectangle.Height), 1, 2048);
        var image = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        try
        {
            image.Erase(SKColors.Transparent);
            using var outline = (GraphicsPath)_path.Clone();
            using var map = new Matrix(width / Rectangle.Width, 0, 0, height / Rectangle.Height,
                -Rectangle.Left * width / Rectangle.Width, -Rectangle.Top * height / Rectangle.Height);
            outline.Flatten(map, .25f);
            var vertices = outline.PathPoints;
            var types = outline.PathTypes;
            var center = map.Skia.MapPoint(_center.X, _center.Y);
            int start = 0;
            while (start < vertices.Length)
            {
                int end = start + 1;
                while (end < vertices.Length && (types[end] & 7) != 0) end++;
                for (int i = start; i < end; i++)
                {
                    int next = i + 1 == end ? start : i + 1;
                    FanTriangle(image, center, vertices[i], vertices[next], Edge(i), Edge(next));
                }
                start = end;
            }
            image.NotifyPixelsChanged();
            // Triangles can extend past a concave edge or cross a hole.
            using var canvas = new SKCanvas(image);
            canvas.ClipPath(outline.Skia, SKClipOperation.Difference);
            canvas.DrawColor(SKColors.Transparent, SKBlendMode.Src);
            return image;
        }
        catch { image.Dispose(); throw; }
    }

    private SKColor Edge(int index) =>
        GradientStops.Premultiply(SkiaConvert.ToSK(_surround[Math.Min(index, _surround.Length - 1)]));

    private unsafe void FanTriangle(SKBitmap bitmap, SKPoint center, PointF a, PointF b, SKColor ca, SKColor cb)
    {
        float ax = a.X - center.X, ay = a.Y - center.Y, bx = b.X - center.X, by = b.Y - center.Y;
        float area = ax * by - ay * bx;
        if (Math.Abs(area) < 1e-7f) return;
        int y1 = Math.Max(0, (int)MathF.Ceiling(Math.Min(center.Y, Math.Min(a.Y, b.Y))));
        int y2 = Math.Min(bitmap.Height - 1, (int)MathF.Floor(Math.Max(center.Y, Math.Max(a.Y, b.Y))));
        var inner = GradientStops.Premultiply(SkiaConvert.ToSK(_centerColor));
        float focusX = Math.Clamp(_focus.X, 0, 1), focusY = Math.Clamp(_focus.Y, 0, 1);
        var pixels = (byte*)bitmap.GetPixels();
        for (int y = y1; y <= y2; y++)
        {
            float dy = y - center.Y;
            // Each scanline visits just the pixels for which both barycentric weights
            // and the remaining weight at the center are nonnegative.
            float lo = -center.X, hi = bitmap.Width - 1 - center.X;
            float u = -dy * bx / area, v = dy * ax / area, du = by / area, dv = -ay / area;
            if (!Restrict(u, du, ref lo, ref hi) || !Restrict(v, dv, ref lo, ref hi) ||
                !Restrict(1 - u - v, -du - dv, ref lo, ref hi)) continue;
            int x1 = Math.Max((int)MathF.Ceiling(lo + center.X - .0001f), 0);
            int x2 = Math.Min((int)MathF.Floor(hi + center.X + .0001f), bitmap.Width - 1);
            var row = (uint*)(pixels + y * bitmap.RowBytes);
            for (int x = x1; x <= x2; x++)
            {
                float dx = x - center.X;
                float weight = v + dx * dv;
                float radial = Math.Clamp(u + dx * du + weight, 0, 1);
                float t = radial > 0 ? Math.Clamp(weight / radial, 0, 1) : 0;
                float fx = ax + t * (bx - ax), fy = ay + t * (by - ay);
                float boundary = fx * (by - ay) * focusY - fy * (bx - ax) * focusX;
                float focus = focusX == focusY ? focusX :
                    boundary == 0 ? 0 : Math.Clamp(area * focusX * focusY / boundary, 0, 1);
                float distance = radial <= focus ? 0 : (radial - focus) / (1 - focus);
                var edge = ca == cb ? ca : GradientStops.Mix(ca, cb, t);
                var color = _stops.Sample(distance, inner, edge, premultiplied: true);
                row[x] = (uint)color;
            }
        }
    }

    private static bool Restrict(float value, float slope, ref float lo, ref float hi)
    {
        if (slope > 0) lo = Math.Max(lo, -value / slope);
        else if (slope < 0) hi = Math.Min(hi, -value / slope);
        else return value >= -.00001f;
        return lo <= hi + .0001f;
    }
}
