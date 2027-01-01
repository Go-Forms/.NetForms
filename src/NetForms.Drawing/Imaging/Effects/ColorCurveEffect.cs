using System;

namespace System.Drawing.Imaging.Effects;

public enum CurveChannel
{
    All,
    Red,
    Green,
    Blue
}

public abstract class ColorCurveEffect : Effect
{
    private protected enum Curve { Exposure, Density, Contrast, Highlight, Shadow, Midtone, WhiteSaturation, BlackSaturation }
    private readonly Curve _curve;
    private readonly int _amount;
    private readonly byte[] _values = new byte[256];

    private protected ColorCurveEffect(CurveChannel channel, Curve curve, int amount)
    {
        if (channel is < CurveChannel.All or > CurveChannel.Blue) throw new ArgumentException("Unknown curve channel.");
        Channel = channel;
        _curve = curve;
        _amount = amount;
        BuildTable(curve, amount);
    }

    public CurveChannel Channel { get; }

    internal override bool TryNative(Bitmap bitmap, Rectangle area) =>
        WindowsEffect.Apply(bitmap, area, WindowsEffect.Curve, (int)_curve, (int)Channel, _amount);

    internal override Color Transform(Color c) => Color.FromArgb(c.A,
        Channel is CurveChannel.All or CurveChannel.Red ? _values[c.R] : c.R,
        Channel is CurveChannel.All or CurveChannel.Green ? _values[c.G] : c.G,
        Channel is CurveChannel.All or CurveChannel.Blue ? _values[c.B] : c.B);

    // Sample a monotonic curve at equally spaced knots, then evaluate its
    // natural cubic spline once to create the byte lookup table. This avoids
    // steps at low midtone values and keeps per-pixel cost constant.
    private void BuildTable(Curve curve, int amount)
    {
        if (curve == Curve.Density)
        {
            for (int i = 0; i < _values.Length; i++) _values[i] = (byte)Byte(i + amount);
            return;
        }

        // GDI+ uses different falloffs for the two ends of the range. These
        // normalized displacements are fitted to 8-bit grey ramps at 5% steps
        // on Windows. The same profile serves positive and negative amounts.
        ReadOnlySpan<double> profile = curve switch
        {
            Curve.Shadow => [0, .0867, .1647, .2272, .2670, .2817, .2809, .2507, .1862, .1128, .0538, 0],
            Curve.Highlight => [0, .0868, .1645, .2274, .2668, .2801, .2508, .1861, .1124, .0564, .0223, 0],
            _ => []
        };
        Span<double> derivatives = stackalloc double[profile.Length];
        if (!profile.IsEmpty) SecondDerivatives(profile, derivatives);
        const int steps = 22;
        Span<double> values = stackalloc double[steps + 1];
        Span<double> second = stackalloc double[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            double x = (double)i / steps;
            double y = curve switch
            {
                Curve.BlackSaturation => (255 * x - amount) / (255 - amount),
                Curve.WhiteSaturation => 255 * x / amount,
                Curve.Contrast or Curve.Shadow when x < .5 =>
                    Bend(2 * x, curve == Curve.Shadow ? -amount : amount, profile, derivatives) / 2,
                Curve.Contrast or Curve.Highlight when x > .5 =>
                    1 - Bend(2 - 2 * x, amount, profile, derivatives) / 2,
                Curve.Midtone => Math.Pow(x, LevelsEffect.Exponent(amount)),
                Curve.Exposure => x + amount / 255.0,
                _ => x
            };
            values[i] = Math.Clamp(y, 0, 1);
        }

        SecondDerivatives(values, second);
        for (int i = 0; i < _values.Length; i++)
        {
            double y = Interpolate(values, second, i / 255.0);
            _values[i] = (byte)Math.Max(i == 0 ? 0 : _values[i - 1], Byte(255 * y));
        }
    }

    private static void SecondDerivatives(ReadOnlySpan<double> values, Span<double> second)
    {
        // Tridiagonal system for a natural cubic spline in knot coordinates.
        int last = values.Length - 1;
        Span<double> upper = stackalloc double[values.Length];
        upper[0] = second[0] = second[last] = 0;
        for (int i = 1; i < last; i++)
        {
            double divisor = 4 - upper[i - 1];
            upper[i] = 1 / divisor;
            second[i] = (6 * (values[i + 1] - 2 * values[i] + values[i - 1]) - second[i - 1]) / divisor;
        }
        for (int i = last - 1; i > 0; i--) second[i] -= upper[i] * second[i + 1];
    }

    private static double Interpolate(ReadOnlySpan<double> values, ReadOnlySpan<double> second, double t)
    {
        double x = t * (values.Length - 1);
        int k = Math.Min((int)x, values.Length - 2);
        double b = x - k, a = 1 - b;
        return a * values[k] + b * values[k + 1]
            + ((a * a * a - a) * second[k] + (b * b * b - b) * second[k + 1]) / 6;
    }

    private static double Bend(double x, int amount, ReadOnlySpan<double> profile, ReadOnlySpan<double> second)
    {
        if (x == 0 || x == 1 || amount == 0) return x;

        // Displace a point on the diagonal to (t + d, t - d).
        // Recover t for the requested input coordinate by bisection.
        double low = 0, high = 1;
        for (int i = 0; i < 24; i++)
        {
            double t = (low + high) / 2;
            double scale = profile.IsEmpty ? .32 * Math.Sin(Math.PI * t) : Interpolate(profile, second, t);
            if (t + amount * scale / 100 < x) low = t;
            else high = t;
        }
        return low + high - x;
    }
}

public class ExposureCurveEffect : ColorCurveEffect
{
    public ExposureCurveEffect(CurveChannel channel, int exposure)
        : base(channel, Curve.Exposure, Range(exposure, -256, 256)) => Exposure = exposure;

    public int Exposure { get; }
}

public class DensityCurveEffect : ColorCurveEffect
{
    public DensityCurveEffect(CurveChannel channel, int density)
        : base(channel, Curve.Density, Range(density, -256, 256)) => Density = density;

    public int Density { get; }
}

public class ContrastCurveEffect : ColorCurveEffect
{
    public ContrastCurveEffect(CurveChannel channel, int contrast)
        : base(channel, Curve.Contrast, Range(contrast, -100, 100)) => Contrast = contrast;

    public int Contrast { get; }
}

public class HighlightCurveEffect : ColorCurveEffect
{
    public HighlightCurveEffect(CurveChannel channel, int highlight)
        : base(channel, Curve.Highlight, Range(highlight, -100, 100)) => Highlight = highlight;

    public int Highlight { get; }
}

public class ShadowCurveEffect : ColorCurveEffect
{
    public ShadowCurveEffect(CurveChannel channel, int shadow)
        : base(channel, Curve.Shadow, Range(shadow, -100, 100)) => Shadow = shadow;

    public int Shadow { get; }
}

public class MidtoneCurveEffect : ColorCurveEffect
{
    public MidtoneCurveEffect(CurveChannel channel, int midtone)
        : base(channel, Curve.Midtone, Range(midtone, -100, 100)) => Midtone = midtone;

    public int Midtone { get; }
}

public class WhiteSaturationCurveEffect : ColorCurveEffect
{
    public WhiteSaturationCurveEffect(CurveChannel channel, int whiteSaturation)
        : base(channel, Curve.WhiteSaturation, Range(whiteSaturation, 1, 255)) => WhiteSaturation = whiteSaturation;

    public int WhiteSaturation { get; }
}

public class BlackSaturationCurveEffect : ColorCurveEffect
{
    public BlackSaturationCurveEffect(CurveChannel channel, int blackSaturation)
        : base(channel, Curve.BlackSaturation, Range(blackSaturation, 0, 254)) => BlackSaturation = blackSaturation;

    public int BlackSaturation { get; }
}
