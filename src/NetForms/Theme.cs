using System.Drawing;

namespace System.Windows.Forms;

/// <summary>Control colors shared by the managed renderers on every host.</summary>
internal static class Theme
{
    private static bool Dark => Application.IsDarkModeEnabled;
    private static Color DarkAccent => Color.FromArgb(0x60, 0xCD, 0xFF);
    private static Color DarkHover => Color.FromArgb(0x40, 0x40, 0x40);
    private static Color DarkPressed => Color.FromArgb(0x27, 0x42, 0x56);

    public static Color ButtonFace => Dark ? SystemColors.Window : Color.FromArgb(0xE1, 0xE1, 0xE1);
    public static Color ButtonFaceHot => Dark ? DarkHover : Color.FromArgb(0xE5, 0xF1, 0xFB);
    public static Color ButtonFacePressed => Dark ? DarkPressed : Color.FromArgb(0xCC, 0xE4, 0xF7);
    public static Color ButtonFaceDisabled => Dark ? SystemColors.ControlLight : Color.FromArgb(0xCC, 0xCC, 0xCC);
    public static Color ButtonBorder => Dark ? SystemColors.ControlDarkDark : Color.FromArgb(0xAD, 0xAD, 0xAD);
    public static Color ButtonBorderHot => Dark ? DarkAccent : Color.FromArgb(0x00, 0x78, 0xD7);
    public static Color ButtonBorderPressed => Dark ? DarkAccent : Color.FromArgb(0x00, 0x54, 0x99);
    public static Color ButtonBorderDefault => Dark ? DarkAccent : Color.FromArgb(0x00, 0x78, 0xD7);
    public static Color ButtonBorderDisabled => Dark ? SystemColors.ControlDark : Color.FromArgb(0xBF, 0xBF, 0xBF);
    public static Color DisabledText => Dark ? SystemColors.GrayText : Color.FromArgb(0x83, 0x83, 0x83);
    public static Color GroupBoxBorder => Dark ? SystemColors.ControlDarkDark : Color.FromArgb(0xDC, 0xDC, 0xDC);
    public static Color CheckBorder => Dark ? SystemColors.GrayText : Color.FromArgb(0x33, 0x33, 0x33);
    public static Color CheckBorderHot => Dark ? DarkAccent : Color.FromArgb(0x00, 0x78, 0xD7);
    public static Color CheckFill => Dark ? SystemColors.Window : Color.White;
    public static Color CheckFillPressed => Dark ? DarkPressed : Color.FromArgb(0xCC, 0xE4, 0xF7);
    public static Color CheckMark => Dark ? SystemColors.WindowText : Color.FromArgb(0x00, 0x00, 0x00);
    public static Color Accent => Dark ? DarkAccent : Color.FromArgb(0x00, 0x78, 0xD7);
    public static Color ProgressTrack => Dark ? SystemColors.Window : Color.FromArgb(0xE6, 0xE6, 0xE6);
    public static Color ProgressTrackBorder => Dark ? SystemColors.ControlDarkDark : Color.FromArgb(0xBC, 0xBC, 0xBC);
    public static Color ProgressFill => Dark ? Color.FromArgb(0x45, 0xBE, 0x5D) : Color.FromArgb(0x06, 0xB0, 0x25);
    public static Color ProgressFillError => Color.FromArgb(0xDA, 0x26, 0x26);
    public static Color ProgressFillPaused => Color.FromArgb(0xDA, 0xCB, 0x26);
    public static Color LinkText => Dark ? DarkAccent : Color.FromArgb(0x00, 0x66, 0xCC);
    public static Color LinkActive => Dark ? Color.Salmon : Color.FromArgb(0xCC, 0x00, 0x00);
    public static Color LinkVisited => Dark ? Color.Plum : Color.FromArgb(0x80, 0x00, 0x80);
    public static Color ScrollTrack => Dark ? SystemColors.Control : Color.FromArgb(0xF0, 0xF0, 0xF0);
    public static Color ScrollThumb => Dark ? SystemColors.ControlDarkDark : Color.FromArgb(0xCD, 0xCD, 0xCD);
    public static Color ScrollThumbHot => Dark ? SystemColors.GrayText : Color.FromArgb(0xA6, 0xA6, 0xA6);
    public static Color ScrollThumbPressed => Dark ? SystemColors.ControlText : Color.FromArgb(0x60, 0x60, 0x60);
    public static Color ScrollThumbDisabled => Dark ? SystemColors.ControlLight : Color.FromArgb(0xE0, 0xE0, 0xE0);
    public static Color ScrollArrow => Dark ? SystemColors.WindowText : Color.FromArgb(0x60, 0x60, 0x60);
    public static Color WindowBorder => Dark ? SystemColors.ControlDarkDark : Color.FromArgb(0x7A, 0x7A, 0x7A);
    public static Color WindowBorderFocused => Dark ? DarkAccent : Color.FromArgb(0x00, 0x78, 0xD7);
    public static Color Highlight => Dark ? SystemColors.Highlight : Color.FromArgb(0x00, 0x78, 0xD7);
    public static Color HighlightText => Color.White;
    /// <summary>Hot-tracked text (TreeView.HotTracking): the system's hot-track blue.</summary>
    public static Color HotTrackText => Dark ? DarkAccent : Color.FromArgb(0x00, 0x66, 0xCC);
    public static Color HighlightInactive => Dark ? SystemColors.ControlDark : Color.FromArgb(0xCC, 0xCC, 0xCC);
    public static Color Selection => Dark ? SystemColors.Highlight : Color.FromArgb(0x00, 0x78, 0xD7);

    // --- strips and menus ---------------------------------------------------------
    // Given explicitly rather than through SystemColors so a ToolStrip looks the same on
    // Linux, where the BCL still reports the XP palette (see docs/PLAN.md, decision 10).

    public static Color StripBackground => Dark ? SystemColors.Control : Color.FromArgb(0xF0, 0xF0, 0xF0);
    public static Color StripBorder => Dark ? SystemColors.ControlDark : Color.FromArgb(0xD6, 0xD6, 0xD6);
    public static Color StripGrip => Dark ? SystemColors.GrayText : Color.FromArgb(0xB0, 0xB0, 0xB0);
    public static Color StripItemHot => Dark ? DarkHover : Color.FromArgb(0xE5, 0xF1, 0xFB);
    public static Color StripItemPressed => Dark ? DarkPressed : Color.FromArgb(0xCC, 0xE4, 0xF7);
    public static Color StripItemChecked => Dark ? DarkPressed : Color.FromArgb(0xCC, 0xE4, 0xF7);
    public static Color StripItemBorder => Dark ? DarkAccent : Color.FromArgb(0x00, 0x78, 0xD7);
    public static Color StripSeparator => Dark ? SystemColors.ControlDark : Color.FromArgb(0xD7, 0xD7, 0xD7);
    public static Color MenuBackground => Dark ? SystemColors.Menu : Color.White;
    public static Color MenuBorder => Dark ? SystemColors.ControlDarkDark : Color.FromArgb(0xB6, 0xB6, 0xB6);
    public static Color MenuImageMargin => Dark ? SystemColors.ControlLight : Color.FromArgb(0xF6, 0xF6, 0xF6);
    public static Color MenuItemSelected => Dark ? DarkPressed : Color.FromArgb(0x91, 0xC9, 0xF7);
    public static Color MenuItemSelectedBorder => Dark ? DarkAccent : Color.FromArgb(0x91, 0xC9, 0xF7);
    public static Color MenuCheckBackground => Dark ? DarkPressed : Color.FromArgb(0xCC, 0xE4, 0xF7);
    public static Color MenuCheckBorder => Dark ? DarkAccent : Color.FromArgb(0x00, 0x78, 0xD7);
    public static Color StatusStripBackground => Dark ? SystemColors.Control : Color.FromArgb(0xF0, 0xF0, 0xF0);
    public static Color SizingGrip => Dark ? SystemColors.GrayText : Color.FromArgb(0xA0, 0xA0, 0xA0);
}
