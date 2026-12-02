using System;
using System.Runtime.InteropServices;

namespace CultureNamesFixture
{
    // Stage 412 (issues #274 and #329, lane E, decision 0124): the two NLS queries CoreLib makes for the
    // launch culture even in ICU mode. CultureInfo.CurrentCulture starts from
    // GetLocaleInfoEx(LOCALE_NAME_USER_DEFAULT, LOCALE_SNAME); CurrentUICulture from
    // GetUserPreferredUILanguages(MUI_LANGUAGE_NAME). Their CoreLib declarations are used here. The
    // names themselves are the machine's (Windows) or the launch's (browser); the runner gives the launch
    // the names the oracle recorded, so the cases compare the buffer protocol and errors exactly. Each
    // case packs up to six fields of -100..899 into one long (see Pack); text compares through a hash.
    static unsafe class Native
    {
        [DllImport("kernel32", SetLastError = true)]
        public static extern int GetLocaleInfoEx(ushort* locale, uint type, void* data, int length);
        [DllImport("kernel32", SetLastError = true)]
        public static extern int GetUserPreferredUILanguages(uint flags, uint* count, char* buffer, uint* size);
    }

    public static unsafe class CultureNames
    {
        private const uint LocaleSName = 0x5c, MuiLanguageName = 0x8;
        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        // FNV-1a over UTF-16 units, folded to 0..799 so it packs.
        private static int Hash(char* text, int units)
        {
            uint hash = 2166136261;
            for (int i = 0; i < units; i++) hash = (hash ^ text[i]) * 16777619;
            return (int)(hash % 800);
        }

        // The user default locale name: size query, exact buffer, short buffer.
        public static long UserDefaultName()
        {
            char* buffer = stackalloc char[85];
            int needed = Native.GetLocaleInfoEx(null, LocaleSName, null, 0);
            int written = Native.GetLocaleInfoEx(null, LocaleSName, buffer, 85);
            int hash = written > 0 ? Hash(buffer, written - 1) : 799;
            bool terminated = written > 0 && buffer[written - 1] == '\0';
            int shortResult = Native.GetLocaleInfoEx(null, LocaleSName, buffer, 2);
            int shortError = Marshal.GetLastWin32Error();
            return Pack(Pack(Pack(Pack(Pack(Pack(0, needed), written), hash), terminated ? 1 : 0), shortResult), shortError);
        }

        // The preferred UI languages as a double-NUL-terminated name list: size query, full read,
        // short buffer.
        public static long PreferredUILanguages()
        {
            uint* count = stackalloc uint[1];
            uint* size = stackalloc uint[1];
            char* buffer = stackalloc char[256];
            *count = 999; *size = 0;
            int query = Native.GetUserPreferredUILanguages(MuiLanguageName, count, null, size);
            int needed = (int)*size, queryCount = (int)*count;
            *size = 256;
            int read = Native.GetUserPreferredUILanguages(MuiLanguageName, count, buffer, size);
            int hash = read != 0 ? Hash(buffer, (int)*size) : 799;
            *size = 1;
            int shortRead = Native.GetUserPreferredUILanguages(MuiLanguageName, count, buffer, size);
            int shortError = Marshal.GetLastWin32Error();
            return Pack(Pack(Pack(Pack(Pack(Pack(0, query | read << 1 | shortRead << 2), needed), queryCount), hash), shortError), (int)*size);
        }
    }
}
