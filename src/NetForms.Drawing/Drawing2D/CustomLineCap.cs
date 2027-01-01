using System;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

public class CustomLineCap : MarshalByRefObject, ICloneable, IDisposable
{
    private GraphicsPath? _fill, _stroke;
    private LineCap _startCap, _endCap;

    public CustomLineCap(GraphicsPath? fillPath, GraphicsPath? strokePath) : this(fillPath, strokePath, LineCap.Flat) { }

    public CustomLineCap(GraphicsPath? fillPath, GraphicsPath? strokePath, LineCap baseCap)
        : this(fillPath, strokePath, baseCap, 0) { }

    public CustomLineCap(GraphicsPath? fillPath, GraphicsPath? strokePath, LineCap baseCap, float baseInset)
    {
        if (fillPath == null && strokePath == null) throw new ArgumentException("A fill or stroke path is required.");
        _fill = (GraphicsPath?)fillPath?.Clone();
        _stroke = (GraphicsPath?)strokePath?.Clone();
        BaseCap = baseCap;
        BaseInset = baseInset;
    }

    private protected CustomLineCap() { }

    public LineJoin StrokeJoin { get; set; }
    public LineCap BaseCap { get; set; }
    public float BaseInset { get; set; }
    public float WidthScale { get; set; } = 1;

    public void SetStrokeCaps(LineCap startCap, LineCap endCap) => (_startCap, _endCap) = (startCap, endCap);
    public void GetStrokeCaps(out LineCap startCap, out LineCap endCap) => (startCap, endCap) = (_startCap, _endCap);

    public object Clone()
    {
        var copy = (CustomLineCap)MemberwiseClone();
        copy._fill = (GraphicsPath?)_fill?.Clone();
        copy._stroke = (GraphicsPath?)_stroke?.Clone();
        return copy;
    }

    internal virtual SKPath Profile()
    {
        var path = _fill == null ? new SKPath() : new SKPath(_fill.Skia);
        if (_stroke != null)
        {
            using var stroke = Stroke(_stroke.Skia);
            path.AddPath(stroke);
        }
        return path;
    }

    private protected SKPath Stroke(SKPath path)
    {
        using var paint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1,
            StrokeCap = _startCap == _endCap ? Pen.Cap(_startCap) : SKStrokeCap.Butt,
            StrokeJoin = Pen.Join(StrokeJoin),
            StrokeMiter = 10
        };
        var shape = paint.GetFillPath(path) ?? new SKPath();
        if (_startCap != _endCap) Pen.AddCaps(shape, path, 1, _startCap, _endCap, null, null);
        return shape;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing) return;
        _fill?.Dispose();
        _stroke?.Dispose();
        _fill = _stroke = null;
    }
}

public sealed class AdjustableArrowCap : CustomLineCap
{
    private float _width, _height;

    public AdjustableArrowCap(float width, float height) : this(width, height, true) { }

    public AdjustableArrowCap(float width, float height, bool isFilled)
    {
        BaseCap = LineCap.Triangle;
        (_width, _height, Filled) = (width, height, isFilled);
        UpdateInset();
    }

    public float Height { get => _height; set { _height = value; UpdateInset(); } }
    public float Width { get => _width; set { _width = value; UpdateInset(); } }
    public float MiddleInset { get; set; }
    public bool Filled { get; set; }

    private void UpdateInset() => BaseInset = _width == 0 ? 0 : _height / _width;

    internal override SKPath Profile()
    {
        var path = new SKPath();
        path.MoveTo(-Width / 2, -Height);
        path.LineTo(0, 0);
        path.LineTo(Width / 2, -Height);
        if (Filled)
        {
            if (MiddleInset != 0) path.LineTo(0, MiddleInset - Height);
            path.Close();
            return path;
        }
        using (path) return Stroke(path);
    }
}
