using System;
using System.Collections.Generic;
using System.IO;

namespace System.Drawing.Imaging;

internal static class TiffCompression
{
    internal static byte[] EncodeRuns(byte[] bytes, int stride)
    {
        using var output = new MemoryStream();
        for (int p = 0; p < bytes.Length;)
        {
            int end = p + stride;
            while (p < end)
            {
                int start = p++;
                while (p < end && p - start < 128 && bytes[p] == bytes[start]) p++;
                if (p - start >= 3)
                {
                    output.WriteByte((byte)(257 - (p - start)));
                    output.WriteByte(bytes[start]);
                    continue;
                }
                while (p < end && p - start < 128)
                {
                    if (p + 2 < end && bytes[p] == bytes[p + 1] && bytes[p] == bytes[p + 2]) break;
                    p++;
                }
                output.WriteByte((byte)(p - start - 1));
                output.Write(bytes, start, p - start);
            }
        }
        return output.ToArray();
    }

    internal static void DecodeRuns(ReadOnlySpan<byte> source, Span<byte> dest)
    {
        while (!dest.IsEmpty)
        {
            if (source.IsEmpty) throw Invalid();
            int header = source[0];
            source = source[1..];
            if (header == 128) continue;
            int n = header < 128 ? header + 1 : 257 - header;
            if (n > dest.Length || source.Length < (header < 128 ? n : 1)) throw Invalid();
            if (header < 128)
            {
                source[..n].CopyTo(dest);
                source = source[n..];
            }
            else
            {
                dest[..n].Fill(source[0]);
                source = source[1..];
            }
            dest = dest[n..];
        }
    }

    private static InvalidDataException Invalid() => new("Invalid compressed TIFF strip.");

    // TIFF packs the codes most-significant bit first and grows the code
    // width one entry earlier than GIF.
    internal static byte[] EncodeLzw(byte[] pixels)
    {
        const int clear = 256, end = 257;
        using var stream = new MemoryStream();
        int remaining = 0, width = 9, next = 258;
        uint bits = 0;
        void Emit(int code)
        {
            bits = bits << width | (uint)code;
            remaining += width;
            while (remaining >= 8)
            {
                remaining -= 8;
                stream.WriteByte((byte)(bits >> remaining));
            }
        }

        var table = new Dictionary<int, int>(4096);
        Emit(clear);
        int prefix = pixels[0];
        for (int i = 1; i < pixels.Length; i++)
        {
            int c = pixels[i];
            int pair = prefix << 8 | c;
            if (table.TryGetValue(pair, out int code)) { prefix = code; continue; }
            Emit(prefix);
            table.Add(pair, next++);
            if (width < 12 && next == 1 << width) width++;
            if (next == 4095)
            {
                Emit(clear);
                table.Clear();
                width = 9;
                next = 258;
            }
            prefix = c;
        }
        Emit(prefix);
        if (width < 12 && next == (1 << width) - 1) width++;
        Emit(end);
        if (remaining > 0) stream.WriteByte((byte)(bits << (8 - remaining)));
        return stream.ToArray();
    }

    internal static void DecodeLzw(ReadOnlySpan<byte> source, Span<byte> dest)
    {
        Span<ushort> prefix = stackalloc ushort[4096];
        Span<byte> suffix = stackalloc byte[4096];
        Span<byte> reversed = stackalloc byte[4096];
        int width = 9, next = 258, previous = -1, pos = 0, available = 0;
        uint buffer = 0;
        byte first = 0;
        while (!dest.IsEmpty)
        {
            while (available < width)
            {
                if (pos == source.Length) throw Invalid();
                buffer = buffer << 8 | source[pos++];
                available += 8;
            }
            available -= width;
            int code = (int)(buffer >> available) & ((1 << width) - 1);
            if (code == 256) { width = 9; next = 258; previous = -1; continue; }
            if (code == 257 || code > next || code == next && previous < 0) throw Invalid();
            int n = 0, c = code;
            if (code == next)
            {
                reversed[n++] = first;
                c = previous;
            }
            while (c >= 258)
            {
                if (c >= next || n >= reversed.Length - 1) throw Invalid();
                reversed[n++] = suffix[c];
                c = prefix[c];
            }
            if (c > 255 || n >= dest.Length) throw Invalid();
            first = (byte)c;
            reversed[n++] = first;
            for (int i = 0; i < n; i++) dest[i] = reversed[n - 1 - i];
            dest = dest[n..];
            if (previous != -1 && next < 4096)
            {
                prefix[next] = (ushort)previous;
                suffix[next++] = first;
                if (width < 12 && next == (1 << width) - 1) width++;
            }
            previous = code;
        }
    }
}
