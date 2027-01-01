using System;
using System.Drawing.Imaging;
using SkiaSharp;

namespace System.Drawing;

/// <summary>DrawImage with ImageAttributes (a color matrix, gamma, color key…) and icons (Ф6.К).</summary>
public sealed partial class Graphics
{
    public delegate bool DrawImageAbort(IntPtr callbackdata);

    public void DrawImage(Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttr) =>
        DrawImage(image, destRect, (float)srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttr, null, IntPtr.Zero);

    public void DrawImage(Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback) =>
        DrawImage(image, destRect, (float)srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttr, callback, IntPtr.Zero);

    public void DrawImage(Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttrs, DrawImageAbort? callback, IntPtr callbackData) =>
        DrawImage(image, destRect, (float)srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttrs, callback, callbackData);

    public void DrawImage(Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttrs) =>
        DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttrs, null, IntPtr.Zero);

    public void DrawImage(Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttrs, DrawImageAbort? callback) =>
        DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttrs, callback, IntPtr.Zero);

    public void DrawImage(Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttrs, DrawImageAbort? callback, IntPtr callbackData)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (callback?.Invoke(callbackData) == true) return; // GDI+ asks before drawing whether to abort
        DrawImageCore(image, destRect, SourcePixels(image, new RectangleF(srcX, srcY, srcWidth, srcHeight), srcUnit), imageAttrs);
    }

    private static RectangleF SourcePixels(Image image, RectangleF rect, GraphicsUnit unit)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (unit is < GraphicsUnit.Pixel or > GraphicsUnit.Millimeter)
            throw new ArgumentException("Invalid image source unit.");
        float x = PixelsPerUnit(unit, image.HorizontalResolution);
        float y = PixelsPerUnit(unit, image.VerticalResolution);
        return new RectangleF(rect.X * x, rect.Y * y, rect.Width * x, rect.Height * y);
    }

    private void DrawPhysical(Image image, float x, float y, RectangleF source)
    {
        var dest = new RectangleF(x, y, source.Width * DpiX / (image.HorizontalResolution * PageFactor(DpiX)),
            source.Height * DpiY / (image.VerticalResolution * PageFactor(DpiY)));
        DrawImageCore(image, dest, source, null);
    }

    public void DrawImage(Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit) =>
        DrawImage(image, destPoints, srcRect, srcUnit, null);

    public void DrawImage(Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr) =>
        DrawImage(image, destPoints, srcRect, srcUnit, imageAttr, null);

    public void DrawImage(Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback) =>
        DrawImage(image, destPoints, srcRect, srcUnit, imageAttr, callback, 0);

    public void DrawImage(Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback, int callbackData)
    {
        ArgumentNullException.ThrowIfNull(destPoints);
        DrawImage(image, Drawing2D.GraphicsPath.ToPointF(destPoints), srcRect, srcUnit, imageAttr, callback, callbackData);
    }

    public void DrawImage(Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit) =>
        DrawImage(image, destPoints, srcRect, srcUnit, null);

    public void DrawImage(Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr) =>
        DrawImage(image, destPoints, srcRect, srcUnit, imageAttr, null);

    public void DrawImage(Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback) =>
        DrawImage(image, destPoints, srcRect, srcUnit, imageAttr, callback, 0);

    public void DrawImage(Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback, int callbackData)
    {
        ArgumentNullException.ThrowIfNull(destPoints);
        if (destPoints.Length != 3) throw new ArgumentException("Three points are required.", nameof(destPoints));
        var pixels = SourcePixels(image, srcRect, srcUnit);
        if (callback?.Invoke(callbackData) == true || pixels.Width == 0 || pixels.Height == 0) return;
        var dest = new RectangleF(0, 0, pixels.Width, pixels.Height);
        using var m = new Drawing2D.Matrix(dest, destPoints);
        int state = Canvas.Save();
        try
        {
            Canvas.Concat(m.Skia);
            DrawImageCore(image, dest, pixels, imageAttr);
        }
        finally { Canvas.RestoreToCount(state); }
    }

    private void DrawImageCore(Image image, RectangleF destRect, RectangleF srcRect, ImageAttributes? attributes)
    {
        if (destRect.Width == 0 || destRect.Height == 0 || srcRect.Width == 0 || srcRect.Height == 0) return;
        if (image is Metafile metafile && attributes == null)
        {
            DrawMetafile(metafile, destRect, srcRect);
            return;
        }
        var bmp = image.SkBitmap ?? throw new ObjectDisposedException(nameof(image));
        SKColorFilter? filter = null;
        var source = attributes?.Apply(image, out filter) ?? bmp;
        try
        {
            using var img = SKImage.FromBitmap(source);
            var sampling = InterpolationMode is Drawing2D.InterpolationMode.NearestNeighbor
                ? new SKSamplingOptions(SKFilterMode.Nearest)
                : new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
            _paint.Reset();
            _paint.ColorFilter = filter;
            _paint.BlendMode = CompositingMode == Drawing2D.CompositingMode.SourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver;
            var dest = SkiaConvert.ToSK(destRect);
            var src = SkiaConvert.ToSK(srcRect);
            if (src.Left >= 0 && src.Top >= 0 && src.Right <= source.Width && src.Bottom <= source.Height &&
                src.Width > 0 && src.Height > 0 && dest.Width > 0 && dest.Height > 0)
            {
                Canvas.DrawImage(img, src, dest, sampling, _paint);
                return;
            }

            // Map the full image into the requested source rectangle before
            // tiling. The mapping also handles negative extents (reflections).
            int saved = Canvas.Save();
            try
            {
                Canvas.Translate(dest.Left, dest.Top);
                Canvas.Scale(dest.Width / src.Width, dest.Height / src.Height);
                Canvas.Translate(-src.Left, -src.Top);
                var extent = new SKRect(Math.Min(src.Left, src.Right), Math.Min(src.Top, src.Bottom),
                    Math.Max(src.Left, src.Right), Math.Max(src.Top, src.Bottom));
                var mode = attributes?.WrapMode ?? Drawing2D.WrapMode.Clamp;
                if (mode == Drawing2D.WrapMode.Clamp && attributes?.WrapColor.A > 0)
                {
                    int outside = Canvas.Save();
                    Canvas.ClipRect(new SKRect(0, 0, source.Width, source.Height), SKClipOperation.Difference);
                    using var fill = new SKPaint { Color = SkiaConvert.ToSK(attributes.WrapColor), BlendMode = _paint.BlendMode };
                    Canvas.DrawRect(extent, fill);
                    Canvas.RestoreToCount(outside);
                }
                var (tx, ty) = TextureBrush.TileModes(mode);
                if (mode == Drawing2D.WrapMode.Clamp)
                {
                    Canvas.ClipRect(new SKRect(0, 0, source.Width, source.Height));
                    tx = ty = SKShaderTileMode.Clamp;
                }
                using var shader = img.ToShader(tx, ty, sampling);
                _paint.Shader = shader;
                Canvas.DrawRect(extent, _paint);
            }
            finally { Canvas.RestoreToCount(saved); }
        }
        finally
        {
            _paint.Shader = null;
            _paint.ColorFilter = null;
            filter?.Dispose();
            if (!ReferenceEquals(source, bmp)) source.Dispose();
        }
    }

    public void DrawIcon(Icon icon, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(icon);
        DrawImage(icon.Bitmap, x, y, icon.Width, icon.Height);
    }

    public void DrawIcon(Icon icon, Rectangle targetRect)
    {
        ArgumentNullException.ThrowIfNull(icon);
        DrawImage(icon.Bitmap, targetRect);
    }

    public void DrawIconUnstretched(Icon icon, Rectangle targetRect)
    {
        ArgumentNullException.ThrowIfNull(icon);
        var state = Canvas.Save();
        Canvas.ClipRect(SkiaConvert.ToSK((RectangleF)targetRect));
        DrawImage(icon.Bitmap, targetRect.X, targetRect.Y, icon.Width, icon.Height);
        Canvas.RestoreToCount(state);
    }
}
