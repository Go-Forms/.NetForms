using System;
using System.Runtime.InteropServices;

namespace System.Drawing.Imaging;

public delegate void PlayRecordCallback(EmfPlusRecordType recordType, int flags, int dataSize, IntPtr recordData);

[StructLayout(LayoutKind.Sequential, Pack = 2)]
public sealed class WmfPlaceableFileHeader
{
    internal const int Signature = unchecked((int)0x9AC6CDD7);
    public int Key { get; set; } = Signature;
    public short Hmf { get; set; }
    public short BboxLeft { get; set; }
    public short BboxTop { get; set; }
    public short BboxRight { get; set; }
    public short BboxBottom { get; set; }
    public short Inch { get; set; }
    public int Reserved { get; set; }
    public short Checksum { get; set; }
}

[StructLayout(LayoutKind.Sequential, Pack = 2)]
public sealed class MetaHeader
{
    public short Type { get; set; }
    public short HeaderSize { get; set; }
    public short Version { get; set; }
    public int Size { get; set; }
    public short NoObjects { get; set; }
    public int MaxRecord { get; set; }
    public short NoParameters { get; set; }

    internal MetaHeader Copy() => (MetaHeader)MemberwiseClone();
}

public sealed class MetafileHeader
{
    internal MetafileHeader() { }

    internal MetaHeader? Wmf { get; init; }
    internal bool Display { get; init; }
    internal RectangleF Frame { get; init; }
    public MetafileType Type { get; internal init; }
    public int MetafileSize { get; internal init; }
    public int Version { get; internal init; }
    public float DpiX { get; internal init; }
    public float DpiY { get; internal init; }
    public Rectangle Bounds => Rectangle.Round(Frame);
    public MetaHeader WmfHeader => Wmf?.Copy() ?? throw new ArgumentException("This is not a WMF metafile.");
    public int EmfPlusHeaderSize { get; internal init; }
    public int LogicalDpiX { get; internal init; }
    public int LogicalDpiY { get; internal init; }

    public bool IsWmf() => Type is MetafileType.Wmf or MetafileType.WmfPlaceable;
    public bool IsWmfPlaceable() => Type == MetafileType.WmfPlaceable;
    public bool IsEmf() => Type == MetafileType.Emf;
    public bool IsEmfOrEmfPlus() => IsEmf() || IsEmfPlus();
    public bool IsEmfPlus() => IsEmfPlusDual() || IsEmfPlusOnly();
    public bool IsEmfPlusDual() => Type == MetafileType.EmfPlusDual;
    public bool IsEmfPlusOnly() => Type == MetafileType.EmfPlusOnly;
    public bool IsDisplay() => Display;
}
