using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SkiaSharp;

namespace System.Drawing;

/// <summary>One set of line breaks and advances for DrawString, MeasureString and character ranges.</summary>
internal sealed class StringLayout
{
    private readonly record struct Run(TextLayout.Line Line, int Count);
    private readonly record struct Row(int First, int Last, float Width);
    private readonly List<Run> _runs = new();
    private readonly List<Row> _rows = new();
    private readonly Font _font;
    private readonly StringFormat _format;
    private readonly string _text;
    private readonly int[]? _indices;
    private readonly List<int>? _mnemonics;
    private readonly RectangleF _area;
    private readonly bool _vertical, _rtl, _clip, _implicitFormat, _hasTabs;
    private readonly float _scale, _pad, _lineHeight, _width, _height, _spacing;
    private float _x, _y;

    internal int Fitted { get; private set; }
    internal int Lines => _rows.Count;
    internal SizeF Size { get; private set; }

    internal StringLayout(string text, Font font, RectangleF area, StringFormat? format, float scale)
    {
        _area = area;
        _font = font;
        _implicitFormat = format == null;
        _hasTabs = text.Contains('\t');
        _format = format ??= StringFormat.GenericDefault;
        _scale = scale;
        _vertical = Flag(StringFormatFlags.DirectionVertical);
        _rtl = Flag(StringFormatFlags.DirectionRightToLeft);
        _clip = !Flag(StringFormatFlags.NoClip);
        _width = (_vertical ? area.Height : area.Width) / scale;
        _height = (_vertical ? area.Width : area.Height) / scale;
        bool typographic = Flag(StringFormatFlags.FitBlackBox);
        _pad = typographic ? 0 : font.SizeInPixels / 6f;
        _spacing = typographic ? 1f : 1.03f;
        _lineHeight = TextLayout.LineHeight(font);
        _text = format.SubstituteDigits(text);

        // A position in the public API is a UTF-16 offset in the original string.
        // Removing accelerator prefixes or CR must not move measured ranges.
        bool hotkeys = format.HotkeyPrefix != Text.HotkeyPrefix.None;
        if (_text.Contains('\r') || hotkeys && _text.Contains('&'))
        {
            _indices = new int[_text.Length + 1];
            var visible = new StringBuilder(_text.Length);
            for (int i = 0; i < _text.Length; i++)
            {
                _indices[i] = visible.Length;
                if (_text[i] == '\r') continue;
                if (hotkeys && _text[i] == '&')
                {
                    if (i + 1 == _text.Length) continue;
                    if (_text[i + 1] == '&') _indices[++i] = visible.Length;
                    else
                    {
                        if (format.HotkeyPrefix == Text.HotkeyPrefix.Show) (_mnemonics ??= new()).Add(visible.Length);
                        continue;
                    }
                }
                visible.Append(_text[i]);
            }
            _indices[^1] = visible.Length;
            _text = visible.ToString();
        }

        BreakLines();
        if (_indices != null)
        {
            int original = 0;
            while (original + 1 < _indices.Length && _indices[original + 1] <= Fitted) original++;
            Fitted = original;
        }
        Position();
    }

    private bool Flag(StringFormatFlags flag) => (_format.FormatFlags & flag) != 0;

    private float NextStop(float x)
    {
        var stops = _format.Tabs;
        if (stops.IsEmpty)
        {
            if (!_implicitFormat) return x;
            float interval = 4 * _font.SizeInPixels;
            return (MathF.Floor(x / interval) + 1) * interval;
        }
        float offset = _format.TabOffset / _scale, position = offset;
        foreach (float interval in stops)
        {
            position += interval / _scale;
            if (position > x) return position;
        }
        float last = stops[^1] / _scale;
        if (!(last > 0)) return x;
        return (MathF.Floor(x / last) + 1) * last;
    }

    private int Fit(ReadOnlySpan<char> text, float width)
    {
        // GDI+ includes its extra glyph spacing when deciding whether the next
        // character fits. The same factor is applied to the measured row below.
        if (!_hasTabs) return TextLayout.FittingText(text, _font.SKFont, width / _spacing);
        int start = 0;
        float x = 0;
        while (start < text.Length)
        {
            int tab = text[start..].IndexOf('\t');
            var part = tab < 0 ? text[start..] : text.Slice(start, tab);
            int fit = TextLayout.FittingText(part, _font.SKFont, (width - x) / _spacing);
            start += fit;
            if (fit < part.Length || tab < 0) break;
            x = NextStop(x + _font.SKFont.MeasureText(part));
            if (x > width) break;
            start++;
        }
        return start;
    }

    private void BreakLines()
    {
        bool wrap = !Flag(StringFormatFlags.NoWrap);
        bool trailing = Flag(StringFormatFlags.MeasureTrailingSpaces);
        bool ellipsis = _format.Trimming is StringTrimming.EllipsisCharacter or StringTrimming.EllipsisWord or StringTrimming.EllipsisPath;
        int maximum = int.MaxValue;
        if (_height > 0 && _lineHeight > 0)
        {
            float n = (_height - (_vertical ? _pad : 0)) / _lineHeight;
            if (n < int.MaxValue) maximum = Math.Max(1, (int)(Flag(StringFormatFlags.LineLimit) ? MathF.Floor(n) : MathF.Ceiling(n)));
        }
        float available = _width > 0 ? Math.Max(0, _width - 2 * _pad) : float.PositiveInfinity;
        for (int paragraph = 0; paragraph < _text.Length && Lines < maximum;)
        {
            int end = _text.IndexOf('\n', paragraph);
            if (end < 0) end = _text.Length;
            int next = end < _text.Length ? end + 1 : end;
            int start = paragraph;
            do
            {
                var rest = _text.AsSpan(start, end - start);
                int n = _width > 0 ? Fit(rest, available) : rest.Length;
                if (n == 0 && rest.Length != 0) n = StringInfo.GetNextTextElementLength(rest);
                bool tooLong = n < rest.Length;
                bool last = Lines + 1 >= maximum || !wrap;
                bool shorten = ellipsis && last && (tooLong || Lines + 1 >= maximum && next < _text.Length);
                if (tooLong && !shorten && (wrap || _format.Trimming == StringTrimming.Word) && rest[n] != ' ')
                {
                    int space = rest[..n].LastIndexOfAny(' ', '\t');
                    if (space >= 0) n = space + 1;
                }
                if (!wrap && _format.Trimming == StringTrimming.None) n = rest.Length;
                int consumed = n;
                while (consumed < rest.Length && rest[consumed] == ' ') consumed++;
                var content = rest[..(trailing ? consumed : n)];
                if (!trailing) content = content.TrimEnd(' ');
                int suffix = 0;
                if (shorten)
                {
                    float spaceLeft = available - _font.SKFont.MeasureText("…");
                    if (_format.Trimming == StringTrimming.EllipsisPath && tooLong)
                    {
                        suffix = PathSuffix(rest, spaceLeft);
                        spaceLeft -= _font.SKFont.MeasureText(rest[^suffix..]);
                    }
                    int count = Fit(content, spaceLeft);
                    if (_format.Trimming == StringTrimming.EllipsisWord && count < content.Length)
                    {
                        int space = content[..count].LastIndexOf(' ');
                        if (space > 0) count = space;
                    }
                    content = content[..count].TrimEnd(' ');
                    consumed = content.Length;
                }
                AddRow(start, content, shorten, end - suffix, suffix);
                start += consumed;
                Fitted += consumed;
                if (start == end && next != end) Fitted++;
                if (last || start >= end) break;
            }
            while (Lines < maximum);
            paragraph = next;
        }
    }

    private int PathSuffix(ReadOnlySpan<char> text, float width)
    {
        if (width <= 0) return 0;
        int split = text.LastIndexOfAny('/', '\\');
        if (split > 0 && _font.SKFont.MeasureText(text[split..]) <= width) return text.Length - split;
        int[] starts = StringInfo.ParseCombiningCharacters(text.ToString());
        int lo = 0, hi = starts.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (_font.SKFont.MeasureText(text[starts[mid]..]) > width / 2) lo = mid + 1;
            else hi = mid;
        }
        return lo == starts.Length ? 0 : text.Length - starts[lo];
    }

    private void AddRow(int start, ReadOnlySpan<char> text, bool ellipsis, int suffixStart, int suffixLength)
    {
        int first = _runs.Count;
        float x = 0;
        while (!text.IsEmpty)
        {
            int tab = text.IndexOf('\t');
            int n = tab < 0 ? text.Length : tab;
            if (n > 0)
            {
                string run = _text.Substring(start, n);
                float width = _font.SKFont.MeasureText(run);
                _runs.Add(new Run(new TextLayout.Line(run, width, start, x), n));
                x += width;
            }
            if (tab < 0) break;
            float next = NextStop(x);
            _runs.Add(new Run(new TextLayout.Line("", next - x, start + n, x), 1));
            x = next;
            text = text[(tab + 1)..];
            start += tab + 1;
        }
        if (ellipsis)
        {
            float width = _font.SKFont.MeasureText("…");
            _runs.Add(new Run(new TextLayout.Line("…", width, -1, x), 0));
            x += width;
            if (suffixLength > 0)
            {
                string suffix = _text.Substring(suffixStart, suffixLength);
                float tail = _font.SKFont.MeasureText(suffix);
                _runs.Add(new Run(new TextLayout.Line(suffix, tail, suffixStart, x), suffixLength));
                x += tail;
            }
        }
        _rows.Add(new Row(first, _runs.Count, x));
    }

    private static float Align(StringAlignment alignment, float size, float space, bool reverse)
    {
        if (alignment == StringAlignment.Center) return (space - size) / 2;
        return (alignment == StringAlignment.Far) ^ reverse ? space - size : 0;
    }

    private void Position()
    {
        if (Lines == 0) return;
        float width = 0;
        foreach (var row in _rows)
        {
            float origin = 0;
            if (_hasTabs && (_implicitFormat || !_format.Tabs.IsEmpty) && row.Last > row.First)
                origin = _runs[row.Last - 1].Line.X;
            width = Math.Max(width, origin + (row.Width - origin) * _spacing);
        }
        float height = Lines * _lineHeight;
        if (Lines == 1 && !_vertical && Fitted >= _text.Length && !_text.Contains('\n') && !_hasTabs && _indices == null)
            height = TextLayout.CellHeight(_font);
        float measuredWidth = width + 2 * _pad;
        float measuredHeight = height + _pad * .75f;
        if (_width > 0) measuredWidth = Math.Min(measuredWidth, _width);
        if (_height > 0) measuredHeight = Math.Min(measuredHeight, _height);
        Size = _vertical ? new(measuredHeight * _scale, measuredWidth * _scale) : new(measuredWidth * _scale, measuredHeight * _scale);
        _x = _area.X;
        _y = _area.Y;
        float y = Align(_format.LineAlignment, height, Math.Max(0, _height), _vertical && _rtl);
        if (_vertical) y += _pad;
        foreach (var row in _rows)
        {
            float x = _pad + Align(_format.Alignment, row.Width + 2 * _pad, Math.Max(0, _width), !_vertical && _rtl);
            for (int i = row.First; i < row.Last; i++)
            {
                var run = _runs[i];
                _runs[i] = run with { Line = run.Line with { X = run.Line.X + x, Y = y } };
            }
            y += _lineHeight;
        }
    }

    internal void Draw(SKCanvas canvas, SKPaint paint)
    {
        int saved = canvas.Save();
        try
        {
            if (_clip && _area.Width > 0 && _area.Height > 0) canvas.ClipRect(SkiaConvert.ToSK(_area));
            canvas.Translate(_x, _y);
            canvas.Scale(_scale, _scale);
            foreach (var run in _runs)
            {
                var line = run.Line;
                if (line.Text.Length == 0) continue;
                if (_vertical)
                {
                    canvas.Save();
                    canvas.Translate(line.Y + _lineHeight, line.X);
                    canvas.RotateDegrees(90);
                    line = line with { X = 0, Y = 0 };
                }
                TextLayout.DrawLine(canvas, line, _font, paint);
                if (_mnemonics != null && line.Start >= 0)
                {
                    foreach (int pos in _mnemonics)
                    {
                        int k = pos - line.Start;
                        if ((uint)k >= (uint)line.Text.Length) continue;
                        float x = line.X + _font.SKFont.MeasureText(line.Text.AsSpan(0, k));
                        int length = StringInfo.GetNextTextElementLength(line.Text.AsSpan(k));
                        float width = _font.SKFont.MeasureText(line.Text.AsSpan(k, length));
                        canvas.DrawRect(x, line.Y - _font.SKFont.Metrics.Ascent + 1, width, 1, paint);
                    }
                }
                if (_vertical) canvas.Restore();
            }
        }
        finally { canvas.RestoreToCount(saved); }
    }

    internal Region Range(int start, int end)
    {
        if (_indices != null) (start, end) = (_indices[start], _indices[end]);
        Region? region = null;
        foreach (var run in _runs)
        {
            var line = run.Line;
            int a = Math.Max(0, start - line.Start), b = Math.Min(run.Count, end - line.Start);
            if (a >= b) continue;
            float x = line.X + (a == 0 ? 0 : _font.SKFont.MeasureText(line.Text.AsSpan(0, a)));
            float right = line.X + (b == run.Count ? line.Width : _font.SKFont.MeasureText(line.Text.AsSpan(0, b)));
            var bounds = _vertical
                ? new RectangleF(_x + line.Y * _scale, _y + x * _scale, _lineHeight * _scale, (right - x) * _scale)
                : new RectangleF(_x + x * _scale, _y + line.Y * _scale, (right - x) * _scale, _lineHeight * _scale);
            if (_clip && _area.Width > 0 && _area.Height > 0) bounds.Intersect(_area);
            if (bounds.Width <= 0 || bounds.Height <= 0) continue;
            if (region == null) region = new Region(bounds);
            else region.Union(bounds);
        }
        if (region != null) return region;
        region = new Region();
        region.MakeEmpty();
        return region;
    }
}
