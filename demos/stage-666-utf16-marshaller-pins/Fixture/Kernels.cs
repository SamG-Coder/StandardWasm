using System.Runtime.InteropServices;

namespace MarshallerPins
{
    // The LibraryImport generator pins a UTF-16 string argument with
    // `fixed (void* p = &Utf16StringMarshaller.GetPinnableReference(name))`, a MemberRef into the platform,
    // as Microsoft.Win32.SystemEvents' Interop.Kernel32.GetModuleHandle and Interop.User32.CreateWindowExW do.
    public static partial class Native
    {
        [LibraryImport("ucrtbase", EntryPoint = "wcslen", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial nuint Length(string text);

        [LibraryImport("ucrtbase", EntryPoint = "wcslen", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        internal static partial nuint LengthWithError(string text);
    }

    public static class Kernels
    {
        public static int ClassName() => (int)Native.Length("WindowsForms10.Window.8.app.0.2bf8098_r6_ad1");

        public static int EmptyName() => (int)Native.Length("") + 5;

        public static int WithLastError() => (int)Native.LengthWithError("SystemEvents") * 10 + Marshal.GetLastPInvokeError();
    }
}
