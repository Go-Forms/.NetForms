using System;

namespace System.Drawing.Imaging.Effects;

public abstract class Effect : IDisposable
{
    private bool _disposed;

    private protected Effect() { }

    internal void EnsureAvailable() => ObjectDisposedException.ThrowIf(_disposed, this);

    private protected static int Range(int n, int minimum = -100, int maximum = 100) =>
        n < minimum || n > maximum ? throw new ArgumentException("Effect value outside its range.") : n;

    private protected static int Byte(double value) => (int)Math.Clamp(Math.Floor(value + .5), 0, 255);

    // Per-pixel effects and neighbourhood filters share the same clipping and
    // writeback, including the target format and palette.
    internal virtual Color Transform(Color color) => color;
    internal virtual Bitmap? Filter(Bitmap source, Rectangle area) => null;
    internal virtual Color Combine(Color source, Color filtered) => filtered;
    internal virtual bool TryNative(Bitmap bitmap, Rectangle area) => false;

    public void Dispose()
    {
        if (!_disposed) Dispose(true);
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing) => _disposed = true;

    ~Effect() => Dispose(false);
}

public class ColorLookupTableEffect : Effect
{
    public ColorLookupTableEffect(byte[]? redLookupTable, byte[]? greenLookupTable, byte[]? blueLookupTable, byte[]? alphaLookupTable)
        : this(redLookupTable.AsSpan(), greenLookupTable.AsSpan(), blueLookupTable.AsSpan(), alphaLookupTable.AsSpan()) { }

    public ColorLookupTableEffect(ReadOnlySpan<byte> redLookupTable, ReadOnlySpan<byte> greenLookupTable,
        ReadOnlySpan<byte> blueLookupTable, ReadOnlySpan<byte> alphaLookupTable)
    {
        RedLookupTable = Table(redLookupTable, nameof(redLookupTable));
        GreenLookupTable = Table(greenLookupTable, nameof(greenLookupTable));
        BlueLookupTable = Table(blueLookupTable, nameof(blueLookupTable));
        AlphaLookupTable = Table(alphaLookupTable, nameof(alphaLookupTable));
    }

    private static byte[] Table(ReadOnlySpan<byte> data, string name)
    {
        if (data.Length > 256) throw new ArgumentOutOfRangeException(name);
        var table = new byte[256];
        data.CopyTo(table);
        return table;
    }

    public ReadOnlyMemory<byte> RedLookupTable { get; }
    public ReadOnlyMemory<byte> GreenLookupTable { get; }
    public ReadOnlyMemory<byte> BlueLookupTable { get; }
    public ReadOnlyMemory<byte> AlphaLookupTable { get; }

    internal override Color Transform(Color color) => Color.FromArgb(AlphaLookupTable.Span[color.A],
        RedLookupTable.Span[color.R], GreenLookupTable.Span[color.G], BlueLookupTable.Span[color.B]);
}

public class ColorMatrixEffect : Effect
{
    private readonly float[] _values;

    public ColorMatrixEffect(ColorMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        Matrix = matrix;
        _values = matrix.ToSkia();
    }

    public ColorMatrix Matrix { get; }

    internal override Color Transform(Color color) => Color.FromArgb(
        Channel(color, 15), Channel(color, 0), Channel(color, 5), Channel(color, 10));

    private int Channel(Color c, int i) => Byte(c.R * _values[i] + c.G * _values[i + 1] + c.B * _values[i + 2] +
        c.A * _values[i + 3] + 255 * _values[i + 4]);
}

public sealed class GrayScaleEffect : ColorMatrixEffect
{
    public GrayScaleEffect() : base(new ColorMatrix(
        .299f, .299f, .299f, 0, 0,
        .587f, .587f, .587f, 0, 0,
        .114f, .114f, .114f, 0, 0,
        0, 0, 0, 1, 0,
        0, 0, 0, 0, 1)) { }
}

public sealed class InvertEffect : ColorMatrixEffect
{
    public InvertEffect() : base(new ColorMatrix(
        -1, 0, 0, 0, 0,
        0, -1, 0, 0, 0,
        0, 0, -1, 0, 0,
        0, 0, 0, 1, 0,
        1, 1, 1, 1, 1)) { }
}

public sealed class SepiaEffect : ColorMatrixEffect
{
    public SepiaEffect() : base(new ColorMatrix(
        .393f, .349f, .272f, 0, 0,
        .769f, .686f, .534f, 0, 0,
        .189f, .168f, .131f, 0, 0,
        0, 0, 0, 1, 0,
        0, 0, 0, 0, 1)) { }
}

public sealed class VividEffect : ColorMatrixEffect
{
    public VividEffect() : base(new ColorMatrix(
        1.2f, -.1f, -.1f, 0, 0,
        -.1f, 1.2f, -.1f, 0, 0,
        -.1f, -.1f, 1.2f, 0, 0,
        0, 0, 0, 1, 0,
        0, 0, 0, 0, 1)) { }
}
