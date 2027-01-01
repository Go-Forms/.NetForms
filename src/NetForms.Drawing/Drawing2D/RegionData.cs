namespace System.Drawing.Drawing2D;

/// <summary>A serialized GDI+ region. The data is independent of the source Region's lifetime.</summary>
public sealed class RegionData
{
    internal RegionData(byte[] data) => Data = data;
    public byte[] Data { get; set; }
}
