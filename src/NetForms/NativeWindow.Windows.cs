using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace System.Windows.Forms;

public partial class NativeWindow
{
    private static class Win32
    {
        internal delegate IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
        internal delegate IntPtr SubclassProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, nuint id, nuint data);

        internal static readonly IntPtr Module = GetModuleHandleW(null);
        internal static readonly int CleanupMessage = RegisterWindowMessageW("NetForms.NativeWindow.Release." + Guid.NewGuid());
        internal static readonly SubclassProc Subclass = (h, m, w, l, id, _) => Dispatch(h, m, w, l, id);
        private static readonly WindowProc s_windowProc = (h, m, w, l) => Dispatch(h, m, w, l, 0);
        private static readonly Dictionary<int, string> s_classes = new();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WindowClassEx
        {
            public int Size, Style;
            public IntPtr Procedure;
            public int ClassExtra, WindowExtra;
            public IntPtr Instance, Icon, Cursor, Background, MenuName;
            public string ClassName;
            public IntPtr SmallIcon;
        }

        internal static string WindowClass(int style)
        {
            lock (s_classes)
            {
                if (s_classes.TryGetValue(style, out var name)) return name;
                name = "NetForms.Window." + Guid.NewGuid().ToString("N");
                var wc = new WindowClassEx
                {
                    Size = Marshal.SizeOf<WindowClassEx>(),
                    Style = style,
                    Instance = Module,
                    ClassName = name,
                    Procedure = Marshal.GetFunctionPointerForDelegate(s_windowProc),
                };
                if (RegisterClassExW(ref wc) == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
                return s_classes[style] = name;
            }
        }

        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string? name);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern uint GetCurrentThreadId();

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern short GetKeyState(int key);

        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassExW(ref WindowClassEx wc);

        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessageW(string message);

        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr CreateWindowExW(int exStyle, string className, string? caption, int style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        internal static extern bool DestroyWindow(IntPtr handle);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern bool PostMessageW(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr DefWindowProcW(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("comctl32.dll", ExactSpelling = true, SetLastError = true)]
        internal static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc callback, nuint id, nuint data);

        [DllImport("comctl32.dll", ExactSpelling = true)]
        internal static extern bool RemoveWindowSubclass(IntPtr hwnd, SubclassProc callback, nuint id);

        [DllImport("comctl32.dll", ExactSpelling = true)]
        internal static extern IntPtr DefSubclassProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    }
}
