using Xunit;

namespace NetForms.Tests;

public class TextRendererTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TextBoxesAndLabelsUseDifferentLineBreakRules(bool portable)
    {
        bool previous = HermeticRendering.OutlineText;
        try
        {
            HermeticRendering.OutlineText = portable;
            using var font = new Font("Segoe UI", 9);
            Size M(string s, TextFormatFlags flags = TextFormatFlags.Default, int width = 1) =>
                TextRenderer.MeasureText(s, font, new Size(width, 120), flags | TextFormatFlags.NoPadding);
            var word = M("longword");
            int h = word.Height;
            Assert.Equal(word, M("longword", TextFormatFlags.WordBreak));
            Assert.Equal(8 * h, M("longword", TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height);
            Assert.Equal(2 * h, M("one two", TextFormatFlags.WordBreak).Height);
            Assert.Equal(h, M("one\u00a0two", TextFormatFlags.WordBreak).Height);
            Assert.Equal(M("ab"), M("a\nb", TextFormatFlags.SingleLine));
            // GDI may give the carriage return one pixel of advance in Segoe UI.
            Assert.Equal(h, M("a\r\nb", TextFormatFlags.SingleLine).Height);
            Assert.Equal(3 * h, M("a\rb\n").Height);
            Assert.Equal(2 * h, M("a\rb\n", TextFormatFlags.TextBoxControl).Height);
            Assert.Equal(M("ab"), M("a\tb"));
            Assert.True(M("a\tb", TextFormatFlags.ExpandTabs).Width > M("ab").Width);
            Assert.Equal(M("a&b"), M("ab"));
            Assert.Equal(M("a&b", TextFormatFlags.NoPrefix), M("a&&b"));
            Assert.Equal(new Size(0, h), M("&"));
            Assert.Equal(Size.Empty, M(""));
        }
        finally
        {
            HermeticRendering.OutlineText = previous;
        }
    }

    [Fact]
    public void EllipsisOnlyAffectsThePaintedCaption()
    {
        foreach (Control control in new Control[] { new Button(), new Label(), new CheckBox(), new RadioButton() })
        using (control)
        {
            control.Text = "Some text with words to wrap";
            var size = control.PreferredSize;
            var narrow = control.GetPreferredSize(new Size(58, 40));
            if (control is Label label) label.AutoEllipsis = true;
            else ((ButtonBase)control).AutoEllipsis = true;
            Assert.Equal(size, control.PreferredSize);
            Assert.Equal(narrow, control.GetPreferredSize(new Size(58, 40)));
        }
    }

    [Fact]
    public void TextBoxBreaksAndTabsKeepUtf16Indices()
    {
        var font = Golden.Font;
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;
        var lines = TextRenderer.LayoutLines("A📁e\u0301👨‍👦\r\n\nЯ", font, new Rectangle(0, 0, 1, 200), flags, out _);
        Assert.Equal(new[] { "A", "📁", "e\u0301", "👨‍👦", "", "Я" }, lines.Select(line => line.Text));
        Assert.Equal(new[] { 0, 1, 3, 5, 12, 13 }, lines.Select(line => line.Start));
        lines = TextRenderer.LayoutLines("a\tb\tc", font, new Rectangle(0, 0, 250, 50),
            flags | TextFormatFlags.ExpandTabs, out _);
        Assert.Equal(new[] { "a", "b", "c" }, lines.Select(l => l.Text));
        Assert.Equal(new[] { 0, 2, 4 }, lines.Select(l => l.Start));
        Assert.True(lines[1].X > lines[0].Width);
        Assert.Equal(2 * lines[1].X, lines[2].X);
        int width = TextRenderer.MeasureText("a\tb\tc", font, new Size(250, 50), flags | TextFormatFlags.ExpandTabs).Width;
        Assert.Equal(width, (int)Math.Ceiling(lines[2].X + lines[2].Width));
    }

    [Fact]
    public void PathEllipsisPreservesTheLastComponentAndEndEllipsisPreservesGraphemes()
    {
        var font = Golden.Font;
        string Trim(string text, TextFormatFlags flags) =>
            Assert.Single(TextRenderer.LayoutLines(text, font, new Rectangle(0, 0, 15, 50),
                flags | TextFormatFlags.NoPadding, out _)).Text;
        Assert.Equal(@"...\file.cs", Trim(@"c:\folder\child\file.cs", TextFormatFlags.PathEllipsis));
        Assert.Equal("file.cs", Trim("file.cs", TextFormatFlags.PathEllipsis));
        Assert.Equal("👨‍👦...", Trim("👨‍👦 group", TextFormatFlags.EndEllipsis));
    }

    [Fact]
    public void PrefixOnlyDrawsTheLastMnemonicAndHidePrefixSuppressesIt()
    {
        var font = Golden.Font;
        List<Point> Ink(string text, TextFormatFlags flags)
        {
            using var image = new Bitmap(100, 30);
            using (var g = Graphics.FromImage(image))
                TextRenderer.DrawText(g, text, font, new Rectangle(0, 0, 100, 30), Color.Black, flags | TextFormatFlags.NoPadding);
            var points = new List<Point>();
            for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                if (image.GetPixel(x, y).A != 0) points.Add(new Point(x, y));
            return points;
        }

        Assert.Empty(Ink("A&&B", TextFormatFlags.PrefixOnly));
        var mark = Ink("&A&B", TextFormatFlags.PrefixOnly);
        Assert.NotEmpty(mark);
        Assert.True(mark.Min(p => p.X) >= (int)TextLayout.MeasureWidth(font, "A") - 1);
        Assert.Single(mark.Select(p => p.Y).Distinct());
        var plain = Ink("AB", 0);
        Assert.Equal(plain, Ink("A&B", TextFormatFlags.HidePrefix));
        Assert.Equal(plain, Ink("A&B", TextFormatFlags.HidePrefix | TextFormatFlags.PrefixOnly));
        Assert.True(Ink("A&B", 0).Count > plain.Count);
    }
}
