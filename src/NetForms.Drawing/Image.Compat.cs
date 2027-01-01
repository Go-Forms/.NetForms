using System;
using System.Drawing.Imaging;
using System.IO;
using SkiaSharp;

namespace System.Drawing;

/// <summary>Image's remaining everyday surface (Ф6.К): RotateFlip, thumbnails, the pixel format helpers.</summary>
public abstract partial class Image
{
    public delegate bool GetThumbnailImageAbort();

    /// <summary>Logical format of the image. Indexed formats also retain their pixel indices.</summary>
    public PixelFormat PixelFormat { get; internal set; } = PixelFormat.Format32bppArgb;

    public ImageFormat RawFormat { get; internal set; } = ImageFormat.MemoryBmp;

    public SizeF PhysicalDimension => this is Metafile metafile
        ? new SizeF(metafile.GetMetafileHeader().Frame.Width * 2540f / HorizontalResolution,
            metafile.GetMetafileHeader().Frame.Height * 2540f / VerticalResolution)
        : new(Width, Height);

    public int Flags { get; internal set; } = (int)ImageFlags.HasAlpha;

    public RectangleF GetBounds(ref GraphicsUnit pageUnit)
    {
        pageUnit = GraphicsUnit.Pixel;
        return this is Metafile metafile ? metafile.GetMetafileHeader().Frame : new RectangleF(0, 0, Width, Height);
    }

    public static Image FromFile(string filename, bool useEmbeddedColorManagement)
    {
        ArgumentNullException.ThrowIfNull(filename);
        var path = WindowsPath.ForReading(filename);
        if (!File.Exists(path)) throw new FileNotFoundException(filename, filename);
        using var stream = File.OpenRead(path);
        return FromStream(stream, useEmbeddedColorManagement);
    }

    public static Image FromStream(Stream stream, bool useEmbeddedColorManagement) =>
        FromStream(stream, useEmbeddedColorManagement, true);

    public static Image FromStream(Stream stream, bool useEmbeddedColorManagement, bool validateImageData)
    {
        byte[] bytes = Bitmap.ReadRemaining(stream);
        return MetafileRecords.Recognizes(bytes) ? new Metafile(bytes)
            : new Bitmap(bytes, useEmbeddedColorManagement, validateImageData);
    }

    public static int GetPixelFormatSize(PixelFormat pixfmt) => ((int)pixfmt >> 8) & 0xFF;

    public static bool IsAlphaPixelFormat(PixelFormat pixfmt) => (pixfmt & PixelFormat.Alpha) != 0;

    public static bool IsExtendedPixelFormat(PixelFormat pixfmt) => (pixfmt & PixelFormat.Extended) != 0;

    public static bool IsCanonicalPixelFormat(PixelFormat pixfmt) => (pixfmt & PixelFormat.Canonical) != 0;

    public Image GetThumbnailImage(int thumbWidth, int thumbHeight, GetThumbnailImageAbort? callback, IntPtr callbackData)
    {
        if (thumbWidth == 0 && thumbHeight == 0) { thumbWidth = 120; thumbHeight = 120; }
        else if (thumbWidth == 0) thumbWidth = Math.Max(1, Width * thumbHeight / Math.Max(1, Height));
        else if (thumbHeight == 0) thumbHeight = Math.Max(1, Height * thumbWidth / Math.Max(1, Width));
        return new Bitmap(this, thumbWidth, thumbHeight);
    }

    /// <summary>Rotates by a multiple of 90° and/or flips, in place (the size swaps for 90° and 270°).</summary>
    public void RotateFlip(RotateFlipType rotateFlipType)
    {
        var src = SkBitmap ?? throw new ObjectDisposedException(nameof(Image));
        int value = (int)rotateFlipType;
        if ((uint)value > 7) throw new ArgumentException("Invalid rotation or reflection.");
        if (value == 0) return;
        int turns = value & 3;
        bool flipX = (value & 4) != 0;
        int w = src.Width, h = src.Height;
        int nw = turns % 2 == 0 ? w : h, nh = turns % 2 == 0 ? h : w;
        var dst = new SKBitmap(new SKImageInfo(nw, nh, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(dst))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Translate(nw / 2f, nh / 2f);
            if (flipX) canvas.Scale(-1, 1);
            canvas.RotateDegrees(90 * turns);
            canvas.Translate(-w / 2f, -h / 2f);
            canvas.DrawBitmap(src, 0, 0);
        }
        RotateIndices(w, h, turns, flipX);
        if (turns % 2 != 0)
            (HorizontalResolution, VerticalResolution) = (VerticalResolution, HorizontalResolution);
        if (Frames != null)
        {
            ImageAnimator.Forget(this);
            Frames = null;
            ActiveFrame = 0;
        }
        RawFormat = ImageFormat.MemoryBmp;
        SkBitmap = dst;
        src.Dispose();
    }
}
