using System.Collections.Generic;
using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing;

public sealed partial class Region
{
    // Keep an immutable description of the operands in addition to the cached pixel
    // mask. A clone shares these managed nodes, never a caller's mutable GraphicsPath.
    private sealed class Shape(int kind)
    {
        public int Kind { get; } = kind;
        public int Count { get; } = 1;
        public RectangleF Rect { get; init; }
        public PathData? Data { get; init; }
        public FillMode FillMode { get; init; }
        private readonly Shape? _left;
        private readonly Shape? _right;

        public Shape(CombineMode mode, Shape left, Shape right) : this((int)mode)
        {
            _left = left;
            _right = right;
            Count = checked(left.Count + right.Count + 1);
        }

        public IEnumerable<Shape> Prefix()
        {
            var pending = new Stack<Shape>();
            pending.Push(this);
            while (pending.TryPop(out var node))
            {
                yield return node;
                if (node._right != null) pending.Push(node._right);
                if (node._left != null) pending.Push(node._left);
            }
        }

        public Region Transform(Matrix matrix)
        {
            using var nodes = Prefix().GetEnumerator();
            return Assemble(Count, () =>
            {
                if (!nodes.MoveNext()) throw BadRegion();
                var node = nodes.Current;
                if (node._left != null) return ((CombineMode)node.Kind, null);
                Region leaf;
                if (node.Data != null)
                {
                    using var path = new GraphicsPath(node.Data.Points!, node.Data.Types!, node.FillMode);
                    path.Transform(matrix);
                    leaf = new Region(path);
                }
                else if (node.Kind == RectangleNode)
                {
                    leaf = new Region(node.Rect);
                    leaf.Transform(matrix);
                }
                else leaf = node.Kind == InfiniteNode ? new Region() : new Region(new SKRegion(), false);
                return (CombineMode.Replace, leaf);
            });
        }
    }

    private Shape Capture()
    {
        if (_combined != null) return _combined;
        if (_isInfinite) return new Shape(InfiniteNode);
        if (_rectangle is { } rect) return new Shape(RectangleNode) { Rect = rect };
        if (_outline != null) return new Shape(PathNode) { Data = _outline.PathData, FillMode = _outline.FillMode };
        if (_region.IsEmpty) return new Shape(EmptyNode);

        // A region imported from an HRGN has scan rectangles and no vector data.
        var scans = Scans();
        return Range(0, scans.Length);

        Shape Range(int index, int count)
        {
            if (count == 1) return new Shape(RectangleNode) { Rect = scans[index] };
            int left = count / 2;
            return new Shape(CombineMode.Union, Range(index, left), Range(index + left, count - left));
        }
    }
}
