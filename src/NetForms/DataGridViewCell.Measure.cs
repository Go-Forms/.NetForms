using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public abstract partial class DataGridViewCell
{
    private static void ValidateMeasurement(Graphics graphics, Font font, TextFormatFlags flags)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(font);
        // DrawText flags plus the two graphics-preservation flags. Padding overrides aren't valid here.
        const TextFormatFlags valid = (TextFormatFlags)0x003FFB7F
            | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform;
        if ((flags & ~valid) != 0)
            throw new InvalidEnumArgumentException(nameof(flags), (int)flags, typeof(TextFormatFlags));
    }

    public static Size MeasureTextSize(Graphics graphics, string? text, Font font, TextFormatFlags flags)
    {
        ValidateMeasurement(graphics, font, flags);
        return TextRenderer.MeasureText(graphics, text, font, new Size(int.MaxValue, int.MaxValue), flags);
    }

    public static int MeasureTextHeight(Graphics graphics, string? text, Font font, int maxWidth, TextFormatFlags flags) =>
        MeasureTextHeight(graphics, text, font, maxWidth, flags, out _);

    public static int MeasureTextHeight(Graphics graphics, string? text, Font font, int maxWidth, TextFormatFlags flags,
        out bool widthTruncated)
    {
        ValidateMeasurement(graphics, font, flags);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWidth);
        var size = TextRenderer.MeasureText(graphics, text, font, new Size(maxWidth, int.MaxValue), flags);
        widthTruncated = size.Width > maxWidth;
        return size.Height;
    }

    public static int MeasureTextWidth(Graphics graphics, string? text, Font font, int maxHeight, TextFormatFlags flags)
    {
        ValidateMeasurement(graphics, font, flags);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxHeight);
        var size = TextRenderer.MeasureText(graphics, text, font, new Size(int.MaxValue, int.MaxValue), flags);
        int width = size.Width;
        // WinForms returns the last width constraint that fits, which can exceed the width of the wrapped text.
        while (size.Width > 1 && size.Height <= maxHeight)
        {
            int constraint = (int)(size.Width * 0.9);
            size = TextRenderer.MeasureText(graphics, text, font, new Size(constraint, int.MaxValue), flags);
            if (size.Height > maxHeight || size.Width > constraint) break;
            width = constraint;
        }
        return width;
    }

    public static Size MeasureTextPreferredSize(Graphics graphics, string? text, Font font, float maxRatio, TextFormatFlags flags)
    {
        ValidateMeasurement(graphics, font, flags);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRatio);
        var size = TextRenderer.MeasureText(graphics, text, font, new Size(int.MaxValue, int.MaxValue), flags);
        // The reference uses the integer aspect ratio and reduces the measured width by ten percent.
        while (size.Width > 1 && size.Height > 0 && size.Width / size.Height > maxRatio)
        {
            int constraint = (int)(size.Width * 0.9);
            var next = TextRenderer.MeasureText(graphics, text, font, new Size(constraint, int.MaxValue), flags);
            if (next.Width >= size.Width) break;
            size = next;
        }
        return size;
    }
}
