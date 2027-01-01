using System;
using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// An area made of rectangles, over <see cref="SKRegion"/> (integer pixel coverage, which
/// is also what GDI+ regions are once rasterised). An "infinite" region is tracked by a flag
/// so it stays infinite through Union/Complement rather than clamping to a large box.
/// </summary>
public sealed partial class Region : MarshalByRefObject, IDisposable
{
    // Big enough for any window, small enough not to overflow int arithmetic in Skia.
    private static readonly SKRectI s_infinite = new(-1 << 22, -1 << 22, 1 << 22, 1 << 22);

    private SKRegion _region;
    private bool _isInfinite;
    private GraphicsPath? _outline;
    private RectangleF? _rectangle;
    private Shape? _combined;

    public Region()
    {
        _region = new SKRegion(s_infinite);
        _isInfinite = true;
    }

    public Region(Rectangle rect)
    {
        _region = new SKRegion(ToSK(rect));
        _rectangle = rect;
    }

    public Region(RectangleF rect)
    {
        _region = new SKRegion(ToScanRect(rect));
        _rectangle = rect;
    }

    // GDI+ scans along integer coordinates, after quantizing to 1/16 of a pixel.
    private static SKRectI ToScanRect(RectangleF rect)
    {
        static int Edge(float x) => (int)Math.Ceiling(Math.Floor((double)x * 16 + .5d) / 16);
        return new SKRectI(Edge(rect.Left), Edge(rect.Top), Edge(rect.Right), Edge(rect.Bottom));
    }

    public Region(GraphicsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _outline = (GraphicsPath)path.Clone();
        _region = new SKRegion();
        using var clip = new SKRegion(s_infinite);
        _region.SetPath(path.Skia, clip);
    }

    private Region(SKRegion region, bool infinite)
    {
        _region = region;
        _isInfinite = infinite;
    }

    internal SKRegion Skia => _region;

    private static SKRectI ToSK(Rectangle r) => new(r.Left, r.Top, r.Right, r.Bottom);

    public Region Clone() => new Region(new SKRegion(_region), _isInfinite)
    {
        _outline = (GraphicsPath?)_outline?.Clone(),
        _rectangle = _rectangle,
        _combined = _combined,
    };

    private void DropOutline()
    {
        _outline?.Dispose();
        _outline = null;
        _rectangle = null;
        _combined = null;
    }

    public void MakeEmpty()
    {
        DropOutline();
        _region.SetEmpty();
        _isInfinite = false;
    }

    public void MakeInfinite()
    {
        DropOutline();
        _region.SetRect(s_infinite);
        _isInfinite = true;
    }

    public bool IsEmpty(Graphics g) => _region.IsEmpty;

    public bool IsInfinite(Graphics g) => _isInfinite;

    public RectangleF GetBounds(Graphics g)
    {
        if (_outline != null) return _outline.GetBounds();
        if (_rectangle is { } rect) return rect;
        var b = _region.Bounds;
        return new RectangleF(b.Left, b.Top, b.Width, b.Height);
    }

    public bool IsVisible(Point point) => IsVisible(point.X, point.Y);

    public bool IsVisible(PointF point) => IsVisible((int)Math.Floor(point.X + .5f), (int)Math.Floor(point.Y + .5f));

    public bool IsVisible(int x, int y) => _outline?.IsVisible(x, y) ?? _region.Contains(x, y);

    public bool IsVisible(float x, float y) => IsVisible(new PointF(x, y));

    public bool IsVisible(int x, int y, Graphics? g) => IsVisible(x, y);

    public bool IsVisible(float x, float y, Graphics? g) => IsVisible(x, y);

    public bool IsVisible(int x, int y, int width, int height) => IsVisible(new Rectangle(x, y, width, height));

    public bool IsVisible(float x, float y, float width, float height) => IsVisible(new RectangleF(x, y, width, height));

    public bool IsVisible(int x, int y, int width, int height, Graphics? g) => IsVisible(x, y, width, height);

    public bool IsVisible(float x, float y, float width, float height, Graphics? g) => IsVisible(x, y, width, height);

    public bool IsVisible(Point point, Graphics? g) => IsVisible(point);

    public bool IsVisible(PointF point, Graphics? g) => IsVisible(point);

    public bool IsVisible(Rectangle rect) => _region.Intersects(ToSK(rect));

    public bool IsVisible(RectangleF rect)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return false;
        int left = (int)Math.Floor(rect.Left + .5f), top = (int)Math.Floor(rect.Top + .5f);
        int right = (int)(Math.Ceiling(rect.Left) + Math.Ceiling(rect.Width));
        int bottom = (int)(Math.Ceiling(rect.Top) + Math.Ceiling(rect.Height));
        return _region.Intersects(new SKRectI(left, top, right, bottom));
    }

    public bool IsVisible(Rectangle rect, Graphics? g) => IsVisible(rect);

    public bool IsVisible(RectangleF rect, Graphics? g) => IsVisible(rect);

    public RectangleF[] GetRegionScans(Matrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        if (!matrix.IsIdentity && !_isInfinite)
        {
            using var transformed = Clone();
            transformed.Transform(matrix);
            return transformed.Scans();
        }
        return Scans();
    }

    private RectangleF[] Scans()
    {
        var list = new System.Collections.Generic.List<RectangleF>();
        using var it = _region.CreateRectIterator();
        while (it.Next(out var r))
        {
            var rf = new RectangleF(r.Left, r.Top, r.Width, r.Height);
            list.Add(rf);
        }
        return list.ToArray();
    }

    // --- combination ---------------------------------------------------------------

    private void Apply(Region other, CombineMode mode)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(this, other)) throw new InvalidOperationException("The region is already in use.");
        var shape = new Shape(mode, Capture(), other.Capture());
        _region.Op(other._region, mode switch
        {
            CombineMode.Intersect => SKRegionOperation.Intersect,
            CombineMode.Union => SKRegionOperation.Union,
            CombineMode.Xor => SKRegionOperation.XOR,
            CombineMode.Exclude => SKRegionOperation.Difference,
            CombineMode.Complement => SKRegionOperation.ReverseDifference,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        });
        DropOutline();
        _combined = shape;
        _isInfinite = _region.IsRect && _region.Bounds.Equals(s_infinite);
    }

    private static SKRegion FromPath(GraphicsPath path)
    {
        var r = new SKRegion();
        using var clip = new SKRegion(s_infinite);
        r.SetPath(path.Skia, clip);
        return r;
    }

    public void Intersect(Rectangle rect) => Intersect((RectangleF)rect);
    public void Intersect(RectangleF rect) { using var o = new Region(rect); Apply(o, CombineMode.Intersect); }
    public void Intersect(GraphicsPath path) { using var o = new Region(path); Apply(o, CombineMode.Intersect); }
    public void Intersect(Region region) => Apply(region, CombineMode.Intersect);

    public void Union(Rectangle rect) => Union((RectangleF)rect);
    public void Union(RectangleF rect) { using var o = new Region(rect); Apply(o, CombineMode.Union); }
    public void Union(GraphicsPath path) { using var o = new Region(path); Apply(o, CombineMode.Union); }
    public void Union(Region region) => Apply(region, CombineMode.Union);

    public void Exclude(Rectangle rect) => Exclude((RectangleF)rect);
    public void Exclude(RectangleF rect) { using var o = new Region(rect); Apply(o, CombineMode.Exclude); }
    public void Exclude(GraphicsPath path) { using var o = new Region(path); Apply(o, CombineMode.Exclude); }
    public void Exclude(Region region) => Apply(region, CombineMode.Exclude);

    public void Xor(Rectangle rect) => Xor((RectangleF)rect);
    public void Xor(RectangleF rect) { using var o = new Region(rect); Apply(o, CombineMode.Xor); }
    public void Xor(GraphicsPath path) { using var o = new Region(path); Apply(o, CombineMode.Xor); }
    public void Xor(Region region) => Apply(region, CombineMode.Xor);

    /// <summary>This = other − this.</summary>
    public void Complement(Rectangle rect) => Complement((RectangleF)rect);
    public void Complement(RectangleF rect) { using var o = new Region(rect); Apply(o, CombineMode.Complement); }
    public void Complement(GraphicsPath path) { using var o = new Region(path); Apply(o, CombineMode.Complement); }
    public void Complement(Region region) => Apply(region, CombineMode.Complement);

    public void Translate(int dx, int dy)
    {
        if (_isInfinite) return;
        if (_combined != null)
        {
            using var translation = new Matrix(1, 0, 0, 1, dx, dy);
            Transform(translation);
            return;
        }
        if (_rectangle is { } rect)
        {
            rect.Offset(dx, dy);
            _rectangle = rect;
        }
        if (_outline != null)
        {
            using var translation = new Matrix(1, 0, 0, 1, dx, dy);
            _outline.Transform(translation);
        }
        _region.Translate(dx, dy);
    }

    public void Translate(float dx, float dy)
    {
        if (dx == (int)dx && dy == (int)dy) Translate((int)dx, (int)dy);
        else
        {
            using var translation = new Matrix(1, 0, 0, 1, dx, dy);
            Transform(translation);
        }
    }

    public void Transform(Matrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        if (_isInfinite || matrix.IsIdentity) return;
        if (_combined != null)
        {
            using var transformed = _combined.Transform(matrix);
            _region.Dispose();
            _region = new SKRegion(transformed._region);
            _combined = transformed._combined;
            _isInfinite = transformed._isInfinite;
            return;
        }
        if (_rectangle is { } rect)
        {
            if (matrix.Skia.SkewX == 0 && matrix.Skia.SkewY == 0)
            {
                var b = matrix.Skia.MapRect(SkiaConvert.ToSK(rect));
                _rectangle = new RectangleF(b.Left, b.Top, b.Width, b.Height);
                _region.SetRect(ToScanRect(_rectangle.Value));
                return;
            }
            _outline = new GraphicsPath();
            _outline.AddRectangle(rect);
            _rectangle = null;
        }
        if (_outline != null)
        {
            _outline.Transform(matrix);
            _region.Dispose();
            _region = FromPath(_outline);
            return;
        }
        using var path = _region.GetBoundaryPath();
        path.Transform(matrix.Skia);
        using var clip = new SKRegion(s_infinite);
        var r = new SKRegion();
        r.SetPath(path, clip);
        _region.Dispose();
        _region = r;
    }

    public bool Equals(Region region, Graphics g)
    {
        ArgumentNullException.ThrowIfNull(region);
        using var xor = new SKRegion(_region);
        xor.Op(region._region, SKRegionOperation.XOR);
        return xor.IsEmpty && _isInfinite == region._isInfinite;
    }

    public void Dispose()
    {
        DropOutline();
        _region.Dispose();
        GC.SuppressFinalize(this);
    }
}
