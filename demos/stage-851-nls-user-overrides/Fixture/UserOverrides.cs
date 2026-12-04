using System;
using System.Runtime.InteropServices;

namespace NlsUserOverridesFixture
{
    // Stage 851 (#232, lane C3b): the Windows NLS locale data CoreLib reads with user overrides. In ICU mode on
    // Windows, CultureData answers the user default culture's number, currency, separator and sign data from
    // NLS rather than ICU (ShouldUseUserOverrideNlsData), through two call shapes taken from CoreLib's IL:
    //   strings (LocaleStringData, LocaleGroupingData): GetLocaleInfoEx(name, type, char[530], 530), the text up
    //     to its NUL (CultureData.GetLocaleInfoEx);
    //   numbers (LocaleNumberData): GetLocaleInfoEx(name, type | LOCALE_RETURN_NUMBER, (char*)&int, 4)
    //     (CultureData.GetLocaleInfoExInt).
    // On the x86 CLR these call the real kernel32; in Wasm kernel32-host.mjs answers from the en-US values
    // recorded on the reference machine (nls-locale-data.mjs). Each case folds every answer into one FNV-1a hash.
    static unsafe class Native
    {
        [DllImport("kernel32", SetLastError = true)]
        public static extern int GetLocaleInfoEx(ushort* locale, uint type, void* data, int length);
    }

    public static unsafe class UserOverrides
    {
        private const uint ReturnNumber = 0x20000000;
        private const int ErrorInsufficientBuffer = 122;

        // CoreLib's LocaleStringData and LocaleGroupingData values (the oracle checks the lists against CoreLib).
        public static readonly uint[] StringTypes =
        {
            0x2, 0x72, 0x73, 0x6f, 0x1001, 0x4, 0x6, 0x1002, 0x8, 0x3, 0xc, 0xe, 0xf, 0x13, 0x14, 0x1007, 0x1008, 0x15,
            0x16, 0x17, 0x28, 0x29, 0x50, 0x51, 0x59, 0x67, 0x5a, 0x68, 0x69, 0x6a, 0x6b, 0x6d, 0x6e, 0x76, 0x77,
            0x10, 0x18,
        };

        // CoreLib's LocaleNumberData values.
        public static readonly uint[] NumberTypes =
        {
            0x1, 0x5b, 0x1014, 0xd, 0x11, 0x1010, 0x19, 0x1b, 0x1c, 0x1009, 0x100c, 0x100d, 0x70, 0x74, 0x75, 0xb,
            0x1004, 0x1011, 0x1012,
        };

        private static uint Mix(uint hash, int value)
        {
            for (int shift = 0; shift < 32; shift += 8) hash = (hash ^ (uint)((value >> shift) & 0xff)) * 16777619;
            return hash;
        }

        private static long Result(uint hash, int count) => (long)hash * 1000 + count;

        // Every string type: the count GetLocaleInfoEx returns and the text it writes, as CoreLib reads it.
        public static long Strings()
        {
            char* buffer = stackalloc char[530];
            uint hash = 2166136261;
            int answered = 0;
            fixed (char* name = "en-US")
            {
                foreach (uint type in StringTypes)
                {
                    int written = Native.GetLocaleInfoEx((ushort*)name, type, buffer, 530);
                    hash = Mix(hash, written);
                    if (written <= 0) { hash = Mix(hash, Marshal.GetLastWin32Error()); continue; }
                    answered++;
                    for (int i = 0; buffer[i] != '\0'; i++) hash = Mix(hash, buffer[i]);
                }
            }
            return Result(hash, answered);
        }

        // Every number type: the count and the 32-bit value LOCALE_RETURN_NUMBER writes.
        public static long Numbers()
        {
            uint hash = 2166136261;
            int answered = 0;
            fixed (char* name = "en-US")
            {
                foreach (uint type in NumberTypes)
                {
                    int value = 0;
                    int written = Native.GetLocaleInfoEx((ushort*)name, type | ReturnNumber, &value, 4);
                    hash = Mix(Mix(hash, written), value);
                    if (written <= 0) hash = Mix(hash, Marshal.GetLastWin32Error());
                    else answered++;
                }
            }
            return Result(hash, answered);
        }

        // The buffer protocol: size queries (cch 0) and one-unit buffers, for a string and a number.
        public static long Protocol()
        {
            char* buffer = stackalloc char[8];
            int value = 0;
            uint hash = 2166136261;
            fixed (char* name = "en-US")
            {
                hash = Mix(hash, Native.GetLocaleInfoEx((ushort*)name, 0x14, null, 0));
                int shortText = Native.GetLocaleInfoEx((ushort*)name, 0x14, buffer, 1);
                hash = Mix(Mix(hash, shortText), shortText == 0 ? Marshal.GetLastWin32Error() : -1);
                hash = Mix(hash, Native.GetLocaleInfoEx((ushort*)name, 0x11 | ReturnNumber, null, 0));
                int shortNumber = Native.GetLocaleInfoEx((ushort*)name, 0x11 | ReturnNumber, &value, 1);
                hash = Mix(Mix(hash, shortNumber), shortNumber == 0 ? Marshal.GetLastWin32Error() : -1);
            }
            return Result(hash, ErrorInsufficientBuffer);
        }
    }
}
