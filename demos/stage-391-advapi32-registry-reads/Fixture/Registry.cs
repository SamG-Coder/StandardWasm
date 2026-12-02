using System;
using System.Runtime.InteropServices;

namespace RegistryReadsFixture
{
    // Stage 391 (issues #274 and #329, lane E, decision 0114): ADVAPI32 registry reads through
    // decision 0083 typed native imports, with the blittable signatures CoreLib and
    // Microsoft.Win32.Registry use. On the x86 CLR they read the real registry. In Wasm,
    // advapi-host.mjs answers them from the browser registry snapshot. The keys are the two the
    // unchanged WinForms startup reads. Each case packs up to six fields of -100..899 into one
    // long (see Pack). String data is compared through its 32-bit FNV-1a hash over UTF-16 units.
    static unsafe class Native
    {
        [DllImport("advapi32")]
        public static extern int RegOpenKeyExW(IntPtr key, ushort* subKey, int options, int access, IntPtr* result);
        [DllImport("advapi32")]
        public static extern int RegQueryValueExW(IntPtr key, ushort* name, int* reserved, int* type, byte* data, uint* size);
        [DllImport("advapi32")] public static extern int RegCloseKey(IntPtr key);
    }

    public static unsafe class Registry
    {
        private const int CurrentUser = unchecked((int)0x80000001), LocalMachine = unchecked((int)0x80000002);
        private const int KeyRead = 0x20019;
        private const string TimeZone = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones\UTC";
        private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        // RegOpenKeyExW into *key (preset to -1 so a write is visible).
        private static int Open(int parent, string name, IntPtr* key)
        {
            *key = (IntPtr)(-1);
            fixed (char* text = name) return Native.RegOpenKeyExW((IntPtr)parent, (ushort*)text, 0, KeyRead, key);
        }

        // RegQueryValueExW into data with *size = capacity on entry; *type preset to -1.
        private static int Query(IntPtr key, string name, int* type, byte* data, uint* size, uint capacity)
        {
            *type = -1;
            *size = capacity;
            fixed (char* text = name) return Native.RegQueryValueExW(key, (ushort*)text, null, type, data, size);
        }

        // FNV-1a over the UTF-16 units of a REG_SZ value without its terminating NUL.
        private static long Hash(byte* data, uint size)
        {
            uint hash = 2166136261;
            ushort* units = (ushort*)data;
            for (int i = 0; i < (int)size / 2 - 1; i++) hash = (hash ^ units[i]) * 16777619;
            return hash;
        }

        // Status, type and byte size of one value of the UTC zone, then the hash of its text.
        private static long ZoneValue(string name, bool text)
        {
            IntPtr* key = stackalloc IntPtr[1];
            int* type = stackalloc int[1];
            uint* size = stackalloc uint[1];
            byte* data = stackalloc byte[512];
            int opened = Open(LocalMachine, TimeZone, key);
            int status = Query(*key, name, type, data, size, 512);
            int closed = Native.RegCloseKey(*key);
            return text ? Hash(data, *size) : Pack(Pack(Pack(Pack(Pack(0, opened), status), *type), (int)*size), closed);
        }

        // TimeZoneInfo's UTC zone: the display strings.
        public static long UtcStandard() => ZoneValue("Std", false);
        public static long UtcStandardText() => ZoneValue("Std", true);
        public static long UtcDisplay() => ZoneValue("Display", false);
        public static long UtcDisplayText() => ZoneValue("Display", true);

        // Application.GetSystemColorModeInternal: a DWORD that is 0 or 1. The value itself is the
        // machine's choice, so only its shape is compared.
        public static long AppsUseLightTheme()
        {
            IntPtr* key = stackalloc IntPtr[1];
            int* type = stackalloc int[1];
            uint* size = stackalloc uint[1];
            int* value = stackalloc int[1];
            *value = -1;
            int opened = Open(CurrentUser, Personalize, key);
            int status = Query(*key, "AppsUseLightTheme", type, (byte*)value, size, 4);
            int closed = Native.RegCloseKey(*key);
            return Pack(Pack(Pack(Pack(Pack(Pack(0, opened), status), *type), (int)*size), *value == 0 || *value == 1 ? 1 : 0), closed);
        }

        // Key and value names are case-insensitive: the same bytes come back as for "Std".
        public static long CaseInsensitive()
        {
            IntPtr* key = stackalloc IntPtr[1];
            int* type = stackalloc int[1];
            uint* size = stackalloc uint[1];
            byte* data = stackalloc byte[512];
            int opened = Open(LocalMachine, @"SOFTWARE\MICROSOFT\WINDOWS NT\CURRENTVERSION\TIME ZONES\UTC", key);
            int status = Query(*key, "sTD", type, data, size, 512);
            Native.RegCloseKey(*key);
            bool same = Hash(data, *size) == ZoneValue("Std", true);
            return Pack(Pack(Pack(Pack(Pack(0, opened), status), *type), (int)*size), same ? 1 : 0);
        }

        // A null key is ERROR_INVALID_HANDLE before any output is written: the type stays as it was,
        // unlike the closed key below.
        public static long NullKey()
        {
            int* type = stackalloc int[1];
            uint* size = stackalloc uint[1];
            byte* data = stackalloc byte[16];
            int status = Query(IntPtr.Zero, "Std", type, data, size, 16);
            return Pack(Pack(Pack(0, status), *type), (int)*size);
        }

        // A size query with no buffer, then a buffer that is too small.
        public static long Sizes()
        {
            IntPtr* key = stackalloc IntPtr[1];
            int* type = stackalloc int[1];
            uint* size = stackalloc uint[1];
            byte* data = stackalloc byte[16];
            Open(LocalMachine, TimeZone, key);
            int status = Query(*key, "Std", type, null, size, 0);
            int firstType = *type, firstSize = (int)*size;
            int small = Query(*key, "Std", type, data, size, 10);
            Native.RegCloseKey(*key);
            return Pack(Pack(Pack(Pack(Pack(Pack(0, status), firstType), firstSize), small), *type), (int)*size);
        }

        // A missing key fails with ERROR_FILE_NOT_FOUND and writes a null handle.
        public static long MissingKey()
        {
            IntPtr* key = stackalloc IntPtr[1];
            int status = Open(LocalMachine, TimeZone + @"\NoSuchKey", key);
            return Pack(Pack(0, status), (int)*key);
        }

        // A missing value: ERROR_FILE_NOT_FOUND, type REG_NONE, size untouched.
        public static long MissingValue()
        {
            IntPtr* key = stackalloc IntPtr[1];
            int* type = stackalloc int[1];
            uint* size = stackalloc uint[1];
            byte* data = stackalloc byte[16];
            Open(LocalMachine, TimeZone, key);
            int status = Query(*key, "NoSuchValue", type, data, size, 16);
            Native.RegCloseKey(*key);
            return Pack(Pack(Pack(0, status), *type), (int)*size);
        }

        // A reserved pointer, or a buffer without a size, is ERROR_INVALID_PARAMETER with the type untouched.
        public static long ParameterErrors()
        {
            IntPtr* key = stackalloc IntPtr[1];
            int* type = stackalloc int[2];
            int* reserved = stackalloc int[1];
            byte* data = stackalloc byte[4];
            *reserved = 0;
            type[0] = -1;
            type[1] = -1;
            Open(LocalMachine, TimeZone, key);
            int reservedStatus, noSize;
            fixed (char* text = "Std")
            {
                reservedStatus = Native.RegQueryValueExW(*key, (ushort*)text, reserved, type, null, null);
                noSize = Native.RegQueryValueExW(*key, (ushort*)text, null, type + 1, data, null);
            }
            Native.RegCloseKey(*key);
            return Pack(Pack(Pack(Pack(0, reservedStatus), type[0]), noSize), type[1]);
        }

        // A closed key fails RegCloseKey and RegQueryValueExW with ERROR_INVALID_HANDLE.
        public static long ClosedKey()
        {
            IntPtr* key = stackalloc IntPtr[1];
            int* type = stackalloc int[1];
            uint* size = stackalloc uint[1];
            byte* data = stackalloc byte[16];
            Open(LocalMachine, TimeZone, key);
            int closed = Native.RegCloseKey(*key);
            int again = Native.RegCloseKey(*key);
            int query = Query(*key, "Std", type, data, size, 16);
            return Pack(Pack(Pack(Pack(Pack(0, closed), again), query), *type), (int)*size);
        }

        // Opening a predefined key with an empty name returns that key, and closing it succeeds.
        public static long PredefinedKeys()
        {
            IntPtr* key = stackalloc IntPtr[1];
            int opened = Open(LocalMachine, "", key);
            return Pack(Pack(Pack(Pack(0, opened), *key == (IntPtr)LocalMachine ? 1 : 0),
                Native.RegCloseKey((IntPtr)LocalMachine)), Native.RegCloseKey((IntPtr)CurrentUser));
        }
    }
}
