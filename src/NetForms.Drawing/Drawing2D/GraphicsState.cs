using System.Drawing.Text;

namespace System.Drawing.Drawing2D;

/// <summary>What <see cref="Graphics.Save"/> captured, for <see cref="Graphics.Restore"/>.</summary>
public sealed class GraphicsState : MarshalByRefObject
{
    internal GraphicsState(Graphics g, int saveCount, int generation, GraphicsState? previous,
        SkiaSharp.SKMatrix matrix, RectangleF? bounds, Region? clip, int clipBaseSave, SkiaSharp.SKMatrix baseMatrix)
    {
        SaveCount = saveCount;
        Generation = generation;
        Previous = previous;
        Matrix = matrix;
        ClipBaseSave = clipBaseSave;
        BaseMatrix = baseMatrix;
        ClipBounds = bounds;
        Clip = clip?.Clone();
        Smoothing = g.SmoothingMode;
        TextHint = g.TextRenderingHint;
        Interpolation = g.InterpolationMode;
        PixelOffset = g.PixelOffsetMode;
        CompositingMode = g.CompositingMode;
        CompositingQuality = g.CompositingQuality;
        TextContrast = g.TextContrast;
        RenderingOrigin = g.RenderingOrigin;
        PageScale = g.PageScale;
        PageUnit = g.PageUnit;
    }

    internal GraphicsState? Previous { get; set; }
    internal SkiaSharp.SKMatrix Matrix { get; }
    internal SkiaSharp.SKMatrix BaseMatrix { get; }
    internal int ClipBaseSave { get; }
    internal bool IsContainer { get; set; }
    internal RectangleF? ClipBounds { get; }
    internal Region? Clip { get; set; }
    internal int Generation { get; }
    internal int SaveCount { get; }
    internal SmoothingMode Smoothing { get; }
    internal TextRenderingHint TextHint { get; }
    internal InterpolationMode Interpolation { get; }
    internal PixelOffsetMode PixelOffset { get; }
    internal CompositingMode CompositingMode { get; }
    internal CompositingQuality CompositingQuality { get; }
    internal int TextContrast { get; }
    internal Point RenderingOrigin { get; }
    internal float PageScale { get; }
    internal GraphicsUnit PageUnit { get; }
}
