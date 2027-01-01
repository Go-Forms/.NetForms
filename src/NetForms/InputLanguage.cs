using System;
using System.Collections;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using NetForms.Platform;

namespace System.Windows.Forms;

public sealed class InputLanguage
{
    private readonly PlatformInputLanguage _layout;

    internal InputLanguage(PlatformInputLanguage layout) => _layout = layout;

    private static IPlatformInputLanguages? Provider
    {
        get
        {
#if NETFORMS_EXTERNAL_HOST
            return Application.PlatformIfCreated?.InputLanguages;
#else
            return Application.Platform.InputLanguages;
#endif
        }
    }

    private static PlatformInputLanguage Fallback =>
        new(IntPtr.Zero, CultureInfo.CurrentCulture, CultureInfo.CurrentCulture.DisplayName);

    public CultureInfo Culture => _layout.Culture;
    public IntPtr Handle => _layout.Handle;
    public string LayoutName => _layout.LayoutName;

    [AllowNull]
    public static InputLanguage CurrentInputLanguage
    {
        get => new(Provider?.Current ?? Fallback);
        set
        {
            if (Provider is { } provider) provider.Current = value?._layout ?? provider.Default;
            else if (value != null && !value.Equals(CurrentInputLanguage))
                throw new PlatformNotSupportedException("The current host does not support switching input languages.");
        }
    }

    public static InputLanguage DefaultInputLanguage => new(Provider?.Default ?? Fallback);

    public static InputLanguageCollection InstalledInputLanguages => new(Provider?.Installed ?? [Fallback]);

    public static InputLanguage? FromCulture(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        foreach (InputLanguage language in InstalledInputLanguages)
            if (language.Culture.Equals(culture)) return language;
        return null;
    }

    internal static InputLanguage Require(CultureInfo culture) => FromCulture(culture) ??
        throw new ArgumentException($"No keyboard layout is installed for {culture.Name}.", nameof(culture));

    public override bool Equals(object? value) => value is InputLanguage other && Handle == other.Handle &&
        (Handle != IntPtr.Zero || Culture.Equals(other.Culture));
    public override int GetHashCode() => Handle == IntPtr.Zero ? Culture.GetHashCode() : Handle.GetHashCode();
}

public class InputLanguageCollection : ReadOnlyCollectionBase
{
    internal InputLanguageCollection(System.Collections.Generic.IReadOnlyList<PlatformInputLanguage> entries)
    {
        foreach (var layout in entries) InnerList.Add(new InputLanguage(layout));
    }

    public InputLanguage this[int index] => (InputLanguage)InnerList[index]!;
    public bool Contains(InputLanguage? value) => InnerList.Contains(value);
    public int IndexOf(InputLanguage? value) => InnerList.IndexOf(value);
    public void CopyTo(InputLanguage[] array, int index) => InnerList.CopyTo(array, index);
}

public delegate void InputLanguageChangedEventHandler(object? sender, InputLanguageChangedEventArgs e);
public delegate void InputLanguageChangingEventHandler(object? sender, InputLanguageChangingEventArgs e);

public class InputLanguageChangedEventArgs : EventArgs
{
    public InputLanguageChangedEventArgs(CultureInfo culture, byte charSet) : this(InputLanguage.Require(culture), charSet) { }

    public InputLanguageChangedEventArgs(InputLanguage inputLanguage, byte charSet)
    {
        InputLanguage = inputLanguage ?? throw new ArgumentNullException(nameof(inputLanguage));
        CharSet = charSet;
    }

    public InputLanguage InputLanguage { get; }
    public CultureInfo Culture => InputLanguage.Culture;
    public byte CharSet { get; }
}

public class InputLanguageChangingEventArgs : CancelEventArgs
{
    public InputLanguageChangingEventArgs(CultureInfo culture, bool sysCharSet) : this(InputLanguage.Require(culture), sysCharSet) { }

    public InputLanguageChangingEventArgs(InputLanguage inputLanguage, bool sysCharSet)
    {
        InputLanguage = inputLanguage ?? throw new ArgumentNullException(nameof(inputLanguage));
        SysCharSet = sysCharSet;
    }

    public InputLanguage InputLanguage { get; }
    public CultureInfo Culture => InputLanguage.Culture;
    public bool SysCharSet { get; }
}

public partial class Form
{
    internal ImeMode PropagatedImeMode { get; private set; } = ImeMode.Inherit;

    // Managed controls share one native input context. Restore its previous mode when focus
    // leaves a control that requested a specific mode for one that lets the host choose.
    internal void ApplyFocusedImeMode()
    {
        var handle = PlatformWindow?.NativeHandle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero || !ImeModeConversion.IsCurrentConversionTableSupported) return;
        var mode = FocusedControl?.ImeMode ?? ImeMode.NoControl;
        if (mode is ImeMode.NoControl or ImeMode.Inherit)
        {
            mode = PropagatedImeMode;
            PropagatedImeMode = ImeMode.Inherit;
        }
        else if (PropagatedImeMode == ImeMode.Inherit)
        {
            PropagatedImeMode = ImeContext.GetImeMode(handle);
        }
        ImeContext.SetImeStatus(mode, handle);
    }

    [Category("Behavior")]
    [Description("Occurs before the input language is changed.")]
    public event InputLanguageChangingEventHandler? InputLanguageChanging;

    [Category("Behavior")]
    [Description("Occurs after the input language changes.")]
    public event InputLanguageChangedEventHandler? InputLanguageChanged;

    protected virtual void OnInputLanguageChanging(InputLanguageChangingEventArgs e) => InputLanguageChanging?.Invoke(this, e);

    protected virtual void OnInputLanguageChanged(InputLanguageChangedEventArgs e) => InputLanguageChanged?.Invoke(this, e);
}
