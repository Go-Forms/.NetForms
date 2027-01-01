using System;
using System.Drawing;

namespace NetForms.Platform;

/// <summary>Optional system desktop services. Coordinates use the same logical screen units as windows.</summary>
public interface IPlatformDesktop
{
    Point CursorPosition { get; set; }
    Rectangle CursorClip { get; set; }

    /// <summary>Return false to let each form paint its own reversible overlay.</summary>
    bool TryDrawReversible(ReversibleShape shape, Point start, Point end, Color background) => false;

    bool TryGetWindowBounds(IntPtr handle, out Rectangle bounds)
    {
        bounds = default;
        return false;
    }
}

public enum ReversibleShape { Line, DashedFrame, ThickFrame, Fill }
