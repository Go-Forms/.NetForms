using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing;

/// <summary>A brush that tiles a private snapshot of the requested image area.</summary>
public sealed class TextureBrush : Brush
{
    private Matrix _transform = new();
    private WrapMode _wrap;
    private readonly Bitmap _image;

    public TextureBrush(Image bitmap) : this(bitmap, WrapMode.Tile) { }

    public TextureBrush(Image image, WrapMode wrapMode)
    {
        ArgumentNullException.ThrowIfNull(image);
        WrapMode = wrapMode;
        _image = image is Bitmap b ? (Bitmap)b.Clone() : new Bitmap(image);
    }

    public TextureBrush(Image image, Rectangle dstRect) : this(image, WrapMode.Tile, dstRect) { }
    public TextureBrush(Image image, RectangleF dstRect) : this(image, WrapMode.Tile, dstRect) { }
    public TextureBrush(Image image, WrapMode wrapMode, Rectangle dstRect) : this(image, wrapMode, (RectangleF)dstRect) { }

    public TextureBrush(Image image, WrapMode wrapMode, RectangleF dstRect)
        : this(image, dstRect, null) => WrapMode = wrapMode;

    public TextureBrush(Image image, Rectangle dstRect, ImageAttributes? imageAttr)
        : this(image, (RectangleF)dstRect, imageAttr) { }

    public TextureBrush(Image image, RectangleF dstRect, ImageAttributes? imageAttr)
    {
        ArgumentNullException.ThrowIfNull(image);
        WrapMode = imageAttr?.WrapMode ?? WrapMode.Tile;
        if (!(dstRect.X >= 0 && dstRect.Y >= 0 && dstRect.Width > 0 && dstRect.Height > 0
            && dstRect.Right <= image.Width && dstRect.Bottom <= image.Height))
            throw new ExternalException("The texture rectangle lies outside the image.");
        _image = new Bitmap(Math.Max(1, (int)dstRect.Width), Math.Max(1, (int)dstRect.Height));
        using var graphics = Graphics.FromImage(_image);
        graphics.DrawImage(image, new Rectangle(Point.Empty, _image.Size), dstRect.X, dstRect.Y,
            dstRect.Width, dstRect.Height, GraphicsUnit.Pixel, imageAttr);
    }

    public Image Image => (Image)_image.Clone();
    public WrapMode WrapMode { get => _wrap; set => _wrap = GradientStops.CheckWrap(value); }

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

    public override object Clone() => new TextureBrush(_image, WrapMode) { _transform = _transform.Clone() };

    internal static (SKShaderTileMode X, SKShaderTileMode Y) TileModes(WrapMode mode) => mode switch
    {
        WrapMode.TileFlipX => (SKShaderTileMode.Mirror, SKShaderTileMode.Repeat),
        WrapMode.TileFlipY => (SKShaderTileMode.Repeat, SKShaderTileMode.Mirror),
        WrapMode.TileFlipXY => (SKShaderTileMode.Mirror, SKShaderTileMode.Mirror),
        WrapMode.Clamp => (SKShaderTileMode.Decal, SKShaderTileMode.Decal),
        _ => (SKShaderTileMode.Repeat, SKShaderTileMode.Repeat)
    };

    internal override void ApplyTo(SKPaint paint)
    {
        paint.Style = SKPaintStyle.Fill;
        paint.Color = SKColors.Black;
        var (tx, ty) = TileModes(WrapMode);
        using var shader = SKShader.CreateBitmap(_image.Skia, tx, ty, _transform.Skia);
        paint.Shader = shader;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _image.Dispose();
        base.Dispose(disposing);
    }
}
