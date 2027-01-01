using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;

namespace System.Drawing;

[AttributeUsage(AttributeTargets.Assembly)]
public class BitmapSuffixInSameAssemblyAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Assembly)]
public class BitmapSuffixInSatelliteAssemblyAttribute : Attribute { }

[Serializable]
public sealed partial class Font
{
    private Font(SerializationInfo info, StreamingContext context) : this(
        info.GetString("Name") ?? FontFamily.GenericSansSerif.Name, info.GetSingle("Size"),
        (FontStyle)info.GetValue("Style", typeof(FontStyle))!, (GraphicsUnit)info.GetValue("Unit", typeof(GraphicsUnit))!)
    { }

    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        info.AddValue("Name", Name);
        info.AddValue("Size", Size);
        info.AddValue("Style", Style);
        info.AddValue("Unit", Unit);
    }
}

[Serializable]
public sealed partial class Icon
{
    private Icon(SerializationInfo info, StreamingContext context)
    {
        using var buffer = new MemoryStream((byte[])info.GetValue("IconData", typeof(byte[]))!, writable: false);
        _bitmap = Decode(buffer, (Size)info.GetValue("IconSize", typeof(Size))!);
    }

    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        using var buffer = new MemoryStream();
        Save(buffer);
        info.AddValue("IconData", buffer.ToArray());
        info.AddValue("IconSize", Size);
    }
}

public sealed partial class Bitmap
{
    public static Bitmap FromResource(IntPtr hinstance, string bitmapName)
    {
        ArgumentNullException.ThrowIfNull(bitmapName);
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Native bitmap resources require Windows.");
        var handle = LoadBitmapW(hinstance, bitmapName);
        if (handle == IntPtr.Zero) throw new ArgumentException("Bitmap resource not found.", nameof(bitmapName));
        try { return FromHbitmap(handle); }
        finally { WindowsBitmap.DeleteObject(handle); }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr LoadBitmapW(IntPtr instance, string name);
}
