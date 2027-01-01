using System;
using System.IO;
using SkiaSharp;

namespace System.Drawing;

[System.ComponentModel.TypeConverter(typeof(ImageConverter))]
public abstract partial class Image : MarshalByRefObject, ICloneable, IDisposable
{
    private SKBitmap? _raster;
    internal SKBitmap? SkBitmap
    {
        get => _raster ??= (this as Imaging.Metafile)?.Rasterize();
        set => _raster = value;
    }

    /// <summary>
    /// The page as vector drawing, when the image is a print-preview page (the Metafile of WinForms'
    /// PreviewPrintController): PrintPreviewControl replays it at any zoom; everything else sees the bitmap.
    /// </summary>
    internal SKPicture? Picture { get; set; }

    public int Width => this is Imaging.Metafile mf ? mf.Bounds.Width : SkBitmap?.Width ?? 0;
    public int Height => this is Imaging.Metafile mf ? mf.Bounds.Height : SkBitmap?.Height ?? 0;
    public Size Size => new Size(Width, Height);
    public float HorizontalResolution { get; internal set; } = 96f;
    public float VerticalResolution { get; internal set; } = 96f;
    public object? Tag { get; set; }

    public static Image FromFile(string filename) => FromFile(filename, false);
    public static Image FromStream(Stream stream) => FromStream(stream, false);

    public virtual object Clone() => new Bitmap(this);

    public void Save(string filename)
    {
        var ext = Path.GetExtension(filename).ToLowerInvariant();
        var fmt = ext switch
        {
            ".jpg" or ".jpeg" => Imaging.ImageFormat.Jpeg,
            ".bmp" => Imaging.ImageFormat.Bmp,
            ".gif" => Imaging.ImageFormat.Gif,
            ".tif" or ".tiff" => Imaging.ImageFormat.Tiff,
            ".webp" => Imaging.ImageFormat.Webp,
            ".emf" when this is Imaging.Metafile => Imaging.ImageFormat.Emf,
            ".wmf" when this is Imaging.Metafile => Imaging.ImageFormat.Wmf,
            _ => Imaging.ImageFormat.Png,
        };
        Save(filename, fmt);
    }

    public void Save(string filename, Imaging.ImageFormat format)
    {
        using var fs = File.Create(WindowsPath.ForWriting(filename));
        Save(fs, format);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (Frames != null) ImageAnimator.Forget(this);
            _writer?.Dispose();
            _writer = null;
        }
        Frames = null;
        OriginalAnimation = null;
        _properties = null;
        _raster?.Dispose();
        SkBitmap = null;
        Picture?.Dispose();
        Picture = null;
    }

    ~Image() => Dispose(false);
}
