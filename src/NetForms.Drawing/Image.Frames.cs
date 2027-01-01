using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;

namespace System.Drawing;

[Serializable]
public abstract partial class Image : ISerializable
{
    internal abstract class FrameSource
    {
        internal abstract int Count { get; }
        internal virtual int SelectableCount => Count;
        internal abstract FrameDimension Dimension { get; }
        internal abstract Bitmap Decode(int index);
        internal abstract byte[] Encoded { get; }
    }

    private Dictionary<int, PropertyItem>? _properties;
    internal FrameSource? Frames { get; set; }
    // Image.Save(Gif) preserves the encoded animation on the original image.
    // A clone can still switch frames but saves its current raster. A page
    // decoder (e.g. TIFF) is never an instruction to copy the input file.
    internal (ImageFormat Format, byte[] Bytes)? OriginalAnimation { get; set; }
    internal int ActiveFrame { get; private set; }
    internal FrameDimension Dimension => Frames?.Dimension ??
        (RawFormat.Equals(ImageFormat.Gif) ? FrameDimension.Time : FrameDimension.Page);
    public Guid[] FrameDimensionsList => [Dimension.Guid];

    public int GetFrameCount(FrameDimension dimension)
    {
        ArgumentNullException.ThrowIfNull(dimension);
        if (SkBitmap == null) throw new ArgumentException("The image has been disposed.");
        if (!dimension.Equals(Dimension) && !RawFormat.Equals(ImageFormat.MemoryBmp))
            throw new ExternalException("The image does not contain the requested frame dimension.");
        return Frames?.Count ?? 1;
    }

    public int SelectActiveFrame(FrameDimension dimension, int frameIndex)
    {
        int count = GetFrameCount(dimension);
        if (RawFormat.Equals(ImageFormat.MemoryBmp)) return 0;
        if ((uint)frameIndex >= (uint)(Frames?.SelectableCount ?? count))
            throw new ExternalException("The frame is outside this image.");
        if (frameIndex == ActiveFrame || Frames == null) return 0;

        // Decode first and transfer ownership only after success. An invalid
        // later frame must not invalidate the current one.
        using var decoded = Frames.Decode(frameIndex);
        if (this is Bitmap bitmap) bitmap.TakeRaster(decoded);
        if (Dimension.Equals(FrameDimension.Page)) _properties = decoded._properties;
        PixelFormat = decoded.PixelFormat;
        Flags = decoded.Flags;
        _palette = decoded._palette;
        Indices = decoded.Indices;
        HorizontalResolution = decoded.HorizontalResolution;
        VerticalResolution = decoded.VerticalResolution;
        ActiveFrame = frameIndex;
        return 0;
    }

    public int[] PropertyIdList
    {
        get
        {
            if (_properties == null) return [];
            var keys = new int[_properties.Count];
            _properties.Keys.CopyTo(keys, 0);
            return keys;
        }
    }

    public PropertyItem[] PropertyItems
    {
        get
        {
            if (_properties == null) return [];
            var items = new PropertyItem[_properties.Count];
            int i = 0;
            foreach (var value in _properties.Values) items[i++] = value.Copy();
            return items;
        }
    }

    public PropertyItem? GetPropertyItem(int propid) => _properties?.TryGetValue(propid, out var item) == true
        ? item.Copy() : throw new ArgumentException("The image does not contain that property.");

    public void SetPropertyItem(PropertyItem propitem)
    {
        ArgumentNullException.ThrowIfNull(propitem);
        if ((uint)propitem.Len > (uint)(propitem.Value?.Length ?? 0)) throw new ArgumentException("Invalid property length.");
        (_properties ??= new())[propitem.Id] = propitem.Copy();
    }

    public void RemovePropertyItem(int propid)
    {
        if (_properties?.Remove(propid) == true) return;
        if (_properties == null) throw new ExternalException("The image has no properties.");
        throw new ArgumentException("The image does not contain that property.");
    }

    internal void AddMetadata(int id, short type, byte[] bytes) =>
        (_properties ??= new())[id] = new PropertyItem(id, type, bytes);

    internal int DelayMilliseconds(int frame)
    {
        const int delayTag = 0x5100;
        if (_properties?.TryGetValue(delayTag, out var item) == true && item.Value is { } data && (uint)frame < (uint)(data.Length / 4))
        {
            int delay = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4 * frame));
            if (delay > 0) return (int)Math.Min(int.MaxValue, (long)delay * 10);
        }
        return 100;
    }

    internal byte[] ResourceData()
    {
        if (this is Metafile metafile) return metafile.Encoded.ToArray();
        if (OriginalAnimation is { } animation && RawFormat.Equals(animation.Format))
            return (byte[])animation.Bytes.Clone();
        using var stream = new MemoryStream();
        Save(stream, Frames == null ? ImageFormat.Png : RawFormat);
        return stream.ToArray();
    }

    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        info.AddValue("Data", ResourceData());
    }
}

[Serializable]
public sealed partial class Bitmap
{
    private Bitmap(SerializationInfo info, StreamingContext context) =>
        Decode((byte[])info.GetValue("Data", typeof(byte[]))!);

    internal void TakeRaster(Bitmap decoded)
    {
        if (_lock != null) throw new InvalidOperationException("The bitmap is locked.");
        (SkBitmap, decoded.SkBitmap) = (decoded.SkBitmap, SkBitmap);
        _straight = decoded._straight;
    }
}
