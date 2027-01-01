using System;

namespace System.Drawing.Imaging;

public sealed class FrameDimension
{
    private readonly string? _name;

    public FrameDimension(Guid guid) => Guid = guid;
    private FrameDimension(string guid, string name) : this(new Guid(guid)) => _name = name;

    public Guid Guid { get; }
    public static FrameDimension Time { get; } = new("6aedbd6d-3fb5-418a-83a6-7f45229dc872", nameof(Time));
    public static FrameDimension Resolution { get; } = new("84236f7b-3bd3-428f-8dab-4ea1439ca315", nameof(Resolution));
    public static FrameDimension Page { get; } = new("7462dc86-6180-4c7e-8e3f-ee7333a7a483", nameof(Page));

    public override int GetHashCode() => Guid.GetHashCode();
    public override bool Equals(object? o) => o is FrameDimension dimension && dimension.Guid == Guid;
    public override string ToString() => _name ?? $"[FrameDimension: {Guid}]";
}

public sealed class PropertyItem
{
    internal PropertyItem() { }

    internal PropertyItem(int id, short type, byte[] value)
    {
        Id = id;
        Type = type;
        Value = value;
        Len = value.Length;
    }

    public int Id { get; set; }
    public int Len { get; set; }
    public short Type { get; set; }
    public byte[]? Value { get; set; }

    internal PropertyItem Copy() => new(Id, Type, Value.AsSpan(0, Len).ToArray());
}
