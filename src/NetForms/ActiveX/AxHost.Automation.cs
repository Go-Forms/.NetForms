using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace System.Windows.Forms;

public abstract partial class AxHost
{
    protected static Color GetColorFromOleColor(uint color) => ColorTranslator.FromOle(unchecked((int)color));
    protected static uint GetOleColorFromColor(Color color) => unchecked((uint)ColorTranslator.ToOle(color));
    protected static double GetOADateFromTime(DateTime time) => time.ToOADate();
    protected static DateTime GetTimeFromOADate(double date) => DateTime.FromOADate(date);

    protected static object? GetIPictureFromPicture(Image? image) => Picture(image, false);
    protected static object? GetIPictureDispFromPicture(Image? image) => Picture(image, true);
    protected static object? GetIPictureFromCursor(Cursor? cursor) => Picture(cursor, false);
    protected static object? GetIFontFromFont(Font? font) => OleFont(font, false);
    protected static object? GetIFontDispFromFont(Font? font) => OleFont(font, true);

    private static object? Picture(object? input, bool dispatch)
    {
        if (input == null) return null;
#if !NETFORMS_EXTERNAL_HOST
        if (OperatingSystem.IsWindows()) return Automation.Picture(input, dispatch);
#endif
        return input;
    }

    private static object? OleFont(Font? font, bool dispatch)
    {
        if (font == null) return null;
#if !NETFORMS_EXTERNAL_HOST
        if (OperatingSystem.IsWindows()) return Automation.ConvertFont(font, dispatch);
#endif
        return font;
    }

    protected static Image? GetPictureFromIPicture(object? picture)
    {
        if (picture == null) return null;
        if (picture is Image image) return (Image)image.Clone();
        if (picture is Cursor cursor)
        {
            var result = new Bitmap(cursor.Size.Width, cursor.Size.Height);
            using var g = Graphics.FromImage(result);
            cursor.Draw(g, new Rectangle(Point.Empty, result.Size));
            return result;
        }
#if !NETFORMS_EXTERNAL_HOST
        if (OperatingSystem.IsWindows()) return Automation.Image(picture);
#endif
        throw new InvalidCastException();
    }

    protected static Image? GetPictureFromIPictureDisp(object? picture) => GetPictureFromIPicture(picture);

    protected static Font? GetFontFromIFont(object? font)
    {
        if (font == null) return null;
        if (font is Font managed) return (Font)managed.Clone();
#if !NETFORMS_EXTERNAL_HOST
        if (OperatingSystem.IsWindows()) return Automation.ReadFont(font);
#endif
        throw new InvalidCastException();
    }

    protected static Font? GetFontFromIFontDisp(object? font) => GetFontFromIFont(font);

#if !NETFORMS_EXTERNAL_HOST
    [SupportedOSPlatform("windows")]
    private static class Automation
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct FontDescription
        {
            internal int Size;
            [MarshalAs(UnmanagedType.LPWStr)] internal string Name;
            internal long Points;
            internal short Weight, CharSet;
            internal int Italic, Underline, Strikeout;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PictureDescription
        {
            internal int Size, Type;
            internal IntPtr Handle, Palette;
            internal int Reserved; // Size of the union for a 32-bit metafile descriptor.
        }

        [ComImport, Guid("BEF6E002-A874-101A-8BBA-00AA00300CAB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFont
        {
            [return: MarshalAs(UnmanagedType.BStr)] string Name();
            void PutName(IntPtr name);
            long Size();
            void PutSize(long value);
            int Bold();
            void PutBold(int value);
            int Italic();
            void PutItalic(int value);
            int Underline();
            void PutUnderline(int value);
            int Strikeout();
            void PutStrikeout(int value);
            short Weight();
            void PutWeight(short value);
            short Charset();
        }

        [ComImport, Guid("7BF80980-BF32-101A-8BBB-00AA00300CAB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPicture
        {
            int Handle();
            int Palette();
            short Type();
        }

        internal static object ConvertFont(Font font, bool dispatch)
        {
            var descriptor = new FontDescription
            {
                Size = Marshal.SizeOf<FontDescription>(),
                Name = font.Name,
                Points = (long)Math.Round(font.SizeInPoints * 10000d),
                Weight = (short)(font.Bold ? 700 : 400),
                CharSet = font.GdiCharSet,
                Italic = font.Italic ? 1 : 0,
                Underline = font.Underline ? 1 : 0,
                Strikeout = font.Strikeout ? 1 : 0
            };
            var iid = dispatch ? new Guid("BEF6E003-A874-101A-8BBA-00AA00300CAB") : typeof(IFont).GUID;
            Marshal.ThrowExceptionForHR(OleCreateFontIndirect(ref descriptor, ref iid, out var result));
            return result;
        }

        internal static Font ReadFont(object input)
        {
            var font = (IFont)input;
            var styles = (font.Bold() != 0 ? FontStyle.Bold : 0) |
                (font.Italic() != 0 ? FontStyle.Italic : 0) |
                (font.Underline() != 0 ? FontStyle.Underline : 0) |
                (font.Strikeout() != 0 ? FontStyle.Strikeout : 0);
            return new Font(font.Name(), font.Size() / 10000f, styles, GraphicsUnit.Point, (byte)font.Charset());
        }

        internal static object Picture(object input, bool dispatch)
        {
            var descriptor = new PictureDescription { Size = IntPtr.Size == 8 ? 24 : 20 };
            var iid = dispatch ? new Guid("7BF80981-BF32-101A-8BBB-00AA00300CAB") : typeof(IPicture).GUID;
            if (input is Cursor cursor)
            {
                descriptor.Type = 3;
                descriptor.Handle = cursor.CopyHandle();
            }
            else
            {
                descriptor.Type = 1;
                using var copy = input is Bitmap ? null : new Bitmap((Image)input);
                descriptor.Handle = (copy ?? (Bitmap)input).GetHbitmap();
            }

            try
            {
                Marshal.ThrowExceptionForHR(OleCreatePictureIndirect(ref descriptor, ref iid, true, out var picture));
                descriptor.Handle = IntPtr.Zero; // The IPicture owns the copy.
                return picture;
            }
            finally
            {
                if (descriptor.Handle != IntPtr.Zero)
                {
                    if (descriptor.Type == 3) WindowsBitmap.DestroyIcon(descriptor.Handle);
                    else WindowsBitmap.DeleteObject(descriptor.Handle);
                }
            }
        }

        internal static Image? Image(object input)
        {
            var picture = (IPicture)input;
            var handle = (IntPtr)picture.Handle();
            if (handle == IntPtr.Zero) return null;
            return picture.Type() switch
            {
                1 => Drawing.Image.FromHbitmap(handle, (IntPtr)picture.Palette()),
                3 => Bitmap.FromHicon(handle),
                _ => throw new NotSupportedException("The ActiveX object did not return a bitmap or icon.")
            };
        }

        [DllImport("oleaut32.dll")] private static extern int OleCreateFontIndirect(ref FontDescription font,
            ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object value);
        [DllImport("oleaut32.dll")] private static extern int OleCreatePictureIndirect(ref PictureDescription picture,
            ref Guid iid, bool own, [MarshalAs(UnmanagedType.IUnknown)] out object value);
    }
#endif
}
