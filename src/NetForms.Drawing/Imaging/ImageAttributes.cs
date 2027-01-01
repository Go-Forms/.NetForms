using System;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Imaging;

public enum ColorMatrixFlag
{
    Default = 0,
    SkipGrays = 1,
    AltGrays = 2,
}

public enum ColorAdjustType
{
    Default = 0,
    Bitmap = 1,
    Brush = 2,
    Pen = 3,
    Text = 4,
    Count = 5,
    Any = 6,
}

/// <summary>A 5×5 matrix over (R, G, B, A, 1) in the 0..1 range, applied as a row vector times the matrix (GDI+).</summary>
public sealed class ColorMatrix
{
    private readonly float[,] _m = new float[5, 5];

    public ColorMatrix()
    {
        for (int i = 0; i < 5; i++) _m[i, i] = 1;
    }

    public ColorMatrix(float[][] newColorMatrix)
    {
        ArgumentNullException.ThrowIfNull(newColorMatrix);
        for (int i = 0; i < 5; i++)
            for (int j = 0; j < 5; j++)
                _m[i, j] = newColorMatrix[i][j];
    }

    public ColorMatrix(params ReadOnlySpan<float> newColorMatrix)
    {
        if (newColorMatrix.Length != 25) throw new ArgumentOutOfRangeException(nameof(newColorMatrix));
        for (int i = 0; i < newColorMatrix.Length; i++) _m[i / 5, i % 5] = newColorMatrix[i];
    }

    public float this[int row, int column]
    {
        get => _m[row, column];
        set => _m[row, column] = value;
    }

    public float Matrix00 { get => _m[0, 0]; set => _m[0, 0] = value; }
    public float Matrix01 { get => _m[0, 1]; set => _m[0, 1] = value; }
    public float Matrix02 { get => _m[0, 2]; set => _m[0, 2] = value; }
    public float Matrix03 { get => _m[0, 3]; set => _m[0, 3] = value; }
    public float Matrix04 { get => _m[0, 4]; set => _m[0, 4] = value; }
    public float Matrix10 { get => _m[1, 0]; set => _m[1, 0] = value; }
    public float Matrix11 { get => _m[1, 1]; set => _m[1, 1] = value; }
    public float Matrix12 { get => _m[1, 2]; set => _m[1, 2] = value; }
    public float Matrix13 { get => _m[1, 3]; set => _m[1, 3] = value; }
    public float Matrix14 { get => _m[1, 4]; set => _m[1, 4] = value; }
    public float Matrix20 { get => _m[2, 0]; set => _m[2, 0] = value; }
    public float Matrix21 { get => _m[2, 1]; set => _m[2, 1] = value; }
    public float Matrix22 { get => _m[2, 2]; set => _m[2, 2] = value; }
    public float Matrix23 { get => _m[2, 3]; set => _m[2, 3] = value; }
    public float Matrix24 { get => _m[2, 4]; set => _m[2, 4] = value; }
    public float Matrix30 { get => _m[3, 0]; set => _m[3, 0] = value; }
    public float Matrix31 { get => _m[3, 1]; set => _m[3, 1] = value; }
    public float Matrix32 { get => _m[3, 2]; set => _m[3, 2] = value; }
    public float Matrix33 { get => _m[3, 3]; set => _m[3, 3] = value; }
    public float Matrix34 { get => _m[3, 4]; set => _m[3, 4] = value; }
    public float Matrix40 { get => _m[4, 0]; set => _m[4, 0] = value; }
    public float Matrix41 { get => _m[4, 1]; set => _m[4, 1] = value; }
    public float Matrix42 { get => _m[4, 2]; set => _m[4, 2] = value; }
    public float Matrix43 { get => _m[4, 3]; set => _m[4, 3] = value; }
    public float Matrix44 { get => _m[4, 4]; set => _m[4, 4] = value; }

    /// <summary>
    /// Skia's 4×5 row-major form (each output channel a row: R' = m0·R + m1·G + m2·B + m3·A + m4),
    /// i.e. the transpose of GDI+'s, translation already in the 0..1 range both use.
    /// </summary>
    internal float[] ToSkia()
    {
        var r = new float[20];
        for (int channel = 0; channel < 4; channel++)
        {
            for (int input = 0; input < 4; input++) r[channel * 5 + input] = _m[input, channel];
            r[channel * 5 + 4] = _m[4, channel];
        }
        return r;
    }
}

public sealed class ColorMap
{
    public Color OldColor { get; set; }
    public Color NewColor { get; set; }
}

/// <summary>Image adjustments, scoped by kind. An explicitly configured kind stops inheriting Default.</summary>
public sealed class ImageAttributes : ICloneable, IDisposable
{
    private sealed class Adjustment
    {
        internal float[]? Matrix, GrayMatrix;
        internal ColorMatrixFlag MatrixMode;
        internal byte[]? Gamma;
        internal (Color Low, Color High)? ColorKey;
        internal Dictionary<int, Color>? Remap;
        internal float? Threshold;
        internal bool NoOp;
        internal ColorChannelFlag? Channel;
        internal string? Profile;

        // Tables are snapshots and are replaced as a whole on each setter.
        internal Adjustment Copy() => (Adjustment)MemberwiseClone();
        internal bool Active => !NoOp && (Matrix != null || Gamma != null || ColorKey != null ||
            Remap != null || Threshold != null || Channel != null);

        internal Color Adjust(Color c)
        {
            if (Remap != null && Remap.TryGetValue(c.ToArgb(), out var replacement)) c = replacement;
            if (ColorKey is { } key && c.R >= key.Low.R && c.R <= key.High.R && c.G >= key.Low.G &&
                c.G <= key.High.G && c.B >= key.Low.B && c.B <= key.High.B)
                return Color.FromArgb(0);

            var matrix = Matrix;
            if (MatrixMode != ColorMatrixFlag.Default && c.R == c.G && c.G == c.B)
            {
                matrix = MatrixMode == ColorMatrixFlag.AltGrays ? GrayMatrix : null;
                // The alternate gray transform is evaluated on opaque gray.
                if (matrix != null) c = Color.FromArgb(255, c);
            }
            if (matrix != null)
                c = Color.FromArgb(ChannelOf(matrix, 15, c), ChannelOf(matrix, 0, c),
                    ChannelOf(matrix, 5, c), ChannelOf(matrix, 10, c));
            if (Gamma != null) c = Color.FromArgb(c.A, Gamma[c.R], Gamma[c.G], Gamma[c.B]);
            if (Threshold is { } t)
                c = Color.FromArgb(c.A, c.R > t ? 255 : 0, c.G > t ? 255 : 0, c.B > t ? 255 : 0);
            return c;
        }

        private static int ChannelOf(float[] m, int i, Color c) =>
            Math.Clamp((int)MathF.Round(m[i] * c.R + m[i + 1] * c.G + m[i + 2] * c.B +
                m[i + 3] * c.A + m[i + 4] * 255), 0, 255);
    }

    private Adjustment?[] _kinds = new Adjustment[(int)ColorAdjustType.Count];
    private bool _disposed;
    internal WrapMode WrapMode { get; private set; } = WrapMode.Clamp;
    internal Color WrapColor { get; private set; }
    internal bool Clamp { get; private set; }

    private Adjustment Get(ColorAdjustType type, bool write = true)
    {
        if (_disposed || type is < ColorAdjustType.Default or >= ColorAdjustType.Count)
            throw new ArgumentException("Invalid adjustment type or disposed attributes.");
        int index = (int)type;
        if (!write && _kinds[index] == null) index = 0;
        return _kinds[index] ??= new Adjustment();
    }

    public void SetColorMatrix(ColorMatrix newColorMatrix) => SetColorMatrix(newColorMatrix, ColorMatrixFlag.Default);
    public void SetColorMatrix(ColorMatrix newColorMatrix, ColorMatrixFlag flags) =>
        SetColorMatrix(newColorMatrix, flags, ColorAdjustType.Default);
    public void SetColorMatrix(ColorMatrix newColorMatrix, ColorMatrixFlag mode, ColorAdjustType type) =>
        SetColorMatrices(newColorMatrix, null, mode, type);

    public void SetColorMatrices(ColorMatrix newColorMatrix, ColorMatrix? grayMatrix) =>
        SetColorMatrices(newColorMatrix, grayMatrix, ColorMatrixFlag.Default);
    public void SetColorMatrices(ColorMatrix newColorMatrix, ColorMatrix? grayMatrix, ColorMatrixFlag flags) =>
        SetColorMatrices(newColorMatrix, grayMatrix, flags, ColorAdjustType.Default);
    public void SetColorMatrices(ColorMatrix newColorMatrix, ColorMatrix? grayMatrix, ColorMatrixFlag mode, ColorAdjustType type)
    {
        ArgumentNullException.ThrowIfNull(newColorMatrix);
        if (mode is < ColorMatrixFlag.Default or > ColorMatrixFlag.AltGrays ||
            (mode == ColorMatrixFlag.AltGrays && grayMatrix == null))
            throw new ArgumentException("The selected mode requires a valid color matrix.");
        var state = Get(type);
        state.Matrix = newColorMatrix.ToSkia();
        state.GrayMatrix = grayMatrix?.ToSkia();
        state.MatrixMode = mode;
    }

    public void ClearColorMatrix() => ClearColorMatrix(ColorAdjustType.Default);
    public void ClearColorMatrix(ColorAdjustType type)
    {
        var state = Get(type);
        state.Matrix = state.GrayMatrix = null;
        state.MatrixMode = ColorMatrixFlag.Default;
    }

    public void SetGamma(float gamma) => SetGamma(gamma, ColorAdjustType.Default);
    public void SetGamma(float gamma, ColorAdjustType type)
    {
        if (!(gamma > 0)) throw new ArgumentException("Gamma must be positive.");
        var lut = new byte[256];
        for (int i = 0; i < lut.Length; i++) lut[i] = (byte)Math.Round(Math.Pow(i / 255.0, gamma) * 255);
        Get(type).Gamma = lut;
    }

    public void ClearGamma() => ClearGamma(ColorAdjustType.Default);
    public void ClearGamma(ColorAdjustType type) => Get(type).Gamma = null;

    public void SetColorKey(Color colorLow, Color colorHigh) => SetColorKey(colorLow, colorHigh, ColorAdjustType.Default);
    public void SetColorKey(Color colorLow, Color colorHigh, ColorAdjustType type) => Get(type).ColorKey = (colorLow, colorHigh);
    public void ClearColorKey() => ClearColorKey(ColorAdjustType.Default);
    public void ClearColorKey(ColorAdjustType type) => Get(type).ColorKey = null;

    public void SetRemapTable(params ColorMap[] map) => SetRemapTable(map, ColorAdjustType.Default);
    public void SetRemapTable(ColorMap[] map, ColorAdjustType type)
    {
        ArgumentNullException.ThrowIfNull(map);
        SetRemapTable(type, map.AsSpan());
    }

    public void SetRemapTable(params ReadOnlySpan<ColorMap> map) => SetRemapTable(ColorAdjustType.Default, map);
    public void SetRemapTable(params ReadOnlySpan<(Color OldColor, Color NewColor)> map) =>
        SetRemapTable(ColorAdjustType.Default, map);

    public void SetRemapTable(ColorAdjustType type, params ReadOnlySpan<ColorMap> map)
    {
        if (map.IsEmpty) throw new ArgumentException("A remap table cannot be empty.");
        var colors = new Dictionary<int, Color>(map.Length);
        foreach (var item in map) colors.TryAdd(item.OldColor.ToArgb(), item.NewColor);
        Get(type).Remap = colors;
    }

    public void SetRemapTable(ColorAdjustType type, params ReadOnlySpan<(Color OldColor, Color NewColor)> map)
    {
        if (map.IsEmpty) throw new ArgumentException("A remap table cannot be empty.");
        var colors = new Dictionary<int, Color>(map.Length);
        foreach (var (oldColor, newColor) in map) colors.TryAdd(oldColor.ToArgb(), newColor);
        Get(type).Remap = colors;
    }

    public void ClearRemapTable() => ClearRemapTable(ColorAdjustType.Default);
    public void ClearRemapTable(ColorAdjustType type) => Get(type).Remap = null;
    public void SetBrushRemapTable(params ColorMap[] map) => SetRemapTable(map, ColorAdjustType.Brush);
    public void SetBrushRemapTable(params ReadOnlySpan<ColorMap> map) => SetRemapTable(ColorAdjustType.Brush, map);
    public void SetBrushRemapTable(params ReadOnlySpan<(Color OldColor, Color NewColor)> map) =>
        SetRemapTable(ColorAdjustType.Brush, map);
    public void ClearBrushRemapTable() => ClearRemapTable(ColorAdjustType.Brush);

    public void SetThreshold(float threshold) => SetThreshold(threshold, ColorAdjustType.Default);
    public void SetThreshold(float threshold, ColorAdjustType type) => Get(type).Threshold = threshold * 255;
    public void ClearThreshold() => ClearThreshold(ColorAdjustType.Default);
    public void ClearThreshold(ColorAdjustType type) => Get(type).Threshold = null;
    public void SetNoOp() => SetNoOp(ColorAdjustType.Default);
    public void SetNoOp(ColorAdjustType type) => Get(type).NoOp = true;
    public void ClearNoOp() => ClearNoOp(ColorAdjustType.Default);
    public void ClearNoOp(ColorAdjustType type) => Get(type).NoOp = false;

    public void SetWrapMode(WrapMode mode) => SetWrapMode(mode, Color.FromArgb(0), false);
    public void SetWrapMode(WrapMode mode, Color color) => SetWrapMode(mode, color, false);
    public void SetWrapMode(WrapMode mode, Color color, bool clamp)
    {
        WrapMode = GradientStops.CheckWrap(mode);
        WrapColor = color;
        Clamp = clamp;
    }

    public void SetOutputChannel(ColorChannelFlag flags) => SetOutputChannel(flags, ColorAdjustType.Default);
    public void SetOutputChannel(ColorChannelFlag flags, ColorAdjustType type)
    {
        if (flags is < ColorChannelFlag.ColorChannelC or >= ColorChannelFlag.ColorChannelLast)
            throw new ArgumentException("Unknown CMYK channel.");
        Get(type).Channel = flags;
    }
    public void ClearOutputChannel() => ClearOutputChannel(ColorAdjustType.Default);
    public void ClearOutputChannel(ColorAdjustType type) => Get(type).Channel = null;

    public void SetOutputChannelColorProfile(string colorProfileFilename) =>
        SetOutputChannelColorProfile(colorProfileFilename, ColorAdjustType.Default);
    public void SetOutputChannelColorProfile(string colorProfileFilename, ColorAdjustType type)
    {
        ArgumentNullException.ThrowIfNull(colorProfileFilename);
        var state = Get(type);
        using var check = new OutputChannel(ColorChannelFlag.ColorChannelC, colorProfileFilename);
        state.Profile = colorProfileFilename;
    }
    public void ClearOutputChannelColorProfile() => ClearOutputChannelColorProfile(ColorAdjustType.Default);
    public void ClearOutputChannelColorProfile(ColorAdjustType type) => Get(type).Profile = null;

    public object Clone()
    {
        var clone = (ImageAttributes)MemberwiseClone();
        clone._kinds = Array.ConvertAll(_kinds, static state => state?.Copy());
        return clone;
    }

    public void Dispose()
    {
        Array.Clear(_kinds);
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    public void GetAdjustedPalette(ColorPalette palette, ColorAdjustType type)
    {
        ArgumentNullException.ThrowIfNull(palette);
        if (type == ColorAdjustType.Default) throw new ArgumentException("Specify the target kind.");
        var state = Get(type, write: false);
        if (!state.Active) return;
        var entries = palette.Entries;
        for (int i = 0; i < entries.Length; i++) entries[i] = state.Adjust(entries[i]);
        if (state.Channel is { } channel)
        {
            using var output = new OutputChannel(channel, state.Profile);
            output.Convert(entries);
        }
    }

    internal SKBitmap Apply(Image image, out SKColorFilter? filter, ColorAdjustType type = ColorAdjustType.Bitmap)
    {
        var source = image.SkBitmap ?? throw new ObjectDisposedException(nameof(image));
        filter = null;
        var state = Get(type, write: false);
        if (!state.Active) return source;
        if (state.Matrix != null && state.MatrixMode == ColorMatrixFlag.Default &&
            state.Remap == null && state.Gamma == null && state.Threshold == null &&
            state.ColorKey == null && state.Channel == null)
        {
            filter = SKColorFilter.CreateColorMatrix(state.Matrix);
            return source;
        }
        using var output = state.Channel is { } channel ? new OutputChannel(channel, state.Profile) : null;
        var line = new Color[source.Width];
        var copy = new SKBitmap(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        try
        {
            var pixels = MemoryMarshal.Cast<byte, uint>(copy.GetPixelSpan());
            for (int y = 0; y < source.Height; y++)
            {
                for (int x = 0; x < line.Length; x++)
                    line[x] = state.Adjust(image is Bitmap bitmap ? bitmap.GetPixel(x, y) : SkiaConvert.ToColor(source.GetPixel(x, y)));
                output?.Convert(line);
                int start = y * (copy.RowBytes / 4);
                for (int x = 0; x < line.Length; x++) pixels[start + x] = Bitmap.Premultiply(line[x]);
            }
            copy.NotifyPixelsChanged();
            return copy;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }
}
