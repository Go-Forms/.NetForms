using System;
using System.Collections.Generic;
using SkiaSharp;

namespace System.Drawing.Imaging;

public sealed class ColorPalette
{
    private static readonly int[] s_standard =
    [
        0x000000, 0x800000, 0x008000, 0x808000, 0x000080, 0x800080, 0x008080, 0x808080,
        0xC0C0C0, 0xFF0000, 0x00FF00, 0xFFFF00, 0x0000FF, 0xFF00FF, 0x00FFFF, 0xFFFFFF
    ];

    public ColorPalette(params Color[] customColors)
    {
        ArgumentNullException.ThrowIfNull(customColors);
        Entries = customColors;
    }

    public ColorPalette(PaletteType fixedPaletteType)
    {
        Flags = (int)fixedPaletteType << 8;
        if (fixedPaletteType == PaletteType.Custom)
        {
            Entries = new Color[256];
            return;
        }
        if (fixedPaletteType == PaletteType.FixedBlackAndWhite)
        {
            Entries = [Opaque(0), Opaque(0xFFFFFF)];
            return;
        }
        if (fixedPaletteType is < PaletteType.FixedHalftone8 or > PaletteType.FixedHalftone256)
            throw new ArgumentException("Unknown palette type.");
        int n = (int)fixedPaletteType - 1;
        var (red, green, blue) = fixedPaletteType switch
        {
            PaletteType.FixedHalftone252 => (6, 7, 6),
            PaletteType.FixedHalftone256 => (8, 8, 4),
            _ => (n, n, n)
        };
        bool extra = fixedPaletteType <= PaletteType.FixedHalftone216;
        Entries = new Color[red * green * blue + (extra ? 8 : 0)];
        static int Value(int i, int levels) => i * ((255 << 16) / (levels - 1)) >> 16;
        int pos = 0;
        for (int r = 0; r < red; r++)
            for (int g = 0; g < green; g++)
                for (int b = 0; b < blue; b++)
                    Entries[pos++] = Color.FromArgb(Value(r, red), Value(g, green), Value(b, blue));
        if (extra)
            foreach (int i in new[] { 8, 7, 1, 2, 4, 3, 5, 6 }) Entries[pos++] = Opaque(s_standard[i]);
    }

    internal ColorPalette(int flags, Color[] entries) : this(entries) => Flags = flags;
    public int Flags { get; }
    public Color[] Entries { get; }
    internal ColorPalette Copy() => new(Flags, (Color[])Entries.Clone());
    private static Color Opaque(int rgb) => Color.FromArgb(rgb | unchecked((int)0xFF000000));

    internal static ColorPalette Default(PixelFormat format)
    {
        if (format == PixelFormat.Format1bppIndexed) return new(2, [Opaque(0), Opaque(0xFFFFFF)]);
        if (format == PixelFormat.Format4bppIndexed) return new(0, Array.ConvertAll(s_standard, Opaque));
        if (format != PixelFormat.Format8bppIndexed)
            return new(Image.IsAlphaPixelFormat(format) || Image.IsExtendedPixelFormat(format) ? 2 : 0, []);
        var entries = new Color[256];
        for (int i = 0; i < s_standard.Length; i++) entries[i] = Opaque(s_standard[i]);
        for (int i = 16; i < 40; i++) entries[i] = Color.FromArgb(0);
        Array.Copy(new ColorPalette(PaletteType.FixedHalftone216).Entries, 0, entries, 40, 216);
        return new(4, entries);
    }

    public static ColorPalette CreateOptimalPalette(int colors, bool useTransparentColor, Bitmap bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        if (colors is < 2 or > 256) throw new ArgumentException("A palette requires 2 to 256 colours.");
        int capacity = colors - (useTransparentColor ? 1 : 0);
        var exact = new List<Color>(colors);
        var seen = new HashSet<int>();
        var source = bitmap.Skia;
        var histogram = new Dictionary<int, Bucket>();
        // Keep exact colours when possible. For photos use a 5-bit-per-channel
        // histogram, bounding the working set independently of the image size.
        for (int y = 0; y < source.Height; y++)
            for (int x = 0; x < source.Width; x++)
            {
                var pixel = source.GetPixel(x, y);
                int rgb = (int)((uint)pixel & 0xFFFFFF);
                if (exact.Count <= capacity && seen.Add(rgb)) exact.Add(Opaque(rgb));
                int key = rgb & 0xF8F8F8;
                if (!histogram.TryGetValue(key, out var bucket)) histogram.Add(key, bucket = new Bucket());
                bucket.Add(pixel);
            }
        if (exact.Count > capacity)
        {
            var boxes = new List<Box> { new(new List<Bucket>(histogram.Values)) };
            while (boxes.Count < capacity)
            {
                int best = 0;
                for (int i = 1; i < boxes.Count; i++)
                    if (boxes[i].Score > boxes[best].Score) best = i;
                if (boxes[best].Score == 0) break;
                var (a, b) = boxes[best].Split();
                boxes[best] = a;
                boxes.Add(b);
            }
            exact.Clear();
            foreach (var box in boxes) exact.Add(box.Mean());
        }
        if (useTransparentColor) exact.Add(Color.FromArgb(0));
        return new ColorPalette(exact.ToArray());
    }

    private sealed class Bucket
    {
        internal long R, G, B, Count;
        internal void Add(SKColor c) { R += c.Red; G += c.Green; B += c.Blue; Count++; }
        internal int Component(int i) => (int)((i == 0 ? R : i == 1 ? G : B) / Count);
    }

    private sealed class Box
    {
        private readonly List<Bucket> _samples;
        private readonly int _axis;
        private readonly long _weight;
        internal long Score { get; }

        internal Box(List<Bucket> samples)
        {
            _samples = samples;
            foreach (var s in samples) _weight += s.Count;
            int range = 0;
            for (int i = 0; i < 3; i++)
            {
                int min = 255, max = 0;
                foreach (var s in samples)
                {
                    int c = s.Component(i);
                    min = Math.Min(min, c);
                    max = Math.Max(max, c);
                }
                if (max - min > range) { range = max - min; _axis = i; }
            }
            Score = range * _weight;
        }

        internal (Box, Box) Split()
        {
            _samples.Sort((x, y) => x.Component(_axis).CompareTo(y.Component(_axis)));
            long weight = 0;
            int i = 0;
            while (i < _samples.Count - 1 && weight * 2 < _weight) weight += _samples[i++].Count;
            return (new Box(_samples.GetRange(0, i)), new Box(_samples.GetRange(i, _samples.Count - i)));
        }

        internal Color Mean()
        {
            long r = 0, g = 0, b = 0;
            foreach (var s in _samples) { r += s.R; g += s.G; b += s.B; }
            return Color.FromArgb((int)(r / _weight), (int)(g / _weight), (int)(b / _weight));
        }
    }
}
