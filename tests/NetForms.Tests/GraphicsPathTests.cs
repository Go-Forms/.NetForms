using System.Drawing.Drawing2D;
using Xunit;

namespace NetForms.Tests;

public class GraphicsPathTests
{
    [Fact]
    public void SpanPrimitivesAndRoundedRectanglesPaintInsideTheirBounds()
    {
        using var bitmap = new Bitmap(100, 100);
        using var g = Graphics.FromImage(bitmap);
        ReadOnlySpan<RectangleF> rects = stackalloc RectangleF[] { new(5, 6, 9, 8), new(20, 20, 20, 10) };
        g.FillRectangles(Brushes.Blue, rects);
        g.DrawRectangles(Pens.Red, rects);
        Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(7, 8).ToArgb());
        Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(20, 22).ToArgb());
        ReadOnlySpan<Point> polygon = stackalloc Point[] { new(10, 50), new(30, 50), new(20, 80) };
        g.FillPolygon(Brushes.Orange, polygon);
        g.DrawPolygon(Pens.Red, polygon);
        Assert.Equal(Color.Orange.ToArgb(), bitmap.GetPixel(20, 55).ToArgb());
        var rect = new Rectangle(52, 50, 36, 34);
        var radius = new Size(14, 14);
        g.FillRoundedRectangle(Brushes.Green, rect, radius);
        g.DrawRoundedRectangle(Pens.Blue, rect, radius);
        Assert.Equal(0, bitmap.GetPixel(52, 50).A);
        Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(70, 50).ToArgb());
        Assert.Equal(Color.Green.ToArgb(), bitmap.GetPixel(70, 60).ToArgb());
    }

    [Fact]
    public void PageUnitsConvertUsingBitmapDpiWithoutChangingWorldTransformOrPhysicalClip()
    {
        using var image = new Bitmap(240, 120);
        image.SetResolution(150, 120);
        using var g = Graphics.FromImage(image);
        using var second = new Bitmap(5, 5, g);
        Assert.Equal(150, second.HorizontalResolution);
        Assert.Equal(120, second.VerticalResolution);
        g.TranslateTransform(3, 4);
        g.SetClip(new Rectangle(0, 0, 20, 20));
        g.PageScale = 2;
        var saved = g.Save();
        g.PageUnit = GraphicsUnit.Pixel;
        Assert.Equal(new RectangleF(-1.5f, -2, 10, 10), g.ClipBounds);
        g.FillRectangle(Brushes.Red, 0, 0, 12, 12);
        Assert.Equal(0, image.GetPixel(5, 8).A);
        Assert.Equal(Color.Red.ToArgb(), image.GetPixel(6, 8).ToArgb());
        Assert.Equal(0, image.GetPixel(23, 8).A);
        g.PageUnit = GraphicsUnit.Inch;
        Span<PointF> pts = stackalloc PointF[] { new(2, 1) };
        g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, pts);
        Assert.Equal(new PointF(1500, 1200), pts[0]);
        g.TransformPoints(CoordinateSpace.Page, CoordinateSpace.Device, pts);
        Assert.Equal(5f, pts[0].X, 4);
        Assert.Equal(5f, pts[0].Y, 4);
        Assert.Equal(3, g.Transform.OffsetX);
        g.Restore(saved);
        Assert.Equal(GraphicsUnit.Display, g.PageUnit);
        Assert.Equal(2f, g.PageScale);
        Assert.Equal(new RectangleF(0, 0, 20, 20), g.ClipBounds);
        Assert.Throws<ArgumentException>(() => g.PageUnit = GraphicsUnit.World);
        Assert.Throws<ArgumentException>(() => g.PageScale = 0);
    }

    [Fact]
    public void IteratorHasIndependentFigureAndMarkerPositionsAndOverlappingTypeRuns()
    {
        using var path = new GraphicsPath();
        path.AddLine(0, 0, 10, 10);
        path.SetMarkers();
        path.AddBezier(10, 10, 20, 20, 30, 40, 50, 40);
        path.AddLine(50, 40, 40, 5);
        path.CloseFigure();
        path.AddRectangle(new Rectangle(5, 6, 40, 10));
        path.SetMarkers();
        path.AddLine(200, 20, 210, 10);
        using var it = new GraphicsPathIterator(path);
        Assert.Equal(12, it.Count);
        Assert.Equal(3, it.SubpathCount);
        Assert.True(it.HasCurve());
        Assert.Equal(0, it.NextPathType(out _, out _, out _));
        Assert.Equal(6, it.NextSubpath(out int f, out int l, out bool closed));
        Assert.Equal((0, 5, true), (f, l, closed));
        foreach (var run in new[] { (1, 0, 1), (3, 1, 4), (1, 4, 5) })
        {
            Assert.Equal(run.Item3 - run.Item2 + 1, it.NextPathType(out byte type, out int start, out int end));
            Assert.Equal(run, ((int)type, start, end));
        }
        Assert.Equal(0, it.NextPathType(out _, out _, out _));
        using var part = new GraphicsPath(FillMode.Winding);
        Assert.Equal(4, it.NextSubpath(part, out closed));
        Assert.True(closed);
        Assert.Equal(FillMode.Winding, part.FillMode);
        Assert.Equal(new byte[] { 0, 1, 1, 161 }, part.PathTypes);
        Assert.Equal(2, it.NextMarker(part));
        Assert.Equal(new byte[] { 0, 33 }, part.PathTypes);
        Assert.Equal(8, it.NextMarker(out f, out l));
        Assert.Equal((2, 9), (f, l));
        Assert.Equal(2, it.NextMarker(part));
        Assert.Equal(2, it.NextSubpath(part, out closed));
        Assert.False(closed);
        Assert.Equal(0, it.NextMarker(part));
        path.ClearMarkers();
        it.Rewind();
        Assert.Equal(12, it.NextMarker(out _, out _));
        Assert.Equal(0, it.NextMarker(out _, out _));
    }

    [Fact]
    public void MarkersSurviveJoiningCloningReversingAndSpanRoundtrip()
    {
        using var first = new GraphicsPath();
        first.AddLine(0, 0, 10, 20);
        first.SetMarkers();
        using var second = new GraphicsPath();
        second.AddLine(10, 20, 30, 40);
        second.SetMarkers();
        first.AddPath(second, true);
        first.AddLine(30, 40, 50, 60);
        first.CloseFigure();
        Span<PointF> pts = stackalloc PointF[4];
        Span<byte> types = stackalloc byte[5];
        types.Fill(99);
        Assert.Equal(4, first.GetPathPoints(pts));
        Assert.Equal(4, first.GetPathTypes(types));
        Assert.Equal(new byte[] { 0, 33, 33, 129, 99 }, types.ToArray());
        using var copy = new GraphicsPath(pts, types[..4]);
        copy.Reverse();
        Assert.Equal(new byte[] { 32, 33, 1, 129 }, copy.PathTypes);
        copy.Reverse();
        Assert.Equal(first.PathTypes, copy.PathTypes);
        Assert.Equal(first.PathPoints, copy.PathPoints);
        using var iter = new GraphicsPathIterator(copy);
        var buffer = new PointF[4];
        var flags = new byte[4];
        Assert.Equal(4, iter.Enumerate(ref buffer, ref flags));
        Assert.Equal(0, iter.Enumerate(buffer, flags));
        Assert.Equal(2, iter.CopyData(buffer, flags, 1, 2));
        Assert.Equal(new PointF(10, 20), buffer[0]);
        Assert.Equal(new PointF(30, 40), buffer[1]);
        Assert.Throws<ArgumentException>(() => iter.CopyData(buffer, flags, 0, 4));
        Assert.Throws<ArgumentException>(() => iter.CopyData(buffer, new byte[3], 0, 1));
    }

    [Fact]
    public void RoundedRectangleAndEllipticArcExposeCubicControlPoints()
    {
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(new Rectangle(1, 2, 20, 10), new Size(4, 3));
        Assert.Equal(22, path.PointCount);
        Assert.Equal(new PointF(19, 2), path.PathPoints[0]);
        Assert.Equal(new PointF(21, 3.5f), path.PathPoints[3]);
        Assert.Equal(new PointF(3, 2), path.GetLastPoint());
        Assert.Equal(131, path.PathTypes[^1]);
        Assert.False(path.IsVisible(1, 2));
        Assert.True(path.IsVisible(4, 4));
        path.Reset();
        path.AddArc(new Rectangle(0, 0, 40, 20), 30, 70);
        Assert.Equal(new byte[] { 0, 3, 3, 3 }, path.PathTypes);
        Assert.Equal(33.093f, path.PathPoints[0].X, 2);
        Assert.Equal(17.559f, path.PathPoints[0].Y, 2);
        Assert.Equal(18.244f, path.GetLastPoint().X, 2);
        Assert.Throws<ArgumentException>(() => path.AddRoundedRectangle(new Rectangle(0, 0, 10, 10), Size.Empty));
    }

    [Fact]
    public void WarpMapsCornersAndAppliesMatrixAfterProjection()
    {
        PointF[] destination = [new(2, 1), new(82, 1), new(2, 41), new(62, 41)];
        using var path = new GraphicsPath();
        path.AddLines(new PointF[] { new(0, 0), new(50, 0), new(100, 0), new(50, 50), new(0, 100), new(100, 100) });
        var rect = new RectangleF(0, 0, 100, 100);
        using var bilinear = (GraphicsPath)path.Clone();
        using var affine = (GraphicsPath)path.Clone();
        path.Warp(destination, rect);
        Assert.Equal(36.28571f, path.PathPoints[3].X, 3);
        Assert.Equal(23.85714f, path.PathPoints[3].Y, 3);
        Assert.Equal(destination[^1], path.GetLastPoint());
        bilinear.Warp(destination.AsSpan(), rect, warpMode: WarpMode.Bilinear);
        Assert.Contains(new PointF(37, 21), bilinear.PathPoints);
        Assert.Contains(new PointF(18.25f, 31), bilinear.PathPoints);
        using var m = new Matrix(2, 0, 0, 2, 10, 5);
        affine.Warp(destination.AsSpan(0, 3), rect, m);
        Assert.Equal(new PointF(14, 7), affine.PathPoints[0]);
        Assert.Equal(new PointF(174, 87), affine.GetLastPoint());
    }

    [Fact]
    public void HitTestingUsesUpdatedFlattenedGeometryAndDeviceRoundingWithoutClipping()
    {
        using var path = new GraphicsPath();
        path.AddEllipse(0, 0, 40, 20);
        Assert.False(path.IsVisible(8, 2));
        Assert.True(path.IsVisible(9, 2));
        using var translate = new Matrix(1, 0, 0, 1, 100, 0);
        path.Transform(translate);
        Assert.False(path.IsVisible(9, 2));
        Assert.True(path.IsVisible(109, 2));
        path.Reset();
        path.AddRectangle(new Rectangle(5, 6, 40, 15));
        using var image = new Bitmap(30, 40);
        using var g = Graphics.FromImage(image);
        g.SetClip(new Rectangle(5, 6, 2, 3));
        g.TranslateTransform(20, 2);
        g.ScaleTransform(2, 3);
        Assert.True(path.IsVisible(4.6f, 7));
        Assert.False(path.IsVisible(4.6f, 7, g));
        Assert.True(path.IsVisible(44.6f, 7, g));
        Assert.False(path.IsVisible(45, 7, g));
        Assert.True(path.IsOutlineVisible(4.4f, 12, Pens.Red, g));
        Assert.False(path.IsOutlineVisible(5.3f, 12, Pens.Red, g));
    }
}
