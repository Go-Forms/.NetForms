using System;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

public sealed class LinearGradientBrush : Brush
{
    private Color _c1, _c2;
    private Matrix _transform;
    private GradientStops _stops = new();
    private WrapMode _wrap;

    public LinearGradientBrush(Point point1, Point point2, Color color1, Color color2)
        : this((PointF)point1, point2, color1, color2) { }

    public LinearGradientBrush(PointF point1, PointF point2, Color color1, Color color2)
    {
        if (point1 == point2) throw new System.Runtime.InteropServices.ExternalException("The gradient endpoints must be distinct.");
        _c1 = color1;
        _c2 = color2;
        float dx = point2.X - point1.X, dy = point2.Y - point1.Y;
        float w = Math.Abs(dx == 0 ? dy : dx);
        float h = Math.Abs(dy == 0 ? dx : dy);
        Rectangle = new RectangleF((point1.X + point2.X - w) / 2, (point1.Y + point2.Y - h) / 2, w, h);
        _transform = Orientation(Rectangle, Math.Atan2(dy, dx), false);
    }

    public LinearGradientBrush(Rectangle rect, Color color1, Color color2, LinearGradientMode linearGradientMode)
        : this((RectangleF)rect, color1, color2, linearGradientMode) { }

    public LinearGradientBrush(RectangleF rect, Color color1, Color color2, LinearGradientMode linearGradientMode)
        : this(rect, color1, color2, linearGradientMode switch
        {
            LinearGradientMode.Horizontal => 0f,
            LinearGradientMode.Vertical => 90f,
            LinearGradientMode.ForwardDiagonal => 45f,
            LinearGradientMode.BackwardDiagonal => 135f,
            _ => throw new System.ComponentModel.InvalidEnumArgumentException(nameof(linearGradientMode),
                (int)linearGradientMode, typeof(LinearGradientMode))
        }, true) { }

    public LinearGradientBrush(Rectangle rect, Color color1, Color color2, float angle)
        : this((RectangleF)rect, color1, color2, angle, false) { }

    public LinearGradientBrush(RectangleF rect, Color color1, Color color2, float angle)
        : this(rect, color1, color2, angle, false) { }

    public LinearGradientBrush(Rectangle rect, Color color1, Color color2, float angle, bool isAngleScaleable)
        : this((RectangleF)rect, color1, color2, angle, isAngleScaleable) { }

    public LinearGradientBrush(RectangleF rect, Color color1, Color color2, float angle, bool isAngleScaleable)
    {
        if (rect.Width == 0 || rect.Height == 0) throw new ArgumentException("Rectangle must have a non-zero size.", nameof(rect));
        Rectangle = rect;
        _c1 = color1;
        _c2 = color2;
        _transform = Orientation(rect, angle * Math.PI / 180, isAngleScaleable);
    }

    // GDI+ stores the orientation in the brush transform. ResetTransform therefore
    // returns even a vertical gradient to the original horizontal colour ramp.
    private static Matrix Orientation(RectangleF r, double angle, bool scalable)
    {
        var (s, c) = Math.SinCos(angle);
        double w = r.Width, h = r.Height;
        double x = r.Left + w * .5, y = r.Top + h * .5;
        double u = scalable ? Math.Abs(s) + Math.Abs(c) : Math.Abs(w * c) + Math.Abs(h * s);
        double v = scalable ? u : Math.Abs(w * s) + Math.Abs(h * c);
        double a = c * u * (scalable ? 1 : 1 / w), b = s * u * (scalable ? h : 1) / w;
        double d = -s * v * (scalable ? w : 1) / h, e = c * v * (scalable ? 1 : 1 / h);
        return new Matrix((float)a, (float)b, (float)d, (float)e,
            (float)(x - x * a - y * d), (float)(y - x * b - y * e));
    }

    public RectangleF Rectangle { get; }

    public Color[] LinearColors
    {
        get => [Color.FromArgb(_c1.ToArgb()), Color.FromArgb(_c2.ToArgb())];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Length < 2) throw new ArgumentException("Two colours are required.", nameof(value));
            _c1 = value[0];
            _c2 = value[1];
        }
    }

    public WrapMode WrapMode { get => _wrap; set => _wrap = GradientStops.CheckWrap(value, allowClamp: false); }
    public bool GammaCorrection { get; set; }
    public Blend? Blend { get => _stops.Blend; set { _stops.Blend = value; } }
    public ColorBlend InterpolationColors { get => _stops.Colors; set { _stops.Colors = value; } }
    public void SetSigmaBellShape(float focus) => SetSigmaBellShape(focus, 1);
    public void SetSigmaBellShape(float focus, float scale) => _stops.Shape(focus, scale, bell: true);
    public void SetBlendTriangularShape(float focus) => SetBlendTriangularShape(focus, 1);
    public void SetBlendTriangularShape(float focus, float scale) => _stops.Shape(focus, scale, bell: false);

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

    public override object Clone() => new LinearGradientBrush(Rectangle, _c1, _c2, 0f)
    {
        _transform = _transform.Clone(),
        _stops = _stops.Copy(),
        WrapMode = WrapMode,
        GammaCorrection = GammaCorrection
    };

    internal override void ApplyTo(SKPaint paint)
    {
        paint.Style = SKPaintStyle.Fill;
        paint.Color = SKColors.Black;
        var (colors, positions) = _stops.LinearStops(_c1, _c2, GammaCorrection);
        var tile = WrapMode is WrapMode.TileFlipX or WrapMode.TileFlipXY ? SKShaderTileMode.Mirror : SKShaderTileMode.Repeat;
        // Skia samples at half-pixel centres. GDI+ evaluates this ramp at integer coordinates.
        var transform = SKMatrix.Concat(SKMatrix.CreateTranslation(.5f, .5f), _transform.Skia);
        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(Rectangle.Left, Rectangle.Top), new SKPoint(Rectangle.Right, Rectangle.Top),
            colors, positions, tile, transform);
        paint.Shader = shader;
    }
}

/// <summary>GDI+ hatch patterns, rasterised as 8×8 tiles.</summary>
public sealed class HatchBrush : Brush
{
    private SKBitmap? _tile;

    public HatchBrush(HatchStyle hatchstyle, Color foreColor) : this(hatchstyle, foreColor, Color.Black) { }

    public HatchBrush(HatchStyle hatchstyle, Color foreColor, Color backColor)
    {
        HatchStyle = hatchstyle;
        ForegroundColor = foreColor;
        BackgroundColor = backColor;
    }

    public HatchStyle HatchStyle { get; }
    public Color ForegroundColor { get; }
    public Color BackgroundColor { get; }

    public override object Clone() => new HatchBrush(HatchStyle, ForegroundColor, BackgroundColor);

    internal override void ApplyTo(SKPaint paint)
    {
        paint.Style = SKPaintStyle.Fill;
        paint.Color = SKColors.Black;
        _tile ??= BuildTile();
        paint.Shader = SKShader.CreateBitmap(_tile, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat);
    }

    private SKBitmap BuildTile()
    {
        var bmp = new SKBitmap(new SKImageInfo(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul));
        var fg = SkiaConvert.ToSK(ForegroundColor);
        var bg = SkiaConvert.ToSK(BackgroundColor);
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                bmp.SetPixel(x, y, IsForeground(x, y) ? fg : bg);
        return bmp;
    }

    private bool IsForeground(int x, int y) => HatchStyle switch
    {
        HatchStyle.Horizontal => y == 0,
        HatchStyle.Vertical => x == 0,
        HatchStyle.ForwardDiagonal => x == y,
        HatchStyle.BackwardDiagonal => x == 7 - y,
        HatchStyle.Cross => x == 0 || y == 0,
        HatchStyle.DiagonalCross => x == y || x == 7 - y,
        HatchStyle.Percent05 => x == 0 && y == 0,
        HatchStyle.Percent10 => (x + y) % 8 == 0 && (x % 4 == 0),
        HatchStyle.Percent20 => (x % 4 == 0 && y % 4 == 0) || (x % 4 == 2 && y % 4 == 2),
        HatchStyle.Percent25 => (x + y) % 4 == 0,
        HatchStyle.Percent30 => (x + y) % 3 == 0,
        HatchStyle.Percent40 => (x + y) % 5 < 2,
        HatchStyle.Percent50 => (x + y) % 2 == 0,
        HatchStyle.Percent60 => (x + y) % 5 >= 2,
        HatchStyle.Percent70 => (x + y) % 3 != 0,
        HatchStyle.Percent75 => (x + y) % 4 != 0,
        HatchStyle.Percent80 => !((x % 4 == 0 && y % 4 == 0) || (x % 4 == 2 && y % 4 == 2)),
        HatchStyle.Percent90 => !(x == 0 && y == 0),
        HatchStyle.LightDownwardDiagonal => (x + y) % 4 == 0,
        HatchStyle.LightUpwardDiagonal => (x - y + 8) % 4 == 0,
        HatchStyle.DarkDownwardDiagonal => (x + y) % 4 < 2,
        HatchStyle.DarkUpwardDiagonal => (x - y + 8) % 4 < 2,
        HatchStyle.WideDownwardDiagonal => (x + y) % 8 < 3,
        HatchStyle.WideUpwardDiagonal => (x - y + 8) % 8 < 3,
        HatchStyle.LightVertical => x % 4 == 0,
        HatchStyle.LightHorizontal => y % 4 == 0,
        HatchStyle.NarrowVertical => x % 2 == 0,
        HatchStyle.NarrowHorizontal => y % 2 == 0,
        HatchStyle.DarkVertical => x % 4 < 2,
        HatchStyle.DarkHorizontal => y % 4 < 2,
        HatchStyle.DashedHorizontal => y == 0 && x < 4 || y == 4 && x >= 4,
        HatchStyle.DashedVertical => x == 0 && y < 4 || x == 4 && y >= 4,
        HatchStyle.SmallGrid => x % 4 == 0 || y % 4 == 0,
        HatchStyle.SmallCheckerBoard => ((x / 2) + (y / 2)) % 2 == 0,
        HatchStyle.LargeCheckerBoard => ((x / 4) + (y / 4)) % 2 == 0,
        HatchStyle.DottedGrid => (x % 4 == 0 && y % 2 == 0) || (y % 4 == 0 && x % 2 == 0),
        HatchStyle.OutlinedDiamond => Math.Abs(x - 3.5) + Math.Abs(y - 3.5) is > 3 and < 4.5,
        HatchStyle.SolidDiamond => Math.Abs(x - 3.5) + Math.Abs(y - 3.5) < 4,
        _ => (x + y) % 2 == 0,
    };

    protected override void Dispose(bool disposing)
    {
        _tile?.Dispose();
        _tile = null;
        base.Dispose(disposing);
    }
}
