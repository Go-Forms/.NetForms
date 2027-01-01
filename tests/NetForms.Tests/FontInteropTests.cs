using System.Drawing.Interop;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Xunit;

namespace NetForms.Tests;

public class FontInteropTests
{
    [Fact]
    public void LogFontHasInlineUnicodeNameAndRoundTripsFontStyle()
    {
        Assert.Equal(92, Marshal.SizeOf<LOGFONT>());
        Assert.Equal(23, Marshal.OffsetOf<LOGFONT>(nameof(LOGFONT.lfCharSet)).ToInt32());
        const FontStyle style = FontStyle.Bold | FontStyle.Italic | FontStyle.Underline | FontStyle.Strikeout;
        using var font = new Font("Arial", 12, style, GraphicsUnit.Point);
        font.ToLogFont(out var log);
        Assert.Equal(32, log.lfFaceName.Length);
        Assert.Equal("Arial", Name(log));
        Assert.Equal(-16, log.lfHeight);
        Assert.Equal(700, log.lfWeight);
        Assert.Equal(1, log.lfItalic);
        Assert.Equal(1, log.lfUnderline);
        Assert.Equal(1, log.lfStrikeOut);
        using var back = Font.FromLogFont(in log);
        Assert.Equal(GraphicsUnit.World, back.Unit);
        Assert.Equal(16f, back.Size);
        Assert.Equal(12f, back.SizeInPoints);
        Assert.Equal(style, back.Style);
        using var bitmap = new Bitmap(50, 30);
        bitmap.SetResolution(150, 120);
        using var g = Graphics.FromImage(bitmap);
        font.ToLogFont(out var mapped, g);
        Assert.Equal(-25, mapped.lfHeight);
        using var vertical = new Font("@Arial", 12);
        Assert.Equal("Arial", vertical.Name);
        Assert.Equal("@Arial", vertical.OriginalFontName);
        object boxed = new LOGFONT();
        vertical.ToLogFont(boxed);
        Assert.Equal("@Arial", Name((LOGFONT)boxed));
    }

    [Fact]
    public void FormattedClassAndNativeFontCanBeUsedInterchangeably()
    {
        using var font = new Font("Arial", 12, FontStyle.Italic, GraphicsUnit.Pixel);
        var legacy = new LegacyFont();
        font.ToLogFont(legacy);
        Assert.Equal("Arial", legacy.lfFaceName);
        Assert.Equal(-12, legacy.lfHeight);
        using var fromClass = Font.FromLogFont(legacy);
        Assert.True(fromClass.Italic);
        Assert.Equal(12, fromClass.Size);
        if (!OperatingSystem.IsWindows()) return;
        var handle = font.ToHfont();
        try
        {
            using var back = Font.FromHfont(handle);
            Assert.Equal(fromClass.Name, back.Name);
            Assert.Equal(fromClass.Style, back.Style);
            using var bitmap = new Bitmap(30, 30);
            using var g = Graphics.FromImage(bitmap);
            var dc = g.GetHdc();
            var old = SelectObject(dc, handle);
            try
            {
                using var selected = Font.FromHdc(dc);
                Assert.Equal(back, selected);
            }
            finally
            {
                SelectObject(dc, old);
                g.ReleaseHdc(dc);
            }
        }
        finally { DeleteObject(handle); }
    }

    [Fact]
    public void FontConvertersUseInstalledNamesAndExcludeDisplayUnits()
    {
        var converter = new FontConverter.FontNameConverter();
        var values = converter.GetStandardValues(null);
        Assert.NotEmpty(values);
        string first = Assert.IsType<string>(values[0]);
        Assert.Equal(first, converter.ConvertFromString(first));
        Assert.Equal("Missing font 1234", converter.ConvertFromString("Missing font 1234"));
        var units = new FontConverter.FontUnitConverter().GetStandardValues(null);
        Assert.DoesNotContain(GraphicsUnit.Display, units.Cast<GraphicsUnit>());
        using var empty = new PrivateFontCollection();
        Assert.Throws<ArgumentException>(() => new FontFamily(first, empty));
        using var installed = new InstalledFontCollection();
        using var family = new FontFamily(first, installed);
        Assert.True(family.GetEmHeight(FontStyle.Regular) > 0);
    }

    private static string Name(LOGFONT log) => log.lfFaceName.ToString().TrimEnd('\0');

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private class LegacyFont
    {
        public int lfHeight, lfWidth, lfEscapement, lfOrientation, lfWeight;
        public byte lfItalic, lfUnderline, lfStrikeOut, lfCharSet, lfOutPrecision, lfClipPrecision, lfQuality, lfPitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string lfFaceName = "";
    }

    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
}
