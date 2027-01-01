using System.Drawing.Text;
using Xunit;

namespace NetForms.Tests;

public class StringLayoutTests
{
    [Fact]
    public void ClonedFormatsOwnTheirTabStopsRangesAndDigitSettings()
    {
        using var fmt = new StringFormat(StringFormatFlags.NoWrap, 1049);
        float[] stops = [20, 30];
        CharacterRange[] ranges = [new(0, 1)];
        fmt.SetTabStops(5, stops);
        fmt.SetMeasurableCharacterRanges(ranges);
        fmt.SetDigitSubstitution(1025, StringDigitSubstitute.National);
        using var clone = (StringFormat)fmt.Clone();
        stops[0] = 0;
        ranges[0] = new CharacterRange(0, 20);
        clone.GetTabStops(out _)[0] = 5;
        fmt.SetTabStops(0, [40]);
        fmt.SetMeasurableCharacterRanges([]);
        Assert.Equal(new float[] { 20, 30 }, clone.GetTabStops(out float offset));
        Assert.Equal(5, offset);
        Assert.Equal(1025, clone.DigitSubstitutionLanguage);
        Assert.Equal(StringDigitSubstitute.National, clone.DigitSubstitutionMethod);
        Assert.Throws<OverflowException>(() => fmt.SetMeasurableCharacterRanges(new CharacterRange[33]));
        Assert.Throws<ArgumentException>(() => fmt.SetTabStops(-1, [1]));
        using var bitmap = new Bitmap(200, 80);
        using var g = Graphics.FromImage(bitmap);
        using var font = new Font("Arial", 12, GraphicsUnit.Pixel);
        using var single = Assert.Single(g.MeasureCharacterRanges("A", font, new Rectangle(0, 0, 200, 40), clone));
        Assert.True(single.GetBounds(g).Width > 0);
        Assert.Empty(g.MeasureCharacterRanges("A", font, new Rectangle(0, 0, 200, 40), fmt));
    }

    [Fact]
    public void TabRunsHaveTheSameOriginsInMeasuredRangesAndRenderedText()
    {
        using var bitmap = new Bitmap(200, 60);
        using var g = Graphics.FromImage(bitmap);
        using var font = new Font("Arial", 12, GraphicsUnit.Pixel);
        using var fmt = new StringFormat();
        fmt.SetTabStops(5, [20, 30]);
        fmt.SetMeasurableCharacterRanges([new(0, 1), new(2, 1), new(4, 1), new(7, -1)]);
        var rect = new RectangleF(0, 0, 200, 45);
        var text = "A\tB\tC\tD".AsSpan();
        var regions = g.MeasureCharacterRanges(text, font, rect, fmt);
        g.DrawString(text, font, Brushes.Blue, rect, fmt);
        int[] left = [2, 27, 57, 92];
        Assert.Equal(left.Length, regions.Length);
        for (int i = 0; i < regions.Length; i++)
        {
            using var region = regions[i];
            var r = Rectangle.Ceiling(region.GetBounds(g));
            Assert.Equal(left[i], r.X);
            Assert.True(HasPaint(bitmap, r));
        }
        Assert.False(HasPaint(bitmap, new Rectangle(40, 0, 12, 45)));
    }

    [Fact]
    public void FittedCharactersRespectLineLimitsCrLfAndSurrogatePairs()
    {
        using var bitmap = new Bitmap(250, 100);
        using var g = Graphics.FromImage(bitmap);
        using var font = new Font("Arial", 12, GraphicsUnit.Pixel);
        using var fmt = new StringFormat(StringFormatFlags.LineLimit);
        string text = "one\r\ntwo\nthree";
        var area = new SizeF(230, font.GetHeight(g) * 2 + 1);
        var size = g.MeasureString(text.AsSpan(), font, area, fmt, out int chars, out int lines);
        Assert.Equal(2, lines);
        Assert.Equal(9, chars);
        Assert.True(size.Height <= area.Height);
        Assert.Equal(size, g.MeasureStringInternal(text, font, new RectangleF(Point.Empty, area), fmt, out chars, out lines));
        Assert.Equal(9, chars);
        fmt.FormatFlags = StringFormatFlags.NoWrap;
        g.MeasureString("😀😀😀", font, new SizeF(5, 25), fmt, out chars, out lines);
        Assert.Equal(2, chars);
        Assert.Equal(1, lines);
        g.MeasureString("first\n", font, new SizeF(200, 50), fmt, out chars, out lines);
        Assert.Equal(6, chars);
        Assert.Equal(1, lines);
    }

    [Fact]
    public void CharacterRangesFollowAlignmentMnemonicAndNonrectangularLineBreaks()
    {
        using var bitmap = new Bitmap(250, 100);
        using var g = Graphics.FromImage(bitmap);
        using var font = new Font("Arial", 12, GraphicsUnit.Pixel);
        using var fmt = new StringFormat { Alignment = StringAlignment.Far, HotkeyPrefix = HotkeyPrefix.Show };
        var rect = new RectangleF(5, 4, 200, 90);
        const string text = "&A\r\nHello";
        fmt.SetMeasurableCharacterRanges([new(0, 1), new(1, 1), new(4, 5), new(1, 8)]);
        var regions = g.MeasureCharacterRanges(text, font, rect, fmt);
        using var amp = regions[0];
        using var first = regions[1];
        using var second = regions[2];
        using var all = regions[3];
        Assert.True(amp.IsEmpty(g));
        Assert.True(first.GetBounds(g).Left > second.GetBounds(g).Left);
        Assert.True(second.GetBounds(g).Top > first.GetBounds(g).Top);
        Assert.False(all.IsVisible(second.GetBounds(g).Left + 1, first.GetBounds(g).Top + 1));
        g.DrawString(text, font, Brushes.Red, rect, fmt);
        Assert.True(HasPaint(bitmap, Rectangle.Ceiling(first.GetBounds(g))));
        fmt.SetMeasurableCharacterRanges([new(0, text.Length + 1)]);
        Assert.Throws<ArgumentException>(() => g.MeasureCharacterRanges(text, font, rect, fmt));
    }

    [Fact]
    public void TypographicTextOmitsPaddingAndPhysicalFontsScaleWithPageUnits()
    {
        using var bitmap = new Bitmap(240, 150);
        bitmap.SetResolution(150, 120);
        using var g = Graphics.FromImage(bitmap);
        using var points = new Font("Arial", 12);
        using var pixels = new Font("Arial", 12, GraphicsUnit.Pixel);
        using var format = StringFormat.GenericTypographic;
        Assert.True(format.FormatFlags.HasFlag(StringFormatFlags.FitBlackBox));
        var px = g.MeasureString("ABC", pixels);
        var normal = g.MeasureString("ABC", points);
        Assert.True(px.Width > g.MeasureString("ABC", pixels, SizeF.Empty, format).Width);
        g.PageUnit = GraphicsUnit.Inch;
        Assert.Equal(normal.Width / 150, g.MeasureString("ABC".AsSpan(), points).Width, 4);
        Assert.Equal(px, g.MeasureString("ABC", pixels));
        g.PageScale = 2;
        Assert.Equal(normal.Height / 300, g.MeasureString("ABC", points).Height, 4);
    }

    private static bool HasPaint(Bitmap bitmap, Rectangle bounds)
    {
        for (int y = bounds.Y; y < bounds.Bottom; y++)
            for (int x = bounds.X; x < bounds.Right; x++)
                if (bitmap.GetPixel(x, y).A != 0) return true;
        return false;
    }
}
