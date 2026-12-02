using System;
using System.Runtime.InteropServices;

namespace RegistryReadsFixture
{
    // Stage 391 (issues #274 and #329, lane E, decision 0114): ADVAPI32 registry reads through
    // decision 0083 typed native imports, with the blittable signatures CoreLib and
    // Microsoft.Win32.Registry use. On the x86 CLR they read the real registry. In Wasm,
    // advapi-host.mjs answers them from the browser registry snapshot. The keys are the two the
    // unchanged WinForms startup reads.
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
        private static readonly IntPtr CurrentUser = (IntPtr)unchecked((int)0x80000001);
        private static readonly IntPtr LocalMachine = (IntPtr)unchecked((int)0x80000002);
        private const int KeyRead = 0x20019;
        private const string TimeZone = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones\UTC";
        private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        private static string Join(params object[] values) => string.Join(",", values);

        private static int Open(IntPtr parent, string name, out IntPtr key)
        {
            IntPtr result = (IntPtr)(-1);
            int status;
            fixed (char* text = name) status = Native.RegOpenKeyExW(parent, (ushort*)text, 0, KeyRead, &result);
            key = result;
            return status;
        }

        // Status, type, byte size and the string read with a buffer of `capacity` bytes.
        private static string QueryString(IntPtr key, string name, uint capacity)
        {
            byte* buffer = stackalloc byte[512];
            int type = -1;
            uint size = capacity;
            int status;
            fixed (char* text = name) status = Native.RegQueryValueExW(key, (ushort*)text, null, &type, buffer, &size);
            string value = status == 0 ? new string((char*)buffer, 0, (int)size / 2 - 1) : "";
            return Join(status, type, size, value);
        }

        // TimeZoneInfo's UTC zone: the display strings.
        public static string UtcZoneNames()
        {
            int opened = Open(LocalMachine, TimeZone, out IntPtr key);
            string std = QueryString(key, "Std", 512), display = QueryString(key, "Display", 512);
            return Join(opened, std, display, Native.RegCloseKey(key));
        }

        // Application.GetSystemColorModeInternal: a DWORD that is 0 or 1. The value itself is the
        // machine's choice, so only its shape is compared.
        public static string AppsUseLightTheme()
        {
            int opened = Open(CurrentUser, Personalize, out IntPtr key);
            int type = -1, value = -1;
            uint size = 4;
            int status;
            fixed (char* text = "AppsUseLightTheme")
                status = Native.RegQueryValueExW(key, (ushort*)text, null, &type, (byte*)&value, &size);
            return Join(opened, status, type, size, value == 0 || value == 1, Native.RegCloseKey(key));
        }

        // Key and value names are case-insensitive.
        public static string CaseInsensitive()
        {
            int opened = Open(LocalMachine, TimeZone.ToUpperInvariant(), out IntPtr key);
            string std = QueryString(key, "sTD", 512);
            Native.RegCloseKey(key);
            return Join(opened, std);
        }

        // A size query with no buffer, then a buffer that is too small.
        public static string Sizes()
        {
            Open(LocalMachine, TimeZone, out IntPtr key);
            int type = -1;
            uint size = 0;
            int status;
            fixed (char* text = "Std") status = Native.RegQueryValueExW(key, (ushort*)text, null, &type, null, &size);
            string small = QueryString(key, "Std", 10);
            Native.RegCloseKey(key);
            return Join(status, type, size, small);
        }

        // Missing keys and values, a reserved pointer, a buffer without a size, bad handles.
        public static string Errors()
        {
            int missingKey = Open(LocalMachine, TimeZone + @"\NoSuchKey", out IntPtr none);
            Open(LocalMachine, TimeZone, out IntPtr key);
            string missingValue = QueryString(key, "NoSuchValue", 512);
            int reserved = 0;
            byte data;
            int reservedStatus, noSize, reservedType = -1, noSizeType = -1;
            fixed (char* text = "Std")
            {
                reservedStatus = Native.RegQueryValueExW(key, (ushort*)text, &reserved, &reservedType, null, null);
                noSize = Native.RegQueryValueExW(key, (ushort*)text, null, &noSizeType, &data, null);
            }
            int closed = Native.RegCloseKey(key);
            int closedAgain = Native.RegCloseKey(key);
            string closedQuery = QueryString(key, "Std", 512);
            return Join(missingKey, (long)none, missingValue, reservedStatus, reservedType, noSize, noSizeType,
                closed, closedAgain, closedQuery);
        }

        // Opening a predefined key with an empty name returns that key, and closing it succeeds.
        public static string PredefinedKeys()
        {
            int opened = Open(LocalMachine, "", out IntPtr key);
            return Join(opened, key == LocalMachine, Native.RegCloseKey(LocalMachine), Native.RegCloseKey(CurrentUser));
        }
    }
}
