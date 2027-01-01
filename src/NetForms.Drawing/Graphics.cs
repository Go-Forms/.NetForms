using System;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// System.Drawing.Graphics over an <see cref="SKCanvas"/>. Coordinates follow GDI+:
/// fills cover exactly the pixels of the rectangle, strokes are centred on pixel centres
/// (so a 1px <see cref="DrawRectangle(Pen, Rectangle)"/> is width+1 pixels wide, like GDI+),
/// and lines include both end points.
///
/// The canvas state at construction is the "base": <see cref="ResetTransform"/> and
/// <see cref="ResetClip"/> return to it, never further, so a control painting through a
/// Graphics handed to it can never escape its own bounds.
/// </summary>
public sealed partial class Graphics : MarshalByRefObject, IDeviceContext, IDisposable
{
    private readonly bool _ownsCanvas;
    private readonly SKPaint _paint = new();
    private readonly int _baseSave;
    private SKMatrix _baseMatrix;
    private int _clipBaseSave;
    private SmoothingMode _smoothing = SmoothingMode.Default;

    private Graphics(SKCanvas canvas, bool ownsCanvas)
    {
        _canvas = canvas;
        _deviceBase = canvas.TotalMatrix;
        _deviceBounds = canvas.DeviceClipBounds;
        _ownsCanvas = ownsCanvas;
        _baseMatrix = canvas.TotalMatrix;
        _clipBaseSave = _baseSave = canvas.Save();
    }

    /// <summary>Wrap an existing canvas; the caller keeps ownership. The current clip and transform become the base state.</summary>
    internal static Graphics FromCanvas(SKCanvas canvas) => new Graphics(canvas, ownsCanvas: false);

    public static Graphics FromImage(Image image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image is Imaging.Metafile metafile) return metafile.StartRecording();
        if (image.IsIndexed) throw new ArgumentException("Cannot create graphics from an indexed image.", nameof(image));
        var bmp = image.SkBitmap ?? throw new ObjectDisposedException(nameof(image));
        return new Graphics(new SKCanvas(bmp), ownsCanvas: true)
        {
            _raster = bmp,
            _dpiX = image.HorizontalResolution,
            _dpiY = image.VerticalResolution
        };
    }

    private readonly SKCanvas _canvas;
    private readonly SKMatrix _deviceBase;
    private readonly SKRectI _deviceBounds;
    private SKBitmap? _raster;
    internal SKCanvas Canvas { get { CheckAvailable(); return _canvas; } }

    private void CheckAvailable()
    {
        if (_disposed) throw new ArgumentException("The graphics context is disposed.");
        if (_acquiredDC != IntPtr.Zero) throw new InvalidOperationException("The graphics context is in use by GDI.");
    }

    public float DpiX { get { CheckAvailable(); return _dpiX; } }
    public float DpiY { get { CheckAvailable(); return _dpiY; } }

    private float _dpiX = 96f;
    private float _dpiY = 96f;

    /// <summary>A printer page (Graphics handed to PrintPage) reports the printer's resolution.</summary>
    internal void SetDpi(float dpiX, float dpiY)
    {
        _dpiX = dpiX;
        _dpiY = dpiY;
    }

    /// <summary>
    /// World units per device-independent pixel for text. 1 on screen; on a printer page, whose unit is
    /// 1/100 inch (GraphicsUnit.Display), a 12pt font must still be 12/72 inch tall, so text is drawn and
    /// measured scaled by 100/96.
    /// </summary>
    internal float TextScale { get; set; } = 1f;

    public SmoothingMode SmoothingMode
    {
        get => _smoothing;
        set => _smoothing = value;
    }

    public TextRenderingHint TextRenderingHint { get; set; } = TextRenderingHint.SystemDefault;
    public InterpolationMode InterpolationMode { get; set; } = InterpolationMode.Default;
    public PixelOffsetMode PixelOffsetMode { get; set; } = PixelOffsetMode.Default;
    public CompositingQuality CompositingQuality { get; set; } = CompositingQuality.Default;
    public CompositingMode CompositingMode { get; set; } = CompositingMode.SourceOver;
    public int TextContrast { get; set; } = 4;

    private bool AntiAlias => _smoothing is SmoothingMode.AntiAlias or SmoothingMode.HighQuality;

    public GraphicsContainer BeginContainer()
    {
        var state = Save();
        if (_pageUnit != GraphicsUnit.Display) Canvas.SetMatrix(SKMatrix.Concat(_baseMatrix, WorldMatrix));
        return StartContainer(state);
    }

    private GraphicsContainer StartContainer(GraphicsState state)
    {
        // A container inherits the parent's physical clip and transform as its new
        // device. ResetClip and ResetTransform must stay inside that device.
        state.IsContainer = true;
        _baseMatrix = Canvas.TotalMatrix;
        _clipBaseSave = Canvas.Save();
        _clipRegion?.Dispose();
        _clipRegion = null;
        _clipBox = null;
        _smoothing = SmoothingMode.None;
        TextRenderingHint = TextRenderingHint.SystemDefault;
        InterpolationMode = InterpolationMode.Default;
        PixelOffsetMode = PixelOffsetMode.Default;
        CompositingMode = CompositingMode.SourceOver;
        CompositingQuality = CompositingQuality.Default;
        _pageScale = 1f;
        _pageUnit = GraphicsUnit.Display;
        return new GraphicsContainer(state);
    }

    public GraphicsContainer BeginContainer(Rectangle dstrect, Rectangle srcrect, GraphicsUnit unit) => BeginContainer((RectangleF)dstrect, srcrect, unit);

    public GraphicsContainer BeginContainer(RectangleF dstrect, RectangleF srcrect, GraphicsUnit unit)
    {
        var state = Save();
        if (srcrect.Width != 0 && srcrect.Height != 0)
        {
            TranslateTransform(dstrect.X, dstrect.Y);
            ScaleTransform(dstrect.Width / (srcrect.Width * PixelsPerUnit(unit, DpiX)),
                dstrect.Height / (srcrect.Height * PixelsPerUnit(unit, DpiY)));
            TranslateTransform(-srcrect.X * PixelsPerUnit(unit, DpiX), -srcrect.Y * PixelsPerUnit(unit, DpiY));
        }
        return StartContainer(state);
    }

    public void EndContainer(GraphicsContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        Restore(container.State);
    }

    public void Flush()
    {
        Canvas.Flush();
        _targetDC?.Present();
    }

    public void Flush(FlushIntention intention) => Flush();

    // --- transforms ----------------------------------------------------------------

    /// <summary>The world transform relative to the base state.</summary>
    public Matrix Transform
    {
        get => new Matrix(WorldMatrix);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            Canvas.SetMatrix(SKMatrix.Concat(PageBase, value.Skia));
        }
    }

    public void MultiplyTransform(Matrix matrix) => MultiplyTransform(matrix, MatrixOrder.Prepend);

    public void MultiplyTransform(Matrix matrix, MatrixOrder order)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        var current = Transform;
        current.Multiply(matrix, order);
        Transform = current;
    }

    public void TranslateTransform(float dx, float dy) => TranslateTransform(dx, dy, MatrixOrder.Prepend);

    public void TranslateTransform(float dx, float dy, MatrixOrder order)
    {
        if (order == MatrixOrder.Prepend) Canvas.Translate(dx, dy);
        else MultiplyTransform(new Matrix(1, 0, 0, 1, dx, dy), MatrixOrder.Append);
    }

    public void ScaleTransform(float sx, float sy) => ScaleTransform(sx, sy, MatrixOrder.Prepend);

    public void ScaleTransform(float sx, float sy, MatrixOrder order)
    {
        if (order == MatrixOrder.Prepend) Canvas.Scale(sx, sy);
        else MultiplyTransform(new Matrix(sx, 0, 0, sy, 0, 0), MatrixOrder.Append);
    }

    public void RotateTransform(float angle) => RotateTransform(angle, MatrixOrder.Prepend);

    public void RotateTransform(float angle, MatrixOrder order)
    {
        if (order == MatrixOrder.Prepend) Canvas.RotateDegrees(angle);
        else
        {
            var m = new Matrix();
            m.Rotate(angle);
            MultiplyTransform(m, MatrixOrder.Append);
        }
    }

    public void ResetTransform() => Canvas.SetMatrix(PageBase);

    // --- clearing and filling ------------------------------------------------------

    public void Clear(Color color)
    {
        Canvas.Clear(SkiaConvert.ToSK(color));
        _recording?.Clear(color);
    }

    private void PrepareBrush(Brush brush)
    {
        ArgumentNullException.ThrowIfNull(brush);
        _paint.Reset();
        brush.ApplyTo(_paint);
        _paint.IsAntialias = AntiAlias;
        _paint.BlendMode = CompositingMode == CompositingMode.SourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver;
    }

    public void FillRoundedRectangle(Brush brush, Rectangle rect, Size radius) => FillRoundedRectangle(brush, (RectangleF)rect, radius);

    public void FillRoundedRectangle(Brush brush, RectangleF rect, SizeF radius)
    {
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(rect, radius);
        FillPath(brush, path);
    }

    public void DrawRoundedRectangle(Pen pen, Rectangle rect, Size radius) => DrawRoundedRectangle(pen, (RectangleF)rect, radius);

    public void DrawRoundedRectangle(Pen pen, RectangleF rect, SizeF radius)
    {
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(rect, radius);
        DrawPath(pen, path);
    }

    public void FillRectangle(Brush brush, Rectangle rect) => FillRectangle(brush, rect.X, rect.Y, rect.Width, rect.Height);

    public void FillRectangle(Brush brush, RectangleF rect) => FillRectangle(brush, rect.X, rect.Y, rect.Width, rect.Height);

    public void FillRectangle(Brush brush, int x, int y, int width, int height) => FillRectangle(brush, (float)x, y, width, height);

    public void FillRectangle(Brush brush, float x, float y, float width, float height)
    {
        if (width <= 0 || height <= 0) { ArgumentNullException.ThrowIfNull(brush); return; }
        PrepareBrush(brush);
        Canvas.DrawRect(x, y, width, height, _paint);
        _recording?.Fill(brush, false, new(x, y, width, height));
    }

    public void FillRectangles(Brush brush, params Rectangle[] rects) =>
        FillRectangles(brush, GraphicsPath.Required(rects));

    public void FillRectangles(Brush brush, params ReadOnlySpan<Rectangle> rects)
    {
        if (rects.IsEmpty) throw new ArgumentException("At least one rectangle is required.");
        foreach (var r in rects) FillRectangle(brush, r);
    }

    public void FillRectangles(Brush brush, params RectangleF[] rects) =>
        FillRectangles(brush, GraphicsPath.Required(rects));

    public void FillRectangles(Brush brush, params ReadOnlySpan<RectangleF> rects)
    {
        if (rects.IsEmpty) throw new ArgumentException("At least one rectangle is required.");
        foreach (var r in rects) FillRectangle(brush, r);
    }

    public void FillEllipse(Brush brush, Rectangle rect) => FillEllipse(brush, (float)rect.X, rect.Y, rect.Width, rect.Height);

    public void FillEllipse(Brush brush, RectangleF rect) => FillEllipse(brush, rect.X, rect.Y, rect.Width, rect.Height);

    public void FillEllipse(Brush brush, int x, int y, int width, int height) => FillEllipse(brush, (float)x, y, width, height);

    public void FillEllipse(Brush brush, float x, float y, float width, float height)
    {
        PrepareBrush(brush);
        Canvas.DrawOval(new SKRect(x, y, x + width, y + height), _paint);
        _recording?.Fill(brush, true, new(x, y, width, height));
    }

    public void FillPie(Brush brush, RectangleF rect, float startAngle, float sweepAngle) => FillPie(brush, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void FillPie(Brush brush, Rectangle rect, float startAngle, float sweepAngle) => FillPie(brush, (float)rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void FillPie(Brush brush, int x, int y, int width, int height, int startAngle, int sweepAngle) => FillPie(brush, (float)x, y, width, height, startAngle, sweepAngle);

    public void FillPie(Brush brush, float x, float y, float width, float height, float startAngle, float sweepAngle)
    {
        if (width != height)
        {
            using var path = new GraphicsPath();
            path.AddPie(x, y, width, height, startAngle, sweepAngle);
            FillPath(brush, path);
            return;
        }
        PrepareBrush(brush);
        Canvas.DrawArc(new SKRect(x, y, x + width, y + height), startAngle, sweepAngle, useCenter: true, _paint);
    }

    public void FillPolygon(Brush brush, Point[] points) =>
        FillPolygon(brush, GraphicsPath.Required(points));

    public void FillPolygon(Brush brush, params ReadOnlySpan<Point> points) => FillPolygon(brush, GraphicsPath.ToPointF(points), FillMode.Alternate);

    public void FillPolygon(Brush brush, Point[] points, FillMode fillMode) =>
        FillPolygon(brush, GraphicsPath.Required(points), fillMode);

    public void FillPolygon(Brush brush, ReadOnlySpan<Point> points, FillMode fillMode) => FillPolygon(brush, GraphicsPath.ToPointF(points), fillMode);

    public void FillPolygon(Brush brush, params PointF[] points) =>
        FillPolygon(brush, GraphicsPath.Required(points));

    public void FillPolygon(Brush brush, params ReadOnlySpan<PointF> points) => FillPolygon(brush, points, FillMode.Alternate);

    public void FillPolygon(Brush brush, PointF[] points, FillMode fillMode) =>
        FillPolygon(brush, GraphicsPath.Required(points), fillMode);

    public void FillPolygon(Brush brush, ReadOnlySpan<PointF> points, FillMode fillMode)
    {
        if (points.IsEmpty) throw new ArgumentException("At least one point is required.");
        if (points.Length == 1) { ArgumentNullException.ThrowIfNull(brush); return; }
        using var path = new SKPath { FillType = fillMode == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd };
        path.MoveTo(points[0].X, points[0].Y);
        for (int i = 1; i < points.Length; i++) path.LineTo(points[i].X, points[i].Y);
        path.Close();
        PrepareBrush(brush);
        Canvas.DrawPath(path, _paint);
    }

    public void FillPath(Brush brush, GraphicsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        PrepareBrush(brush);
        Canvas.DrawPath(path.Skia, _paint);
    }

    public void FillRegion(Brush brush, Region region)
    {
        ArgumentNullException.ThrowIfNull(region);
        PrepareBrush(brush);
        using var path = region.Skia.GetBoundaryPath();
        Canvas.DrawPath(path, _paint);
    }

    public void FillClosedCurve(Brush brush, params Point[] points) =>
        FillClosedCurve(brush, GraphicsPath.Required(points));

    public void FillClosedCurve(Brush brush, params ReadOnlySpan<Point> points) => FillClosedCurve(brush, GraphicsPath.ToPointF(points), FillMode.Alternate, 0.5f);

    public void FillClosedCurve(Brush brush, params PointF[] points) =>
        FillClosedCurve(brush, GraphicsPath.Required(points));

    public void FillClosedCurve(Brush brush, params ReadOnlySpan<PointF> points) => FillClosedCurve(brush, points, FillMode.Alternate, 0.5f);

    public void FillClosedCurve(Brush brush, Point[] points, FillMode fillmode) =>
        FillClosedCurve(brush, GraphicsPath.Required(points), fillmode);

    public void FillClosedCurve(Brush brush, ReadOnlySpan<Point> points, FillMode fillmode) => FillClosedCurve(brush, GraphicsPath.ToPointF(points), fillmode, 0.5f);

    public void FillClosedCurve(Brush brush, PointF[] points, FillMode fillmode) =>
        FillClosedCurve(brush, GraphicsPath.Required(points), fillmode);

    public void FillClosedCurve(Brush brush, ReadOnlySpan<PointF> points, FillMode fillmode) => FillClosedCurve(brush, points, fillmode, 0.5f);

    public void FillClosedCurve(Brush brush, Point[] points, FillMode fillmode, float tension) =>
        FillClosedCurve(brush, GraphicsPath.Required(points), fillmode, tension);

    public void FillClosedCurve(Brush brush, ReadOnlySpan<Point> points, FillMode fillmode, float tension) => FillClosedCurve(brush, GraphicsPath.ToPointF(points), fillmode, tension);

    public void FillClosedCurve(Brush brush, PointF[] points, FillMode fillmode, float tension) =>
        FillClosedCurve(brush, GraphicsPath.Required(points), fillmode, tension);

    public void FillClosedCurve(Brush brush, ReadOnlySpan<PointF> points, FillMode fillmode, float tension)
    {
        using var path = new GraphicsPath(fillmode);
        path.AddClosedCurve(points, tension);
        FillPath(brush, path);
    }

    // --- strokes -------------------------------------------------------------------

    private void PreparePen(Pen pen)
    {
        ArgumentNullException.ThrowIfNull(pen);
        _paint.Reset();
        pen.ApplyTo(_paint);
        _paint.IsAntialias = AntiAlias;
        _paint.BlendMode = CompositingMode == CompositingMode.SourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver;
    }

    private void Stroke(Pen pen, SKPath path)
    {
        if (!pen.NeedsOutline)
        {
            Canvas.DrawPath(path, _paint);
            return;
        }

        float capOffset = !AntiAlias && PixelOffset(pen) == 0 ? .5f : 0;
        using var outline = pen.Outline(path, _paint, capOffset);
        _paint.Style = SKPaintStyle.Fill;
        _paint.PathEffect = null;
        Canvas.DrawPath(outline, _paint);
    }

    /// <summary>Half-pixel offset that puts an odd-width stroke on pixel centres.</summary>
    private float PixelOffset(Pen pen)
    {
        if (PixelOffsetMode is PixelOffsetMode.Half or PixelOffsetMode.HighQuality) return 0f;
        return ((int)Math.Round(pen.Width) & 1) == 1 ? 0.5f : 0f;
    }

    public void DrawRectangle(Pen pen, Rectangle rect) => DrawRectangle(pen, (float)rect.X, rect.Y, rect.Width, rect.Height);

    public void DrawRectangle(Pen pen, RectangleF rect) => DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);

    public void DrawRectangle(Pen pen, int x, int y, int width, int height) => DrawRectangle(pen, (float)x, y, width, height);

    public void DrawRectangle(Pen pen, float x, float y, float width, float height)
    {
        PreparePen(pen);
        float o = PixelOffset(pen);
        if (pen.NeedsOutline)
        {
            using var path = new SKPath();
            path.AddRect(SKRect.Create(x + o, y + o, width, height));
            Stroke(pen, path);
        }
        else Canvas.DrawRect(x + o, y + o, width, height, _paint);
        _recording?.Stroke(pen, Imaging.EmfPlusRecordType.DrawRects, new(x, y, width, height));
    }

    public void DrawRectangles(Pen pen, params Rectangle[] rects) =>
        DrawRectangles(pen, GraphicsPath.Required(rects));

    public void DrawRectangles(Pen pen, params ReadOnlySpan<Rectangle> rects)
    {
        if (rects.IsEmpty) throw new ArgumentException("At least one rectangle is required.");
        foreach (var r in rects) DrawRectangle(pen, r);
    }

    public void DrawRectangles(Pen pen, params RectangleF[] rects) =>
        DrawRectangles(pen, GraphicsPath.Required(rects));

    public void DrawRectangles(Pen pen, params ReadOnlySpan<RectangleF> rects)
    {
        if (rects.IsEmpty) throw new ArgumentException("At least one rectangle is required.");
        foreach (var r in rects) DrawRectangle(pen, r);
    }

    public void DrawLine(Pen pen, Point pt1, Point pt2) => DrawLine(pen, (float)pt1.X, pt1.Y, pt2.X, pt2.Y);

    public void DrawLine(Pen pen, PointF pt1, PointF pt2) => DrawLine(pen, pt1.X, pt1.Y, pt2.X, pt2.Y);

    public void DrawLine(Pen pen, int x1, int y1, int x2, int y2) => DrawLine(pen, (float)x1, y1, x2, y2);

    public void DrawLine(Pen pen, float x1, float y1, float x2, float y2)
    {
        PreparePen(pen);
        float o = PixelOffset(pen);
        if (pen.NeedsOutline)
        {
            using var path = new SKPath();
            path.MoveTo(x1 + o, y1 + o);
            path.LineTo(x2 + o, y2 + o);
            Stroke(pen, path);
            return;
        }
        // GDI+ draws both end pixels; a square cap on a pixel-centred line does the same.
        if (pen.StartCap == LineCap.Flat && pen.EndCap == LineCap.Flat && pen.DashCap == DashCap.Flat && pen.Width <= 1 && !AntiAlias)
            _paint.StrokeCap = SKStrokeCap.Square;
        Canvas.DrawLine(x1 + o, y1 + o, x2 + o, y2 + o, _paint);
        _recording?.Stroke(pen, Imaging.EmfPlusRecordType.DrawLines, new(x1, y1, x2, y2));
    }

    public void DrawLines(Pen pen, params Point[] points) =>
        DrawLines(pen, GraphicsPath.Required(points));

    public void DrawLines(Pen pen, params ReadOnlySpan<Point> points) => DrawLines(pen, GraphicsPath.ToPointF(points));

    public void DrawLines(Pen pen, params PointF[] points) =>
        DrawLines(pen, GraphicsPath.Required(points));

    public void DrawLines(Pen pen, params ReadOnlySpan<PointF> points)
    {
        if (points.Length < 2) throw new ArgumentException("At least two points are required.");
        PreparePen(pen);
        float o = PixelOffset(pen);
        using var path = new SKPath();
        path.MoveTo(points[0].X + o, points[0].Y + o);
        for (int i = 1; i < points.Length; i++) path.LineTo(points[i].X + o, points[i].Y + o);
        Stroke(pen, path);
    }

    public void DrawEllipse(Pen pen, Rectangle rect) => DrawEllipse(pen, (float)rect.X, rect.Y, rect.Width, rect.Height);

    public void DrawEllipse(Pen pen, RectangleF rect) => DrawEllipse(pen, rect.X, rect.Y, rect.Width, rect.Height);

    public void DrawEllipse(Pen pen, int x, int y, int width, int height) => DrawEllipse(pen, (float)x, y, width, height);

    public void DrawEllipse(Pen pen, float x, float y, float width, float height)
    {
        PreparePen(pen);
        float o = PixelOffset(pen);
        var bounds = SKRect.Create(x + o, y + o, width, height);
        if (pen.NeedsOutline)
        {
            using var path = new SKPath();
            path.AddOval(bounds);
            Stroke(pen, path);
        }
        else Canvas.DrawOval(bounds, _paint);
        _recording?.Stroke(pen, Imaging.EmfPlusRecordType.DrawEllipse, new(x, y, width, height));
    }

    public void DrawArc(Pen pen, Rectangle rect, float startAngle, float sweepAngle) => DrawArc(pen, (float)rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void DrawArc(Pen pen, RectangleF rect, float startAngle, float sweepAngle) => DrawArc(pen, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void DrawArc(Pen pen, int x, int y, int width, int height, int startAngle, int sweepAngle) => DrawArc(pen, (float)x, y, width, height, startAngle, sweepAngle);

    public void DrawArc(Pen pen, float x, float y, float width, float height, float startAngle, float sweepAngle)
    {
        PreparePen(pen);
        float o = PixelOffset(pen);
        if (pen.NeedsOutline || width != height)
        {
            using var path = new GraphicsPath();
            path.AddArc(x + o, y + o, width, height, startAngle, sweepAngle);
            Stroke(pen, path.Skia);
        }
        else Canvas.DrawArc(new SKRect(x + o, y + o, x + o + width, y + o + height), startAngle, sweepAngle, useCenter: false, _paint);
    }

    public void DrawPie(Pen pen, Rectangle rect, float startAngle, float sweepAngle) => DrawPie(pen, (float)rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void DrawPie(Pen pen, RectangleF rect, float startAngle, float sweepAngle) => DrawPie(pen, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

    public void DrawPie(Pen pen, int x, int y, int width, int height, int startAngle, int sweepAngle) => DrawPie(pen, (float)x, y, width, height, startAngle, sweepAngle);

    public void DrawPie(Pen pen, float x, float y, float width, float height, float startAngle, float sweepAngle)
    {
        PreparePen(pen);
        float o = PixelOffset(pen);
        if (pen.NeedsOutline || width != height)
        {
            using var path = new GraphicsPath();
            path.AddPie(x + o, y + o, width, height, startAngle, sweepAngle);
            Stroke(pen, path.Skia);
        }
        else Canvas.DrawArc(new SKRect(x + o, y + o, x + o + width, y + o + height), startAngle, sweepAngle, useCenter: true, _paint);
    }

    public void DrawPolygon(Pen pen, params Point[] points) =>
        DrawPolygon(pen, GraphicsPath.Required(points));

    public void DrawPolygon(Pen pen, params ReadOnlySpan<Point> points) => DrawPolygon(pen, GraphicsPath.ToPointF(points));

    public void DrawPolygon(Pen pen, params PointF[] points) =>
        DrawPolygon(pen, GraphicsPath.Required(points));

    public void DrawPolygon(Pen pen, params ReadOnlySpan<PointF> points)
    {
        if (points.Length < 2) throw new ArgumentException("At least two points are required.");
        PreparePen(pen);
        float o = PixelOffset(pen);
        using var path = new SKPath();
        path.MoveTo(points[0].X + o, points[0].Y + o);
        for (int i = 1; i < points.Length; i++) path.LineTo(points[i].X + o, points[i].Y + o);
        path.Close();
        Stroke(pen, path);
    }

    public void DrawBezier(Pen pen, Point pt1, Point pt2, Point pt3, Point pt4) => DrawBezier(pen, (PointF)pt1, pt2, pt3, pt4);

    public void DrawBezier(Pen pen, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4) =>
        DrawBezier(pen, new PointF(x1, y1), new PointF(x2, y2), new PointF(x3, y3), new PointF(x4, y4));

    public void DrawBezier(Pen pen, PointF pt1, PointF pt2, PointF pt3, PointF pt4)
    {
        PreparePen(pen);
        float o = PixelOffset(pen);
        using var path = new SKPath();
        path.MoveTo(pt1.X + o, pt1.Y + o);
        path.CubicTo(pt2.X + o, pt2.Y + o, pt3.X + o, pt3.Y + o, pt4.X + o, pt4.Y + o);
        Stroke(pen, path);
    }

    public void DrawBeziers(Pen pen, params Point[] points) =>
        DrawBeziers(pen, GraphicsPath.Required(points));

    public void DrawBeziers(Pen pen, params ReadOnlySpan<Point> points) => DrawBeziers(pen, GraphicsPath.ToPointF(points));

    public void DrawBeziers(Pen pen, params PointF[] points) =>
        DrawBeziers(pen, GraphicsPath.Required(points));

    public void DrawBeziers(Pen pen, params ReadOnlySpan<PointF> points)
    {
        using var path = new GraphicsPath();
        path.AddBeziers(points);
        DrawPath(pen, path);
    }

    public void DrawCurve(Pen pen, params Point[] points) =>
        DrawCurve(pen, GraphicsPath.Required(points));

    public void DrawCurve(Pen pen, params ReadOnlySpan<Point> points) => DrawCurve(pen, GraphicsPath.ToPointF(points), 0.5f);

    public void DrawCurve(Pen pen, params PointF[] points) =>
        DrawCurve(pen, GraphicsPath.Required(points));

    public void DrawCurve(Pen pen, params ReadOnlySpan<PointF> points) => DrawCurve(pen, points, 0.5f);

    public void DrawCurve(Pen pen, Point[] points, float tension) =>
        DrawCurve(pen, GraphicsPath.Required(points), tension);

    public void DrawCurve(Pen pen, ReadOnlySpan<Point> points, float tension) => DrawCurve(pen, GraphicsPath.ToPointF(points), tension);

    public void DrawCurve(Pen pen, PointF[] points, float tension) =>
        DrawCurve(pen, GraphicsPath.Required(points), tension);

    public void DrawCurve(Pen pen, ReadOnlySpan<PointF> points, float tension)
    {
        using var path = new GraphicsPath();
        path.AddCurve(points, tension);
        DrawPath(pen, path);
    }

    public void DrawCurve(Pen pen, PointF[] points, int offset, int numberOfSegments) =>
        DrawCurve(pen, GraphicsPath.Required(points), offset, numberOfSegments);

    public void DrawCurve(Pen pen, ReadOnlySpan<PointF> points, int offset, int numberOfSegments) => DrawCurve(pen, points, offset, numberOfSegments, 0.5f);

    public void DrawCurve(Pen pen, Point[] points, int offset, int numberOfSegments, float tension) =>
        DrawCurve(pen, GraphicsPath.Required(points), offset, numberOfSegments, tension);

    public void DrawCurve(Pen pen, ReadOnlySpan<Point> points, int offset, int numberOfSegments, float tension) => DrawCurve(pen, GraphicsPath.ToPointF(points), offset, numberOfSegments, tension);

    public void DrawCurve(Pen pen, PointF[] points, int offset, int numberOfSegments, float tension) =>
        DrawCurve(pen, GraphicsPath.Required(points), offset, numberOfSegments, tension);

    public void DrawCurve(Pen pen, ReadOnlySpan<PointF> points, int offset, int numberOfSegments, float tension)
    {
        using var path = new GraphicsPath();
        path.AddCurveCore(points, offset, numberOfSegments, tension);
        DrawPath(pen, path);
    }

    public void DrawClosedCurve(Pen pen, params Point[] points) =>
        DrawClosedCurve(pen, GraphicsPath.Required(points));

    public void DrawClosedCurve(Pen pen, params ReadOnlySpan<Point> points) => DrawClosedCurve(pen, GraphicsPath.ToPointF(points), 0.5f, FillMode.Alternate);

    public void DrawClosedCurve(Pen pen, params PointF[] points) =>
        DrawClosedCurve(pen, GraphicsPath.Required(points));

    public void DrawClosedCurve(Pen pen, params ReadOnlySpan<PointF> points) => DrawClosedCurve(pen, points, 0.5f, FillMode.Alternate);

    public void DrawClosedCurve(Pen pen, Point[] points, float tension, FillMode fillmode) =>
        DrawClosedCurve(pen, GraphicsPath.Required(points), tension, fillmode);

    public void DrawClosedCurve(Pen pen, ReadOnlySpan<Point> points, float tension, FillMode fillmode) => DrawClosedCurve(pen, GraphicsPath.ToPointF(points), tension, fillmode);

    public void DrawClosedCurve(Pen pen, PointF[] points, float tension, FillMode fillmode) =>
        DrawClosedCurve(pen, GraphicsPath.Required(points), tension, fillmode);

    public void DrawClosedCurve(Pen pen, ReadOnlySpan<PointF> points, float tension, FillMode fillmode)
    {
        using var path = new GraphicsPath(fillmode);
        path.AddClosedCurve(points, tension);
        DrawPath(pen, path);
    }

    public void DrawPath(Pen pen, GraphicsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        PreparePen(pen);
        float o = PixelOffset(pen);
        if (o != 0)
        {
            Canvas.Save();
            Canvas.Translate(o, o);
            try { Stroke(pen, path.Skia); }
            finally { Canvas.Restore(); }
        }
        else
        {
            Stroke(pen, path.Skia);
        }
    }

    // --- images --------------------------------------------------------------------

    public void DrawImage(Image image, Point point) => DrawImage(image, point.X, point.Y);

    public void DrawImage(Image image, PointF point) => DrawImage(image, point.X, point.Y);

    public void DrawImage(Image image, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(image);
        DrawPhysical(image, x, y, new RectangleF(0, 0, image.Width, image.Height));
    }

    public void DrawImage(Image image, float x, float y)
    {
        ArgumentNullException.ThrowIfNull(image);
        DrawPhysical(image, x, y, new RectangleF(0, 0, image.Width, image.Height));
    }

    public void DrawImage(Image image, Rectangle rect) => DrawImage(image, (RectangleF)rect);

    public void DrawImage(Image image, int x, int y, int width, int height) => DrawImage(image, new RectangleF(x, y, width, height));

    public void DrawImage(Image image, float x, float y, float width, float height) => DrawImage(image, new RectangleF(x, y, width, height));

    public void DrawImage(Image image, RectangleF rect)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image is not Imaging.Metafile && image.SkBitmap == null) throw new ObjectDisposedException(nameof(image));
        DrawImage(image, rect, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel);
    }

    public void DrawImage(Image image, Rectangle destRect, Rectangle srcRect, GraphicsUnit srcUnit) => DrawImage(image, (RectangleF)destRect, (RectangleF)srcRect, srcUnit);

    public void DrawImage(Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit) =>
        DrawImage(image, (RectangleF)destRect, new RectangleF(srcX, srcY, srcWidth, srcHeight), srcUnit);

    public void DrawImage(Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit) =>
        DrawImage(image, (RectangleF)destRect, new RectangleF(srcX, srcY, srcWidth, srcHeight), srcUnit);

    public void DrawImage(Image image, int x, int y, Rectangle srcRect, GraphicsUnit srcUnit) =>
        DrawPhysical(image, x, y, SourcePixels(image, srcRect, srcUnit));

    public void DrawImage(Image image, float x, float y, RectangleF srcRect, GraphicsUnit srcUnit) =>
        DrawPhysical(image, x, y, SourcePixels(image, srcRect, srcUnit));

    public void DrawImage(Image image, RectangleF destRect, RectangleF srcRect, GraphicsUnit srcUnit) =>
        DrawImageCore(image, destRect, SourcePixels(image, srcRect, srcUnit), null);

    public void DrawImage(Image image, Point[] destPoints)
    {
        ArgumentNullException.ThrowIfNull(image);
        DrawImage(image, destPoints, new Rectangle(Point.Empty, image.Size), GraphicsUnit.Pixel);
    }

    public void DrawImage(Image image, PointF[] destPoints)
    {
        ArgumentNullException.ThrowIfNull(image);
        DrawImage(image, destPoints, new RectangleF(PointF.Empty, image.Size), GraphicsUnit.Pixel);
    }

    public void DrawImageUnscaled(Image image, int x, int y) => DrawImage(image, x, y);

    public void DrawImageUnscaled(Image image, Point point) => DrawImage(image, point);

    public void DrawImageUnscaled(Image image, Rectangle rect) => DrawImage(image, rect.X, rect.Y);

    public void DrawImageUnscaled(Image image, int x, int y, int width, int height) => DrawImage(image, x, y);

    public void DrawImageUnscaledAndClipped(Image image, Rectangle rect)
    {
        ArgumentNullException.ThrowIfNull(image);
        var state = Save();
        IntersectClip(rect);
        DrawImage(image, rect.X, rect.Y);
        Restore(state);
    }

    // --- pixels --------------------------------------------------------------------

    public Color GetNearestColor(Color color) => color;

    // --- lifetime ------------------------------------------------------------------

    private bool _disposed;

    /// <summary>Idempotent, as GDI+: the print loop disposes a page's Graphics after its controller already has.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        try
        {
            if (_acquiredDC != IntPtr.Zero) ReleaseHdc();
            if (_targetDC != null) Flush();
        }
        finally
        {
            _disposed = true;
            ReleaseSavedStates();
            _clipRegion?.Dispose();
            _paint.Dispose();
            if (_ownsCanvas) _canvas.Dispose();
            else _canvas.RestoreToCount(_baseSave);
            _targetDC?.Dispose();
            _targetDC = null;
            _raster = null;
            GC.SuppressFinalize(this);
            _recording?.Finish();
            _recording = null;
        }
    }
}
