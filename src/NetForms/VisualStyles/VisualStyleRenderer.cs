using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.VisualStyles;

/// <summary>
/// A reusable part of the NetForms theme. Layout, painting and hit testing use the same
/// geometry on every platform, including when there is no native window or device context.
/// </summary>
public sealed partial class VisualStyleRenderer
{
    private SafeHandle? _handle;
    private string _kind = string.Empty;

    public VisualStyleRenderer(VisualStyleElement element) : this(element.ClassName, element.Part, element.State) { }
    public VisualStyleRenderer(string className, int part, int state) => SetParameters(className, part, state);

    public static bool IsSupported => true;
    public string Class { get; private set; } = string.Empty;
    public int Part { get; private set; }
    public int State { get; private set; }
    public int LastHResult { get; private set; }

    /// <summary>A borrowed native theme handle for host interop, or zero on a managed-only host.</summary>
    public IntPtr Handle
    {
        get
        {
#if NETFORMS_EXTERNAL_HOST
            _handle ??= Application.PlatformIfCreated?.OpenVisualStyle(Class);
#else
            _handle ??= Application.Platform.OpenVisualStyle(Class);
#endif
            return _handle?.DangerousGetHandle() ?? IntPtr.Zero;
        }
    }

    private static string Kind(string className) =>
        className.Equals("Explorer::TreeView", StringComparison.OrdinalIgnoreCase) ? "TREEVIEW" : className.ToUpperInvariant();

    // Parts are class-specific. Zero addresses the class itself. State numbers are
    // deliberately open-ended: a newer state can use the normal face of an older theme.
    private static bool Defined(string kind, int part) => part >= 0 && part <= (kind switch
    {
        "BUTTON" or "SCROLLBAR" or "TAB" => 11,
        "COMBOBOX" or "EDIT" => 9,
        "PAGE" or "SPIN" or "TREEVIEW" => 4,
        "TRACKBAR" or "LISTVIEW" => 10,
        "EXPLORERBAR" or "PROGRESS" => 12,
        "HEADER" or "TOOLTIP" => 7,
        "MENUBAND" or "TRAYNOTIFY" => 2,
        "MENU" => 27,
        "REBAR" or "TASKBAR" => 8,
        "STARTPANEL" => 19,
        "STATUS" or "TASKBAND" => 3,
        "CLOCK" => 1,
        "TOOLBAR" => 7,
        "WINDOW" => 39,
        _ => -1,
    });

    public static bool IsElementDefined(VisualStyleElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return Defined(Kind(element.ClassName), element.Part);
    }

    public void SetParameters(VisualStyleElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        SetParameters(element.ClassName, element.Part, element.State);
    }

    public void SetParameters(string className, int part, int state)
    {
        ArgumentNullException.ThrowIfNull(className);
        string kind = Kind(className);
        if (!Defined(kind, part)) throw new ArgumentException($"The theme does not define part {part} of '{className}'.");
        if (!string.Equals(Class, className, StringComparison.OrdinalIgnoreCase))
        {
            _handle?.Dispose();
            _handle = null;
        }
        Class = className;
        _kind = kind;
        Part = part;
        State = state;
        LastHResult = 0;
    }

    private static Graphics Context(IDeviceContext dc) => dc switch
    {
        Graphics g => g,
        DrawItemEventArgs args => args.Graphics,
        PaintEventArgs args => args.Graphics,
        null => throw new ArgumentNullException(nameof(dc)),
        _ => throw new ArgumentException("Only Graphics device contexts are supported.", nameof(dc)),
    };

    private static T Check<T>(T value, string name = "prop") where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new InvalidEnumArgumentException(name, Convert.ToInt32(value), typeof(T));

    private int InteractionState => (_kind, Part) switch
    {
        ("SCROLLBAR", 1) or ("BUTTON", 2 or 3) when State > 0 => (State - 1) % 4 + 1,
        ("TRACKBAR", >= 3 and <= 8) when State == 5 => 4,
        ("TRACKBAR", >= 3 and <= 8) when State == 4 => 1,
        _ => State,
    };

    private Color SurfaceColor => (_kind, Part) switch
    {
        ("EDIT", _) => State is 4 or 6 ? SystemColors.Control : SystemColors.Window,
        ("TAB", 9 or 10) or ("TAB", <= 8) when Part >= 9 || State == 3 => SystemColors.Window,
        ("PROGRESS", 1 or 2) or ("TRACKBAR", 1 or 2) => Theme.ProgressTrack,
        ("PROGRESS", _) => Theme.ProgressFill,
        ("TRACKBAR", >= 3 and <= 8) => InteractionState switch
        {
            4 => Theme.ButtonFaceDisabled, 3 => Theme.ButtonBorderPressed, 2 => Theme.ButtonBorderHot, _ => Theme.Accent,
        },
        ("SCROLLBAR", 2 or 3) => InteractionState switch
        {
            2 => Theme.ScrollThumbHot, 3 => Theme.ScrollThumbPressed, 4 => Theme.ScrollThumbDisabled, _ => Theme.ScrollThumb,
        },
        ("SCROLLBAR", _) => Theme.ScrollTrack,
        ("TREEVIEW" or "LISTVIEW", 1) => State is 3 or 6 ? Theme.Highlight : State == 5 ? Theme.HighlightInactive : SystemColors.Window,
        ("TOOLTIP", _) => SystemColors.Info,
        ("WINDOW", >= 1 and <= 6) => State == 2 ? SystemColors.InactiveCaption : SystemColors.ActiveCaption,
        ("MENU", _) => State == 2 ? Theme.MenuItemSelected : SystemColors.Menu,
        ("STATUS" or "REBAR" or "TASKBAR" or "TRAYNOTIFY", _) => SystemColors.Control,
        _ => InteractionState switch
        {
            2 => Theme.ButtonFaceHot, 3 => Theme.ButtonFacePressed, 4 => Theme.ButtonFaceDisabled, _ => Theme.ButtonFace,
        },
    };

    private Color BorderColor => _kind switch
    {
        "PROGRESS" or "TRACKBAR" => Theme.ProgressTrackBorder,
        "EDIT" => State switch
        {
            2 or 3 or 5 => Theme.WindowBorderFocused, 4 => Theme.ButtonBorderDisabled, _ => Theme.WindowBorder,
        },
        "TAB" when Part >= 9 || State == 3 => Theme.ScrollThumb,
        _ => InteractionState switch
        {
            2 => Theme.ButtonBorderHot, 3 => Theme.ButtonBorderPressed, 4 => Theme.ButtonBorderDisabled,
            5 => Theme.ButtonBorderDefault, _ => Theme.ButtonBorder,
        },
    };

    private Color TextColor => InteractionState == 4 ? Theme.DisabledText : _kind switch
    {
        "TOOLTIP" => SystemColors.InfoText,
        "TREEVIEW" or "LISTVIEW" when State is 3 or 6 => Theme.HighlightText,
        "EDIT" => SystemColors.WindowText,
        "WINDOW" when Part is >= 1 and <= 6 => State == 2 ? SystemColors.InactiveCaptionText : SystemColors.ActiveCaptionText,
        _ => SystemColors.ControlText,
    };

    public Color GetColor(ColorProperty prop) => Check(prop) switch
    {
        ColorProperty.BorderColor or ColorProperty.BorderColorHint => BorderColor,
        ColorProperty.TextColor or ColorProperty.GlyphTextColor => TextColor,
        ColorProperty.EdgeLightColor => SystemColors.ControlLight,
        ColorProperty.EdgeHighlightColor => SystemColors.ControlLightLight,
        ColorProperty.EdgeShadowColor => SystemColors.ControlDark,
        ColorProperty.EdgeDarkShadowColor or ColorProperty.ShadowColor => SystemColors.ControlDarkDark,
        ColorProperty.AccentColorHint or ColorProperty.GlowColor => Theme.Accent,
        ColorProperty.TransparentColor or ColorProperty.GlyphTransparentColor => Color.Transparent,
        ColorProperty.TextBorderColor or ColorProperty.TextShadowColor => Color.Empty,
        _ => SurfaceColor,
    };

    public bool IsBackgroundPartiallyTransparent() => (_kind, Part) switch
    {
        ("BUTTON", _) or ("COMBOBOX", 1) or ("HEADER", _) or ("TAB", >= 1 and <= 8) or ("SCROLLBAR", 1)
            or ("TRACKBAR", >= 3 and <= 8) or ("TREEVIEW", 4) => true,
        _ => false,
    };

    public bool GetBoolean(BooleanProperty prop) => Check(prop) switch
    {
        BooleanProperty.Transparent or BooleanProperty.GlyphTransparent => IsBackgroundPartiallyTransparent(),
        BooleanProperty.BorderOnly => _kind == "BUTTON" && Part == 4,
        BooleanProperty.BackgroundFill => !IsBackgroundPartiallyTransparent(),
        BooleanProperty.AutoSize or BooleanProperty.GlyphOnly or BooleanProperty.UniformSizing => FixedSize,
        BooleanProperty.MirrorImage => _kind is "SCROLLBAR" or "COMBOBOX" or "SPIN",
        _ => false,
    };

    public int GetInteger(IntegerProperty prop) => Check(prop) switch
    {
        IntegerProperty.AlphaLevel or IntegerProperty.Saturation => 255,
        IntegerProperty.ImageCount or IntegerProperty.BorderSize => 1,
        IntegerProperty.GlyphIndex => Math.Max(0, State - 1),
        IntegerProperty.ProgressChunkSize => ProgressBarRenderer.ChunkThickness,
        IntegerProperty.ProgressSpaceSize => ProgressBarRenderer.ChunkSpaceThickness,
        IntegerProperty.Width => NaturalSize.Width,
        IntegerProperty.Height => NaturalSize.Height,
        IntegerProperty.MinDpi1 => 96,
        _ => 0,
    };

    public int GetEnumValue(EnumProperty prop) => Check(prop) switch
    {
        EnumProperty.BackgroundType => (int)BackgroundType.BorderFill,
        EnumProperty.BorderType => (int)(_kind == "BUTTON" && Part == 2 ? BorderType.Ellipse : BorderType.Rectangle),
        EnumProperty.FillType => (int)FillType.Solid,
        EnumProperty.SizingType => (int)(FixedSize ? SizingType.FixedSize : SizingType.Stretch),
        EnumProperty.HorizontalAlignment or EnumProperty.ContentAlignment => _kind == "BUTTON" && Part == 1 ? 1 : 0,
        EnumProperty.VerticalAlignment => (int)VerticalAlignment.Center,
        _ => 0,
    };

    public Point GetPoint(PointProperty prop) => Check(prop) switch
    {
        PointProperty.MinSize or PointProperty.MinSize1 => new Point(MinimumSize.Width, MinimumSize.Height),
        _ => Point.Empty,
    };

    public Font? GetFont(IDeviceContext dc, FontProperty prop)
    {
        _ = Context(dc);
        Check(prop);
        // No part of the managed theme overrides the control's font.
        return null;
    }

    public string GetString(StringProperty prop) { Check(prop); return string.Empty; }
    public string GetFilename(FilenameProperty prop) { Check(prop); return string.Empty; }
}
