using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Graphics
{
    // Keep the user's logical clip separate from the bitmap or host's clipping bounds.
    // It lives in coordinates relative to the original canvas. A transform changes the
    // coordinates returned to the caller, but does not move an existing clip.
    private static readonly RectangleF InfiniteBounds = new(-4194304, -4194304, 8388608, 8388608);
    private RectangleF? _clipBox;
    private Region? _clipRegion;
    private GraphicsState? _saved;
    private int _clipGeneration;

    internal SKMatrix DeviceMatrix => RelativeTo(Canvas.TotalMatrix, _baseMatrix);

    private static SKMatrix RelativeTo(SKMatrix matrix, SKMatrix baseline) => baseline.IsIdentity ? matrix
        : baseline.TryInvert(out var inverse) ? SKMatrix.Concat(inverse, matrix) : SKMatrix.Identity;

    public System.Numerics.Matrix3x2 TransformElements
    {
        get
        {
            var m = WorldMatrix;
            return new(m.ScaleX, m.SkewY, m.SkewX, m.ScaleY, m.TransX, m.TransY);
        }
        set => Canvas.SetMatrix(SKMatrix.Concat(PageBase,
            new SKMatrix(value.M11, value.M21, value.M31, value.M12, value.M22, value.M32, 0, 0, 1)));
    }

    public Point RenderingOrigin { get; set; }

    private static RectangleF Map(SKMatrix matrix, RectangleF rect)
    {
        if (rect.Width == 0 || rect.Height == 0) return RectangleF.Empty;
        var mapped = matrix.MapRect(SkiaConvert.ToSK(rect));
        return new RectangleF(mapped.Left, mapped.Top, mapped.Width, mapped.Height);
    }

    public RectangleF ClipBounds => DeviceMatrix.TryInvert(out var inverse)
        ? Map(inverse, _clipBox ?? InfiniteBounds) : RectangleF.Empty;

    public RectangleF VisibleClipBounds
    {
        get
        {
            // LocalClipBounds deliberately expands each edge by one device pixel.
            // DeviceClipBounds is the actual intersection with the drawable surface.
            var bounds = Canvas.DeviceClipBounds;
            return bounds.IsEmpty || !Canvas.TotalMatrix.TryInvert(out var inverse) ? RectangleF.Empty
                : Map(inverse, new RectangleF(bounds.Left, bounds.Top, bounds.Width, bounds.Height));
        }
    }

    public bool IsClipEmpty => _clipBox is { } box && (box.Width <= 0 || box.Height <= 0);
    public bool IsVisibleClipEmpty => Canvas.IsClipEmpty;

    private static Region Snapshot(RectangleF? box, Region? shape) => shape?.Clone()
        ?? (box is RectangleF rect ? new Region(rect) : new Region());

    public Region Clip
    {
        get
        {
            var result = Snapshot(_clipBox, _clipRegion);
            if (_clipBox != null && DeviceMatrix.TryInvert(out var inverse) && !inverse.IsIdentity)
            {
                using var transform = new Matrix(inverse);
                result.Transform(transform);
            }
            return result;
        }
        set => SetClip(value, CombineMode.Replace);
    }

    public bool IsVisible(Point point) => IsVisible(point.X, point.Y);
    public bool IsVisible(PointF point) => IsVisible(point.X, point.Y);
    public bool IsVisible(int x, int y) => IsVisible((float)x, y);
    public bool IsVisible(float x, float y)
    {
        if (!VisibleClipBounds.Contains(x, y)) return false;
        if (_clipBox == null) return true;
        var point = DeviceMatrix.MapPoint(x, y);
        return _clipRegion?.IsVisible(point.X, point.Y) ?? _clipBox.Value.Contains(point.X, point.Y);
    }

    public bool IsVisible(int x, int y, int width, int height) => IsVisible(new Rectangle(x, y, width, height));
    public bool IsVisible(float x, float y, float width, float height) => IsVisible(new RectangleF(x, y, width, height));
    public bool IsVisible(Rectangle rect) => IsVisible((RectangleF)rect);
    public bool IsVisible(RectangleF rect)
    {
        var visible = RectangleF.Intersect(VisibleClipBounds, rect);
        if (visible.Width <= 0 || visible.Height <= 0) return false;
        return _clipRegion == null || _clipRegion.IsVisible(Map(DeviceMatrix, visible));
    }

    // Skia clips only shrink. Returning to the base is needed for Replace, Union and
    // ResetClip. The logical stack lets Restore reinstate a saved state across a rewind.
    private void RebuildClip(SKMatrix matrix)
    {
        Canvas.RestoreToCount(_clipBaseSave);
        Canvas.Save();
        _clipGeneration++;
        if (_clipRegion != null)
        {
            using var path = _clipRegion.Skia.GetBoundaryPath();
            Canvas.ClipPath(path, SKClipOperation.Intersect, antialias: false);
        }
        else if (_clipBox is RectangleF rect)
        {
            Canvas.ClipRect(SkiaConvert.ToSK(rect), SKClipOperation.Intersect, antialias: false);
        }
        Canvas.SetMatrix(matrix);
    }

    public void SetClip(Rectangle rect) => SetClip((RectangleF)rect, CombineMode.Replace);
    public void SetClip(Rectangle rect, CombineMode combineMode) => SetClip((RectangleF)rect, combineMode);
    public void SetClip(RectangleF rect) => SetClip(rect, CombineMode.Replace);

    public void SetClip(RectangleF rect, CombineMode combineMode)
    {
        var matrix = DeviceMatrix;
        // The normal paint loop intersects thousands of rectangles. Keep these exact
        // and avoid allocating a region for each item.
        if (matrix.SkewX == 0 && matrix.SkewY == 0 &&
            (combineMode == CombineMode.Replace || combineMode == CombineMode.Intersect && _clipRegion == null))
        {
            var mapped = Map(matrix, rect);
            if (combineMode == CombineMode.Replace)
            {
                _clipRegion?.Dispose();
                _clipRegion = null;
                _clipBox = mapped;
                RebuildClip(Canvas.TotalMatrix);
            }
            else
            {
                _clipBox = _clipBox is RectangleF old ? RectangleF.Intersect(old, mapped) : mapped;
                Canvas.ClipRect(SkiaConvert.ToSK(rect), SKClipOperation.Intersect, antialias: false);
            }
            return;
        }
        using var region = new Region(rect);
        SetClip(region, combineMode);
    }

    public void SetClip(GraphicsPath path) => SetClip(path, CombineMode.Replace);
    public void SetClip(GraphicsPath path, CombineMode combineMode)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var region = new Region(path);
        ApplyClip(region, combineMode, path);
    }

    public void SetClip(Region region) => SetClip(region, CombineMode.Replace);
    public void SetClip(Region region, CombineMode combineMode)
    {
        ArgumentNullException.ThrowIfNull(region);
        ApplyClip(region, combineMode, null);
    }

    private void ApplyClip(Region input, CombineMode mode, GraphicsPath? path)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentException("Invalid clip combination mode.");
        using var matrix = new Matrix(DeviceMatrix);
        using var incoming = input.Clone();
        if (!matrix.IsIdentity) incoming.Transform(matrix);
        var result = mode == CombineMode.Replace ? incoming.Clone() : Snapshot(_clipBox, _clipRegion);
        switch (mode)
        {
            case CombineMode.Intersect: result.Intersect(incoming); break;
            case CombineMode.Union: result.Union(incoming); break;
            case CombineMode.Xor: result.Xor(incoming); break;
            case CombineMode.Exclude: result.Exclude(incoming); break;
            case CombineMode.Complement: result.Complement(incoming); break;
        }
        _clipRegion?.Dispose();
        _clipBox = result.IsInfinite(this) ? null : result.GetBounds(this);
        _clipRegion = result.Skia.IsRect || result.Skia.IsEmpty ? null : result;
        if (_clipRegion == null) result.Dispose();

        if (path != null && mode is CombineMode.Replace or CombineMode.Intersect or CombineMode.Exclude)
        {
            if (mode == CombineMode.Replace)
            {
                var total = Canvas.TotalMatrix;
                Canvas.RestoreToCount(_clipBaseSave);
                Canvas.Save();
                _clipGeneration++;
                Canvas.SetMatrix(total);
            }
            Canvas.ClipPath(path.Skia, mode == CombineMode.Exclude ? SKClipOperation.Difference : SKClipOperation.Intersect, AntiAlias);
        }
        else RebuildClip(Canvas.TotalMatrix);
    }

    public void SetClip(Graphics g) => SetClip(g, CombineMode.Replace);
    public void SetClip(Graphics g, CombineMode combineMode)
    {
        ArgumentNullException.ThrowIfNull(g);
        using var region = g.Clip;
        SetClip(region, combineMode);
    }

    public void IntersectClip(Rectangle rect) => SetClip(rect, CombineMode.Intersect);
    public void IntersectClip(RectangleF rect) => SetClip(rect, CombineMode.Intersect);
    public void IntersectClip(Region region) => SetClip(region, CombineMode.Intersect);
    public void ExcludeClip(Rectangle rect) => SetClip(rect, CombineMode.Exclude);
    public void ExcludeClip(Region region) => SetClip(region, CombineMode.Exclude);

    public void ResetClip()
    {
        _clipRegion?.Dispose();
        _clipRegion = null;
        _clipBox = null;
        RebuildClip(Canvas.TotalMatrix);
    }

    public void TranslateClip(int dx, int dy) => TranslateClip((float)dx, dy);
    public void TranslateClip(float dx, float dy)
    {
        if (_clipBox is not RectangleF rect) return;
        var m = DeviceMatrix;
        float x = dx * m.ScaleX + dy * m.SkewX;
        float y = dx * m.SkewY + dy * m.ScaleY;
        rect.Offset(x, y);
        _clipRegion?.Translate(x, y);
        _clipBox = _clipRegion?.GetBounds(this) ?? rect;
        RebuildClip(Canvas.TotalMatrix);
    }

    public GraphicsState Save()
    {
        _saved = new GraphicsState(this, Canvas.Save(), _clipGeneration, _saved, Canvas.TotalMatrix, _clipBox, _clipRegion,
            _clipBaseSave, _baseMatrix);
        return _saved;
    }

    public object GetContextInfo()
    {
        var transform = ContextTransform(true, out var clip);
        return new object[] { clip ?? new Region(), new Matrix(transform) };
    }

    public void GetContextInfo(out PointF offset)
    {
        var transform = ContextTransform(false, out _);
        offset = new PointF(transform.TransX, transform.TransY);
    }

    public void GetContextInfo(out PointF offset, out Region? clip)
    {
        var transform = ContextTransform(true, out clip);
        offset = new PointF(transform.TransX, transform.TransY);
    }

    // Consecutive saves belong to one context. A container introduces a new origin
    // and a parent clip that also constrains drawing in the nested context.
    private SKMatrix ContextTransform(bool includeClip, out Region? clip)
    {
        var cumulative = WorldMatrix;
        clip = includeClip && _clipBox != null ? Clip : null;
        bool saved = false;
        for (var state = _saved; state != null; state = state.Previous)
        {
            if (saved && !state.IsContainer) continue;
            saved = !state.IsContainer;
            var parent = RelativeTo(state.Matrix, state.BaseMatrix);
            if (includeClip && state.ClipBounds != null)
            {
                var part = Snapshot(state.ClipBounds, state.Clip);
                if (parent.TryInvert(out var inverse) && !inverse.IsIdentity)
                {
                    using var transform = new Matrix(inverse);
                    part.Transform(transform);
                }
                part.Translate(-cumulative.TransX, -cumulative.TransY);
                if (clip == null) clip = part;
                else
                {
                    clip.Intersect(part);
                    part.Dispose();
                }
            }
            cumulative = SKMatrix.Concat(cumulative, SKMatrix.CreateTranslation(parent.TransX, parent.TransY));
        }
        return cumulative;
    }

    private void ReleaseSavedStates(GraphicsState? until = null)
    {
        while (_saved != until && _saved != null)
        {
            var state = _saved;
            _saved = state.Previous;
            state.Previous = null;
            state.Clip?.Dispose();
            state.Clip = null;
        }
    }

    public void Restore(GraphicsState gstate)
    {
        ArgumentNullException.ThrowIfNull(gstate);
        var saved = _saved;
        while (saved != gstate && saved != null) saved = saved.Previous;
        if (saved == null) return;
        ReleaseSavedStates(gstate);
        _saved = gstate.Previous;
        gstate.Previous = null;
        _clipRegion?.Dispose();
        _clipRegion = gstate.Clip;
        _clipBox = gstate.ClipBounds;
        _clipBaseSave = gstate.ClipBaseSave;
        _baseMatrix = gstate.BaseMatrix;
        gstate.Clip = null;
        if (gstate.Generation == _clipGeneration) Canvas.RestoreToCount(gstate.SaveCount);
        else RebuildClip(gstate.Matrix);
        _smoothing = gstate.Smoothing;
        TextRenderingHint = gstate.TextHint;
        InterpolationMode = gstate.Interpolation;
        PixelOffsetMode = gstate.PixelOffset;
        CompositingMode = gstate.CompositingMode;
        CompositingQuality = gstate.CompositingQuality;
        TextContrast = gstate.TextContrast;
        RenderingOrigin = gstate.RenderingOrigin;
        _pageScale = gstate.PageScale;
        _pageUnit = gstate.PageUnit;
    }
}
