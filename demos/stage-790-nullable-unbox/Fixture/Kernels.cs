using System;

namespace NullableUnbox
{
    public enum SystemColorMode { Classic = 0, System = 1, Dark = 2 }

    public struct Point { public int X, Y; }

    public static class Registry
    {
        // Stands in for Microsoft.Win32.Registry.GetValue: an object that may be a boxed DWORD, null or anything else.
        public static object Value(int which) =>
            which == 0 ? (object)0 : which == 1 ? (object)1 : which == 2 ? null : which == 3 ? (object)"dark" : (object)7L;
    }

    public static class Kernels
    {
        private static int Code(int? value) => value.HasValue ? 10 + value.GetValueOrDefault() : 1;

        // `obj as int?` compiles to isinst Nullable<int>; unbox.any Nullable<int>.
        public static int AsBoxedInt() => Code(Registry.Value(1) as int?) * 100 + Code(Registry.Value(0) as int?);

        public static int AsNull() => Code(Registry.Value(2) as int?);

        public static int AsString() => Code(Registry.Value(3) as int?);

        // A boxed long is not a boxed int: isinst Nullable<int> fails, so no value.
        public static int AsBoxedLong() => Code(Registry.Value(4) as int?) * 100 + Code((int?)(Registry.Value(4) as long?));

        // `(int?)obj` is unbox.any Nullable<int> alone.
        public static int CastBoxedInt() => Code((int?)Registry.Value(1)) * 100 + Code((int?)Registry.Value(2));

        public static int CastWrongType()
        {
            try { return Code((int?)Registry.Value(3)); }
            catch (InvalidCastException) { return -7; }
        }

        public static int AsEnum()
        {
            object dark = SystemColorMode.Dark;
            SystemColorMode? mode = dark as SystemColorMode?;
            SystemColorMode? none = Registry.Value(2) as SystemColorMode?;
            return (mode.HasValue ? (int)mode.Value : -1) * 10 + (none.HasValue ? 1 : 0);
        }

        // WinForms' Application.GetSystemColorModeInternal shape: a registry DWORD read as int?, inside try/catch.
        public static int ColorModeShape()
        {
            int result = 0;
            for (int which = 0; which < 5; which++)
            {
                int mode = 1;
                try
                {
                    int? light = Registry.Value(which) as int?;
                    mode = light.GetValueOrDefault(-1) == 0 ? 2 : 1;
                }
                catch (Exception) { mode = 9; }
                result = result * 10 + mode;
            }
            return result;
        }

        // A struct T is not lowered (only primitive and enum T are); it stays diagnosed.
        public static int RejectStruct()
        {
            object point = new Point { X = 1, Y = 2 };
            Point? value = point as Point?;
            return value.HasValue ? value.Value.X : 0;
        }
    }
}
