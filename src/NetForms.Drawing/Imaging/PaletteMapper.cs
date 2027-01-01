using System;
using System.Collections.Generic;

namespace System.Drawing.Imaging;

/// <summary>Maps straight pixels to palette indices, keeping at most two rows of diffusion error.</summary>
internal sealed class PaletteMapper
{
    private readonly Color[] _entries;
    private readonly Dictionary<int, byte> _lookup = new();
    private readonly int _transparent;
    private readonly float _threshold;
    private readonly DitherType _dither;
    private readonly int[,]? _pattern;

    internal PaletteMapper(ColorPalette palette, DitherType dither, float threshold)
    {
        _entries = palette.Entries;
        _transparent = Array.FindIndex(_entries, c => c.A == 0);
        _threshold = threshold * 255f / 100;
        _dither = dither;
        for (int i = 0; i < _entries.Length; i++)
            if (_entries[i].A != 0) _lookup.TryAdd(_entries[i].ToArgb() & 0xFFFFFF, (byte)i);
        if (dither is >= DitherType.Ordered4x4 and <= DitherType.DualSpiral8x8)
            _pattern = Pattern(dither);
    }

    internal byte Nearest(Color c) => Find(c.R, c.G, c.B, c.A);

    private byte Find(int r, int g, int b, byte a)
    {
        if (_transparent >= 0 && a < _threshold) return (byte)_transparent;
        int key = r << 16 | g << 8 | b;
        if (_lookup.TryGetValue(key, out byte index)) return index;
        // Beyond the exact-colour cache use a bounded, five-bit RGB cube.
        if (_lookup.Count >= 4096)
        {
            key = (key & 0xF8F8F8) | 0x1000000;
            if (_lookup.TryGetValue(key, out index)) return index;
        }
        int best = int.MaxValue;
        for (int i = 0; i < _entries.Length; i++)
        {
            var c = _entries[i];
            if (c.A == 0) continue;
            int dr = c.R - r, dg = c.G - g, db = c.B - b;
            int distance = dr * dr + dg * dg + db * db;
            if (distance < best) { best = distance; index = (byte)i; }
        }
        _lookup[key] = index;
        return index;
    }

    internal byte[] Map(Bitmap bitmap)
    {
        int width = bitmap.Width, height = bitmap.Height;
        var indices = new byte[checked(width * height)];
        bool diffuse = _dither == DitherType.ErrorDiffusion;
        var current = diffuse ? new int[checked((width + 2) * 3)] : null;
        var next = diffuse ? new int[current!.Length] : null;
        int size = _pattern?.GetLength(0) ?? 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var c = bitmap.GetPixel(x, y);
                int r = c.R, g = c.G, b = c.B;
                int offset = (x + 1) * 3;
                if (current != null)
                {
                    r = Math.Clamp(r + current[offset] / 16, 0, 255);
                    g = Math.Clamp(g + current[offset + 1] / 16, 0, 255);
                    b = Math.Clamp(b + current[offset + 2] / 16, 0, 255);
                }
                else if (_pattern != null)
                {
                    int d = _pattern[y % size, x % size];
                    r = Math.Clamp(r + d, 0, 255);
                    g = Math.Clamp(g + d, 0, 255);
                    b = Math.Clamp(b + d, 0, 255);
                }
                byte index = Find(r, g, b, c.A);
                indices[y * width + x] = index;
                if (current != null && index != _transparent)
                {
                    var q = _entries[index];
                    Spread(current, next!, offset, r - q.R);
                    Spread(current, next!, offset + 1, g - q.G);
                    Spread(current, next!, offset + 2, b - q.B);
                }
            }
            if (current == null) continue;
            Array.Clear(current);
            (current, next) = (next, current);
        }
        return indices;
    }

    private static void Spread(int[] current, int[] next, int i, int error)
    {
        current[i + 3] += error * 7;
        next[i - 3] += error * 3;
        next[i] += error * 5;
        next[i + 3] += error;
    }

    private int[,] Pattern(DitherType mode)
    {
        int size = mode switch
        {
            DitherType.Ordered16x16 => 16,
            DitherType.Ordered8x8 or DitherType.Spiral8x8 or DitherType.DualSpiral8x8 => 8,
            _ => 4
        };
        var pattern = new int[size, size];
        if (mode <= DitherType.Ordered16x16)
        {
            // Bayer rank from interleaved bits, most significant rank first.
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    for (int bit = 1; bit < size; bit <<= 1)
                        pattern[y, x] = pattern[y, x] * 4 + (((x ^ y) & bit) == 0 ? 0 : 2) + ((y & bit) == 0 ? 0 : 1);
        }
        else
        {
            bool dual = mode is DitherType.DualSpiral4x4 or DitherType.DualSpiral8x8;
            int rank = size * size - 1;
            for (int lo = 0, hi = size - 1; lo < hi; lo++, hi--)
            {
                for (int x = lo; x < hi; x++) pattern[lo, x] = rank--;
                for (int y = lo; y < hi; y++) pattern[y, hi] = rank--;
                for (int x = hi; x > lo; x--) pattern[hi, x] = rank--;
                for (int y = hi; y > lo; y--) pattern[y, lo] = rank--;
            }
            if (dual)
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int rankAt = pattern[y, x] >> 1;
                        pattern[y, x] = ((x + y) & 1) == 0 ? rankAt : size * size - 1 - rankAt;
                    }
        }
        double step = 255.0 / Math.Max(1, Math.Round(Math.Cbrt(_entries.Length)) - 1);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pattern[y, x] = (int)Math.Round(((pattern[y, x] + .5) / pattern.Length - .5) * step);
        return pattern;
    }
}
