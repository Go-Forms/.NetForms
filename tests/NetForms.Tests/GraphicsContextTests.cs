using System.Drawing.Drawing2D;
using System.Numerics;
using Xunit;

namespace NetForms.Tests;

public class GraphicsContextTests
{
    [Fact]
    public void RegionDataIsInterchangeableWithGdiPlusAndIndependentOfTheSourceRegion()
    {
        // Generated on Windows by System.Drawing.Common 10.0.
        const string cut = "4C00000001F5B5FE0210C0DB040000000200000004000000000000100000A0400000C040000020420000F041"
            + "0000001000002041000030410000A0400000E0400000001000007042000020420000304100003041";
        const string compact = "30000000900A17D20210C0DB0000000001000010200000000210C0DB0400000000400000010002001F0002001F002A0001002A0000010181";
        using var bitmap = new Bitmap(95, 65);
        using var g = Graphics.FromImage(bitmap);
        using var original = new Region(new Rectangle(5, 6, 40, 30));
        var data = original.GetRegionData();
        Assert.Equal("1C000000655AE8EE0210C0DB00000000000000100000A0400000C040000020420000F041", Convert.ToHexString(data.Data));
        original.Exclude(new Rectangle(10, 11, 5, 7));
        original.Union(new Rectangle(60, 40, 11, 11));
        Assert.Equal(cut, Convert.ToHexString(original.GetRegionData().Data));
        data.Data = Convert.FromHexString(cut);
        using var restored = new Region(data);
        Assert.True(restored.Equals(original, g));
        Assert.False(restored.IsVisible(12, 14));
        Assert.True(restored.IsVisible(61, 43));
        Assert.Equal(new RectangleF(5, 6, 66, 45), restored.GetBounds(g));
        data.Data = Convert.FromHexString(compact);
        using var rect = new Region(data);
        Assert.Equal(new RectangleF(1, 2, 30, 40), rect.GetBounds(g));
        data.Data[^1] ^= 0x80;
        Assert.Throws<ArgumentException>(() => new Region(data));
        Assert.Equal(compact, Convert.ToHexString(rect.GetRegionData().Data));
        Assert.Throws<InvalidOperationException>(() => rect.Union(rect));
    }

    [Fact]
    public void CombinedRegionPreservesBezierCurvesWhenClonedSerializedAndScaled()
    {
        using var bitmap = new Bitmap(95, 65);
        using var g = Graphics.FromImage(bitmap);
        using var path = new GraphicsPath();
        path.AddEllipse(5, 1, 7, 9);
        Assert.Equal(13, path.PointCount);
        var bounds = new RectangleF(1.25f, 2.25f, 30, 40);
        using var source = new Region(bounds);
        Assert.Equal(bounds, source.GetBounds(g));
        Assert.False(source.IsVisible(1.3f, 3f));
        Assert.True(source.IsVisible(1.5f, 3f));
        source.Exclude(path);
        path.Reset();
        using var clone = source.Clone();
        source.MakeEmpty();
        using (var empty = new Region(source.GetRegionData())) Assert.True(empty.IsEmpty(g));
        source.MakeInfinite();
        using (var all = new Region(source.GetRegionData())) Assert.True(all.IsInfinite(g));
        var bytes = clone.GetRegionData();
        Assert.Equal(180, bytes.Data.Length);
        using var restored = new Region(bytes);
        restored.Translate(2.25f, 1.25f);
        Assert.Equal(new RectangleF(4, 4, 30, 40), restored.GetBounds(g));
        using var scale = new Matrix(6, 0, 0, 4, 0, 0);
        restored.Transform(scale);
        using var expected = new Region(new RectangleF(21, 14, 180, 160));
        path.AddEllipse(43.5f, 9, 42, 36);
        expected.Exclude(path);
        Assert.True(restored.Equals(expected, g));
        Assert.False(restored.IsVisible(60, 22));
        Assert.True(restored.IsVisible(25, 16));
        Assert.False(clone.IsVisible(8, 6));
    }

    [Fact]
    public void LogicalClipAndVisibleClipStayDistinctAcrossExcludeTranslateAndNestedRestores()
    {
        using var bmp = new Bitmap(95, 65);
        using var g = Graphics.FromImage(bmp);
        using (var region = g.Clip) Assert.True(region.IsInfinite(g));
        Assert.Equal(new RectangleF(0, 0, 95, 65), g.VisibleClipBounds);
        g.SetClip(new Rectangle(5, 5, 120, 40));
        Assert.Equal(new RectangleF(5, 5, 120, 40), g.ClipBounds);
        Assert.Equal(new RectangleF(5, 5, 90, 40), g.VisibleClipBounds);
        g.ExcludeClip(new Rectangle(12, 12, 20, 20));
        var state = g.Save();
        g.SetClip(new Rectangle(14, 14, 30, 30));
        var inner = g.Save();
        g.TranslateTransform(3, 2);
        Assert.Equal(new RectangleF(11, 12, 30, 30), g.ClipBounds);
        g.ResetClip();
        g.Restore(inner);
        Assert.Equal(new RectangleF(14, 14, 30, 30), g.ClipBounds);
        Assert.True(g.IsVisible(20, 20));
        g.Restore(state);
        Assert.False(g.IsVisible(20, 20));
        Assert.False(g.IsVisible(13, 14, 5, 7));
        Assert.False(g.IsVisible(120, 20));
        g.FillRectangle(Brushes.Beige, 0, 0, bmp.Width, bmp.Height);
        Assert.Equal(0, bmp.GetPixel(20, 20).A);
        Assert.Equal(Color.Beige.ToArgb(), bmp.GetPixel(10, 10).ToArgb());
        g.TranslateTransform(10, 20);
        g.ScaleTransform(2, 2);
        g.TranslateClip(3, 4);
        Assert.Equal(new RectangleF(.5f, -3.5f, 60, 20), g.ClipBounds);
        Assert.Equal(new RectangleF(.5f, -3.5f, 42, 20), g.VisibleClipBounds);
        g.ResetTransform();
        Assert.Equal(new RectangleF(11, 13, 120, 40), g.ClipBounds);
        g.SetClip(new Rectangle(110, 110, 30, 30));
        Assert.False(g.IsClipEmpty);
        Assert.True(g.IsVisibleClipEmpty);
    }

    [Fact]
    public void ResettingTheClipInsideAContainerDoesNotRemoveTheParentsClip()
    {
        using var bmp = new Bitmap(100, 100);
        using var g = Graphics.FromImage(bmp);
        g.SetClip(new Rectangle(5, 5, 80, 40));
        g.TransformElements = Matrix3x2.CreateTranslation(3, 5);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.RenderingOrigin = new Point(4, 7);
        g.CompositingMode = CompositingMode.SourceCopy;
        var container = g.BeginContainer();
        Assert.True(g.TransformElements.IsIdentity);
        Assert.Equal(new RectangleF(2, 0, 80, 40), g.VisibleClipBounds);
        g.TranslateTransform(3, 6);
        g.GetContextInfo(out var offset);
        Assert.Equal(new PointF(6, 11), offset);
        g.SetClip(new Rectangle(0, 0, 1, 1));
        g.ResetClip();
        g.ResetTransform();
        g.RenderingOrigin = Point.Empty;
        g.FillRectangle(Brushes.Beige, 0, 0, 100, 100);
        Assert.Equal(0, bmp.GetPixel(4, 10).A);
        Assert.Equal(Color.Beige.ToArgb(), bmp.GetPixel(5, 10).ToArgb());
        g.EndContainer(container);
        Assert.Equal(SmoothingMode.AntiAlias, g.SmoothingMode);
        Assert.Equal(CompositingMode.SourceCopy, g.CompositingMode);
        Assert.Equal(new Point(4, 7), g.RenderingOrigin);
        Assert.Equal(Matrix3x2.CreateTranslation(3, 5), g.TransformElements);
        Assert.Equal(new RectangleF(2, 0, 80, 40), g.ClipBounds);
        g.GetContextInfo(out var restored, out var clip);
        using (clip) Assert.Equal(g.ClipBounds, clip!.GetBounds(g));
        Assert.Equal(new PointF(3, 5), restored);
        g.ResetClip();
        Assert.True(g.IsVisible(1, 1));
    }

    [Fact]
    public void AClipCopiedFromAnotherGraphicsKeepsHolesWhenCombined()
    {
        using var a = new Bitmap(70, 50);
        using var b = new Bitmap(70, 50);
        using var source = Graphics.FromImage(a);
        using var dest = Graphics.FromImage(b);
        source.SetClip(new Rectangle(1, 2, 30, 40));
        using var hole = new GraphicsPath();
        hole.AddEllipse(5, 5, 14, 14);
        source.SetClip(hole, CombineMode.Exclude);
        dest.SetClip(source);
        source.ResetClip();
        dest.SetClip(new Rectangle(35, 10, 15, 15), CombineMode.Union);
        Assert.True(dest.IsVisible(44, 14));
        Assert.True(dest.IsVisible(4, 12));
        Assert.False(dest.IsVisible(12, 12));
        dest.SetClip(new Rectangle(10, 10, 5, 5), CombineMode.Xor);
        Assert.True(dest.IsVisible(12, 12));
        Assert.False(dest.IsVisible(8, 12));
        dest.FillRectangle(Brushes.Red, 0, 0, 70, 50);
        Assert.Equal(0, b.GetPixel(8, 12).A);
        Assert.Equal(Color.Red.ToArgb(), b.GetPixel(12, 12).ToArgb());
    }
}
