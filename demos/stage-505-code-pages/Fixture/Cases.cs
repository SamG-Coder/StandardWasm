using System;
using System.Runtime.InteropServices;

namespace CodePagesFixture
{
    // Stage 505 (lane E of #329, decision 0173): KERNEL32 WideCharToMultiByte and MultiByteToWideChar for the launch's code
    // pages (decision 0142): UTF-8 (also CP_ACP) and the single-byte pages 1252, 437, 20127 and 28591. The same cases run on the
    // Windows x86 CLR, against the real kernel32, and in Edge. Each case packs up to six fields of -100..899 into one long;
    // text compares through FNV-1a hashes folded to 0..799.
    public static unsafe class Cases
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern int WideCharToMultiByte(uint codePage, uint flags, char* wide, int count, byte* output, int size,
            byte* defaultChar, int* usedDefault);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern int MultiByteToWideChar(uint codePage, uint flags, byte* input, int count, char* wide, int size);

        private const uint Utf8 = 65001, NoBestFit = 0x400, ErrInvalidChars = 0x80, MbErrInvalidChars = 8;

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;
        private static int Error() => Marshal.GetLastWin32Error();

        private static int HashBytes(byte* bytes, int count)
        {
            uint hash = 2166136261;
            for (int i = 0; i < count; i++) hash = (hash ^ bytes[i]) * 16777619;
            return (int)(hash % 800);
        }

        private static int HashChars(char* text, int count)
        {
            uint hash = 2166136261;
            for (int i = 0; i < count; i++) hash = (hash ^ text[i]) * 16777619;
            return (int)(hash % 800);
        }

        private static void Fill(byte* bytes, string hex)
        {
            for (int i = 0; i < hex.Length / 2; i++) bytes[i] = (byte)(Digit(hex[2 * i]) * 16 + Digit(hex[2 * i + 1]));
        }

        private static int Digit(char c) => c <= '9' ? c - '0' : c - 'a' + 10;

        private static char* Text(char* buffer, string text)
        {
            for (int i = 0; i < text.Length; i++) buffer[i] = text[i];
            buffer[text.Length] = '\0';
            return buffer;
        }

        // "Aé€\U0001F600" to UTF-8: the size query, the bytes and their hash, the count with the terminator (-1), and
        // a 5-byte buffer (ERROR_INSUFFICIENT_BUFFER).
        public static long Utf8Encode()
        {
            char* text = stackalloc char[8];
            byte* bytes = stackalloc byte[32];
            Text(text, "Aé€\U0001F600");
            long packed = Pack(0, WideCharToMultiByte(Utf8, 0, text, 5, null, 0, null, null));
            int written = WideCharToMultiByte(Utf8, 0, text, 5, bytes, 32, null, null);
            packed = Pack(packed, written);
            packed = Pack(packed, HashBytes(bytes, written));
            packed = Pack(packed, WideCharToMultiByte(Utf8, 0, text, -1, bytes, 32, null, null));
            return Pack(packed, WideCharToMultiByte(Utf8, 0, text, 5, bytes, 5, null, null) * 1000 + Error() % 1000);
        }

        // An unpaired surrogate: U+FFFD by default; WC_ERR_INVALID_CHARS, lpDefaultChar and WC_NO_BEST_FIT_CHARS errors for UTF-8.
        public static long Utf8Errors()
        {
            char* text = stackalloc char[8];
            byte* bytes = stackalloc byte[32];
            byte star = (byte)'*';
            Text(text, "a\ud800b");
            int written = WideCharToMultiByte(Utf8, 0, text, 3, bytes, 32, null, null);
            long packed = Pack(Pack(0, written), HashBytes(bytes, written));
            packed = Pack(packed, WideCharToMultiByte(Utf8, ErrInvalidChars, text, 3, bytes, 32, null, null) + Error() % 900);
            packed = Pack(packed, WideCharToMultiByte(Utf8, 0, text, 3, bytes, 32, &star, null) + Error() % 900);
            packed = Pack(packed, WideCharToMultiByte(Utf8, NoBestFit, text, 3, bytes, 32, null, null) + Error() % 900);
            return Pack(packed, WideCharToMultiByte(12345, 0, text, 3, bytes, 32, null, null) + Error() % 900);
        }

        // UTF-8 to UTF-16: valid input, invalid sequences (replacement), MB_ERR_INVALID_CHARS, and the edge sequences where
        // Windows' replacement differs from WHATWG's (ED A0 80, E0 80 AF, F4 90 80 80).
        public static long Utf8Decode()
        {
            // Filled from hex text: a stackalloc initializer is a compiler gap (-2) today.
            byte* valid = stackalloc byte[16];
            byte* invalid = stackalloc byte[16];
            Fill(valid, "41c3a9e282acf09f9880");
            Fill(invalid, "41c328e282fff09f98eda08042");
            char* text = stackalloc char[32];
            int count = MultiByteToWideChar(Utf8, 0, valid, 10, text, 32);
            long packed = Pack(Pack(0, count), HashChars(text, count));
            count = MultiByteToWideChar(Utf8, 0, invalid, 13, text, 32);
            packed = Pack(Pack(packed, count), HashChars(text, count));
            packed = Pack(packed, MultiByteToWideChar(Utf8, MbErrInvalidChars, invalid, 13, text, 32) + Error() % 900);
            byte* edges = stackalloc byte[16];
            Fill(edges, "eda080e080aff4908080");
            count = MultiByteToWideChar(Utf8, 0, edges, 10, text, 32);
            return Pack(packed, count * 10 + HashChars(text, count) % 10);
        }

        // All 256 bytes decoded by each single-byte page.
        public static long SingleByteDecode()
        {
            byte* bytes = stackalloc byte[256];
            char* text = stackalloc char[256];
            for (int i = 0; i < 256; i++) bytes[i] = (byte)i;
            uint[] pages = { 1252, 437, 20127, 28591 };
            long packed = 0;
            for (int p = 0; p < pages.Length; p++)
            {
                int count = MultiByteToWideChar(pages[p], 0, bytes, 256, text, 256);
                packed = Pack(packed, count == 256 ? HashChars(text, 256) : -1);
            }
            return Pack(packed, MultiByteToWideChar(1252, 0, bytes, 256, text, 10) + Error() % 900);
        }

        // "Aé€─Ā\U0001F600" to each single-byte page with WC_NO_BEST_FIT_CHARS: the bytes' hash * 2 + whether
        // the default character was used; then 1252 with lpDefaultChar '*'.
        public static long SingleByteEncode()
        {
            char* text = stackalloc char[16];
            byte* bytes = stackalloc byte[32];
            Text(text, "Aé€─Ā\U0001F600");
            uint[] pages = { 1252, 437, 20127, 28591 };
            long packed = 0;
            for (int p = 0; p < pages.Length; p++)
            {
                int used = -1;
                int written = WideCharToMultiByte(pages[p], NoBestFit, text, 7, bytes, 32, null, &used);
                packed = Pack(packed, written > 0 ? HashBytes(bytes, written) % 400 * 2 + used : -1);
            }
            byte star = (byte)'*';
            int starred = -1;
            int count = WideCharToMultiByte(1252, NoBestFit, text, 7, bytes, 32, &star, &starred);
            return Pack(packed, count > 0 ? HashBytes(bytes, count) % 400 * 2 + starred : -1);
        }
    }
}
