using System.Windows.Forms.VisualStyles;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using Xunit;

namespace NetForms.Tests;

public class ThemeRendererTests
{
    [Fact]
    public void VisualStyleRendererSharesTheControlThemeAndRestoresTheClip()
    {
        TestPlatform.Install();
        var renderer = new VisualStyleRenderer(VisualStyleElement.Button.PushButton.Hot);
        Assert.True(VisualStyleRenderer.IsSupported && VisualStyleInformation.IsEnabledByUser);
        Assert.Equal(("BUTTON", 1, 2), (renderer.Class, renderer.Part, renderer.State));
        Assert.False(VisualStyleRenderer.IsElementDefined(VisualStyleElement.CreateElement("Unknown", 1, 1)));
        Assert.Throws<ArgumentException>(() => renderer.SetParameters("BUTTON", 99, 2));
        Assert.Throws<InvalidEnumArgumentException>(() => renderer.GetColor((ColorProperty)(-1)));
        Assert.Equal(1, renderer.Part);
        var bounds = new Rectangle(5, 5, 80, 40);
        using var bmp = new Bitmap(100, 60);
        using var g = Graphics.FromImage(bmp);
        using var args = new PaintEventArgs(g, bounds);
        g.Clear(Color.Magenta);
        g.SetClip(new Rectangle(0, 0, 75, 58));
        renderer.DrawBackground(args, bounds, new Rectangle(40, 0, 60, 60));
        Assert.Equal(Color.Magenta.ToArgb(), bmp.GetPixel(10, 10).ToArgb());
        Assert.Equal(renderer.GetColor(ColorProperty.FillColor).ToArgb(), bmp.GetPixel(50, 25).ToArgb());
        Assert.Equal(Color.Magenta.ToArgb(), bmp.GetPixel(80, 10).ToArgb());
        Assert.Equal(new RectangleF(0, 0, 75, 58), g.ClipBounds);
        var content = renderer.GetBackgroundContentRectangle(g, bounds);
        Assert.Equal(new Rectangle(8, 8, 74, 34), content);
        Assert.Equal(bounds, renderer.GetBackgroundExtent(g, content));
        Assert.Equal(new Size(80, 40), renderer.GetPartSize(args, bounds, ThemeSizeType.Draw));
        var metrics = renderer.GetTextMetrics(g);
        Assert.Equal(metrics.Height, metrics.Descent + metrics.Ascent);
        Assert.True(metrics.AverageCharWidth > 0 && metrics.MaxCharWidth >= metrics.AverageCharWidth);
        var text = renderer.GetTextExtent(g, bounds, "Тест", TextFormatFlags.SingleLine);
        Assert.True(text.Width > 0 && text.Height > 0);
        Assert.Equal(bounds.Location, text.Location);
        renderer.DrawText(g, bounds, "Тест");
        renderer.SetParameters(VisualStyleElement.Button.CheckBox.CheckedNormal);
        Assert.Equal(new Size(13, 13), renderer.GetPartSize(g, bounds, ThemeSizeType.Draw));
        renderer.DrawBackground(g, new Rectangle(8, 8, 13, 13));
        Assert.NotEqual(Color.Magenta.ToArgb(), bmp.GetPixel(14, 14).ToArgb());
    }

    [Fact]
    public void NativeAndManagedRegionHolesRestrictHitTestingAndScansHonorTheTransform()
    {
        using var bmp = new Bitmap(100, 50);
        using var g = Graphics.FromImage(bmp);
        var renderer = new VisualStyleRenderer("button", 1, 1);
        var bounds = new Rectangle(5, 5, 80, 40);
        Assert.Equal(new Rectangle(7, 7, 78, 38), renderer.DrawEdge(g, bounds,
            Edges.Left | Edges.Top, EdgeStyle.Raised, EdgeEffects.FillInterior));
        Assert.Equal(HitTestCode.TopLeft, renderer.HitTestBackground(g, bounds, new Point(6, 6), HitTestOptions.ResizingBorder));
        Assert.Equal(HitTestCode.Client, renderer.HitTestBackground(g, bounds, new Point(30, 20), 0));
        using var region = renderer.GetBackgroundRegion(g, bounds);
        region.Exclude(new Rectangle(20, 15, 20, 10));
        Assert.Equal(HitTestCode.Nowhere, renderer.HitTestBackground(g, bounds, region, new Point(30, 20), 0));
        using var translation = new Matrix();
        translation.Translate(2, 3);
        var scans = region.GetRegionScans(translation);
        Assert.DoesNotContain(scans, r => r.Contains(32, 23));
        Assert.Contains(scans, r => r.Contains(86, 47));
        Assert.False(region.IsVisible(86, 47));
        if (!OperatingSystem.IsWindows()) return;
        g.TranslateTransform(2, 3);
        var handle = region.GetHrgn(g);
        try
        {
            Assert.NotEqual(IntPtr.Zero, handle);
            Assert.Equal(HitTestCode.Nowhere, renderer.HitTestBackground(g, bounds, handle, new Point(32, 23), 0));
            Assert.Equal(HitTestCode.Client, renderer.HitTestBackground(g, bounds, handle, new Point(21, 20), 0));
            using var copy = Region.FromHrgn(handle);
            Assert.Equal(new RectangleF(7, 8, 80, 40), copy.GetBounds(g));
            Assert.False(copy.IsVisible(32, 23));
            Assert.True(copy.IsVisible(21, 20));
        }
        finally { region.ReleaseHrgn(handle); }
    }

    [Fact]
    public void TabAndEditRenderersUseDifferentFacesAndHonorExplicitContentBounds()
    {
        Assert.True(TabRenderer.IsSupported && TextBoxRenderer.IsSupported);
        using var bmp = new Bitmap(160, 96);
        using var icon = new Bitmap(6, 6);
        using (var ink = Graphics.FromImage(icon)) ink.Clear(Color.Red);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Magenta);
            TabRenderer.DrawTabPage(g, new Rectangle(2, 25, 148, 32));
            TabRenderer.DrawTabItem(g, new Rectangle(2, 2, 70, 24), "Tab", Control.DefaultFont,
                icon, new Rectangle(7, 9, 6, 6), true, TabItemState.Selected);
            TabRenderer.DrawTabItem(g, new Rectangle(72, 2, 68, 23), TabItemState.Hot);
            TextBoxRenderer.DrawTextBox(g, new Rectangle(2, 60, 148, 32), "Test", Control.DefaultFont,
                new Rectangle(70, 63, 50, 25), TextFormatFlags.SingleLine, TextBoxState.Readonly);
        }
        Assert.Equal(Color.Red.ToArgb(), bmp.GetPixel(10, 11).ToArgb());
        Assert.Equal(bmp.GetPixel(12, 45).ToArgb(), bmp.GetPixel(12, 25).ToArgb());
        Assert.Equal(Theme.ButtonFaceHot.ToArgb(), bmp.GetPixel(78, 13).ToArgb());
        // The module fixes the rendered palette across platforms. The host's SystemColors can differ.
        int background = HermeticRendering.WindowsDefaultPalette[KnownColor.Control].ToArgb();
        Assert.Equal(background, bmp.GetPixel(10, 72).ToArgb());
        Assert.Contains(Enumerable.Range(70, 45), x => bmp.GetPixel(x, 71).ToArgb() != background);
        Assert.Equal(Color.Magenta.ToArgb(), bmp.GetPixel(155, 90).ToArgb());
    }

    [Fact]
    public void TrackBarTicksUseTwoPixelsAtEachPositionAndThumbPointsTowardTheTicks()
    {
        Assert.True(TrackBarRenderer.IsSupported);
        using var bmp = new Bitmap(65, 50);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Magenta);
            TrackBarRenderer.DrawHorizontalTicks(g, new Rectangle(5, 5, 21, 5), 7, EdgeStyle.Raised);
            TrackBarRenderer.DrawVerticalTicks(g, new Rectangle(30, 5, 4, 21), int.MaxValue, EdgeStyle.Etched);
            TrackBarRenderer.DrawHorizontalTicks(g, new Rectangle(40, 4, 1, 3), 1, EdgeStyle.Sunken);
            TrackBarRenderer.DrawVerticalTicks(g, new Rectangle(5, 15, 20, 20), 0, EdgeStyle.Raised);
            Assert.Equal(new Size(19, 11), TrackBarRenderer.GetLeftPointingThumbSize(g, TrackBarThumbState.Normal));
            var size = TrackBarRenderer.GetBottomPointingThumbSize(g, TrackBarThumbState.Pressed);
            Assert.Equal(new Size(11, 19), size);
            TrackBarRenderer.DrawBottomPointingThumb(g, new Rectangle(new Point(47, 5), size), TrackBarThumbState.Pressed);
        }
        bool Painted(int x, int y) => bmp.GetPixel(x, y).ToArgb() != Color.Magenta.ToArgb();
        Assert.Equal(new[] { 5, 6, 8, 9, 11, 12, 14, 15, 18, 19, 21, 22, 24, 25 },
            Enumerable.Range(0, 29).Where(x => Painted(x, 7)));
        Assert.Equal(Enumerable.Range(5, 21), Enumerable.Range(0, 50).Where(y => Painted(32, y)));
        Assert.True(Painted(40, 5));
        Assert.False(Painted(41, 5));
        Assert.False(Painted(6, 15));
        Assert.True(Painted(52, 22));
        Assert.False(Painted(47, 22));
    }
}
