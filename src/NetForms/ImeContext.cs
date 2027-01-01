using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace System.Windows.Forms;

public readonly struct ImeModeConversion
{
    internal const uint Native = 0x01, Katakana = 0x02, FullShape = 0x08;
    internal const int Chinese = 0x04, Japanese = 0x11, Korean = 0x12;
    internal readonly uint SetBits, ClearBits;
    private ImeModeConversion(uint set, uint clear) => (SetBits, ClearBits) = (set, clear);

    public static Dictionary<ImeMode, ImeModeConversion> ImeModeConversionBits { get; } = new()
    {
        [ImeMode.Hiragana] = new(Native | FullShape, Katakana),
        [ImeMode.Katakana] = new(Native | Katakana | FullShape, 0),
        [ImeMode.KatakanaHalf] = new(Native | Katakana, FullShape),
        [ImeMode.AlphaFull] = new(FullShape, Native | Katakana),
        [ImeMode.Alpha] = new(0, Native | Katakana | FullShape),
        [ImeMode.HangulFull] = new(Native | FullShape, 0),
        [ImeMode.Hangul] = new(Native, FullShape),
        [ImeMode.OnHalf] = new(Native, Katakana | FullShape),
    };

    internal static int Language => OperatingSystem.IsWindows() ? (int)(GetKeyboardLayout(0).ToInt64() & 0x3ff) : 0;
    public static bool IsCurrentConversionTableSupported => Language is Chinese or Japanese or Korean;

    internal static ImeMode Decode(int language, bool open, uint flags)
    {
        if (language is not (Chinese or Japanese or Korean)) return ImeMode.Inherit;
        if (!open) return language switch
        {
            Chinese => ImeMode.Close, Korean => ImeMode.Alpha, _ => ImeMode.Off
        };
        bool full = (flags & FullShape) != 0;
        if ((flags & Native) == 0)
            return language == Chinese ? ImeMode.Off : full ? ImeMode.AlphaFull : ImeMode.Alpha;
        if (language == Chinese) return full ? ImeMode.On : ImeMode.OnHalf;
        if (language == Korean) return full ? ImeMode.HangulFull : ImeMode.Hangul;
        if ((flags & Katakana) == 0) return ImeMode.Hiragana;
        return full ? ImeMode.Katakana : ImeMode.KatakanaHalf;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetKeyboardLayout(uint threadId);
}

public static class ImeContext
{
    private static IntPtr Acquire(IntPtr handle) =>
        NativeWindow.IsOwnedByCurrentThread(handle) ? ImmGetContext(handle) : IntPtr.Zero;

    public static void Disable(IntPtr handle)
    {
        if (!NativeWindow.IsOwnedByCurrentThread(handle)) return;
        SetOpenStatus(false, handle);
        ImmAssociateContext(handle, IntPtr.Zero);
    }

    public static void Enable(IntPtr handle)
    {
        if (!NativeWindow.IsOwnedByCurrentThread(handle)) return;
        var context = ImmGetContext(handle);
        if (context == IntPtr.Zero) ImmAssociateContextEx(handle, IntPtr.Zero, 0x0010); // IACE_DEFAULT
        else ImmReleaseContext(handle, context);
    }

    public static bool IsOpen(IntPtr handle)
    {
        var context = Acquire(handle);
        if (context == IntPtr.Zero) return false;
        try { return ImmGetOpenStatus(context); }
        finally { ImmReleaseContext(handle, context); }
    }

    public static void SetOpenStatus(bool open, IntPtr handle)
    {
        var context = Acquire(handle);
        if (context == IntPtr.Zero) return;
        try { ImmSetOpenStatus(context, open); }
        finally { ImmReleaseContext(handle, context); }
    }

    public static ImeMode GetImeMode(IntPtr handle)
    {
        if (handle == IntPtr.Zero || !ImeModeConversion.IsCurrentConversionTableSupported) return ImeMode.Inherit;
        var context = Acquire(handle);
        if (context == IntPtr.Zero) return ImeMode.Disable;
        try
        {
            bool open = ImmGetOpenStatus(context);
            uint flags = 0;
            if (open && !ImmGetConversionStatus(context, out flags, out _)) return ImeMode.On;
            return ImeModeConversion.Decode(ImeModeConversion.Language, open, flags);
        }
        finally { ImmReleaseContext(handle, context); }
    }

    public static void SetImeStatus(ImeMode imeMode, IntPtr handle)
    {
        if (imeMode is ImeMode.NoControl or ImeMode.Inherit || handle == IntPtr.Zero ||
            !ImeModeConversion.IsCurrentConversionTableSupported) return;
        if (imeMode == ImeMode.Disable)
        {
            Disable(handle);
            return;
        }
        Enable(handle);
        var context = Acquire(handle);
        if (context == IntPtr.Zero) return;
        try
        {
            if (ImeModeConversion.Language == ImeModeConversion.Chinese)
                imeMode = imeMode switch { ImeMode.On => ImeMode.Hiragana, ImeMode.Off => ImeMode.Alpha, _ => imeMode };
            bool open = imeMode is not (ImeMode.Off or ImeMode.Close);
            if (ImmGetOpenStatus(context) != open) ImmSetOpenStatus(context, open);
            if (open && ImeModeConversion.ImeModeConversionBits.TryGetValue(imeMode, out var bits) &&
                ImmGetConversionStatus(context, out var conversion, out var sentence))
                ImmSetConversionStatus(context, (conversion & ~bits.ClearBits) | bits.SetBits, sentence);
        }
        finally { ImmReleaseContext(handle, context); }
    }

    [DllImport("imm32.dll", ExactSpelling = true)]
    private static extern IntPtr ImmGetContext(IntPtr hwnd);
    [DllImport("imm32.dll", ExactSpelling = true)]
    private static extern bool ImmReleaseContext(IntPtr hwnd, IntPtr context);
    [DllImport("imm32.dll", ExactSpelling = true)]
    private static extern IntPtr ImmAssociateContext(IntPtr hwnd, IntPtr context);
    [DllImport("imm32.dll", ExactSpelling = true)]
    private static extern bool ImmAssociateContextEx(IntPtr hwnd, IntPtr context, uint flags);
    [DllImport("imm32.dll", ExactSpelling = true)]
    private static extern bool ImmGetOpenStatus(IntPtr context);
    [DllImport("imm32.dll", ExactSpelling = true)]
    private static extern bool ImmSetOpenStatus(IntPtr context, bool open);
    [DllImport("imm32.dll", ExactSpelling = true)]
    private static extern bool ImmGetConversionStatus(IntPtr context, out uint conversion, out uint sentence);
    [DllImport("imm32.dll", ExactSpelling = true)]
    private static extern bool ImmSetConversionStatus(IntPtr context, uint conversion, uint sentence);
}
