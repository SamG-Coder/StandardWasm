namespace MutableNullableStatics
{
    public enum SystemColorMode { Classic = 0, System = 1, Dark = 2 }

    // WinForms' Application shape: a static constructor, and a mutable Nullable<enum> static read through its address.
    public static class Application
    {
        private static SystemColorMode? s_colorMode;
        private static readonly int s_seed;

        static Application() { s_seed = 3; }

        public static SystemColorMode ColorMode => s_colorMode.GetValueOrDefault();
        public static bool ColorModeSet => s_colorMode.HasValue;
        public static int Value => (int)s_colorMode.Value;
        public static void SetColorMode(SystemColorMode? mode) => s_colorMode = mode;
        public static int Seed => s_seed;
    }

    // A Nullable<int> static without a type initializer.
    public static class Counter
    {
        private static int? s_count;
        public static int Next() { s_count = s_count.GetValueOrDefault() + 1; return s_count.Value; }
    }

    public static class Kernels
    {
        public static int Default() => (int)Application.ColorMode * 10 + (Application.ColorModeSet ? 1 : 0);

        public static int SetAndClear()
        {
            Application.SetColorMode(SystemColorMode.Dark);
            int set = (int)Application.ColorMode * 100 + Application.Value * 10 + (Application.ColorModeSet ? 1 : 0);
            Application.SetColorMode(null);
            return set * 10 + (Application.ColorModeSet ? 1 : 0) + Application.Seed * 10000;
        }

        public static int CountUp() { Counter.Next(); Counter.Next(); return Counter.Next(); }
    }
}
