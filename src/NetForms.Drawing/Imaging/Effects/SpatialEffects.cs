using System;
using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

public class BlurEffect : Effect
{
    public BlurEffect(float radius, bool expandEdge)
    {
        if (!(radius is >= 0 and <= 256)) throw new ArgumentException("Invalid blur radius.");
        Radius = radius;
        ExpandEdge = expandEdge;
    }

    public float Radius { get; }
    public bool ExpandEdge { get; }

    internal override bool TryNative(Bitmap bitmap, Rectangle area) =>
        WindowsEffect.Apply(bitmap, area, WindowsEffect.Blur, BitConverter.SingleToInt32Bits(Radius), ExpandEdge ? 1 : 0);

    internal static Bitmap? Blur(Bitmap source, Rectangle area, float radius, bool expandEdge)
    {
        if (radius == 0) return null;
        using var subset = new SKBitmap();
        if (!source.Skia.ExtractSubset(subset, new SKRectI(area.Left, area.Top, area.Right, area.Bottom)))
            throw new ArgumentException("Invalid filter area.");
        var result = new Bitmap(area.Width, area.Height);
        try
        {
            using var canvas = new SKCanvas(result.Skia);
            float sigma = radius * .5f;
            using var filter = SKImageFilter.CreateBlur(sigma, sigma, expandEdge ? SKShaderTileMode.Decal : SKShaderTileMode.Clamp);
            using var paint = new SKPaint { ImageFilter = filter, BlendMode = SKBlendMode.Src };
            canvas.DrawBitmap(subset, 0, 0, paint);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    internal override Bitmap? Filter(Bitmap source, Rectangle area) => Blur(source, area, Radius, ExpandEdge);

    internal override Color Combine(Color source, Color filtered) => !ExpandEdge ? filtered :
        Color.FromArgb(filtered.A, (filtered.R * filtered.A + 127) / 255, (filtered.G * filtered.A + 127) / 255,
            (filtered.B * filtered.A + 127) / 255);
}

public class SharpenEffect : Effect
{
    public SharpenEffect(float radius, float amount)
    {
        if (!(radius is >= 0 and <= 256) || !(amount is >= 0 and <= 100))
            throw new ArgumentException("Invalid sharpen settings.");
        Radius = radius;
        Amount = amount;
    }

    public float Radius { get; }
    public float Amount { get; }

    internal override bool TryNative(Bitmap bitmap, Rectangle area) =>
        WindowsEffect.Apply(bitmap, area, WindowsEffect.Sharpen, BitConverter.SingleToInt32Bits(Radius), BitConverter.SingleToInt32Bits(Amount));

    internal override Bitmap? Filter(Bitmap source, Rectangle area) => Amount == 0 ? null : BlurEffect.Blur(source, area, Radius, false);

    internal override Color Combine(Color source, Color filtered)
    {
        int Sharpen(int value, int smooth) => Byte(value + (value - smooth) * Amount / 100);
        return Color.FromArgb(source.A, Sharpen(source.R, filtered.R), Sharpen(source.G, filtered.G), Sharpen(source.B, filtered.B));
    }
}
