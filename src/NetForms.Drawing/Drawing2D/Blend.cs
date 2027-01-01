using System;
using System.ComponentModel;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

public enum QualityMode { Invalid = -1, Default, Low, High }
public enum PenAlignment { Center, Inset, Outset, Left, Right }
public enum PenType { SolidColor, HatchFill, TextureFill, PathGradient, LinearGradient }
public enum DashCap { Flat, Round = 2, Triangle }
public enum WarpMode { Perspective, Bilinear }

public sealed class Blend
{
    public Blend() : this(1) { }
    public Blend(int count)
    {
        Factors = new float[count];
        Positions = new float[count];
    }
    public float[] Factors { get; set; }
    public float[] Positions { get; set; }
    internal Blend Copy() => new(0) { Factors = (float[])Factors.Clone(), Positions = (float[])Positions.Clone() };
}

public sealed class ColorBlend
{
    public ColorBlend() : this(1) { }
    public ColorBlend(int count)
    {
        Colors = new Color[count];
        Positions = new float[count];
    }
    public Color[] Colors { get; set; }
    public float[] Positions { get; set; }
    internal ColorBlend Copy() => new(0) { Colors = (Color[])Colors.Clone(), Positions = (float[])Positions.Clone() };
}

internal sealed class GradientStops
{
    private Blend _blend = new() { Factors = [1] };
    private ColorBlend? _colors;

    internal Blend? Blend
    {
        get => _colors == null ? _blend.Copy() : null;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            CheckStops(value.Factors.Length, value.Positions, 1);
            _blend = value.Copy();
            _colors = null;
        }
    }

    internal ColorBlend Colors
    {
        get => _colors?.Copy() ?? new ColorBlend();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            CheckStops(value.Colors.Length, value.Positions, 2);
            _colors = value.Copy();
            for (int i = 0; i < _colors.Colors.Length; i++)
                _colors.Colors[i] = Color.FromArgb(_colors.Colors[i].ToArgb());
        }
    }

    private static void CheckStops(int count, float[] positions, int minimum)
    {
        if (count < minimum || positions.Length != count ||
            count > 1 && (positions[0] != 0 || positions[^1] != 1))
            throw new ArgumentException("The gradient positions must span the interval from 0 to 1.");
        for (int i = 1; i < count; i++)
            if (!float.IsFinite(positions[i]) || positions[i] < positions[i - 1])
                throw new ArgumentException("Gradient positions must be in increasing order.");
    }

    internal static WrapMode CheckWrap(WrapMode mode, bool allowClamp = true)
    {
        if ((uint)mode > (uint)WrapMode.Clamp)
            throw new InvalidEnumArgumentException(nameof(mode), (int)mode, typeof(WrapMode));
        if (!allowClamp && mode == WrapMode.Clamp) throw new ArgumentException("Cannot clamp a linear gradient.");
        return mode;
    }

    internal static Matrix CopyTransform(Matrix value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!value.IsInvertible) throw new ArgumentException("The brush transform must be invertible.");
        return value.Clone();
    }

    internal GradientStops Copy() => new() { _blend = _blend.Copy(), _colors = _colors?.Copy() };

    // The sigma shape is the cumulative normal distribution from -2 to +2 standard deviations.
    // Normalize each half independently and share the peak when 0 < focus < 1.
    private static readonly float[] s_normal = NormalCurve();

    private static float[] NormalCurve()
    {
        static double Density(double t) => Math.Exp(-.5 * t * t);
        double total = 0;
        var samples = new float[256];
        for (int i = 1; i <= 255; i++)
        {
            double a = (i - 1) * (4d / 255) - 2, b = i * (4d / 255) - 2;
            total += Density(a) + 4 * Density((a + b) / 2) + Density(b);
            samples[i] = (float)total;
        }
        for (int i = 1; i <= 255; i++) samples[i] /= (float)total;
        return samples;
    }

    internal void Shape(float focus, float scale, bool bell)
    {
        if (!(focus >= 0 && focus <= 1 && scale >= 0 && scale <= 1))
            throw new ArgumentException("Focus and scale must be between 0 and 1.");
        int steps = bell ? 255 : 1;
        var blend = new Blend((focus is 0 or 1 ? 1 : 2) * steps + 1);
        int start = focus > 0 ? steps : 0;
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            float factor = scale * (bell ? s_normal[i] : t);
            if (focus > 0)
            {
                blend.Positions[i] = focus * t;
                blend.Factors[i] = factor;
            }
            if (focus < 1)
            {
                blend.Positions[start + steps - i] = 1 - (1 - focus) * t;
                blend.Factors[start + steps - i] = factor;
            }
        }
        blend.Positions[start] = focus;
        _blend = blend;
        _colors = null;
    }

    private static float Relative(float[] positions, float t, out int index)
    {
        int upper = Array.BinarySearch(positions, t);
        if (upper < 0) upper = ~upper;
        index = Math.Clamp(upper, 1, positions.Length - 1) - 1;
        float interval = positions[index + 1] - positions[index];
        return interval <= 0 ? 1 : Math.Clamp((t - positions[index]) / interval, 0, 1);
    }

    internal static SKColor Mix(SKColor start, SKColor end, float factor, bool gamma = false)
    {
        static byte Byte(float f) => (byte)Math.Clamp((int)(f + .5f), 0, 255);
        byte Channel(byte a, byte b)
        {
            if (!gamma) return Byte(a + (b - a) * factor);
            float x = MathF.Pow(a / 255f, 2.2f), y = MathF.Pow(b / 255f, 2.2f);
            return Byte(255 * MathF.Pow(x + (y - x) * factor, 1 / 2.2f));
        }

        return new SKColor(Channel(start.Red, end.Red), Channel(start.Green, end.Green), Channel(start.Blue, end.Blue),
            Byte(start.Alpha + (end.Alpha - start.Alpha) * factor));
    }

    internal static SKColor Premultiply(SKColor c) => c.Alpha == 255 ? c : new(
        (byte)((c.Red * c.Alpha + 127) / 255), (byte)((c.Green * c.Alpha + 127) / 255),
        (byte)((c.Blue * c.Alpha + 127) / 255), c.Alpha);

    internal SKColor Sample(float t, SKColor start, SKColor end, bool gamma = false, bool premultiplied = false)
    {
        if (_colors != null)
        {
            float f = Relative(_colors.Positions, t, out int i);
            var a = SkiaConvert.ToSK(_colors.Colors[i]);
            var b = SkiaConvert.ToSK(_colors.Colors[i + 1]);
            return premultiplied ? Mix(Premultiply(a), Premultiply(b), f) : Mix(a, b, f, gamma);
        }
        if (_blend.Factors.Length > 1)
        {
            float f = Relative(_blend.Positions, t, out int i);
            t = _blend.Factors[i] + (_blend.Factors[i + 1] - _blend.Factors[i]) * f;
        }
        return Mix(start, end, t, gamma);
    }

    internal (SKColor[] Colors, float[]? Positions) LinearStops(Color color1, Color color2, bool gamma)
    {
        if (_colors != null && !gamma) return AlphaStops(Array.ConvertAll(_colors.Colors, SkiaConvert.ToSK), _colors.Positions);
        var a = SkiaConvert.ToSK(color1);
        var b = SkiaConvert.ToSK(color2);
        if (gamma)
        {
            // GDI+ interpolates between sixteen gamma-corrected intervals.
            var samples = new SKColor[17];
            for (int i = 0; i < samples.Length; i++) samples[i] = Sample(i / 16f, a, b, true);
            return (samples, null);
        }
        if (_blend.Factors.Length <= 1) return AlphaStops([a, b], null);
        return AlphaStops(Array.ConvertAll(_blend.Factors, f => MixWithAlpha(a, b, f)), _blend.Positions);
    }

    // GDI+ interpolates premultiplied colours. SkiaSharp's gradient API interpolates
    // straight RGBA. Subdivide only spans with different alpha, preserving hard stops.
    private static (SKColor[], float[]?) AlphaStops(SKColor[] colors, float[]? positions)
    {
        static int Steps(SKColor a, SKColor b) => 1 + Math.Abs(a.Alpha - b.Alpha) / 8;
        int count = 1;
        for (int i = 1; i < colors.Length; i++) count = checked(count + Steps(colors[i - 1], colors[i]));
        if (count == colors.Length) return (colors, positions);
        var result = new SKColor[count];
        var stops = new float[count];
        int n = 0;
        for (int i = 1; i < colors.Length; i++)
        {
            SKColor a = colors[i - 1], b = colors[i];
            int steps = Steps(a, b);
            float left = positions?[i - 1] ?? 0, right = positions?[i] ?? 1;
            for (int j = 0; j < steps; j++)
            {
                float t = (float)j / steps;
                result[n] = MixWithAlpha(a, b, t);
                stops[n++] = left + t * (right - left);
            }
        }
        result[n] = colors[^1];
        stops[n] = 1;
        return (result, stops);
    }

    private static SKColor MixWithAlpha(SKColor a, SKColor b, float t)
    {
        if (a.Alpha == b.Alpha) return Mix(a, b, t);
        float alpha = a.Alpha + (b.Alpha - a.Alpha) * t;
        return Mix(a, b, alpha > 0 ? t * b.Alpha / alpha : 1).WithAlpha((byte)Math.Clamp((int)(alpha + .5f), 0, 255));
    }
}
