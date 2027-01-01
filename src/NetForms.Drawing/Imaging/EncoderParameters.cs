using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Kind = System.Drawing.Imaging.EncoderParameterValueType;

namespace System.Drawing.Imaging;

public sealed class EncoderParameters : IDisposable
{
    public EncoderParameters() : this(1) { }
    public EncoderParameters(int count) => Param = new EncoderParameter[count];

    public EncoderParameter[] Param { get; set; }

    internal int? Value(Encoder encoder)
    {
        if (Param != null)
            foreach (var parameter in Param)
                if (parameter?.Id == encoder.Guid) return parameter.FirstValue;
        return null;
    }

    public void Dispose()
    {
        if (Param != null)
            foreach (var param in Param) param?.Dispose();
        Param = null!;
    }
}

public sealed class EncoderParameter : IDisposable
{
    // Store a private managed copy even for raw pointers. The caller is free
    // to release the original buffers as soon as the constructor returns.
    private byte[]? _data;
    internal Guid Id { get; private set; }

    public Encoder Encoder
    {
        get => new(Id);
        set { ArgumentNullException.ThrowIfNull(value); Id = value.Guid; }
    }

    public EncoderParameterValueType Type { get; }
    public EncoderParameterValueType ValueType => Type;
    public int NumberOfValues { get; }

    private EncoderParameter(Encoder encoder, Kind kind, int count, byte[] data)
    {
        Encoder = encoder;
        Type = kind;
        NumberOfValues = count;
        _data = data;
    }

    public EncoderParameter(Encoder encoder, byte value) : this(encoder, value, false) { }
    public EncoderParameter(Encoder encoder, byte value, bool undefined)
        : this(encoder, undefined ? Kind.ValueTypeUndefined : Kind.ValueTypeByte, 1, [value]) { }
    public EncoderParameter(Encoder encoder, short value) : this(encoder, Kind.ValueTypeShort, 1, BitConverter.GetBytes(value)) { }
    public EncoderParameter(Encoder encoder, long value) : this(encoder, Kind.ValueTypeLong, 1, BitConverter.GetBytes(unchecked((int)value))) { }
    public EncoderParameter(Encoder encoder, int numerator, int denominator)
        : this(encoder, Kind.ValueTypeRational, 1, Pack([numerator], [denominator])) { }
    public EncoderParameter(Encoder encoder, long rangebegin, long rangeend)
        : this(encoder, Kind.ValueTypeLongRange, 1, Pack([(int)rangebegin], [(int)rangeend])) { }
    public EncoderParameter(Encoder encoder, int numerator1, int demoninator1, int numerator2, int demoninator2)
        : this(encoder, Kind.ValueTypeRationalRange, 1, Pack([numerator1], [demoninator1], [numerator2], [demoninator2])) { }

    public EncoderParameter(Encoder encoder, string value)
        : this(encoder, Kind.ValueTypeAscii, value.Length, System.Text.Encoding.ASCII.GetBytes(value + "\0")) { }
    public EncoderParameter(Encoder encoder, byte[] value) : this(encoder, value, false) { }
    public EncoderParameter(Encoder encoder, byte[] value, bool undefined)
        : this(encoder, undefined ? Kind.ValueTypeUndefined : Kind.ValueTypeByte, value.Length, (byte[])value.Clone()) { }
    public EncoderParameter(Encoder encoder, short[] value)
        : this(encoder, Kind.ValueTypeShort, value.Length, MemoryMarshal.AsBytes(value.AsSpan()).ToArray()) { }
    public EncoderParameter(Encoder encoder, long[] value) : this(encoder, Kind.ValueTypeLong, value.Length, Pack(Ints(value))) { }
    public EncoderParameter(Encoder encoder, int[] numerator, int[] denominator)
        : this(encoder, Kind.ValueTypeRational, numerator.Length, Pack(numerator, denominator)) { }
    public EncoderParameter(Encoder encoder, long[] rangebegin, long[] rangeend)
        : this(encoder, Kind.ValueTypeLongRange, rangebegin.Length, Pack(Ints(rangebegin), Ints(rangeend))) { }
    public EncoderParameter(Encoder encoder, int[] numerator1, int[] denominator1, int[] numerator2, int[] denominator2)
        : this(encoder, Kind.ValueTypeRationalRange, numerator1.Length, Pack(numerator1, denominator1, numerator2, denominator2)) { }

    [Obsolete("Use the overload accepting IntPtr.")]
    public EncoderParameter(Encoder encoder, int NumberOfValues, int Type, int Value)
        : this(encoder, NumberOfValues, (Kind)Type, (IntPtr)Value) { }

    public EncoderParameter(Encoder encoder, int numberValues, EncoderParameterValueType type, IntPtr value)
        : this(encoder, type, numberValues, Copy(numberValues, type, value)) { }

    private static int[] Ints(long[] values) => Array.ConvertAll(values, static v => unchecked((int)v));

    private static byte[] Pack(params int[][] columns)
    {
        int n = columns[0].Length;
        foreach (var column in columns)
            if (column.Length != n) throw new ArgumentException("All encoder parameter arrays must have the same length.");
        byte[] bytes = new byte[checked(4 * n * columns.Length)];
        int pos = 0;
        for (int i = 0; i < n; i++)
            foreach (var column in columns)
            {
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(pos), column[i]);
                pos += 4;
            }
        return bytes;
    }

    private static byte[] Copy(int count, Kind type, IntPtr value)
    {
        if (count < 0 || count > 0 && value == IntPtr.Zero) throw new ArgumentException("Invalid encoder parameter buffer.");
        int size = type switch
        {
            Kind.ValueTypeByte or Kind.ValueTypeUndefined or Kind.ValueTypeAscii => 1,
            Kind.ValueTypeShort => 2,
            Kind.ValueTypeLong => 4,
            Kind.ValueTypeRational or Kind.ValueTypeLongRange => 8,
            Kind.ValueTypeRationalRange => 16,
            Kind.ValueTypePointer => IntPtr.Size,
            _ => throw new ArgumentException("Unknown encoder parameter type.")
        };
        var bytes = new byte[checked(count * size)];
        if (bytes.Length != 0) Marshal.Copy(value, bytes, 0, bytes.Length);
        return bytes;
    }

    internal int? FirstValue
    {
        get
        {
            ObjectDisposedException.ThrowIf(_data == null, this);
            if (NumberOfValues == 0) return null;
            return Type switch
            {
                Kind.ValueTypeByte or Kind.ValueTypeUndefined => _data[0],
                Kind.ValueTypeShort => BinaryPrimitives.ReadUInt16LittleEndian(_data),
                Kind.ValueTypeLong => BinaryPrimitives.ReadInt32LittleEndian(_data),
                _ => null
            };
        }
    }

    public void Dispose()
    {
        _data = null;
        GC.SuppressFinalize(this);
    }

    ~EncoderParameter() => _data = null;
}
