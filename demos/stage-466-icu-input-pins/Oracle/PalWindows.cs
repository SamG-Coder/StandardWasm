using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace IcuInputPins
{
    // The oracle's Pal: the same entries through CoreLib's internal Interop.Globalization methods, which the
    // Windows x86 CLR binds to its ICU (as Stage 413's oracle does). Cases.cs runs unchanged on both sides.
    internal static unsafe class Pal
    {
        private static readonly Type Interop = typeof(object).Assembly.GetType("Interop+Globalization", true)!;

        private static MethodInfo Method(string name, params Type[] parameters) =>
            Interop.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null, parameters, null)
            ?? throw new MissingMethodException("Interop.Globalization." + name);

        private static object Call(MethodInfo method, params object?[] args) => method.Invoke(null, args)!;
        private static object Ptr(void* pointer, Type type) => Pointer.Box(pointer, type);

        internal static IntPtr SortHandle(string locale)
        {
            object?[] args = { locale, IntPtr.Zero };
            object result = Call(Method("GetSortHandle", typeof(string), typeof(IntPtr).MakeByRefType()), args);
            return Convert.ToInt32(result) == 0 ? (IntPtr)args[1]! : IntPtr.Zero;
        }

        internal static int CompareString(IntPtr handle, char* left, int leftLength, char* right, int rightLength, int options) =>
            (int)Call(Method("CompareString", typeof(IntPtr), typeof(char*), typeof(int), typeof(char*), typeof(int), typeof(CompareOptions)),
                handle, Ptr(left, typeof(char*)), leftLength, Ptr(right, typeof(char*)), rightLength, (CompareOptions)options);

        private static object Search(string name, IntPtr handle, char* target, int targetLength, char* source, int sourceLength,
            int options, int* match) =>
            Call(Method(name, typeof(IntPtr), typeof(char*), typeof(int), typeof(char*), typeof(int), typeof(CompareOptions), typeof(int*)),
                handle, Ptr(target, typeof(char*)), targetLength, Ptr(source, typeof(char*)), sourceLength, (CompareOptions)options,
                Ptr(match, typeof(int*)));

        [DllImport("kernel32.dll", EntryPoint = "CompareStringEx")]
        internal static extern int CompareStringEx(char* localeName, uint flags, char* left, int leftLength, char* right, int rightLength,
            void* version, void* reserved, IntPtr parameter);

        internal static int IndexOf(IntPtr h, char* t, int tl, char* s, int sl, int o, int* m) => (int)Search("IndexOf", h, t, tl, s, sl, o, m);
        internal static int LastIndexOf(IntPtr h, char* t, int tl, char* s, int sl, int o, int* m) => (int)Search("LastIndexOf", h, t, tl, s, sl, o, m);
        internal static int StartsWith(IntPtr h, char* t, int tl, char* s, int sl, int o, int* m) => (bool)Search("StartsWith", h, t, tl, s, sl, o, m) ? 1 : 0;
        internal static int EndsWith(IntPtr h, char* t, int tl, char* s, int sl, int o, int* m) => (bool)Search("EndsWith", h, t, tl, s, sl, o, m) ? 1 : 0;
    }
}
