using System.Buffers.Binary;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Windows.Forms;

public partial class DataObject
{
    private static Encoding TextEncoding(string format)
    {
        if (format == DataFormats.UnicodeText || format == DataFormats.StringFormat || format == "FileNameW")
            return Encoding.Unicode;
        if (format == DataFormats.Html || !OperatingSystem.IsWindows()) return Encoding.UTF8;
        int codePage = format == DataFormats.OemText ? GetOEMCP() : GetACP();
        return CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.UTF8;
    }

    internal static byte[] Encode(string name, object? value)
    {
        if (value is string text) return TextEncoding(name).GetBytes(text + '\0');
        if (value is JsonData json) return Encoding.UTF8.GetBytes(json.Json + '\0');
        if (value is string[] files && files.Length > 0)
        {
            if (name != DataFormats.FileDrop) return TextEncoding(name).GetBytes(files[0] + '\0');
            var names = Encoding.Unicode.GetBytes(string.Join('\0', files) + "\0\0");
            // DROPFILES: pFiles, POINT, fNC, fWide, followed by a double-null terminated list.
            var result = new byte[names.Length + 20];
            BinaryPrimitives.WriteInt32LittleEndian(result, 20);
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(16), 1);
            names.CopyTo(result, 20);
            return result;
        }
        if (value is byte[] bytes) return bytes;
        if (value is MemoryStream memory) return memory.ToArray();
        if (value is Stream stream)
        {
            using var buffer = new MemoryStream();
            long position = stream.CanSeek ? stream.Position : 0;
            try { if (stream.CanSeek) stream.Position = 0; stream.CopyTo(buffer); }
            finally { if (stream.CanSeek) stream.Position = position; }
            return buffer.ToArray();
        }
        if (value is Image image) return image.ResourceData();
        throw new COMException("No OLE representation for this value.", InvalidFormat);
    }

    internal static object Decode(string name, byte[] bytes)
    {
        if (name == DataFormats.FileDrop)
        {
            if (bytes.Length < 20) throw new COMException("Invalid file list.", InvalidMedium);
            int start = BinaryPrimitives.ReadInt32LittleEndian(bytes);
            if (start < 20 || start >= bytes.Length) throw new COMException("Invalid file list.", InvalidMedium);
            bool wide = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16)) != 0;
            var encoding = wide ? Encoding.Unicode : TextEncoding("FileName");
            var list = encoding.GetString(bytes, start, bytes.Length - start);
            int end = list.IndexOf("\0\0", StringComparison.Ordinal);
            return (end < 0 ? list : list[..end]).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
        if (IsText(name) || name == DataFormats.Html || name == DataFormats.Rtf ||
            name == DataFormats.CommaSeparatedValue || name == DataFormats.OemText || name is "FileName" or "FileNameW")
        {
            string text = TextEncoding(name).GetString(bytes);
            int end = text.IndexOf('\0');
            if (end >= 0) text = text[..end];
            return name is "FileName" or "FileNameW" ? new[] { text } : text;
        }
        if (name == typeof(Bitmap).FullName || name == DataFormats.Bitmap)
            return Image.FromStream(new MemoryStream(bytes));
        return new MemoryStream(bytes);
    }

    private static IntPtr AllocateGlobal(byte[] bytes)
    {
        IntPtr handle = GlobalAlloc(0x42, (nuint)Math.Max(bytes.Length, 1));
        if (handle == IntPtr.Zero) throw new OutOfMemoryException();
        try { CopyToGlobal(handle, bytes); return handle; }
        catch { GlobalFree(handle); throw; }
    }

    private static void CopyToGlobal(IntPtr handle, byte[] bytes)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("OLE media require Windows.");
        if (GlobalSize(handle) < (nuint)bytes.Length)
            throw new COMException("The destination is too small.", unchecked((int)0x80030070));
        var pointer = GlobalLock(handle);
        if (pointer == IntPtr.Zero) throw new COMException("Cannot lock OLE storage.", InvalidMedium);
        try { Marshal.Copy(bytes, 0, pointer, bytes.Length); }
        finally { GlobalUnlock(handle); }
    }

    private static byte[] ReadGlobal(IntPtr handle)
    {
        var length = GlobalSize(handle);
        if (length == 0 || length > (nuint)Array.MaxLength)
            throw new COMException("Invalid OLE storage size.", InvalidMedium);
        var pointer = GlobalLock(handle);
        if (pointer == IntPtr.Zero) throw new COMException("Cannot lock OLE storage.", InvalidMedium);
        try
        {
            var bytes = new byte[(int)length];
            Marshal.Copy(pointer, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { GlobalUnlock(handle); }
    }

    [DllImport("kernel32.dll")] private static extern int GetACP();
    [DllImport("kernel32.dll")] private static extern int GetOEMCP();
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(int flags, nuint bytes);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr memory);
}
