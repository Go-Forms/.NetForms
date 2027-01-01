using System.Drawing;
using System.Reflection;

namespace System.Windows.Forms.VisualStyles;

/// <summary>Information about the managed theme used to paint NetForms controls.</summary>
public static class VisualStyleInformation
{
    public static bool IsSupportedByOS => true;
    public static bool IsEnabledByUser => true;
    public static string ColorScheme => "NormalColor";
    public static string Size => "NormalSize";
    public static string DisplayName => "NetForms";
    public static string Company => typeof(VisualStyleInformation).Assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? string.Empty;
    public static string Author => DisplayName;
    public static string Copyright => string.Empty;
    public static string Url => string.Empty;
    public static string Version => typeof(VisualStyleInformation).Assembly.GetName().Version?.ToString() ?? string.Empty;
    public static string Description => "NetForms control theme";
    public static bool SupportsFlatMenus => true;
    public static int MinimumColorDepth => 8;
    public static Color TextControlBorder => Theme.WindowBorder;
    public static Color ControlHighlightHot => Theme.ButtonBorderHot;
}
