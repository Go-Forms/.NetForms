#if !NETFORMS_EXTERNAL_HOST
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;

namespace System.Windows.Forms;

public abstract partial class AxHost
{
    private sealed partial class OleSite
    {
        public bool HasPages
        {
            get
            {
                if (_instance is not ISpecifyPropertyPages source || source.GetPages(out var pages) < 0) return false;
                try { return pages.Count > 0 && pages.Values != IntPtr.Zero; }
                finally { Marshal.FreeCoTaskMem(pages.Values); }
            }
        }

        public void ShowPages(IntPtr owner)
        {
            if (_instance is not ISpecifyPropertyPages source) return;
            Marshal.ThrowExceptionForHR(source.GetPages(out var pages));
            try
            {
                if (pages.Count == 0) return;
                var instance = Marshal.GetIUnknownForObject(_instance);
                try
                {
                    Marshal.ThrowExceptionForHR(OleCreatePropertyFrame(owner, 0, 0, _host.Name, 1, ref instance,
                        pages.Count, pages.Values, System.Globalization.CultureInfo.CurrentCulture.LCID, 0, IntPtr.Zero));
                }
                finally { Marshal.Release(instance); }
            }
            finally { Marshal.FreeCoTaskMem(pages.Values); }
        }

        public void Draw(Bitmap bitmap, Rectangle bounds)
        {
            if (_instance is not IViewObject view || bounds.Width <= 0 || bounds.Height <= 0) return;
            using var surface = new Bitmap(bounds.Width, bounds.Height);
            var handle = surface.GetHbitmap(_host.BackColor);
            IntPtr dc = IntPtr.Zero, previous = IntPtr.Zero;
            try
            {
                dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                previous = SelectObject(dc, handle);
                var rect = new Rect(new Rectangle(Point.Empty, bounds.Size));
                if (view.Draw(Content, -1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, dc,
                    ref rect, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) < 0) return;
                SelectObject(dc, previous);
                previous = IntPtr.Zero;
                using var copy = Image.FromHbitmap(handle);
                using var g = Graphics.FromImage(bitmap);
                g.DrawImageUnscaled(copy, bounds.Location);
            }
            finally
            {
                if (previous != IntPtr.Zero) SelectObject(dc, previous);
                if (dc != IntPtr.Zero) DeleteDC(dc);
                DeleteObject(handle);
            }
        }

        [DllImport("oleaut32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int OleCreatePropertyFrame(IntPtr owner, int x, int y, string caption, int count,
            ref IntPtr instance, uint numPages, IntPtr pages, int lcid, int reserved, IntPtr reservedPtr);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    }
}
#endif
