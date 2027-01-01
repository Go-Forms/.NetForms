using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace NetForms.Tests;

public class ImagingAdjustmentTests
{
    private static Color Apply(ImageAttributes attributes, Color color)
    {
        using var source = new Bitmap(1, 1);
        source.SetPixel(0, 0, color);
        using var output = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(output);
        graphics.DrawImage(source, new Rectangle(0, 0, 1, 1), 0, 0, 1, 1, GraphicsUnit.Pixel, attributes);
        return output.GetPixel(0, 0);
    }

    [Fact]
    public void AlternateGrayMatrixAndRemapsAreSnapshotsScopedToTheTargetKind()
    {
        var matrix = new ColorMatrix { Matrix00 = 0, Matrix21 = 1, Matrix41 = .2f };
        var gray = new ColorMatrix { Matrix11 = 0, Matrix22 = 0 };
        using var attrs = new ImageAttributes();
        attrs.SetColorMatrix(matrix, ColorMatrixFlag.SkipGrays);
        Assert.Equal(Color.Gray.ToArgb(), Apply(attrs, Color.Gray).ToArgb());
        attrs.SetColorMatrices(matrix, gray, ColorMatrixFlag.AltGrays);
        gray.Matrix22 = 1;
        matrix.Matrix00 = 1;
        Assert.Equal(Color.FromArgb(128, 0, 0), Apply(attrs, Color.Gray));
        Assert.Equal(Color.FromArgb(0, 51, 0), Apply(attrs, Color.Red));
        Assert.Equal(Color.Red.ToArgb(), Apply(attrs, Color.Transparent).ToArgb());
        attrs.SetGamma(2);
        Assert.Equal(Color.FromArgb(64, 0, 0), Apply(attrs, Color.Gray));
        attrs.ClearColorMatrix();
        attrs.SetRemapTable((Color.Red, Color.Gray), (Color.Blue, Color.Lime));
        attrs.SetBrushRemapTable((Color.Red, Color.Blue));
        using var clone = (ImageAttributes)attrs.Clone();
        attrs.SetThreshold(.4f, ColorAdjustType.Bitmap);
        attrs.ClearThreshold(ColorAdjustType.Bitmap);
        Assert.Equal(Color.Red.ToArgb(), Apply(attrs, Color.Red).ToArgb());
        Assert.Equal(Color.FromArgb(64, 64, 64), Apply(clone, Color.Red));
        var palette = new ColorPalette(Color.Red, Color.White);
        attrs.GetAdjustedPalette(palette, ColorAdjustType.Brush);
        Assert.Equal(Color.Blue.ToArgb(), palette.Entries[0].ToArgb());
        Assert.Throws<ArgumentException>(() => attrs.SetGamma(0));
        Assert.Throws<ArgumentException>(() => attrs.SetColorMatrix(matrix, ColorMatrixFlag.AltGrays));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ColorMatrix(new float[24]));
        var values = new float[25];
        values[21] = .25f;
        Assert.Equal(.25f, new ColorMatrix(values).Matrix41);
    }

    [Fact]
    public void GammaAndColorChannelsPreserveAlphaAndUseTheWindowsRoundingRule()
    {
        using var attrs = new ImageAttributes();
        attrs.SetGamma(2f);
        var color = Color.FromArgb(120, 70, 130, 220);
        Assert.Equal(Color.FromArgb(120, 19, 65, 189), Apply(attrs, color));
        attrs.ClearGamma();
        attrs.SetOutputChannel(ColorChannelFlag.ColorChannelK);
        var black = Apply(attrs, Color.Black);
        Assert.Equal(Color.Black.ToArgb(), black.ToArgb());
        Assert.Equal(Color.White.ToArgb(), Apply(attrs, Color.White).ToArgb());
        var gray = Apply(attrs, color);
        Assert.Equal(120, gray.A);
        Assert.Equal(gray.R, gray.G);
        Assert.Equal(gray.G, gray.B);
        attrs.ClearOutputChannel();
        Assert.Equal(Color.FromArgb(120, 70, 129, 221), Apply(attrs, color));
    }

    [Fact]
    public void SourceUnitsAndPhysicalImageSizeIncludeDpiAndTheDestinationPageUnit()
    {
        using var source = new Bitmap(24, 12);
        source.SetResolution(48, 24);
        using (var draw = Graphics.FromImage(source)) draw.Clear(Color.Red);
        using var target = new Bitmap(80, 80);
        using var g = Graphics.FromImage(target);
        g.DrawImage(source, 0, 0);
        Assert.Equal(255, target.GetPixel(47, 47).A);
        Assert.Equal(0, target.GetPixel(48, 48).A);
        g.Clear(Color.Transparent);
        g.DrawImage(source, new RectangleF(0, 0, 48, 48), new RectangleF(0, 0, 1, 1), GraphicsUnit.Inch);
        Assert.Equal(255, target.GetPixel(23, 23).A);
        Assert.Equal(0, target.GetPixel(23, 24).A);
        g.PageUnit = GraphicsUnit.Point;
        g.DrawImageUnscaled(source, 0, 0);
        Assert.Equal(255, target.GetPixel(47, 47).A);
        Assert.Equal(0, target.GetPixel(48, 48).A);
        Assert.Throws<ArgumentException>(() => g.DrawImage(source, new Rectangle(0, 0, 1, 1), 0, 0, 1, 1, GraphicsUnit.World));
    }

    [Fact]
    public void MirroredTilingAndAbortCallbackWorkInTheThreePointOverload()
    {
        using var source = new Bitmap(2, 1);
        source.SetPixel(0, 0, Color.Red);
        source.SetPixel(1, 0, Color.Blue);
        using var target = new Bitmap(8, 1);
        using var g = Graphics.FromImage(target);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        using var attrs = new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipX);
        Point[] corners = [new(0, 0), new(8, 0), new(0, 1)];
        var area = new Rectangle(-2, 0, 8, 1);
        int value = 0;
        g.DrawImage(source, corners, area, GraphicsUnit.Pixel, attrs, data => { value = (int)data; return true; }, 19);
        Assert.Equal(19, value);
        Assert.Equal(0, target.GetPixel(0, 0).A);
        g.DrawImage(source, corners, area, GraphicsUnit.Pixel, attrs);
        Assert.Equal([255, 0, 0, 255, 255, 0, 0, 255], Enumerable.Range(0, 8).Select(x => (int)target.GetPixel(x, 0).B));
        attrs.SetWrapMode(WrapMode.Clamp, Color.Lime);
        g.DrawImage(source, corners, area, GraphicsUnit.Pixel, attrs);
        Assert.Equal(Color.Lime.ToArgb(), target.GetPixel(0, 0).ToArgb());
        Assert.Equal(Color.Red.ToArgb(), target.GetPixel(2, 0).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(3, 0).ToArgb());
    }
}
