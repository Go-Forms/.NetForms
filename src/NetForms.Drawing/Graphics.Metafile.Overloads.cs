using System;
using System.Drawing.Imaging;

namespace System.Drawing;

public sealed partial class Graphics
{
    public void EnumerateMetafile(Metafile metafile, Point destPoint, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, null, GraphicsUnit.Pixel, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Point destPoint, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, null, GraphicsUnit.Pixel, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Point destPoint, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, null, GraphicsUnit.Pixel, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, Point destPoint, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Point destPoint, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Point destPoint, Rectangle srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, srcRect, unit, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, null, GraphicsUnit.Pixel, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, null, GraphicsUnit.Pixel, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, null, GraphicsUnit.Pixel, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, PointF destPoint, RectangleF srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, new RectangleF(destPoint, SizeF.Empty), null, srcRect, unit, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, default, destPoints ?? throw new ArgumentNullException(nameof(destPoints)), null, GraphicsUnit.Pixel, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, default, destPoints ?? throw new ArgumentNullException(nameof(destPoints)), null, GraphicsUnit.Pixel, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, default, destPoints ?? throw new ArgumentNullException(nameof(destPoints)), null, GraphicsUnit.Pixel, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, default, destPoints ?? throw new ArgumentNullException(nameof(destPoints)), srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, default, destPoints ?? throw new ArgumentNullException(nameof(destPoints)), srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, RectangleF srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, default, destPoints ?? throw new ArgumentNullException(nameof(destPoints)), srcRect, unit, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, default, Drawing2D.GraphicsPath.ToPointF(destPoints ?? throw new ArgumentNullException(nameof(destPoints))), null, GraphicsUnit.Pixel, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, default, Drawing2D.GraphicsPath.ToPointF(destPoints ?? throw new ArgumentNullException(nameof(destPoints))), null, GraphicsUnit.Pixel, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, default, Drawing2D.GraphicsPath.ToPointF(destPoints ?? throw new ArgumentNullException(nameof(destPoints))), null, GraphicsUnit.Pixel, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, default, Drawing2D.GraphicsPath.ToPointF(destPoints ?? throw new ArgumentNullException(nameof(destPoints))), srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, default, Drawing2D.GraphicsPath.ToPointF(destPoints ?? throw new ArgumentNullException(nameof(destPoints))), srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Point[] destPoints, Rectangle srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, default, Drawing2D.GraphicsPath.ToPointF(destPoints ?? throw new ArgumentNullException(nameof(destPoints))), srcRect, unit, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, destRect, null, null, GraphicsUnit.Pixel, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, destRect, null, null, GraphicsUnit.Pixel, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, destRect, null, null, GraphicsUnit.Pixel, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, destRect, null, srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, destRect, null, srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, Rectangle destRect, Rectangle srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, destRect, null, srcRect, unit, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, destRect, null, null, GraphicsUnit.Pixel, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, destRect, null, null, GraphicsUnit.Pixel, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, destRect, null, null, GraphicsUnit.Pixel, callback, callbackData, imageAttr);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback) =>
        EnumerateCore(metafile, destRect, null, srcRect, srcUnit, callback, IntPtr.Zero, null);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData) =>
        EnumerateCore(metafile, destRect, null, srcRect, srcUnit, callback, callbackData, null);

    public void EnumerateMetafile(Metafile metafile, RectangleF destRect, RectangleF srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr) =>
        EnumerateCore(metafile, destRect, null, srcRect, unit, callback, callbackData, imageAttr);
}
