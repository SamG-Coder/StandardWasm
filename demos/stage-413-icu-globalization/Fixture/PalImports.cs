using System;
using System.Runtime.InteropServices;

namespace IcuGlobalizationFixture
{
    // The fixture's Pal: CoreLib's System.Globalization.Native declarations, which the browser launch
    // answers through globalization-host.mjs and the ICU sidecar (decision 0123). Enums cross as ints.
    internal static unsafe class Pal
    {
        private const string Library = "System.Globalization.Native";

        [DllImport(Library, EntryPoint = "GlobalizationNative_GetLocaleName")]
        internal static extern int GetLocaleName(ushort* locale, char* value, int length);
        [DllImport(Library, EntryPoint = "GlobalizationNative_GetLocaleInfoString")]
        internal static extern int GetLocaleInfoString(ushort* locale, uint type, char* value, int length, ushort* uiLocale);
        [DllImport(Library, EntryPoint = "GlobalizationNative_GetLocaleInfoInt")]
        internal static extern int GetLocaleInfoInt(ushort* locale, uint type, int* value);
        [DllImport(Library, EntryPoint = "GlobalizationNative_GetLocaleInfoGroupingSizes")]
        internal static extern int GetLocaleInfoGroupingSizes(ushort* locale, uint type, int* primary, int* secondary);
        [DllImport(Library, EntryPoint = "GlobalizationNative_GetSortHandle")]
        private static extern int GetSortHandle(byte* locale, IntPtr* handle);
        [DllImport(Library, EntryPoint = "GlobalizationNative_CloseSortHandle")]
        internal static extern void CloseSortHandle(IntPtr handle);
        [DllImport(Library, EntryPoint = "GlobalizationNative_CompareString")]
        internal static extern int CompareString(IntPtr handle, char* left, int leftLength, char* right, int rightLength, int options);
        [DllImport(Library, EntryPoint = "GlobalizationNative_IndexOf")]
        internal static extern int IndexOf(IntPtr handle, char* target, int targetLength, char* source, int sourceLength, int options, int* match);
        [DllImport(Library, EntryPoint = "GlobalizationNative_StartsWith")]
        internal static extern int StartsWith(IntPtr handle, char* prefix, int prefixLength, char* source, int sourceLength, int options, int* match);
        [DllImport(Library, EntryPoint = "GlobalizationNative_GetSortKey")]
        internal static extern int GetSortKey(IntPtr handle, char* source, int length, byte* key, int keyLength, int options);
        [DllImport(Library, EntryPoint = "GlobalizationNative_ChangeCase")]
        internal static extern void ChangeCase(char* source, int length, char* destination, int capacity, int upper);
        [DllImport(Library, EntryPoint = "GlobalizationNative_ChangeCaseInvariant")]
        internal static extern void ChangeCaseInvariant(char* source, int length, char* destination, int capacity, int upper);
        [DllImport(Library, EntryPoint = "GlobalizationNative_ChangeCaseTurkish")]
        internal static extern void ChangeCaseTurkish(char* source, int length, char* destination, int capacity, int upper);
        [DllImport(Library, EntryPoint = "GlobalizationNative_NormalizeString")]
        internal static extern int NormalizeString(int form, char* source, int length, char* destination, int capacity);
        [DllImport(Library, EntryPoint = "GlobalizationNative_IsNormalized")]
        internal static extern int IsNormalized(int form, char* source, int length);
        [DllImport(Library, EntryPoint = "GlobalizationNative_ToAscii")]
        internal static extern int ToAscii(uint flags, char* source, int length, char* destination, int capacity);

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
