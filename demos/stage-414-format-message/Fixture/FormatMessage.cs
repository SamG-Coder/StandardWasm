using System;
using System.Runtime.InteropServices;

namespace FormatMessageFixture
{
    // Stage 414 (issues #274 and #329, lane E, decision 0127): FormatMessageW as CoreLib's
    // Interop.Kernel32.GetMessage calls it (FROM_SYSTEM | IGNORE_INSERTS | ARGUMENT_ARRAY, language 0, a
    // 256-unit buffer), which every Win32Exception and IOException message comes from. On the x86 CLR it
    // calls the real kernel32; in Wasm kernel32-host.mjs answers from the recorded system message table.
    // Each case packs up to six fields of -100..899 into one long (see Pack); text compares as a hash.
    static unsafe class Native
    {
        [DllImport("kernel32", SetLastError = true)]
        public static extern int FormatMessageW(int flags, IntPtr source, uint messageId, int languageId, void* buffer, int size, IntPtr arguments);
    }

    public static unsafe class FormatMessage
    {
        // CoreLib's flags: FORMAT_MESSAGE_IGNORE_INSERTS | FROM_SYSTEM | ARGUMENT_ARRAY.
        private const int Flags = 0x200 | 0x1000 | 0x2000;
        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        private static int Hash(char* text, int units)
        {
            uint hash = 2166136261;
            for (int i = 0; i < units; i++) hash = (hash ^ text[i]) * 16777619;
            return (int)(hash % 800);
        }

        // Length (folded) and text hash of one system message, three codes per case.
        private static long Messages(uint a, uint b, uint c)
        {
            char* buffer = stackalloc char[256];
            long packed = 0;
            foreach (uint code in new[] { a, b, c })
            {
                int length = Native.FormatMessageW(Flags, IntPtr.Zero, code, 0, buffer, 256, IntPtr.Zero);
                packed = Pack(Pack(packed, length % 800), length > 0 ? Hash(buffer, length) : 799);
            }
            return packed;
        }

        // The file and path errors the CoreLib IO paths raise.
        public static long FileErrors() => Messages(2, 3, 5);
        public static long SharingErrors() => Messages(32, 80, 183);
        public static long ParameterErrors() => Messages(87, 122, 123);
        public static long NameErrors() => Messages(206, 161, 6);
        public static long SystemErrors() => Messages(8, 1, 0);
        public static long WindowErrors() => Messages(1400, 1460, 1223);
        public static long ResourceErrors() => Messages(1813, 1814, 14001);
        public static long FileFormatErrors() => Messages(1006, 995, 0x8007000E);

        // An id Windows has no message for, and a buffer too short for the text.
        public static long Failures()
        {
            char* buffer = stackalloc char[256];
            int unknown = Native.FormatMessageW(Flags, IntPtr.Zero, 0x2F2F, 0, buffer, 256, IntPtr.Zero);
            int unknownError = Marshal.GetLastWin32Error();
            int tooShort = Native.FormatMessageW(Flags, IntPtr.Zero, 2, 0, buffer, 4, IntPtr.Zero);
            int tooShortError = Marshal.GetLastWin32Error();
            return Pack(Pack(Pack(Pack(0, unknown), unknownError), tooShort), tooShortError);
        }
    }
}
