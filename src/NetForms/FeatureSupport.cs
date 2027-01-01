using System;
using System.Reflection;

namespace System.Windows.Forms;

public interface IFeatureSupport
{
    bool IsPresent(object feature);
    bool IsPresent(object feature, Version minimumVersion);
    Version? GetVersionPresent(object feature);
}

/// <summary>Version checks for features identified by a public static field on a provider.</summary>
public abstract class FeatureSupport : IFeatureSupport
{
    protected FeatureSupport() { }

    public static bool IsPresent(string featureClassName, string featureConstName) =>
        GetVersionPresent(featureClassName, featureConstName) != null;

    public static bool IsPresent(string featureClassName, string featureConstName, Version minimumVersion) =>
        GetVersionPresent(featureClassName, featureConstName) is { } version && version >= minimumVersion;

    public static Version? GetVersionPresent(string featureClassName, string featureConstName)
    {
        if (string.IsNullOrEmpty(featureClassName)) return null;
        var type = Type.GetType(featureClassName, throwOnError: false);
        if (type == null || !typeof(IFeatureSupport).IsAssignableFrom(type)) return null;
        var field = type.GetField(featureConstName, BindingFlags.Public | BindingFlags.Static);
        if (field?.GetValue(null) is not { } feature) return null;
        var provider = (IFeatureSupport)Activator.CreateInstance(type)!;
        return provider.GetVersionPresent(feature);
    }

    public virtual bool IsPresent(object feature) => GetVersionPresent(feature) != null;
    public virtual bool IsPresent(object feature, Version minimumVersion) =>
        GetVersionPresent(feature) is { } version && version >= minimumVersion;
    public abstract Version? GetVersionPresent(object feature);
}

public class OSFeature : FeatureSupport
{
    public static readonly object LayeredWindows = new();
    public static readonly object Themes = new();
    public static OSFeature Feature { get; } = new();

    protected OSFeature() { }

    // WinForms uses 0.0.0.0 to indicate support for features without a separate
    // version number. Both the desktop and view hosts honor opacity and themes.
    private static readonly Version s_supported = new(0, 0, 0, 0);
    public override Version? GetVersionPresent(object feature) =>
        ReferenceEquals(feature, LayeredWindows) || ReferenceEquals(feature, Themes) ? s_supported : null;

    // These are the metrics exposed by SystemInformation. Their availability
    // is independent of whether the corresponding animation or effect is on.
    public static bool IsPresent(SystemParameter enumVal) => Enum.IsDefined(enumVal);
}

public enum SystemParameter
{
    DropShadow,
    FlatMenu,
    FontSmoothingContrastMetric,
    FontSmoothingTypeMetric,
    MenuFadeEnabled,
    SelectionFade,
    ToolTipAnimationMetric,
    UIEffects,
    CaretWidthMetric,
    VerticalFocusThicknessMetric,
    HorizontalFocusThicknessMetric,
}
