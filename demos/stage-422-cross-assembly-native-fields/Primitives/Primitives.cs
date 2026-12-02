using System;
using System.Runtime.InteropServices;

// Stage 422 (#380): the CsWin32 shapes WinForms takes from System.Windows.Forms.Primitives. They are
// internal to this library and reached from the kernels library through InternalsVisibleTo, so every
// field access there is a MemberRef into another bundle assembly.
namespace Windows.Win32.Foundation
{
    internal readonly unsafe struct PCWSTR
    {
        internal readonly char* Value;
        internal PCWSTR(char* value) => Value = value;
        public static implicit operator PCWSTR(char* value) => new PCWSTR(value);
    }

    internal readonly struct HINSTANCE
    {
        internal readonly IntPtr Value;
        internal HINSTANCE(IntPtr value) => Value = value;
    }

    internal readonly struct HMODULE
    {
        internal readonly IntPtr Value;
        internal HMODULE(IntPtr value) => Value = value;
        public static implicit operator HINSTANCE(HMODULE module) => new HINSTANCE(module.Value);
    }

    internal readonly struct HBRUSH
    {
        internal readonly IntPtr Value;
        internal HBRUSH(IntPtr value) => Value = value;
        public static explicit operator HBRUSH(IntPtr value) => new HBRUSH(value);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        internal int x, y;
    }
}

namespace Windows.Win32.UI.WindowsAndMessaging
{
    using Windows.Win32.Foundation;

    [StructLayout(LayoutKind.Sequential)]
    internal struct WNDCLASSW
    {
        internal uint style;
        internal IntPtr lpfnWndProc;
        internal int cbClsExtra, cbWndExtra;
        internal HINSTANCE hInstance;
        internal IntPtr hIcon, hCursor;
        internal HBRUSH hbrBackground;
        internal PCWSTR lpszMenuName, lpszClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MSG
    {
        internal IntPtr hwnd;
        internal uint message;
        internal UIntPtr wParam;
        internal IntPtr lParam;
        internal uint time;
        internal POINT pt;
    }
}

namespace Windows.Win32
{
    using Windows.Win32.Foundation;

    // Stand-ins for the P/Invoke wrappers, so the library runs without a host.
    internal static unsafe class PInvokeCore
    {
        internal static IntPtr GetStockObject(int index) => (IntPtr)(1000 + index);
        internal static HMODULE GetModuleHandle(PCWSTR name) => new HMODULE((IntPtr)(name.Value == null ? 0x400000 : 0x500000));
    }
}
