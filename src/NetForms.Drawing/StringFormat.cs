using System;
using System.ComponentModel;
using System.Globalization;

namespace System.Drawing;

public enum StringDigitSubstitute { User, None, National, Traditional }

public enum StringUnit { World, Display, Pixel, Point, Inch, Document, Millimeter, Em = 32 }

public struct CharacterRange : IEquatable<CharacterRange>
{
    public CharacterRange(int First, int Length) => (this.First, this.Length) = (First, Length);
    public int First { get; set; }
    public int Length { get; set; }
    public readonly bool Equals(CharacterRange other) => First == other.First && Length == other.Length;
    public override readonly bool Equals(object? obj) => obj is CharacterRange range && Equals(range);
    public override readonly int GetHashCode() => HashCode.Combine(First, Length);
    public static bool operator ==(CharacterRange cr1, CharacterRange cr2) => cr1.Equals(cr2);
    public static bool operator !=(CharacterRange cr1, CharacterRange cr2) => !cr1.Equals(cr2);
}

public sealed class StringFormat : MarshalByRefObject, IDisposable, ICloneable
{
    private StringAlignment _alignment, _lineAlignment;
    private StringTrimming _trimming = StringTrimming.Character;
    private Text.HotkeyPrefix _prefix;
    private int _language;
    private CharacterRange[] _ranges = [];
    private float[] _tabs = [];
    private float _tabOffset;

    public StringFormat() { }

    public StringFormat(StringFormatFlags options) : this(options, 0) { }

    public StringFormat(StringFormatFlags options, int language)
    {
        FormatFlags = options;
        _language = (ushort)language;
    }

    public StringFormat(StringFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        FormatFlags = format.FormatFlags;
        Alignment = format.Alignment;
        LineAlignment = format.LineAlignment;
        Trimming = format.Trimming;
        HotkeyPrefix = format.HotkeyPrefix;
        _language = format._language;
        _tabOffset = format._tabOffset;
        _tabs = (float[])format._tabs.Clone();
        _ranges = (CharacterRange[])format._ranges.Clone();
        DigitSubstitutionLanguage = format.DigitSubstitutionLanguage;
        DigitSubstitutionMethod = format.DigitSubstitutionMethod;
    }

    public StringFormatFlags FormatFlags { get; set; }
    public StringAlignment Alignment { get => _alignment; set => _alignment = Validate(value); }
    public StringAlignment LineAlignment { get => _lineAlignment; set => _lineAlignment = Validate(value); }
    public StringTrimming Trimming { get => _trimming; set => _trimming = Validate(value); }
    public Text.HotkeyPrefix HotkeyPrefix { get => _prefix; set => _prefix = Validate(value); }
    public StringDigitSubstitute DigitSubstitutionMethod { get; private set; }
    public int DigitSubstitutionLanguage { get; private set; }

    private static T Validate<T>(T value) where T : struct, Enum => Enum.IsDefined(value)
        ? value : throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));

    internal ReadOnlySpan<CharacterRange> Ranges => _ranges;
    internal ReadOnlySpan<float> Tabs => _tabs;
    internal float TabOffset => _tabOffset;

    public void SetMeasurableCharacterRanges(CharacterRange[] ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        if (ranges.Length > 32) throw new OverflowException("At most 32 ranges can be measured at once.");
        _ranges = (CharacterRange[])ranges.Clone();
    }

    public void SetTabStops(float firstTabOffset, float[] tabStops)
    {
        ArgumentNullException.ThrowIfNull(tabStops);
        if (firstTabOffset < 0) throw new ArgumentException("The tab offset must be nonnegative.");
        if (tabStops.Length == 0) return;
        // GDI+ reserves negative intervals and reports NotImplemented for them.
        if (Array.Exists(tabStops, t => t < 0)) throw new NotImplementedException("Negative tab intervals are reserved.");
        _tabOffset = firstTabOffset;
        _tabs = (float[])tabStops.Clone();
    }

    public float[] GetTabStops(out float firstTabOffset)
    {
        firstTabOffset = _tabOffset;
        return (float[])_tabs.Clone();
    }

    public void SetDigitSubstitution(int language, StringDigitSubstitute substitute)
    {
        DigitSubstitutionLanguage = (ushort)language;
        DigitSubstitutionMethod = substitute;
    }

    internal string SubstituteDigits(string text)
    {
        if (DigitSubstitutionMethod is not (StringDigitSubstitute.National or StringDigitSubstitute.Traditional) ||
            !text.AsSpan().ContainsAnyInRange('0', '9')) return text;
        int language = DigitSubstitutionLanguage != 0 ? DigitSubstitutionLanguage : _language;
        CultureInfo culture;
        try { culture = language == 0 ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(language); }
        catch (CultureNotFoundException) { return text; }
        var digits = culture.NumberFormat.NativeDigits;
        if (digits[0] == "0" || Array.Exists(digits, d => d.Length != 1)) return text;
        return string.Create(text.Length, (text, digits), static (span, state) =>
        {
            for (int i = 0; i < state.text.Length; i++)
            {
                char c = state.text[i];
                span[i] = char.IsAsciiDigit(c) ? state.digits[c - '0'][0] : c;
            }
        });
    }

    public static StringFormat GenericDefault => new StringFormat();

    public static StringFormat GenericTypographic => new StringFormat(StringFormatFlags.FitBlackBox | StringFormatFlags.LineLimit | StringFormatFlags.NoClip)
    {
        Trimming = StringTrimming.None,
    };

    public object Clone() => new StringFormat(this);

    public void Dispose() { }

    public override string ToString() => $"[StringFormat, FormatFlags={FormatFlags}]";
}
