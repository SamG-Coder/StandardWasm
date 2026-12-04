using System;
using System.Runtime.InteropServices;

// CsWin32's single-pointer handle and string wrappers, in their own namespaces as WinForms declares them
// (System.Private.Windows.Core and System.Windows.Forms.Primitives), passed and returned by value.
namespace Windows.Win32.Foundation
{
    public unsafe readonly struct PCWSTR { public readonly char* Value; public PCWSTR(char* value) => Value = value; }
    public unsafe readonly struct HANDLE { public readonly void* Value; public HANDLE(void* value) => Value = value; }
    public unsafe readonly struct HMODULE { public readonly void* Value; public HMODULE(void* value) => Value = value; }
}

namespace Windows.Win32.System.LibraryLoader
{
    [global::System.Flags] public enum LOAD_LIBRARY_FLAGS : uint { LOAD_LIBRARY_SEARCH_SYSTEM32 = 0x800 }
}

namespace PointerWrapperPinvokes
{
    using Windows.Win32.Foundation;
    using Windows.Win32.System.LibraryLoader;

    // The shape of System.Windows.Forms.Primitives' PInvoke.LoadLibraryEx (a LibraryImport-style SetLastError wrapper
    // around a local DllImport of KERNEL32.dll!LoadLibraryExW that takes and returns the wrappers).
    public static unsafe class PInvoke
    {
        internal static HMODULE LoadLibraryEx(PCWSTR lpLibFileName, HANDLE hFile, LOAD_LIBRARY_FLAGS dwFlags)
        {
            Marshal.SetLastSystemError(0);
            HMODULE result = LocalExternFunction(lpLibFileName, hFile, dwFlags);
            Marshal.SetLastPInvokeError(Marshal.GetLastSystemError());
            return result;

            [DllImport("KERNEL32.dll", EntryPoint = "LoadLibraryExW", ExactSpelling = true)]
            static extern HMODULE LocalExternFunction(PCWSTR lpLibFileName, HANDLE hFile, LOAD_LIBRARY_FLAGS dwFlags);
        }

        [DllImport("KERNEL32.dll", ExactSpelling = true)]
        static extern int FreeLibrary(HMODULE module);

        // As WinForms calls it: a pinned string.
        public static HMODULE Load(string name)
        {
            fixed (char* text = name) return LoadLibraryEx(new PCWSTR(text), default, LOAD_LIBRARY_FLAGS.LOAD_LIBRARY_SEARCH_SYSTEM32);
        }
        public static bool Free(HMODULE module) => FreeLibrary(module) != 0;
    }

    public static unsafe class Probe
    {
        // System DLLs the launch host knows (WinForms.Primitives' LoadLibraryFromSystemPathIfAvailable loads kernel32
        // first): the handles are non-null, distinct, and free.
        public static int KnownLibraries()
        {
            HMODULE comctl = PInvoke.Load("kernel32.dll"), uxtheme = PInvoke.Load("user32.dll");
            int result = (comctl.Value != null ? 1 : 0) + (uxtheme.Value != null ? 2 : 0) + (comctl.Value != uxtheme.Value ? 4 : 0);
            if (comctl.Value != null) result += PInvoke.Free(comctl) ? 8 : 0;
            if (uxtheme.Value != null) result += PInvoke.Free(uxtheme) ? 16 : 0;
            return result;
        }

        // An unknown DLL fails with ERROR_MOD_NOT_FOUND (126) through Marshal.GetLastPInvokeError.
        public static int UnknownLibrary()
        {
            HMODULE missing = PInvoke.Load("standardwasm-no-such-library.dll");
            return (missing.Value == null ? 1000 : 0) + Marshal.GetLastPInvokeError();
        }

        // KnownLibraries is recorded by the oracle but not part of All: the launch host's LoadLibraryExW serves only the
        // libraries a platform registers, which this stage's bare host does not (lane A, #232).
        public static int All() => UnknownLibrary();
    }
}
