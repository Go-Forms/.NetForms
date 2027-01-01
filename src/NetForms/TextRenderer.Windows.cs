using System;
using System.Drawing;
using System.Drawing.Interop;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace System.Windows.Forms;

public static partial class TextRenderer
{
#if !NETFORMS_EXTERNAL_HOST
    // A compatible memory DC can measure the installed font without opening a window
    // or reading the desktop. Keep one selected HFONT per drawing thread. Skia handles
    // private fonts, hermetic rendering and hosts without GDI.
    private sealed class WindowsMetrics : SafeHandleZeroOrMinusOneIsInvalid
    {
        [ThreadStatic] private static WindowsMetrics? t_current;
        [ThreadStatic] private static WindowsMetrics? t_controlFont;
        private IntPtr _selectedFont;
        private Font? _font;
        private bool _initialized;
        internal int Height { get; private set; }

        private WindowsMetrics() : base(ownsHandle: true) => SetHandle(CreateCompatibleDC(IntPtr.Zero));

        internal static WindowsMetrics? For(Font? font, bool roundToNearest = false)
        {
            if (!OperatingSystem.IsWindows() || HermeticRendering.OutlineText ||
                (font != null && FontResolver.IsPrivate(font.Name))) return null;
            var metrics = roundToNearest
                ? (t_controlFont ??= new WindowsMetrics())
                : (t_current ??= new WindowsMetrics());
            if (metrics.IsInvalid || !metrics.SelectFont(font, roundToNearest)) return null;
            return metrics;
        }

        private bool SelectFont(Font? font, bool roundToNearest)
        {
            if (_initialized && (ReferenceEquals(_font, font) || (_font != null && font != null &&
                _font.Equals(font) && _font.GdiCharSet == font.GdiCharSet && _font.GdiVerticalFont == font.GdiVerticalFont)))
                return true;

            IntPtr next;
            if (font == null)
            {
                next = GetStockObject(13); // SYSTEM_FONT
            }
            else
            {
                if (font.SizeInPixels > 32767) return false;
                var logical = new LOGFONT
                {
                    Name = font.GdiVerticalFont ? "@" + font.Name : font.Name,
                    lfHeight = -(int)(roundToNearest ? Math.Round(font.SizeInPixels) : Math.Ceiling(font.SizeInPixels)),
                    lfWeight = font.Bold ? 700 : 400,
                    lfItalic = (byte)(font.Italic ? 1 : 0),
                    lfUnderline = (byte)(font.Underline ? 1 : 0),
                    lfStrikeOut = (byte)(font.Strikeout ? 1 : 0),
                    lfCharSet = font.GdiCharSet
                };
                next = CreateFontIndirectW(in logical);
            }
            if (next == IntPtr.Zero) return false;
            if (SelectObject(handle, next) == IntPtr.Zero)
            {
                if (font != null) DeleteObject(next);
                return false;
            }
            if (_selectedFont != IntPtr.Zero) DeleteObject(_selectedFont);
            _selectedFont = font == null ? IntPtr.Zero : next;
            _font = font;
            _initialized = GetTextMetricsW(handle, out var metrics) && metrics.Height > 0;
            Height = metrics.Height;
            return _initialized;
        }

        internal Size Measure(string text, Size proposed, TextFormatFlags flags)
        {
            var (left, right) = TextPadding(Height, flags);
            var parameters = new DrawTextParameters { Size = Marshal.SizeOf<DrawTextParameters>(), Left = left, Right = right };
            var rect = new NativeRect { Right = Math.Max(1 + left + right, proposed.Width), Bottom = Math.Max(1, proposed.Height) };
            const uint CalculateRect = 0x400;
            // Do not allow Win32 to write ellipses into immutable string storage.
            uint nativeFlags = (uint)(flags & ~TextFormatFlags.ModifyString) & 0x00ffffff;
            DrawTextExW(handle, text, text.Length, ref rect, nativeFlags | CalculateRect, ref parameters);
            return new Size(rect.Right - rect.Left, rect.Bottom - rect.Top);
        }

        protected override bool ReleaseHandle()
        {
            bool released = DeleteDC(handle);
            if (_selectedFont != IntPtr.Zero) DeleteObject(_selectedFont);
            return released;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct DrawTextParameters { public int Size, TabLength, Left, Right, LengthDrawn; }
        [StructLayout(LayoutKind.Sequential, Size = 60)]
        private struct TextMetric { public int Height; }

        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern IntPtr CreateFontIndirectW(in LOGFONT font);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern IntPtr GetStockObject(int index);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern bool GetTextMetricsW(IntPtr dc, out TextMetric metrics);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int DrawTextExW(IntPtr dc, string text, int length, ref NativeRect rect, uint flags, ref DrawTextParameters parameters);
    }
#endif
}
