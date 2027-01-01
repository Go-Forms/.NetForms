namespace System.Windows.Forms.VisualStyles;

public enum ThemeSizeType
{
    Minimum,
    True,
    Draw,
}

public enum TextMetricsCharacterSet
{
    Ansi = 0,
    Default = 1,
    Symbol = 2,
    Mac = 77,
    ShiftJis = 128,
    Hangul = 129,
    Johab = 130,
    Gb2312 = 134,
    ChineseBig5 = 136,
    Greek = 161,
    Turkish = 162,
    Vietnamese = 163,
    Hebrew = 177,
    Arabic = 178,
    Baltic = 186,
    Russian = 204,
    Thai = 222,
    EastEurope = 238,
    Oem = 255,
}

[Flags]
public enum TextMetricsPitchAndFamilyValues
{
    FixedPitch = 1,
    Vector = 2,
    TrueType = 4,
    Device = 8,
}

public struct TextMetrics
{
    public int Height { get; set; }
    public int Ascent { get; set; }
    public int Descent { get; set; }
    public int InternalLeading { get; set; }
    public int ExternalLeading { get; set; }
    public int AverageCharWidth { get; set; }
    public int MaxCharWidth { get; set; }
    public int Weight { get; set; }
    public int Overhang { get; set; }
    public int DigitizedAspectX { get; set; }
    public int DigitizedAspectY { get; set; }
    public char FirstChar { get; set; }
    public char LastChar { get; set; }
    public char DefaultChar { get; set; }
    public char BreakChar { get; set; }
    public bool Italic { get; set; }
    public bool Underlined { get; set; }
    public bool StruckOut { get; set; }
    public TextMetricsPitchAndFamilyValues PitchAndFamily { get; set; }
    public TextMetricsCharacterSet CharSet { get; set; }
}
