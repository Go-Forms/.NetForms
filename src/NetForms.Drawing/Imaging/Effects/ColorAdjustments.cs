using System;

namespace System.Drawing.Imaging.Effects;

public class BrightnessContrastEffect : Effect
{
    private readonly byte[] _values = new byte[256];

    public BrightnessContrastEffect(int brightnessLevel, int contrastLevel)
    {
        BrightnessLevel = Range(brightnessLevel, -255, 255);
        ContrastLevel = Range(contrastLevel);
        double slope = contrastLevel < 0 ? 1 + contrastLevel / 100.0 : 100.0 / Math.Max(1, 100 - contrastLevel);
        double shift = brightnessLevel * (1 + slope) / 2;
        for (int i = 0; i < _values.Length; i++)
            _values[i] = (byte)(contrastLevel == 100 ? (2 * i + brightnessLevel <= 255 ? 0 : 255)
                : Byte((i - 127.5) * slope + 127.5 + shift - (brightnessLevel == 0 ? 0 : 1e-10)));
    }

    public int BrightnessLevel { get; }
    public int ContrastLevel { get; }
    internal override Color Transform(Color c) => Color.FromArgb(c.A, _values[c.R], _values[c.G], _values[c.B]);
    internal override bool TryNative(Bitmap bitmap, Rectangle area) =>
        WindowsEffect.Apply(bitmap, area, WindowsEffect.BrightnessContrast, BrightnessLevel, ContrastLevel);
}

public class ColorBalanceEffect : Effect
{
    public ColorBalanceEffect(int cyanRed, int magentaGreen, int yellowBlue)
    {
        CyanRed = Range(cyanRed);
        MagentaGreen = Range(magentaGreen);
        YellowBlue = Range(yellowBlue);
    }

    public int CyanRed { get; }
    public int MagentaGreen { get; }
    public int YellowBlue { get; }
    internal override Color Transform(Color c) => Color.FromArgb(c.A,
        Byte(c.R * (100 + CyanRed) / 100.0), Byte(c.G * (100 + MagentaGreen) / 100.0), Byte(c.B * (100 + YellowBlue) / 100.0));
}

public class LevelsEffect : Effect
{
    private readonly byte[] _values = new byte[256];

    public LevelsEffect(int highlight, int midtone, int shadow)
    {
        Highlight = Range(highlight, 0, 100);
        Midtone = Range(midtone);
        Shadow = Range(shadow, 0, 100);
        double low = shadow * 255 / 100.0, high = highlight * 255 / 100.0;
        double exponent = Exponent(midtone);
        for (int i = 0; i < _values.Length; i++)
        {
            double value = low == high ? (i <= low ? 0 : 1) : Math.Clamp((i - low) / (high - low), 0, 1);
            _values[i] = (byte)Byte(255 * Math.Pow(value, exponent) - 1e-10);
        }
    }

    public int Highlight { get; }
    public int Midtone { get; }
    public int Shadow { get; }
    internal static double Exponent(int midtone)
    {
        // Each successive half of the remaining control range spans one
        // gamma unit. Interpolate within the interval containing the setting.
        double left = 100 - Math.Abs(midtone);
        if (left == 0) return midtone < 0 ? 10 : .1;
        double width = 50;
        int gamma = 1;
        while (left < width) { width /= 2; gamma++; }
        double value = gamma + 2 - left / width;
        return midtone > 0 ? 1 / value : value;
    }

    internal override Color Transform(Color c) => Color.FromArgb(c.A, _values[c.R], _values[c.G], _values[c.B]);
    internal override bool TryNative(Bitmap bitmap, Rectangle area) =>
        WindowsEffect.Apply(bitmap, area, WindowsEffect.Levels, Highlight, Midtone, Shadow);
}

public class TintEffect : Effect
{
    private readonly int _red, _green, _blue, _strength;
    public TintEffect(Color color, int amount) : this((int)color.GetHue(), amount) { }
    public TintEffect(int hue, int amount)
    {
        if (hue is < 0 or > 360) throw new ArgumentOutOfRangeException(nameof(hue));
        Hue = hue % 360;
        Amount = Range(amount);
        _strength = Math.Sign(amount) * ((Math.Abs(amount) * 255 + 49) / 100);
        (_red, _green, _blue) = Chroma(Hue);
    }

    public int Hue { get; }
    public int Amount { get; }

    private static (int Red, int Green, int Blue) Chroma(int hue)
    {
        // GDI+ represents hue as a signed angle. The negative half of the
        // circle crosses a different byte boundary when quantized. In
        // particular 240 degrees is not an exact primary in this color wheel.
        const int peak = 254;
        static int Ramp(int step) => peak * step / 43;
        if (hue <= 180)
        {
            int k = (hue * 255 + 180) / 360;
            return k switch
            {
                <= 43 => (peak, Ramp(k), 0),
                <= 85 => (Ramp(85 - k), peak, 0),
                _ => (0, peak, Ramp(k - 85))
            };
        }
        else
        {
            int k = ((360 - hue) * 255 - 181) / 360;
            return k switch
            {
                < 42 => (peak, 0, Ramp(k)),
                < 85 => (Ramp(85 - k), 0, peak),
                _ => (0, Ramp(k - 85), peak)
            };
        }
    }

    internal override Color Transform(Color c)
    {
        // Blend in fixed point, then restore luminance using the integer
        // parts of the blended channels. A signed shift also rounds negative
        // strengths down at the same stage as the native filter.
        int scale = Math.Max(c.R, Math.Max(c.G, c.B)) * _strength >> 8;
        int original = 255 - _strength;
        int r = original * c.R + scale * _red;
        int g = original * c.G + scale * _green;
        int b = original * c.B + scale * _blue;
        int correction = (c.R - (r >> 8)) * 54 + (c.G - (g >> 8)) * 183 + (c.B - (b >> 8)) * 19;
        int Channel(int value) => Math.Clamp((value + correction) >> 8, 0, 255);
        return Color.FromArgb(c.A, Channel(r), Channel(g), Channel(b));
    }

    internal override bool TryNative(Bitmap bitmap, Rectangle area) =>
        WindowsEffect.Apply(bitmap, area, WindowsEffect.Tint, Hue > 180 ? Hue - 360 : Hue, Amount);
}
