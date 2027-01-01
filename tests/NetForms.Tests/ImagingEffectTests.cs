using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;
using Xunit;

namespace NetForms.Tests;

public class ImagingEffectTests
{
    [Fact]
    public void MatricesUseStraightColorsAndApplyOnlyToTheSelectedArea()
    {
        using var bitmap = new Bitmap(3, 2);
        bitmap.SetPixel(0, 0, Color.FromArgb(120, 50, 100, 150));
        bitmap.SetPixel(2, 1, Color.Red);
        using var grayscale = new GrayScaleEffect();
        bitmap.ApplyEffect(grayscale, new Rectangle(-1, -1, 2, 2));
        Assert.Equal(Color.FromArgb(120, 91, 91, 91), bitmap.GetPixel(0, 0));
        Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(2, 1).ToArgb());
        using var invert = new InvertEffect();
        bitmap.ApplyEffect(invert);
        Assert.Equal(Color.Cyan.ToArgb(), bitmap.GetPixel(2, 1).ToArgb());
        Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(1, 1).ToArgb());
        var matrix = new ColorMatrix();
        using var effect = new ColorMatrixEffect(matrix);
        matrix.Matrix00 = 0;
        Assert.Same(matrix, effect.Matrix);
        bitmap.ApplyEffect(effect);
        Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(1, 1).ToArgb());
        effect.Dispose();
        Assert.Throws<ObjectDisposedException>(() => bitmap.ApplyEffect(effect));
    }

    [Fact]
    public void LookupTablesArePaddedTo256AndDetachedFromTheInput()
    {
        byte[] rgb = [11, 48, 96, 188];
        byte[] alpha = Enumerable.Range(0, 256).Select(i => (byte)(255 - i)).ToArray();
        using var effect = new ColorLookupTableEffect(rgb, rgb, rgb, alpha);
        Array.Clear(rgb);
        Assert.Equal(256, effect.BlueLookupTable.Length);
        Assert.Equal(48, effect.GreenLookupTable.Span[1]);
        using var bitmap = new Bitmap(2, 1);
        bitmap.SetPixel(0, 0, Color.FromArgb(75, 0, 1, 2));
        bitmap.SetPixel(1, 0, Color.FromArgb(45, 3, 4, 5));
        bitmap.ApplyEffect(effect);
        Assert.Equal(Color.FromArgb(180, 11, 48, 96), bitmap.GetPixel(0, 0));
        Assert.Equal(Color.FromArgb(210, 188, 0, 0), bitmap.GetPixel(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ColorLookupTableEffect(new byte[257], rgb, rgb, alpha));
    }

    [Fact]
    public void DrawEffectPreservesTheOriginalAndComposesCropTransformThenAttributes()
    {
        using var source = new Bitmap(4, 3);
        using (var g = Graphics.FromImage(source)) g.Clear(Color.Red);
        using var target = new Bitmap(20, 15);
        using var graphics = Graphics.FromImage(target);
        using var matrix = new Matrix();
        matrix.Translate(3, 4);
        matrix.Scale(2, 2);
        using var shift = new ImageAttributes();
        shift.SetRemapTable((Color.Red, Color.Blue), (Color.Cyan, Color.Lime));
        using var effect = new InvertEffect();
        graphics.DrawImage(source, effect, new RectangleF(1, 1, 2, 1), matrix, GraphicsUnit.Pixel, shift);
        Assert.Equal(Color.Red.ToArgb(), source.GetPixel(1, 1).ToArgb());
        Assert.Equal(Color.Lime.ToArgb(), target.GetPixel(5, 6).ToArgb());
        Assert.Equal(Color.Lime.ToArgb(), target.GetPixel(8, 7).ToArgb());
        Assert.Equal(0, target.GetPixel(9, 7).A);
        Assert.Equal(0, target.GetPixel(8, 8).A);
        Assert.True(graphics.Transform.IsIdentity);
    }

    [Fact]
    public void PortableAndDesktopMidtoneCurvesAgreeAtBothEndsAndPreserveUnselectedChannels()
    {
        int[] values = [0, 5, 12, 16, 24, 32, 64, 96, 112, 128, 160, 192, 224, 255];
        int[] expected = [0, 97, 190, 206, 207, 207, 222, 231, 235, 238, 243, 248, 252, 255];
        using var effect = new MidtoneCurveEffect(CurveChannel.Red, 100);
        foreach (bool portable in new[] { false, true })
        {
            using var image = new Bitmap(values.Length, 1);
            for (int i = 0; i < values.Length; i++) image.SetPixel(i, 0, Color.FromArgb(135, values[i], 72, 46));
            if (portable) image.ApplyPortable(effect, new Rectangle(Point.Empty, image.Size));
            else image.ApplyEffect(effect);
            for (int i = 0; i < values.Length; i++)
                Assert.Equal(Color.FromArgb(135, expected[i], 72, 46), image.GetPixel(i, 0));
        }
    }

    [Theory]
    [InlineData(15, 50, 45, 61, 170, 106, 52, 85)]
    [InlineData(42, -10, 200, 73, 86, 203, 70, 98)]
    [InlineData(73, -84, 60, 90, 254, 54, 59, 255)]
    [InlineData(131, 100, 171, 51, 123, 0, 127, 0)]
    [InlineData(181, 25, 196, 247, 196, 160, 255, 220)]
    [InlineData(204, -50, 64, 219, 164, 57, 228, 98)]
    [InlineData(240, 100, 128, 128, 128, 120, 118, 244)]
    [InlineData(251, 0, 111, 0, 172, 110, 0, 171)]
    [InlineData(289, -66, 206, 108, 126, 177, 127, 22)]
    [InlineData(348, 70, 111, 153, 48, 210, 118, 103)]
    public void TintMatchesWindowsByteRounding(int hue, int amount, int r, int g, int b, int red, int green, int blue)
    {
        using var tint = new TintEffect(hue, amount);
        using var bitmap = new Bitmap(1, 1);
        foreach (bool portable in new[] { true, false })
        {
            bitmap.SetPixel(0, 0, Color.FromArgb(120, r, g, b));
            if (portable) bitmap.ApplyPortable(tint, new Rectangle(0, 0, 1, 1));
            else bitmap.ApplyEffect(tint);
            Assert.Equal(Color.FromArgb(120, red, green, blue), bitmap.GetPixel(0, 0));
        }
    }

    [Fact]
    public void PortableToneCurvesMatchWindowsAcrossBothHalvesOfTheRamp()
    {
        // Independent samples from System.Drawing.Common on Windows,
        // including both sides of the midpoint.
        int[] input = [0, 16, 32, 64, 96, 112, 127, 128, 144, 161, 192, 224, 255];
        Check(new ShadowCurveEffect(CurveChannel.Red, 37), [0, 32, 57, 89, 108, 118, 127, 128, 144, 161, 192, 224, 255]);
        Check(new ShadowCurveEffect(CurveChannel.Red, -74), [0, 3, 6, 17, 42, 82, 127, 128, 144, 161, 192, 224, 255]);
        Check(new HighlightCurveEffect(CurveChannel.Red, 100), [0, 16, 32, 64, 96, 112, 127, 128, 169, 232, 249, 254, 255]);
        Check(new HighlightCurveEffect(CurveChannel.Red, -74), [0, 16, 32, 64, 96, 112, 127, 128, 139, 147, 157, 172, 255]);
        Check(new ContrastCurveEffect(CurveChannel.Red, 100), [0, 0, 0, 4, 17, 27, 123, 132, 229, 240, 252, 255, 255]);

        void Check(ColorCurveEffect effect, int[] expected)
        {
            using (effect)
            using (var image = new Bitmap(256, 1))
            {
                for (int i = 0; i < 256; i++) image.SetPixel(i, 0, Color.FromArgb(135, i, 51, 72));
                image.ApplyPortable(effect, new Rectangle(0, 0, 256, 1));
                for (int i = 0; i < input.Length; i++)
                {
                    var actual = image.GetPixel(input[i], 0);
                    Assert.InRange(Math.Abs(actual.R - expected[i]), 0, 1);
                    Assert.Equal(Color.FromArgb(135, actual.R, 51, 72), actual);
                }
                for (int i = 1; i < 256; i++)
                    Assert.True(image.GetPixel(i, 0).R >= image.GetPixel(i - 1, 0).R);
            }
        }
    }

    [Fact]
    public void SpatialFiltersLimitTheirSourceAndWritesToTheSelectedArea()
    {
        foreach (bool portable in new[] { false, true })
        {
            using var image = new Bitmap(9, 9);
            using (var g = Graphics.FromImage(image)) g.Clear(Color.Black);
            image.SetPixel(4, 4, Color.White);
            var area = new Rectangle(3, 4, 1, 1);
            using var blur = new BlurEffect(2, false);
            if (portable) image.ApplyPortable(blur, area);
            else image.ApplyEffect(blur, area);
            Assert.Equal(0, image.GetPixel(3, 4).R);
            Assert.Equal(255, image.GetPixel(4, 4).R);
            area = new Rectangle(3, 4, 2, 1);
            if (portable) image.ApplyPortable(blur, area);
            else image.ApplyEffect(blur, area);
            Assert.InRange(image.GetPixel(3, 4).R, 1, 120);
            Assert.Equal(0, image.GetPixel(5, 4).R);
            Assert.InRange(image.GetPixel(4, 4).R, 121, 254);
            image.SetPixel(4, 4, Color.Gray);
            using var sharpen = new SharpenEffect(2, 100);
            if (portable) image.ApplyPortable(sharpen, new Rectangle(Point.Empty, image.Size));
            else image.ApplyEffect(sharpen);
            Assert.True(image.GetPixel(4, 4).R > 128);
        }
    }

    [Fact]
    public void LevelsColorBalanceAndTintsValidateParametersAndPreserveAlpha()
    {
        using var source = new Bitmap(1, 1);
        source.SetPixel(0, 0, Color.FromArgb(120, 50, 100, 150));
        using var balance = new ColorBalanceEffect(50, 0, -50);
        source.ApplyEffect(balance);
        Assert.Equal(Color.FromArgb(120, 75, 100, 75), source.GetPixel(0, 0));
        using var levels = new LevelsEffect(100, 50, 0);
        source.ApplyEffect(levels);
        Assert.Equal(Color.FromArgb(120, 138, 160, 138), source.GetPixel(0, 0));
        using var tint = new TintEffect(Color.Blue, 100);
        Assert.Equal(240, tint.Hue);
        source.ApplyEffect(tint);
        Assert.Equal(120, source.GetPixel(0, 0).A);
        Assert.True(source.GetPixel(0, 0).B > source.GetPixel(0, 0).R);
        Assert.Throws<ArgumentException>(() => new BrightnessContrastEffect(0, 101));
        Assert.Throws<ArgumentException>(() => new BlurEffect(257, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TintEffect(-1, 0));
    }
}
