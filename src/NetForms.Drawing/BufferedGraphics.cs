using System;
using System.Drawing.Imaging;
using SkiaSharp;

namespace System.Drawing;

/// <summary>A reusable off-screen surface for double-buffered painting.</summary>
public sealed class BufferedGraphicsContext : IDisposable
{
    private readonly object _gate = new();
    private Size _limit = new(225, 96);
    private Bitmap? _spare;
    private bool _inUse;
    private int _generation;

    public Size MaximumBuffer
    {
        get { lock (_gate) return _limit; }
        set
        {
            if (value.Width <= 0 || value.Height <= 0)
                throw new ArgumentException("Both dimensions must be positive.", nameof(value));
            lock (_gate)
            {
                if (Area(value) < Area(_limit)) Invalidate();
                _limit = value;
            }
        }
    }

    private static long Area(Size size) => (long)size.Width * size.Height;

    public BufferedGraphics Allocate(Graphics targetGraphics, Rectangle targetRectangle)
    {
        if (targetGraphics == null) throw new ArgumentNullException("hdc");
        return AllocateCore(targetGraphics, IntPtr.Zero, targetRectangle);
    }

    public BufferedGraphics Allocate(IntPtr targetDC, Rectangle targetRectangle)
    {
        if (targetDC == IntPtr.Zero) throw new ArgumentNullException("hdc");
        GdiSurface.ValidateDC(targetDC);
        return AllocateCore(null, targetDC, targetRectangle);
    }

    private BufferedGraphics AllocateCore(Graphics? graphics, IntPtr dc, Rectangle bounds)
    {
        var size = new Size(Math.Max(1, bounds.Width), Math.Max(1, bounds.Height));
        int generation;
        Bitmap? surface = null;
        bool pooled;
        lock (_gate)
        {
            generation = _generation;
            pooled = !_inUse && Area(size) <= Area(_limit);
            if (pooled)
            {
                _inUse = true;
                surface = _spare;
                _spare = null;
            }
        }
        try
        {
            if (surface?.Size != size)
            {
                surface?.Dispose();
                surface = null;
                surface = new Bitmap(size.Width, size.Height);
                surface.Skia.Erase(SKColors.Black);
            }
            return new BufferedGraphics(pooled ? this : null, generation, surface, graphics, dc, bounds);
        }
        catch
        {
            surface?.Dispose();
            if (pooled) lock (_gate) _inUse = false;
            throw;
        }
    }

    internal void Return(Bitmap surface, int generation)
    {
        lock (_gate)
        {
            _inUse = false;
            if (generation == _generation) _spare = surface;
            else surface.Dispose();
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _generation++;
            _spare?.Dispose();
            _spare = null;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_inUse) throw new InvalidOperationException("The buffer is still in use.");
            Invalidate();
        }
        GC.SuppressFinalize(this);
    }

    ~BufferedGraphicsContext() => _spare?.Dispose();
}

public static class BufferedGraphicsManager
{
    public static BufferedGraphicsContext Current { get; } = new();
}

public sealed class BufferedGraphics : IDisposable
{
    private readonly BufferedGraphicsContext? _context;
    private readonly int _generation;
    private readonly Bitmap _surface;
    private readonly Graphics? _target;
    private readonly IntPtr _dc;
    private readonly Rectangle _bounds;

    internal BufferedGraphics(BufferedGraphicsContext? context, int generation, Bitmap surface, Graphics? target, IntPtr dc, Rectangle bounds)
    {
        _context = context;
        _generation = generation;
        _surface = surface;
        _target = target;
        _dc = dc;
        _bounds = bounds;
        Graphics = Graphics.FromImage(surface);
        Graphics.TranslateTransform(-bounds.X, -bounds.Y);
    }

    public Graphics Graphics { get; private set; }

    public void Render()
    {
        if (_target != null) Render(_target);
        else Render(_dc);
    }

    public void Render(Graphics? target)
    {
        if (target == null) return;
        Graphics.Flush();
        target.CopyBuffer(_surface, _bounds);
    }

    public void Render(IntPtr targetDC)
    {
        using var target = Graphics.FromHdc(targetDC);
        Render(target);
    }

    public void Dispose()
    {
        if (Graphics == null) return;
        Graphics.Dispose();
        Graphics = null!;
        if (_context != null) _context.Return(_surface, _generation);
        else _surface.Dispose();
    }
}

public sealed partial class Graphics
{
    // BitBlt works in device coordinates. For a borrowed canvas the host's base
    // transform and clip delimit the target, even when a nested control paints.
    internal void CopyBuffer(Bitmap surface, Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        if (_raster != null)
        {
            Canvas.Flush();
            using var direct = new SKCanvas(_raster);
            direct.DrawBitmap(surface.Skia, bounds.Left, bounds.Top);
            return;
        }
        var canvas = Canvas;
        int saved = canvas.Save();
        try
        {
            canvas.SetMatrix(_deviceBase);
            canvas.DrawBitmap(surface.Skia, bounds.Left, bounds.Top);
        }
        finally { canvas.RestoreToCount(saved); }
    }

    public void DrawCachedBitmap(CachedBitmap cachedBitmap, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(cachedBitmap);
        var bitmap = cachedBitmap.Snapshot;
        var m = DeviceMatrix;
        if (m.ScaleX != 1 || m.ScaleY != 1 || m.SkewX != 0 || m.SkewY != 0)
            throw new InvalidOperationException("A cached bitmap supports only translation.");
        Canvas.DrawBitmap(bitmap, x, y);
    }
}
