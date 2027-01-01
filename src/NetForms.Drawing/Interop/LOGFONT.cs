using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace System.Drawing.Interop;

/// <summary>Blittable Unicode LOGFONT with an inline, null-terminated face name.</summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public unsafe struct LOGFONT
{
    public int lfHeight, lfWidth, lfEscapement, lfOrientation, lfWeight;
    public byte lfItalic, lfUnderline, lfStrikeOut, lfCharSet;
    public byte lfOutPrecision, lfClipPrecision, lfQuality, lfPitchAndFamily;
    private fixed char _lfFaceName[32];

    [UnscopedRef]
    public Span<char> lfFaceName => MemoryMarshal.CreateSpan(ref _lfFaceName[0], 32);

    internal string Name
    {
        get
        {
            var name = lfFaceName;
            int end = name.IndexOf('\0');
            return (end < 0 ? name : name[..end]).ToString();
        }
        set
        {
            var name = lfFaceName;
            name.Clear();
            value.AsSpan(0, Math.Min(value.Length, name.Length - 1)).CopyTo(name);
        }
    }
}
