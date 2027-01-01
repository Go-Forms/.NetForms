using System;

namespace System.Drawing.Drawing2D;

/// <summary>Iterates figures, runs of equal segment type and marked ranges independently.</summary>
public sealed class GraphicsPathIterator : MarshalByRefObject, IDisposable
{
    private GraphicsPath? _source;
    private PointF[] _points;
    private byte[] _types;
    private readonly int _subpaths;
    private readonly bool _curves;
    private int _markerVersion;
    private int _figure, _first, _last, _segment, _marker;
    private bool _disposed;

    public GraphicsPathIterator(GraphicsPath? path)
    {
        _source = path;
        var data = path?.PathData;
        _points = data?.Points ?? [];
        _types = data?.Types ?? [];
        _markerVersion = path?.MarkerVersion ?? 0;
        for (int i = 0; i < _types.Length; i++)
        {
            if (i == 0 || (_types[i] & 7) == 0) _subpaths++;
            if ((_types[i] & 7) == (byte)PathPointType.Bezier) _curves = true;
        }
        Rewind();
    }

    private void Check()
    {
        if (_disposed) throw new ArgumentException("The path iterator has been disposed.");
        if (_source == null || _source.MarkerVersion == _markerVersion) return;
        _markerVersion = _source.MarkerVersion;
        _source.UpdateMarkers(_types);
    }

    public int Count { get { Check(); return _types.Length; } }
    public int SubpathCount { get { Check(); return _subpaths; } }
    public bool HasCurve() { Check(); return _curves; }

    public void Rewind()
    {
        Check();
        _first = _figure = _segment = _marker = 0;
        _last = -1;
    }

    public int NextSubpath(out int startIndex, out int endIndex, out bool isClosed)
    {
        Check();
        if (_figure >= _types.Length)
        {
            startIndex = endIndex = 0;
            isClosed = _types.Length != 0;
            return 0;
        }
        _first = _figure++;
        while (_figure < _types.Length && (_types[_figure] & 7) != 0) _figure++;
        _last = _figure - 1;
        startIndex = _segment = _first;
        endIndex = _last;
        isClosed = (_types[_last] & (byte)PathPointType.CloseSubpath) != 0;
        return _figure - _first;
    }

    public int NextSubpath(GraphicsPath path, out bool isClosed)
    {
        ArgumentNullException.ThrowIfNull(path);
        int n = NextSubpath(out int start, out _, out isClosed);
        if (n != 0) path.LoadData(_points.AsSpan(start, n), _types.AsSpan(start, n));
        return n;
    }

    public int NextPathType(out byte pathType, out int startIndex, out int endIndex)
    {
        Check();
        if (_segment >= _last)
        {
            pathType = 0;
            startIndex = endIndex = 0;
            return 0;
        }
        startIndex = _segment;
        pathType = (byte)(_types[++_segment] & 7);
        while (_segment < _last && (_types[_segment + 1] & 7) == pathType) _segment++;
        endIndex = _segment;
        return endIndex - startIndex + 1;
    }

    public int NextMarker(out int startIndex, out int endIndex)
    {
        Check();
        if (_marker >= _types.Length)
        {
            startIndex = endIndex = 0;
            return 0;
        }
        startIndex = _marker;
        // A marker on the first point in a group does not split off an isolated point.
        if (_marker + 1 < _types.Length) _marker++;
        while (_marker < _types.Length - 1 && (_types[_marker] & (byte)PathPointType.PathMarker) == 0) _marker++;
        endIndex = _marker++;
        return _marker - startIndex;
    }

    public int NextMarker(GraphicsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int n = NextMarker(out int start, out _);
        if (n > 0 && (_types[start] & 7) != (byte)PathPointType.Bezier)
            path.LoadData(_points.AsSpan(start, n), _types.AsSpan(start, n));
        return n;
    }

    public int Enumerate(ref PointF[] points, ref byte[] types) => Enumerate(points.AsSpan(), types.AsSpan());

    public int Enumerate(Span<PointF> points, Span<byte> types)
    {
        Check();
        if (points.Length != types.Length) throw new ArgumentException("The buffers must be the same length.");
        int start = _first > 0 ? _first : _figure;
        if (start >= _types.Length) return 0;
        int n = CopyData(points, types, start, _types.Length - 1);
        _first = _figure = _types.Length;
        _segment = _last;
        return n;
    }

    public int CopyData(ref PointF[] points, ref byte[] types, int startIndex, int endIndex) =>
        CopyData(points.AsSpan(), types.AsSpan(), startIndex, endIndex);

    public int CopyData(Span<PointF> points, Span<byte> types, int startIndex, int endIndex)
    {
        Check();
        if (points.Length != types.Length || startIndex < 0 || endIndex < startIndex || endIndex >= _types.Length ||
            endIndex - startIndex >= points.Length) throw new ArgumentException("Invalid range or buffer sizes.");
        int n = endIndex - startIndex + 1;
        _points.AsSpan(startIndex, n).CopyTo(points);
        _types.AsSpan(startIndex, n).CopyTo(types);
        return n;
    }

    public void Dispose()
    {
        _disposed = true;
        _points = [];
        _types = [];
        _source = null;
        GC.SuppressFinalize(this);
    }

    ~GraphicsPathIterator() => _source = null;
}
