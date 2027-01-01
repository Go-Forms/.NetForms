using System;

namespace System.Drawing.Imaging;

public enum ColorMode
{
    Argb32Mode = 0,
    Argb64Mode = 1,
}

public enum ColorMapType
{
    Default = 0,
    Brush = 1,
}

public enum ColorChannelFlag
{
    ColorChannelC = 0,
    ColorChannelM = 1,
    ColorChannelY = 2,
    ColorChannelK = 3,
    ColorChannelLast = 4,
}

public enum DitherType
{
    None = 0,
    Solid = 1,
    Ordered4x4 = 2,
    Ordered8x8 = 3,
    Ordered16x16 = 4,
    Spiral4x4 = 5,
    Spiral8x8 = 6,
    DualSpiral4x4 = 7,
    DualSpiral8x8 = 8,
    ErrorDiffusion = 9,
}

[Flags]
public enum PaletteFlags
{
    HasAlpha = 1,
    GrayScale = 2,
    Halftone = 4,
}

public enum PaletteType
{
    Custom = 0,
    FixedBlackAndWhite = 2,
    FixedHalftone8 = 3,
    FixedHalftone27 = 4,
    FixedHalftone64 = 5,
    FixedHalftone125 = 6,
    FixedHalftone216 = 7,
    FixedHalftone252 = 8,
    FixedHalftone256 = 9,
}

[Flags]
public enum ImageFlags
{
    None = 0,
    Scalable = 1,
    HasAlpha = 2,
    HasTranslucent = 4,
    PartiallyScalable = 8,
    ColorSpaceRgb = 16,
    ColorSpaceCmyk = 32,
    ColorSpaceGray = 64,
    ColorSpaceYcbcr = 128,
    ColorSpaceYcck = 256,
    HasRealDpi = 4096,
    HasRealPixelSize = 8192,
    ReadOnly = 65536,
    Caching = 131072,
}
