using System;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace System.Drawing;

public abstract partial class Brush
{
    private Brush? _imported;
    private GdiBrushHandle? _native;

    // A user-defined Brush can initialize its base with a native GpBrush. The caller
    // provides the GDI+ session; the brush takes ownership of that handle on success.
    protected internal void SetNativeBrush(IntPtr brush)
    {
        if (brush == IntPtr.Zero) throw new ArgumentNullException(nameof(brush));
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("GDI+ handles require Windows.");
        if (_native?.DangerousGetHandle() == brush) return;
        var imported = GdiBrushHandle.Read(brush);
        _imported?.Dispose();
        _native?.Dispose();
        _native = new GdiBrushHandle(brush);
        _imported = imported;
    }

    private sealed class GdiBrushHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        internal GdiBrushHandle(IntPtr value) : base(true) => SetHandle(value);
        protected override bool ReleaseHandle() => GdipDeleteBrush(handle) == 0;
        private static void Check(int status)
        {
            if (status != 0) throw new ArgumentException($"Cannot read the GDI+ brush (status {status}).");
        }

        internal static Brush Read(IntPtr brush)
        {
            Check(GdipGetBrushType(brush, out PenType kind));
            switch (kind)
            {
                case PenType.SolidColor:
                    Check(GdipGetSolidFillColor(brush, out int color));
                    return new SolidBrush(Color.FromArgb(color));
                case PenType.HatchFill:
                    Check(GdipGetHatchStyle(brush, out var hatch));
                    Check(GdipGetHatchForegroundColor(brush, out int fore));
                    Check(GdipGetHatchBackgroundColor(brush, out int back));
                    return new HatchBrush(hatch, Color.FromArgb(fore), Color.FromArgb(back));
                case PenType.LinearGradient:
                    Check(GdipGetLineRect(brush, out var rect));
                    int[] colors = new int[2];
                    Check(GdipGetLineColors(brush, colors));
                    Check(GdipGetLineGammaCorrection(brush, out bool gamma));
                    Check(GdipGetLineWrapMode(brush, out var wrap));
                    return new LinearGradientBrush(rect, Color.FromArgb(colors[0]), Color.FromArgb(colors[1]), 0f)
                    {
                        GammaCorrection = gamma,
                        WrapMode = wrap,
                        Transform = TransformOf(brush, kind)
                    };
                case PenType.TextureFill: return Texture(brush);
                case PenType.PathGradient: return Gradient(brush);
                default: throw new ArgumentException("Unknown GDI+ brush type.");
            }
        }

        private static Matrix TransformOf(IntPtr brush, PenType type)
        {
            Check(GdipCreateMatrix(out var matrix));
            try
            {
                Check(type switch
                {
                    PenType.LinearGradient => GdipGetLineTransform(brush, matrix),
                    PenType.PathGradient => GdipGetPathGradientTransform(brush, matrix),
                    _ => GdipGetTextureTransform(brush, matrix)
                });
                var elements = new float[6];
                Check(GdipGetMatrixElements(matrix, elements));
                return new Matrix(elements[0], elements[1], elements[2], elements[3], elements[4], elements[5]);
            }
            finally { GdipDeleteMatrix(matrix); }
        }

        private static Brush Texture(IntPtr brush)
        {
            Check(GdipGetTextureWrapMode(brush, out var wrap));
            Check(GdipGetTextureImage(brush, out var image));
            try
            {
                Check(GdipCreateHBITMAPFromBitmap(image, out var hbitmap, 0));
                try
                {
                    using var bitmap = Image.FromHbitmap(hbitmap);
                    return new TextureBrush(bitmap, wrap) { Transform = TransformOf(brush, PenType.TextureFill) };
                }
                finally { WindowsBitmap.DeleteObject(hbitmap); }
            }
            finally { GdipDisposeImage(image); }
        }

        private static Brush Gradient(IntPtr brush)
        {
            Check(GdipCreatePath(FillMode.Alternate, out var path));
            try
            {
                Check(GdipGetPathGradientPath(brush, path));
                Check(GdipGetPointCount(path, out int count));
                var points = new PointF[count];
                var types = new byte[count];
                Check(GdipGetPathPoints(path, points, count));
                Check(GdipGetPathTypes(path, types, count));
                using var outline = new GraphicsPath(points, types);
                Check(GdipGetPathGradientCenterColor(brush, out int color));
                Check(GdipGetPathGradientCenterPoint(brush, out var center));
                Check(GdipGetPathGradientSurroundColorCount(brush, out int n));
                int[] surround = new int[n];
                Check(GdipGetPathGradientSurroundColorsWithCount(brush, surround, ref n));
                return new PathGradientBrush(outline)
                {
                    CenterPoint = center,
                    CenterColor = Color.FromArgb(color),
                    SurroundColors = Array.ConvertAll(surround, Color.FromArgb),
                    Transform = TransformOf(brush, PenType.PathGradient)
                };
            }
            finally { GdipDeletePath(path); }
        }

        private const string Gdi = "gdiplus.dll";
        [DllImport(Gdi)] private static extern int GdipDeleteBrush(IntPtr brush);
        [DllImport(Gdi)] private static extern int GdipGetBrushType(IntPtr brush, out PenType type);
        [DllImport(Gdi)] private static extern int GdipGetSolidFillColor(IntPtr brush, out int color);
        [DllImport(Gdi)] private static extern int GdipGetHatchStyle(IntPtr brush, out HatchStyle style);
        [DllImport(Gdi)] private static extern int GdipGetHatchForegroundColor(IntPtr brush, out int color);
        [DllImport(Gdi)] private static extern int GdipGetHatchBackgroundColor(IntPtr brush, out int color);
        [DllImport(Gdi)] private static extern int GdipGetLineRect(IntPtr brush, out RectangleF rect);
        [DllImport(Gdi)] private static extern int GdipGetLineColors(IntPtr brush, [Out] int[] colors);
        [DllImport(Gdi)] private static extern int GdipGetLineGammaCorrection(IntPtr brush, out bool enabled);
        [DllImport(Gdi)] private static extern int GdipGetLineWrapMode(IntPtr brush, out WrapMode mode);
        [DllImport(Gdi)] private static extern int GdipGetLineTransform(IntPtr brush, IntPtr matrix);
        [DllImport(Gdi)] private static extern int GdipCreateMatrix(out IntPtr matrix);
        [DllImport(Gdi)] private static extern int GdipGetMatrixElements(IntPtr matrix, [Out] float[] elements);
        [DllImport(Gdi)] private static extern int GdipDeleteMatrix(IntPtr matrix);
        [DllImport(Gdi)] private static extern int GdipGetTextureImage(IntPtr brush, out IntPtr image);
        [DllImport(Gdi)] private static extern int GdipGetTextureWrapMode(IntPtr brush, out WrapMode mode);
        [DllImport(Gdi)] private static extern int GdipGetTextureTransform(IntPtr brush, IntPtr matrix);
        [DllImport(Gdi)] private static extern int GdipCreateHBITMAPFromBitmap(IntPtr image, out IntPtr handle, int color);
        [DllImport(Gdi)] private static extern int GdipDisposeImage(IntPtr image);
        [DllImport(Gdi)] private static extern int GdipCreatePath(FillMode mode, out IntPtr path);
        [DllImport(Gdi)] private static extern int GdipDeletePath(IntPtr path);
        [DllImport(Gdi)] private static extern int GdipGetPointCount(IntPtr path, out int count);
        [DllImport(Gdi)] private static extern int GdipGetPathPoints(IntPtr path, [Out] PointF[] points, int count);
        [DllImport(Gdi)] private static extern int GdipGetPathTypes(IntPtr path, [Out] byte[] types, int count);
        [DllImport(Gdi)] private static extern int GdipGetPathGradientPath(IntPtr brush, IntPtr path);
        [DllImport(Gdi)] private static extern int GdipGetPathGradientCenterColor(IntPtr brush, out int color);
        [DllImport(Gdi)] private static extern int GdipGetPathGradientCenterPoint(IntPtr brush, out PointF center);
        [DllImport(Gdi)] private static extern int GdipGetPathGradientSurroundColorCount(IntPtr brush, out int count);
        [DllImport(Gdi)] private static extern int GdipGetPathGradientSurroundColorsWithCount(IntPtr brush, [Out] int[] colors, ref int count);
        [DllImport(Gdi)] private static extern int GdipGetPathGradientTransform(IntPtr brush, IntPtr matrix);
    }
}
