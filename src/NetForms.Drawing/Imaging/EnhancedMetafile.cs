using System;
using System.IO;
using System.Text;
using SkiaSharp;
using Record = System.Drawing.Imaging.EmfPlusRecordType;

namespace System.Drawing.Imaging;

/// <summary>EMR records use byte offsets and 32-bit alignment, including nested EMF+ comments.</summary>
internal sealed class EnhancedMetafile : IDisposable
{
    private readonly MemoryStream _stream = new();
    private readonly BinaryWriter _output;
    private int _records;

    internal EnhancedMetafile(Rectangle frame, MetafileHeader header, int pxX, int pxY, int mmX, int mmY, string? description)
    {
        _output = new(_stream);
        int start = Begin(Record.EmfHeader);
        Rect(frame);
        int Units(int value, float dpi) => checked((int)Math.Round(value * 2540.0 / dpi));
        Ints(Units(frame.Left, header.DpiX), Units(frame.Top, header.DpiY),
            Units(frame.Right - 1, header.DpiX), Units(frame.Bottom - 1, header.DpiY));
        Ints(MetafileRecords.EmfSignature, 0x10000, 0, 0, 1);
        string label = string.IsNullOrEmpty(description) ? "" : "NetForms\0" + description + "\0\0";
        Ints(label.Length, label.Length == 0 ? 0 : 108, 0, pxX, pxY, mmX, mmY, 0, 0, 0, mmX * 1000, mmY * 1000);
        _output.Write(Encoding.Unicode.GetBytes(label));
        End(start);
    }

    private int Offset => checked((int)_stream.Position);
    private void Ints(params ReadOnlySpan<int> values)
    {
        foreach (int value in values) _output.Write(value);
    }

    private void Rect(Rectangle bounds) => Ints(bounds.Left, bounds.Top, bounds.Right - 1, bounds.Bottom - 1);

    private int Begin(Record type)
    {
        int start = Offset;
        Ints((int)type, 0);
        _records++;
        return start;
    }

    private void Patch(int offset, int value)
    {
        long back = _stream.Position;
        _stream.Position = offset;
        _output.Write(value);
        _stream.Position = back;
    }

    private void Align()
    {
        while ((Offset & 3) != 0) _output.Write((byte)0);
    }

    private void End(int start)
    {
        Align();
        Patch(start + 4, Offset - start);
    }

    internal void Plus(Record record, int flags, Action<BinaryWriter>? payload)
    {
        int comment = Begin(Record.EmfGdiComment);
        Ints(0, MetafileRecords.PlusSignature);
        int start = Offset;
        Ints((int)record | flags << 16, 0, 0);
        payload?.Invoke(_output);
        Align();
        Patch(start + 8, Offset - start - 12);
        Patch(start + 4, Offset - start);
        Patch(comment + 8, Offset - comment - 12);
        End(comment);
    }

    internal void Comment(byte[] data, bool plus)
    {
        if (plus)
        {
            Plus(Record.Comment, (-data.Length) & 3, w => w.Write(data));
            return;
        }
        int record = Begin(Record.EmfGdiComment);
        _output.Write(data.Length);
        _output.Write(data);
        End(record);
    }

    internal void Image(SKBitmap pixels, Rectangle frame)
    {
        using var img = SKImage.FromBitmap(pixels);
        using var png = img.Encode(SKEncodedImageFormat.Png, 100);
        Plus(Record.Object, 0x500, w =>
        {
            Ints(MetafileRecords.PlusVersion, 1, 0, 0, 0, 0, 1);
            w.Write(png.AsSpan());
        });
        Plus(Record.DrawImage, 0, w =>
        {
            Ints(-1, (int)GraphicsUnit.Pixel, 0, 0);
            w.Write((float)pixels.Width);
            w.Write((float)pixels.Height);
            w.Write((float)frame.X);
            w.Write((float)frame.Y);
            w.Write((float)frame.Width);
            w.Write((float)frame.Height);
        });
    }

    internal void Dib(SKBitmap pixels, Rectangle frame)
    {
        int record = Begin(Record.EmfStretchDIBits);
        int bytes = checked(frame.Width * frame.Height * 4);
        Rect(frame);
        Ints(frame.Left, frame.Top, 0, 0, frame.Width, frame.Height);
        Ints(80, 40, 120, bytes, 0, 0x00CC0020, frame.Width, frame.Height);
        Ints(40, frame.Width, -frame.Height, (32 << 16) | 1, 0, bytes, 0, 0, 0, 0);
        // BI_RGB has no alpha channel. Composite over paper white for the GDI fallback.
        ReadOnlySpan<byte> original = pixels.GetPixelSpan();
        byte[] line = new byte[frame.Width * 4];
        for (int y = 0; y < frame.Height; y++)
        {
            var row = original.Slice(y * pixels.RowBytes, line.Length);
            for (int i = 0; i < line.Length; i += 4)
            {
                int white = 255 - row[i + 3];
                line[i] = (byte)(white + row[i]);
                line[i + 1] = (byte)(white + row[i + 1]);
                line[i + 2] = (byte)(white + row[i + 2]);
            }
            _output.Write(line);
        }
        End(record);
    }

    internal byte[] Finish()
    {
        int eof = Begin(Record.EmfEof);
        Ints(0, 16, 20);
        End(eof);
        Patch(48, Offset);
        Patch(52, _records);
        return _stream.ToArray();
    }

    public void Dispose()
    {
        _output.Dispose();
        _stream.Dispose();
    }
}
