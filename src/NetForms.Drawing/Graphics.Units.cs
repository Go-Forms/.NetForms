using System;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Graphics
{
    private GraphicsUnit _pageUnit = GraphicsUnit.Display;
    private float _pageScale = 1;

    public GraphicsUnit PageUnit
    {
        get => _pageUnit;
        set
        {
            if ((uint)value > (uint)GraphicsUnit.Millimeter)
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(GraphicsUnit));
            if (value == GraphicsUnit.World) throw new ArgumentException("World is not a page unit.");
            if (_pageUnit == value) return;
            var world = WorldMatrix;
            _pageUnit = value;
            Canvas.SetMatrix(SKMatrix.Concat(PageBase, world));
        }
    }

    public float PageScale
    {
        get => _pageScale;
        set
        {
            if (!(value > 0 && value <= 1_000_000_000f)) throw new ArgumentException("Invalid page scale.");
            if (_pageScale == value) return;
            var world = WorldMatrix;
            _pageScale = value;
            Canvas.SetMatrix(SKMatrix.Concat(PageBase, world));
        }
    }

    internal static float PixelsPerUnit(GraphicsUnit unit, float dpi) => unit switch
    {
        GraphicsUnit.Inch => dpi,
        GraphicsUnit.Point => dpi / 72f,
        GraphicsUnit.Millimeter => dpi / 25.4f,
        GraphicsUnit.Document => dpi / 300f,
        _ => 1
    };

    // The host's canvas is the device. Page units convert physical distances on
    // that device, while Transform exposes only the independent world transform.
    private float PageFactor(float dpi) => _pageUnit == GraphicsUnit.Display ? 1 : _pageScale * PixelsPerUnit(_pageUnit, dpi);
    private SKMatrix PageMatrix => SKMatrix.CreateScale(PageFactor(DpiX), PageFactor(DpiY));
    private SKMatrix PageBase => _pageUnit == GraphicsUnit.Display ? _baseMatrix : SKMatrix.Concat(_baseMatrix, PageMatrix);
    private SKMatrix WorldMatrix => RelativeTo(Canvas.TotalMatrix, PageBase);

    private Matrix Mapping(CoordinateSpace destSpace, CoordinateSpace srcSpace)
    {
        static void Validate(CoordinateSpace space)
        {
            if ((uint)space > (uint)CoordinateSpace.Device) throw new ArgumentException("Invalid coordinate space.");
        }
        Validate(destSpace);
        Validate(srcSpace);
        if (srcSpace == destSpace) return new Matrix();
        SKMatrix ToDevice(CoordinateSpace space) => space switch
        {
            CoordinateSpace.World => DeviceMatrix,
            CoordinateSpace.Page => PageMatrix,
            _ => SKMatrix.Identity
        };
        return new Matrix(RelativeTo(ToDevice(srcSpace), ToDevice(destSpace)));
    }

    public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, params PointF[] pts) =>
        TransformPoints(destSpace, srcSpace, GraphicsPath.Required(pts));

    public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, params Point[] pts) =>
        TransformPoints(destSpace, srcSpace, GraphicsPath.Required(pts));

    public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, params ReadOnlySpan<Point> pts)
    {
        using var matrix = Mapping(destSpace, srcSpace);
        matrix.TransformPoints(pts);
    }

    public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, params ReadOnlySpan<PointF> pts)
    {
        using var matrix = Mapping(destSpace, srcSpace);
        matrix.TransformPoints(pts);
    }
}
