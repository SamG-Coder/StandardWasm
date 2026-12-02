using System;
using System.Runtime.InteropServices;

namespace IcuInputPins
{
    // The fixture's Pal: System.Globalization.Native's collation entries, which the browser launch answers
    // through globalization-host.mjs and the ICU sidecar (decision 0123), as in Stage 413.
    internal static unsafe class Pal
    {
        private const string Library = "System.Globalization.Native";

        [DllImport(Library, EntryPoint = "GlobalizationNative_GetSortHandle")]
        private static extern int GetSortHandle(byte* locale, IntPtr* handle);
        [DllImport(Library, EntryPoint = "GlobalizationNative_CompareString")]
        internal static extern int CompareString(IntPtr handle, char* left, int leftLength, char* right, int rightLength, int options);
        [DllImport(Library, EntryPoint = "GlobalizationNative_IndexOf")]
        internal static extern int IndexOf(IntPtr handle, char* target, int targetLength, char* source, int sourceLength, int options, int* match);
        [DllImport(Library, EntryPoint = "GlobalizationNative_LastIndexOf")]
        internal static extern int LastIndexOf(IntPtr handle, char* target, int targetLength, char* source, int sourceLength, int options, int* match);
        [DllImport(Library, EntryPoint = "GlobalizationNative_StartsWith")]
        internal static extern int StartsWith(IntPtr handle, char* prefix, int prefixLength, char* source, int sourceLength, int options, int* match);
        [DllImport(Library, EntryPoint = "GlobalizationNative_EndsWith")]
        internal static extern int EndsWith(IntPtr handle, char* suffix, int suffixLength, char* source, int sourceLength, int options, int* match);

        // The NLS path's entry (CompareInfo.NlsCompareString). The browser host leaves it unregistered.
        [DllImport("kernel32.dll", EntryPoint = "CompareStringEx")]
        internal static extern int CompareStringEx(char* localeName, uint flags, char* left, int leftLength, char* right, int rightLength,
            void* version, void* reserved, IntPtr parameter);

        // The sort handle for an ASCII locale name, as CoreLib passes it (NUL-terminated UTF-8).
        internal static IntPtr SortHandle(string locale)
        {
            byte* name = stackalloc byte[locale.Length + 1];
            for (int i = 0; i < locale.Length; i++) name[i] = (byte)locale[i];
            name[locale.Length] = 0;
            IntPtr handle = IntPtr.Zero;
            int result = GetSortHandle(name, &handle);
            return result == 0 ? handle : IntPtr.Zero;
        }
    }
}
