using System;
using System.Drawing.Interop;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static System.Drawing.GdiPlusSession;

namespace System.Drawing;

public sealed partial class Font
{
    private const string GdiPlus = "gdiplus.dll";
    private const string Gdi32 = "gdi32.dll";

    internal static FontFamily[]? InstalledFamilies()
    {
        if (!OperatingSystem.IsWindows()) return null;
        using var session = new GdiPlusSession();
        if (GdipNewInstalledFontCollection(out var collection) != 0 ||
            GdipGetFontCollectionFamilyCount(collection, out int count) != 0 || count <= 0) return null;
        // The installed collection and the returned pointers belong to GDI+.
        // Only the managed names may outlive this session.
        var families = new IntPtr[count];
        if (GdipGetFontCollectionFamilyList(collection, count, families, out int found) != 0) return null;
        var result = new System.Collections.Generic.List<FontFamily>(found);
        for (int i = 0; i < found; i++)
            if (GdipGetFamilyName(families[i], out var family, 0) == 0 && family.ToString() is { Length: > 0 } name)
                result.Add(new FontFamily(name));
        return result.Count == 0 ? null : result.ToArray();
    }

    public void ToLogFont(object logFont) => StoreLogFont(logFont, GetLogFont(null));

    public void ToLogFont(object logFont, Graphics graphics)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        StoreLogFont(logFont, GetLogFont(graphics));
    }

    public void ToLogFont(out LOGFONT logFont) => logFont = GetLogFont(null);

    public void ToLogFont(out LOGFONT logFont, Graphics graphics)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        logFont = GetLogFont(graphics);
    }

    private LOGFONT GetLogFont(Graphics? graphics)
    {
        if (OperatingSystem.IsWindows() && TryGetWindowsFont(graphics, out var native)) return native;
        var world = graphics?.TransformElements ?? System.Numerics.Matrix3x2.Identity;
        float dpi = graphics?.DpiX ?? 96;
        float em = Unit is GraphicsUnit.World or GraphicsUnit.Pixel ? Size : SizeInPoints * dpi / 72;
        double scale = Math.Sqrt(world.M21 * world.M21 + world.M22 * world.M22);
        double angle = -Math.Atan2(world.M12, world.M11) * 1800 / Math.PI;
        int orientation = ((int)Math.Round(angle) % 3600 + 3600) % 3600;
        return new LOGFONT
        {
            Name = GdiVerticalFont ? "@" + Name : Name,
            lfHeight = -(int)Math.Round(em * scale),
            lfEscapement = orientation,
            lfOrientation = orientation,
            lfWeight = Bold ? 700 : 400,
            lfItalic = (byte)(Italic ? 1 : 0),
            lfUnderline = (byte)(Underline ? 1 : 0),
            lfStrikeOut = (byte)(Strikeout ? 1 : 0),
            lfCharSet = GdiCharSet
        };
    }

    // Use Windows' own font mapper for installed font metrics, locale-dependent
    // character sets and rotated text. Private Skia fonts use the portable path.
    private bool TryGetWindowsFont(Graphics? graphics, out LOGFONT result)
    {
        result = default;
        using var session = new GdiPlusSession();
        if (GdipCreateFontFamilyFromName(Name, IntPtr.Zero, out var family) != 0) return false;
        IntPtr font = default, image = default, context = default, matrix = default;
        try
        {
            if (GdipCreateFont(family, Size, Style, Unit, out font) != 0) return false;
            Check(GdipCreateBitmapFromScan0(1, 1, 0, Imaging.PixelFormat.Format32bppArgb, IntPtr.Zero, out image));
            Check(GdipBitmapSetResolution(image, graphics?.DpiX ?? 96, graphics?.DpiY ?? 96));
            Check(GdipGetImageGraphicsContext(image, out context));
            if (graphics != null)
            {
                var m = graphics.TransformElements;
                Check(GdipCreateMatrix2(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32, out matrix));
                Check(GdipSetWorldTransform(context, matrix));
                Check(GdipSetPageUnit(context, graphics.PageUnit));
                Check(GdipSetPageScale(context, graphics.PageScale));
            }
            Check(GdipGetLogFontW(font, context, out result));
            if (GdiVerticalFont && result.lfFaceName[0] != '@') result.Name = "@" + result.Name;
            if (result.lfCharSet == 0) result.lfCharSet = GdiCharSet;
            return true;
        }
        finally
        {
            if (matrix != IntPtr.Zero) GdipDeleteMatrix(matrix);
            if (context != IntPtr.Zero) GdipDeleteGraphics(context);
            if (image != IntPtr.Zero) GdipDisposeImage(image);
            if (font != IntPtr.Zero) GdipDeleteFont(font);
            GdipDeleteFontFamily(family);
        }
    }

    public IntPtr ToHfont()
    {
        GdiSurface.RequireWindows();
        ToLogFont(out var log);
        var handle = CreateFontIndirectW(in log);
        return handle != IntPtr.Zero ? handle : throw new System.ComponentModel.Win32Exception();
    }

    public static Font FromHfont(IntPtr hfont)
    {
        GdiSurface.RequireWindows();
        if (GetObjectW(hfont, Marshal.SizeOf<LOGFONT>(), out var log) != Marshal.SizeOf<LOGFONT>())
            throw new ArgumentException("Invalid font handle.");
        return FromLogFont(in log);
    }

    public static Font FromHdc(IntPtr hdc)
    {
        GdiSurface.RequireWindows();
        var font = GetCurrentObject(hdc, 6);
        if (font == IntPtr.Zero || GetObjectW(font, Marshal.SizeOf<LOGFONT>(), out var log) != Marshal.SizeOf<LOGFONT>())
            throw new ArgumentException("No font is selected in the device context.");
        return FromLogFont(in log, hdc);
    }

    public static Font FromLogFont(object lf) => FromLogFont(ReadLogFont(lf));
    public static Font FromLogFont(object lf, IntPtr hdc) => FromLogFont(ReadLogFont(lf), hdc);
    public static Font FromLogFont(in LOGFONT logFont) => FromLogFont(in logFont, IntPtr.Zero);

    public static Font FromLogFont(in LOGFONT logFont, IntPtr hdc)
    {
        var copy = logFont;
        string name = copy.Name;
        bool vertical = name.StartsWith('@');
        if (!OperatingSystem.IsWindows())
        {
            var style = (copy.lfWeight >= 700 ? FontStyle.Bold : 0) |
                        (copy.lfItalic != 0 ? FontStyle.Italic : 0) |
                        (copy.lfUnderline != 0 ? FontStyle.Underline : 0) |
                        (copy.lfStrikeOut != 0 ? FontStyle.Strikeout : 0);
            float em = copy.lfHeight == 0 ? 16 : Math.Abs((float)copy.lfHeight);
            return new Font(name.Length == 0 ? FontFamily.GenericSansSerif.Name : name,
                em, style, GraphicsUnit.World, copy.lfCharSet, vertical);
        }
        using var session = new GdiPlusSession();
        bool own = hdc == IntPtr.Zero;
        if (own) hdc = GdiSurface.GetDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        IntPtr font = default, family = default;
        try
        {
            Check(GdipCreateFontFromLogfontW(hdc, in logFont, out font));
            Check(GdipGetFamily(font, out family));
            Check(GdipGetFamilyName(family, out var familyName, 0));
            Check(GdipGetFontUnit(font, out var unit));
            Check(GdipGetFontSize(font, out var size));
            Check(GdipGetFontStyle(font, out var style));
            return new Font(familyName.ToString(), size, style, unit, copy.lfCharSet, vertical);
        }
        finally
        {
            if (family != IntPtr.Zero) GdipDeleteFontFamily(family);
            if (font != IntPtr.Zero) GdipDeleteFont(font);
            if (own) GdiSurface.ReleaseDC(IntPtr.Zero, hdc);
        }
    }

    // Older WinForms applications pass their own formatted LOGFONT class. Map
    // the documented fields rather than copying bytes into an arbitrary object.
    private static void StoreLogFont(object logFont, LOGFONT value)
    {
        ArgumentNullException.ThrowIfNull(logFont);
        if (logFont is LOGFONT) { Unsafe.Unbox<LOGFONT>(logFont) = value; return; }
        var target = logFont.GetType();
        var face = Field(target, "lfFaceName");
        foreach (var field in typeof(LOGFONT).GetFields())
        {
            var dest = Field(target, field.Name);
            dest.SetValue(logFont, Convert.ChangeType(field.GetValue(value), dest.FieldType));
        }
        face.SetValue(logFont, face.FieldType == typeof(char[]) ? value.lfFaceName.ToArray() : value.Name);
    }

    private static LOGFONT ReadLogFont(object lf)
    {
        ArgumentNullException.ThrowIfNull(lf);
        if (lf is LOGFONT typed) return typed;
        var type = lf.GetType();
        object boxed = new LOGFONT();
        foreach (var field in typeof(LOGFONT).GetFields())
        {
            var src = Field(type, field.Name);
            field.SetValue(boxed, Convert.ChangeType(src.GetValue(lf), field.FieldType));
        }
        var result = (LOGFONT)boxed;
        result.Name = Field(type, "lfFaceName").GetValue(lf) switch
        {
            char[] chars => new string(chars).TrimEnd('\0'),
            string name => name,
            null => "",
            _ => throw new ArgumentException("Invalid LOGFONT face name.")
        };
        return result;
    }

    private static FieldInfo Field(Type type, string name) =>
        type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.IgnoreCase)
        ?? throw new ArgumentException("A formatted LOGFONT instance is required.");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct FamilyName
    {
        private fixed char _text[32];
        public override string ToString()
        {
            var text = MemoryMarshal.CreateSpan(ref _text[0], 32);
            int length = text.IndexOf('\0');
            return text[..(length < 0 ? text.Length : length)].ToString();
        }
    }

    [DllImport(Gdi32, SetLastError = true)] private static extern IntPtr CreateFontIndirectW(in LOGFONT log);
    [DllImport(Gdi32)] private static extern int GetObjectW(IntPtr handle, int size, out LOGFONT log);
    [DllImport(Gdi32)] private static extern IntPtr GetCurrentObject(IntPtr dc, int type);
    [DllImport(GdiPlus, CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GdipCreateFontFamilyFromName(string name, IntPtr collection, out IntPtr family);
    [DllImport(GdiPlus)] private static extern int GdipCreateFont(IntPtr family, float size, FontStyle style, GraphicsUnit unit, out IntPtr font);
    [DllImport(GdiPlus)] private static extern int GdipDeleteFont(IntPtr font);
    [DllImport(GdiPlus)] private static extern int GdipDeleteFontFamily(IntPtr family);
    [DllImport(GdiPlus)] private static extern int GdipCreateBitmapFromScan0(int w, int h, int stride, Imaging.PixelFormat format, IntPtr data, out IntPtr bitmap);
    [DllImport(GdiPlus)] private static extern int GdipDisposeImage(IntPtr image);
    [DllImport(GdiPlus)] private static extern int GdipBitmapSetResolution(IntPtr bitmap, float x, float y);
    [DllImport(GdiPlus)] private static extern int GdipGetImageGraphicsContext(IntPtr image, out IntPtr context);
    [DllImport(GdiPlus)] private static extern int GdipDeleteGraphics(IntPtr graphics);
    [DllImport(GdiPlus)] private static extern int GdipCreateMatrix2(float xx, float xy, float yx, float yy, float tx, float ty, out IntPtr matrix);
    [DllImport(GdiPlus)] private static extern int GdipDeleteMatrix(IntPtr matrix);
    [DllImport(GdiPlus)] private static extern int GdipSetWorldTransform(IntPtr graphics, IntPtr matrix);
    [DllImport(GdiPlus)] private static extern int GdipSetPageUnit(IntPtr graphics, GraphicsUnit unit);
    [DllImport(GdiPlus)] private static extern int GdipSetPageScale(IntPtr graphics, float scale);
    [DllImport(GdiPlus)] private static extern int GdipGetLogFontW(IntPtr font, IntPtr graphics, out LOGFONT log);
    [DllImport(GdiPlus)] private static extern int GdipCreateFontFromLogfontW(IntPtr dc, in LOGFONT log, out IntPtr font);
    [DllImport(GdiPlus)] private static extern int GdipGetFamily(IntPtr font, out IntPtr family);
    [DllImport(GdiPlus)] private static extern int GdipGetFamilyName(IntPtr family, out FamilyName name, ushort language);
    [DllImport(GdiPlus)] private static extern int GdipGetFontStyle(IntPtr font, out FontStyle style);
    [DllImport(GdiPlus)] private static extern int GdipGetFontSize(IntPtr font, out float size);
    [DllImport(GdiPlus)] private static extern int GdipGetFontUnit(IntPtr font, out GraphicsUnit unit);
    [DllImport(GdiPlus)] private static extern int GdipNewInstalledFontCollection(out IntPtr collection);
    [DllImport(GdiPlus)] private static extern int GdipGetFontCollectionFamilyCount(IntPtr collection, out int count);
    [DllImport(GdiPlus)] private static extern int GdipGetFontCollectionFamilyList(IntPtr collection, int count,
        [Out] IntPtr[] families, out int found);
}
