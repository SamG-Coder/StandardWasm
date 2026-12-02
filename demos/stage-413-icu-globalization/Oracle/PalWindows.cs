using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace IcuGlobalizationFixture
{
    // The oracle's Pal: the same entries reached through CoreLib's own internal Interop.Globalization
    // methods, which the Windows x86 CLR binds to its ICU (System.Globalization.Native is linked into the
    // runtime, so an ordinary DllImport cannot reach it). Each method turns the raw arguments into what
    // CoreLib's wrapper takes and returns the raw result, so Cases.cs runs unchanged on both sides.
    internal static unsafe class Pal
    {
        private static readonly Type Interop = typeof(object).Assembly.GetType("Interop+Globalization", true)!;

        private static MethodInfo Method(string name, params Type[] parameters) =>
            Interop.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null, parameters, null)
            ?? throw new MissingMethodException("Interop.Globalization." + name);

        private static string Text(ushort* text) => text == null ? null! : new string((char*)text);
        private static object Call(MethodInfo method, params object?[] args) => method.Invoke(null, args)!;
        private static object Ptr(void* pointer, Type type) => Pointer.Box(pointer, type);

        internal static int GetLocaleName(ushort* locale, char* value, int length) =>
            (bool)Call(Method("GetLocaleName", typeof(string), typeof(char*), typeof(int)), Text(locale), Ptr(value, typeof(char*)), length) ? 1 : 0;

        internal static int GetLocaleInfoString(ushort* locale, uint type, char* value, int length, ushort* uiLocale) =>
            (bool)Call(Method("GetLocaleInfoString", typeof(string), typeof(uint), typeof(char*), typeof(int), typeof(string)),
                Text(locale), type, Ptr(value, typeof(char*)), length, Text(uiLocale)) ? 1 : 0;

        internal static int GetLocaleInfoInt(ushort* locale, uint type, int* value)
        {
            object?[] args = { Text(locale), type, 0 };
            bool ok = (bool)Call(Method("GetLocaleInfoInt", typeof(string), typeof(uint), typeof(int).MakeByRefType()), args);
            if (ok) *value = (int)args[2]!;
            return ok ? 1 : 0;
        }

        internal static int GetLocaleInfoGroupingSizes(ushort* locale, uint type, int* primary, int* secondary)
        {
            object?[] args = { Text(locale), type, 0, 0 };
            bool ok = (bool)Call(Method("GetLocaleInfoGroupingSizes", typeof(string), typeof(uint), typeof(int).MakeByRefType(),
                typeof(int).MakeByRefType()), args);
            if (ok) { *primary = (int)args[2]!; *secondary = (int)args[3]!; }
            return ok ? 1 : 0;
        }

        internal static IntPtr SortHandle(string locale)
        {
            object?[] args = { locale, IntPtr.Zero };
            object result = Call(Method("GetSortHandle", typeof(string), typeof(IntPtr).MakeByRefType()), args);
            return Convert.ToInt32(result) == 0 ? (IntPtr)args[1]! : IntPtr.Zero;
        }

        internal static void CloseSortHandle(IntPtr handle) => Call(Method("CloseSortHandle", typeof(IntPtr)), handle);

        internal static int CompareString(IntPtr handle, char* left, int leftLength, char* right, int rightLength, int options) =>
            (int)Call(Method("CompareString", typeof(IntPtr), typeof(char*), typeof(int), typeof(char*), typeof(int), typeof(CompareOptions)),
                handle, Ptr(left, typeof(char*)), leftLength, Ptr(right, typeof(char*)), rightLength, (CompareOptions)options);

        internal static int IndexOf(IntPtr handle, char* target, int targetLength, char* source, int sourceLength, int options, int* match) =>
            (int)Call(Method("IndexOf", typeof(IntPtr), typeof(char*), typeof(int), typeof(char*), typeof(int), typeof(CompareOptions), typeof(int*)),
                handle, Ptr(target, typeof(char*)), targetLength, Ptr(source, typeof(char*)), sourceLength, (CompareOptions)options, Ptr(match, typeof(int*)));

        internal static int StartsWith(IntPtr handle, char* prefix, int prefixLength, char* source, int sourceLength, int options, int* match) =>
            (bool)Call(Method("StartsWith", typeof(IntPtr), typeof(char*), typeof(int), typeof(char*), typeof(int), typeof(CompareOptions), typeof(int*)),
                handle, Ptr(prefix, typeof(char*)), prefixLength, Ptr(source, typeof(char*)), sourceLength, (CompareOptions)options, Ptr(match, typeof(int*))) ? 1 : 0;

        internal static int GetSortKey(IntPtr handle, char* source, int length, byte* key, int keyLength, int options) =>
            (int)Call(Method("GetSortKey", typeof(IntPtr), typeof(char*), typeof(int), typeof(byte*), typeof(int), typeof(CompareOptions)),
                handle, Ptr(source, typeof(char*)), length, Ptr(key, typeof(byte*)), keyLength, (CompareOptions)options);

        private static void Case(string name, char* source, int length, char* destination, int capacity, int upper) =>
            Call(Method(name, typeof(char*), typeof(int), typeof(char*), typeof(int), typeof(bool)),
                Ptr(source, typeof(char*)), length, Ptr(destination, typeof(char*)), capacity, upper != 0);
        internal static void ChangeCase(char* s, int n, char* d, int c, int upper) => Case("ChangeCase", s, n, d, c, upper);
        internal static void ChangeCaseInvariant(char* s, int n, char* d, int c, int upper) => Case("ChangeCaseInvariant", s, n, d, c, upper);
        internal static void ChangeCaseTurkish(char* s, int n, char* d, int c, int upper) => Case("ChangeCaseTurkish", s, n, d, c, upper);

        internal static int NormalizeString(int form, char* source, int length, char* destination, int capacity) =>
            (int)Call(Method("NormalizeString", typeof(NormalizationForm), typeof(char*), typeof(int), typeof(char*), typeof(int)),
                (NormalizationForm)form, Ptr(source, typeof(char*)), length, Ptr(destination, typeof(char*)), capacity);

        internal static int IsNormalized(int form, char* source, int length) =>
            Convert.ToInt32(Call(Method("IsNormalized", typeof(NormalizationForm), typeof(char*), typeof(int)),
                (NormalizationForm)form, Ptr(source, typeof(char*)), length));

        internal static int ToAscii(uint flags, char* source, int length, char* destination, int capacity) =>
            (int)Call(Method("ToAscii", typeof(uint), typeof(char*), typeof(int), typeof(char*), typeof(int)),
                flags, Ptr(source, typeof(char*)), length, Ptr(destination, typeof(char*)), capacity);
    }
}
