using System;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Pen : MarshalByRefObject, ICloneable, IDisposable
{
    private Color _color;
    private Brush? _brush;
    private float _width, _dashOffset, _miter = 10;
    private DashStyle _dashStyle;
    private float[]? _dashPattern, _compound;
    private LineCap _start, _end;
    private CustomLineCap? _startCap, _endCap;
    private LineJoin _lineJoin;
    private DashCap _dashCap;
    private PenAlignment _alignment;
    private Matrix? _transform;

    internal bool IsSystemOwned { get; set; }
    public Pen(Color color) : this(color, 1f) { }
    public Pen(Color color, float width) => (_color, _width) = (color, width);
    public Pen(Brush brush) : this(brush, 1f) { }
    public Pen(Brush brush, float width)
    {
        ArgumentNullException.ThrowIfNull(brush);
        _width = width;
        Brush = brush;
    }

    private void CheckMutable()
    {
        if (IsSystemOwned) throw new ArgumentException("Cannot change a system pen.");
    }

    private static T Check<T>(T value) where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));

    public Color Color
    {
        get => _brush != null && _color.IsEmpty ? throw new ArgumentException("This pen has no solid colour.") : _color;
        set
        {
            CheckMutable();
            _brush?.Dispose();
            _brush = null;
            _color = value;
        }
    }

    public PenType PenType => _brush switch
    {
        LinearGradientBrush => PenType.LinearGradient,
        PathGradientBrush => PenType.PathGradient,
        TextureBrush => PenType.TextureFill,
        HatchBrush => PenType.HatchFill,
        _ => PenType.SolidColor
    };

    public Brush Brush
    {
        get => _brush == null ? new SolidBrush(_color) : (Brush)_brush.Clone();
        set
        {
            CheckMutable();
            ArgumentNullException.ThrowIfNull(value);
            if (value is SolidBrush solid) Color = Color.FromArgb(solid.Color.ToArgb());
            else
            {
                var copy = (Brush)value.Clone();
                _brush?.Dispose();
                _brush = copy;
            }
        }
    }

    public float Width { get => _width; set { CheckMutable(); _width = value; } }
    public float MiterLimit { get => _miter; set { CheckMutable(); _miter = Math.Max(1, value); } }
    public float DashOffset { get => _dashOffset; set { CheckMutable(); _dashOffset = value; } }
    public DashCap DashCap { get => _dashCap; set { CheckMutable(); _dashCap = Check(value); } }
    public LineJoin LineJoin { get => _lineJoin; set { CheckMutable(); _lineJoin = Check(value); } }

    public PenAlignment Alignment
    {
        get => _alignment;
        set
        {
            CheckMutable();
            Check(value);
            if (_compound != null && value != PenAlignment.Center)
                throw new NotImplementedException("Compound strokes require centred alignment.");
            _alignment = value;
        }
    }

    public DashStyle DashStyle
    {
        get => _dashStyle;
        set
        {
            CheckMutable();
            _dashStyle = Check(value);
            _dashPattern = value switch
            {
                DashStyle.Dash => [3, 1],
                DashStyle.Dot => [1, 1],
                DashStyle.DashDot => [3, 1, 1, 1],
                DashStyle.DashDotDot => [3, 1, 1, 1, 1, 1],
                DashStyle.Custom => _dashPattern ?? [1],
                _ => null
            };
        }
    }

    public float[] DashPattern
    {
        get => _dashPattern == null ? throw new InvalidOperationException("The pen is solid.") : (float[])_dashPattern.Clone();
        set
        {
            CheckMutable();
            ArgumentNullException.ThrowIfNull(value);
            if (value.Length == 0 || Array.Exists(value, v => !(v > 0) || !float.IsFinite(v)))
                throw new ArgumentException("Dash lengths must be positive.");
            _dashPattern = (float[])value.Clone();
            _dashStyle = DashStyle.Custom;
        }
    }

    public float[] CompoundArray
    {
        get => _compound == null ? [] : (float[])_compound.Clone();
        set
        {
            CheckMutable();
            ArgumentNullException.ThrowIfNull(value);
            if (value.Length == 0 || value.Length % 2 != 0)
                throw new ArgumentException("A compound stroke needs pairs of boundaries.");
            float previous = 0;
            foreach (float f in value)
            {
                if (!(f >= previous && f <= 1)) throw new ArgumentException("Compound boundaries must increase from 0 to 1.");
                previous = f;
            }
            _compound = (float[])value.Clone();
            _alignment = PenAlignment.Center;
        }
    }

    public LineCap StartCap
    {
        get => _start;
        set { CheckMutable(); _start = Check(value); if (value != LineCap.Custom) Clear(ref _startCap); }
    }

    public LineCap EndCap
    {
        get => _end;
        set { CheckMutable(); _end = Check(value); if (value != LineCap.Custom) Clear(ref _endCap); }
    }

    private static void Clear(ref CustomLineCap? cap)
    {
        cap?.Dispose();
        cap = null;
    }

    public CustomLineCap CustomStartCap
    {
        get => Copy(_startCap);
        set { CheckMutable(); var cap = Copy(value); Clear(ref _startCap); _startCap = cap; _start = LineCap.Custom; }
    }

    public CustomLineCap CustomEndCap
    {
        get => Copy(_endCap);
        set { CheckMutable(); var cap = Copy(value); Clear(ref _endCap); _endCap = cap; _end = LineCap.Custom; }
    }

    private static CustomLineCap Copy(CustomLineCap? cap) => cap == null
        ? throw new ArgumentException("The pen has no custom line cap.") : (CustomLineCap)cap.Clone();

    public void SetLineCap(LineCap startCap, LineCap endCap, DashCap dashCap)
    {
        Check(startCap);
        Check(endCap);
        Check(dashCap);
        (StartCap, EndCap, DashCap) = (startCap, endCap, dashCap);
    }

    private Matrix MutableTransform
    {
        get { CheckMutable(); return _transform ??= new Matrix(); }
    }

    public Matrix Transform
    {
        get => _transform?.Clone() ?? new Matrix();
        set { CheckMutable(); _transform = GradientStops.CopyTransform(value); }
    }

    public void ResetTransform() { CheckMutable(); _transform = null; }
    public void MultiplyTransform(Matrix matrix) => MultiplyTransform(matrix, MatrixOrder.Prepend);
    public void MultiplyTransform(Matrix matrix, MatrixOrder order) => MutableTransform.Multiply(matrix, order);
    public void TranslateTransform(float dx, float dy) => TranslateTransform(dx, dy, MatrixOrder.Prepend);
    public void TranslateTransform(float dx, float dy, MatrixOrder order) => MutableTransform.Translate(dx, dy, order);
    public void ScaleTransform(float sx, float sy) => ScaleTransform(sx, sy, MatrixOrder.Prepend);
    public void ScaleTransform(float sx, float sy, MatrixOrder order) => MutableTransform.Scale(sx, sy, order);
    public void RotateTransform(float angle) => RotateTransform(angle, MatrixOrder.Prepend);
    public void RotateTransform(float angle, MatrixOrder order) => MutableTransform.Rotate(angle, order);

    public object Clone()
    {
        var pen = (Pen)MemberwiseClone();
        pen.IsSystemOwned = false;
        pen._brush = (Brush?)_brush?.Clone();
        pen._transform = _transform?.Clone();
        pen._startCap = (CustomLineCap?)_startCap?.Clone();
        pen._endCap = (CustomLineCap?)_endCap?.Clone();
        pen._dashPattern = (float[]?)_dashPattern?.Clone();
        pen._compound = (float[]?)_compound?.Clone();
        return pen;
    }

    internal static SKStrokeCap Cap(LineCap cap) => cap switch
    {
        LineCap.Round => SKStrokeCap.Round,
        LineCap.Square => SKStrokeCap.Square,
        _ => SKStrokeCap.Butt
    };

    internal static SKStrokeJoin Join(LineJoin join) => join switch
    {
        LineJoin.Bevel => SKStrokeJoin.Bevel,
        LineJoin.Round => SKStrokeJoin.Round,
        _ => SKStrokeJoin.Miter
    };

    internal void ApplyTo(SKPaint paint)
    {
        if (_brush != null) _brush.ApplyTo(paint);
        else
        {
            paint.Color = SkiaConvert.ToSK(_color);
            paint.Shader = null;
        }
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = Math.Abs(_width);
        paint.StrokeCap = _dashPattern != null
            ? _dashCap == DashCap.Round ? SKStrokeCap.Round : SKStrokeCap.Butt
            : StartCap == EndCap ? Cap(StartCap) : SKStrokeCap.Butt;
        paint.StrokeJoin = Join(LineJoin);
        paint.StrokeMiter = _miter;
        if (_dashPattern == null) paint.PathEffect = null;
        else
        {
            float width = Math.Max(1, Math.Abs(_width));
            var pattern = new float[_dashPattern.Length * (_dashPattern.Length % 2 + 1)];
            for (int i = 0; i < pattern.Length; i++) pattern[i] = _dashPattern[i % _dashPattern.Length] * width;
            using var dash = SKPathEffect.CreateDash(pattern, _dashOffset * width);
            paint.PathEffect = dash;
        }
    }

    public void Dispose()
    {
        if (IsSystemOwned) return;
        _brush?.Dispose();
        Clear(ref _startCap);
        Clear(ref _endCap);
        GC.SuppressFinalize(this);
    }
}
