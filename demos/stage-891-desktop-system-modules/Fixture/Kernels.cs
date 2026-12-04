using System;
using System.Runtime.InteropServices;

// CsWin32's Foundation wrappers, in the namespaces WinForms declares them (System.Private.Windows.Core and
// System.Windows.Forms.Primitives), so the imports bind through the same Win32 module shapes as WinForms' own.
namespace Windows.Win32.Foundation
{
    public unsafe readonly struct PCWSTR { public readonly char* Value; public PCWSTR(char* value) => Value = value; }
    public unsafe readonly struct PCSTR { public readonly byte* Value; public PCSTR(byte* value) => Value = value; }
    public unsafe readonly struct HANDLE { public readonly void* Value; public HANDLE(void* value) => Value = value; }
    public unsafe readonly struct HMODULE { public readonly void* Value; public HMODULE(void* value) => Value = value; }
    public readonly struct FARPROC { public readonly nint Value; }
}

namespace Windows.Win32.System.LibraryLoader
{
    [global::System.Flags] public enum LOAD_LIBRARY_FLAGS : uint { LOAD_LIBRARY_SEARCH_SYSTEM32 = 0x800 }
}

namespace DesktopSystemModules
{
    using Windows.Win32.Foundation;
    using Windows.Win32.System.LibraryLoader;

    // The shapes of WinForms' PInvoke.GetModuleHandle, LoadLibraryEx and GetProcAddress: SetLastError wrappers around
    // local DllImports of KERNEL32.dll that take and return the Foundation wrappers.
    public static unsafe class PInvoke
    {
        internal static HMODULE GetModuleHandle(PCWSTR lpModuleName)
        {
            Marshal.SetLastSystemError(0);
            HMODULE result = LocalExternFunction(lpModuleName);
            Marshal.SetLastPInvokeError(Marshal.GetLastSystemError());
            return result;

            [DllImport("KERNEL32.dll", EntryPoint = "GetModuleHandleW", ExactSpelling = true)]
            static extern HMODULE LocalExternFunction(PCWSTR lpModuleName);
        }

        internal static HMODULE LoadLibraryEx(PCWSTR lpLibFileName, HANDLE hFile, LOAD_LIBRARY_FLAGS dwFlags)
        {
            Marshal.SetLastSystemError(0);
            HMODULE result = LocalExternFunction(lpLibFileName, hFile, dwFlags);
            Marshal.SetLastPInvokeError(Marshal.GetLastSystemError());
            return result;

            [DllImport("KERNEL32.dll", EntryPoint = "LoadLibraryExW", ExactSpelling = true)]
            static extern HMODULE LocalExternFunction(PCWSTR lpLibFileName, HANDLE hFile, LOAD_LIBRARY_FLAGS dwFlags);
        }

        internal static FARPROC GetProcAddress(HMODULE hModule, PCSTR lpProcName)
        {
            Marshal.SetLastSystemError(0);
            FARPROC result = LocalExternFunction(hModule, lpProcName);
            Marshal.SetLastPInvokeError(Marshal.GetLastSystemError());
            return result;

            [DllImport("KERNEL32.dll", EntryPoint = "GetProcAddress", ExactSpelling = true)]
            static extern FARPROC LocalExternFunction(HMODULE hModule, PCSTR lpProcName);
        }

        public static HMODULE ModuleHandle(string name)
        {
            fixed (char* text = name) return GetModuleHandle(new PCWSTR(text));
        }

        public static HMODULE Load(string name, LOAD_LIBRARY_FLAGS flags)
        {
            fixed (char* text = name) return LoadLibraryEx(new PCWSTR(text), default, flags);
        }

        // An ASCII export name, as WinForms' GetProcAddress(HMODULE, string) encodes it.
        public static FARPROC Procedure(HMODULE module, string name)
        {
            byte* text = stackalloc byte[name.Length + 1];
            for (int i = 0; i < name.Length; i++) text[i] = (byte)name[i];
            text[name.Length] = 0;
            return GetProcAddress(module, new PCSTR(text));
        }
    }

    // What Control.CreateParams and Application.InitializeComCtlSupportsVisualStyles do on the way to comctl32.
    public static unsafe class Probe
    {
        const LOAD_LIBRARY_FLAGS System32 = LOAD_LIBRARY_FLAGS.LOAD_LIBRARY_SEARCH_SYSTEM32;

        // LoadLibraryFromSystemPathIfAvailable: kernel32 is mapped in every process, so GetModuleHandle finds it.
        public static int KernelMapped() => PInvoke.ModuleHandle("kernel32.dll").Value != null ? 1 : 0;

        // LoadComctl32's first try, <StartupPath>\comctl32.dll, a full path to a file that does not exist:
        // 1000 + ERROR_MOD_NOT_FOUND (126).
        public static int StartupPathCopy()
        {
            HMODULE missing = PInvoke.Load(@"C:\StandardWasm-no-such-directory\comctl32.dll", 0);
            return (missing.Value == null ? 1000 : 0) + Marshal.GetLastPInvokeError();
        }

        // Its second, comctl32 from System32: a handle, which GetModuleHandle then returns too.
        public static int Comctl32()
        {
            HMODULE loaded = PInvoke.Load("comctl32.dll", System32);
            return (loaded.Value != null ? 1 : 0) + (PInvoke.ModuleHandle("comctl32.dll").Value == loaded.Value ? 2 : 0);
        }

        // The visual-styles-off probe: System32's comctl32 without a visual-styles activation context is
        // version 5, which has no ImageList_WriteEx: NULL, then 1000 + ERROR_PROC_NOT_FOUND (127).
        public static int ImageListWriteEx()
        {
            FARPROC writeEx = PInvoke.Procedure(PInvoke.Load("comctl32.dll", System32), "ImageList_WriteEx");
            return (writeEx.Value == 0 ? 1000 : 0) + Marshal.GetLastPInvokeError();
        }

        // uxtheme, the visual-styles module: a handle distinct from comctl32's.
        public static int UxTheme()
        {
            HMODULE uxtheme = PInvoke.Load("uxtheme.dll", System32), comctl = PInvoke.Load("comctl32.dll", System32);
            return (uxtheme.Value != null ? 1 : 0) + (uxtheme.Value != comctl.Value ? 2 : 0);
        }

        public static int All() => KernelMapped() + 10 * StartupPathCopy() + 100000 * Comctl32() +
            1000000 * UxTheme() + 10000000 * (ImageListWriteEx() == 1127 ? 1 : 0);
    }
}
