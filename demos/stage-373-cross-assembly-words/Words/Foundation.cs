using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("CrossAssemblyWords")]

// Library A: one-word values shaped like System.Private.Windows.Core's. HWND wraps void*, as
// WinForms' does; BOOL wraps int; LRESULT, WPARAM and LPARAM wrap nint/nuint. PCWSTR wraps char*,
// which decision 0107 keeps a located diagnostic.
namespace Windows.Win32.Foundation
{
    internal readonly unsafe struct HWND
    {
        internal readonly void* Value;
        internal HWND(nint value) => Value = (void*)value;
    }

    internal readonly struct BOOL
    {
        internal readonly int Value;
    }

    internal readonly struct WPARAM
    {
        internal readonly nuint Value;
        internal WPARAM(nuint value) => Value = value;
    }

    internal readonly struct LPARAM
    {
        internal readonly nint Value;
        internal LPARAM(nint value) => Value = value;
    }

    internal readonly struct LRESULT
    {
        internal readonly nint Value;
    }

    internal readonly unsafe struct PCWSTR
    {
        internal readonly char* Value;
    }
}
