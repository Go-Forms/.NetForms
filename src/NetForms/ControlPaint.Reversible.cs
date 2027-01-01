using System;
using System.Collections.Generic;
using System.Drawing;
using NetForms.Platform;
using SkiaSharp;

namespace System.Windows.Forms;

public static partial class ControlPaint
{
    public static void DrawReversibleFrame(Rectangle rectangle, Color backColor, FrameStyle style) =>
        DrawReversible(style == FrameStyle.Thick ? ReversibleShape.ThickFrame : ReversibleShape.DashedFrame,
            rectangle.Location, new Point(rectangle.Right, rectangle.Bottom), backColor);

    public static void DrawReversibleLine(Point start, Point end, Color backColor) =>
        DrawReversible(ReversibleShape.Line, start, end, backColor);

    public static void FillReversibleRectangle(Rectangle rectangle, Color backColor) =>
        DrawReversible(ReversibleShape.Fill, rectangle.Location, new Point(rectangle.Right, rectangle.Bottom), backColor);

    private static void DrawReversible(ReversibleShape shape, Point start, Point end, Color background)
    {
        if (start == end || (shape != ReversibleShape.Line && (start.X == end.X || start.Y == end.Y))) return;
        if (Application.Platform.Desktop?.TryDrawReversible(shape, start, end, background) == true) return;
        var mark = new ReversibleMark(shape, start, end, background.ToArgb() & 0x00ffffff);
        foreach (var form in Application.OpenForms.ToArray())
            if (form.PlatformWindow != null) form.ToggleReversibleMark(mark);
    }
}

// Embedded hosts cannot XOR pixels outside their surfaces. Overlay a mark
// in each affected form and remove it on the next identical call. Redrawing
// the underlying controls also restores content changed during a drag.
internal readonly record struct ReversibleMark(ReversibleShape Kind, Point Start, Point End, int Rgb)
{
    internal Rectangle Damage(Point origin, Size client)
    {
        int pad = Kind == ReversibleShape.ThickFrame ? 2 : 1;
        int left = (int)Math.Clamp((long)Math.Min(Start.X, End.X) - origin.X - pad, 0, client.Width);
        int right = (int)Math.Clamp((long)Math.Max(Start.X, End.X) - origin.X + pad + 1, 0, client.Width);
        int top = (int)Math.Clamp((long)Math.Min(Start.Y, End.Y) - origin.Y - pad, 0, client.Height);
        int bottom = (int)Math.Clamp((long)Math.Max(Start.Y, End.Y) - origin.Y + pad + 1, 0, client.Height);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    internal void Draw(SKCanvas canvas)
    {
        var back = Color.FromArgb(Rgb);
        int mask = back.GetBrightness() < 0.5f ? Rgb ^ 0xffffff : Rgb;
        using var paint = new SKPaint
        {
            Color = new SKColor(0xff000000u | (uint)mask),
            BlendMode = SKBlendMode.Difference,
            IsAntialias = false,
            Style = Kind == ReversibleShape.Fill ? SKPaintStyle.Fill : SKPaintStyle.Stroke,
            StrokeWidth = Kind == ReversibleShape.ThickFrame ? 2 : 1
        };
        if (Kind == ReversibleShape.Line)
        {
            canvas.DrawLine(Start.X + 0.5f, Start.Y + 0.5f, End.X + 0.5f, End.Y + 0.5f, paint);
            return;
        }
        using var dash = Kind == ReversibleShape.DashedFrame ? SKPathEffect.CreateDash([1, 1], 0) : null;
        if (dash != null) paint.PathEffect = dash;
        float offset = dash == null ? 0 : 0.5f;
        canvas.DrawRect(new SKRect(Math.Min(Start.X, End.X) + offset, Math.Min(Start.Y, End.Y) + offset,
            Math.Max(Start.X, End.X) - offset, Math.Max(Start.Y, End.Y) - offset), paint);
    }
}

public partial class Form
{
    private HashSet<ReversibleMark>? _reversibleMarks;

    internal void ToggleReversibleMark(ReversibleMark mark)
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        var damage = mark.Damage(_windowLocation, ClientSize);
        bool intersects = damage.Width > 0 && damage.Height > 0;
        if (_reversibleMarks?.Remove(mark) != true)
        {
            if (!intersects) return;
            (_reversibleMarks ??= new()).Add(mark);
        }
        if (intersects) InvalidateWindow(damage);
    }

    private void PaintReversibleMarks(SKCanvas canvas, Rectangle clip)
    {
        if (_reversibleMarks is not { Count: > 0 } marks) return;
        int saved = canvas.Save();
        try
        {
            canvas.ClipRect(new SKRect(clip.Left, clip.Top, clip.Right, clip.Bottom));
            canvas.Translate(-(float)_windowLocation.X, -(float)_windowLocation.Y);
            foreach (var mark in marks) mark.Draw(canvas);
        }
        finally { canvas.RestoreToCount(saved); }
    }
}
