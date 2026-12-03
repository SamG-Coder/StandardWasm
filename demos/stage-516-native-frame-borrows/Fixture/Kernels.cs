using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FrameLibrary;

namespace FrameBorrows
{
    // CsWin32's ComScope<T>, reduced: a ref struct over one native word. Dispose clears the word through
    // the void** conversion (a native field borrow), and the nint conversion only reads it.
    public readonly unsafe ref struct Scope
    {
        private readonly nint _value;
        public Scope(nint value) => _value = value;
        public static implicit operator nint(in Scope scope) => scope._value;
        public static implicit operator void**(in Scope scope) => (void**)Unsafe.AsPointer(ref Unsafe.AsRef(in scope._value));
        public void Dispose() => *(void**)this = null;
        // Writes through its argument: not a read-only borrow.
        public static void Replace(ref Scope scope, nint value) => *(nint*)(void**)scope = value;
    }

    public enum Shade { None, Light = 7, Dark = 0x12345678 }
    public enum Small : byte { None, Some = 200 }
    public enum Wide : long { None, Far = 0x0123456789ABCDEF }

    internal static unsafe class Native
    {
        [DllImport("kernel32", ExactSpelling = true)]
        public static extern int FileTimeToSystemTime(FILETIME* fileTime, SYSTEMTIME* systemTime);
        [DllImport("ucrtbase", EntryPoint = "memcpy", ExactSpelling = true)]
        public static extern void* CopyImageType(ImageType* destination, int* source, nuint count);
        [DllImport("ucrtbase", EntryPoint = "memcpy", ExactSpelling = true)]
        public static extern void* CopyShade(Shade* destination, int* source, nuint count);
        [DllImport("ucrtbase", EntryPoint = "memcpy", ExactSpelling = true)]
        public static extern void* CopySmall(Small* destination, byte* source, nuint count);
        [DllImport("ucrtbase", EntryPoint = "memcpy", ExactSpelling = true)]
        public static extern void* CopyWide(Wide* destination, long* source, nuint count);
    }

    public static unsafe class Kernels
    {
        // FILETIME and SYSTEMTIME come from FrameLibrary: the P/Invoke's pointees are TypeRefs.
        public static int CrossAssemblyPointees()
        {
            // 2024-02-29T13:45:30.123Z as 100 ns ticks since 1601-01-01.
            long ticks = 133536399301230000L;
            var fileTime = new FILETIME { dwLowDateTime = (uint)ticks, dwHighDateTime = (uint)(ticks >> 32) };
            var systemTime = new SYSTEMTIME();
            int ok = Native.FileTimeToSystemTime(&fileTime, &systemTime);
            return ok * 100000000 + systemTime.wMonth * 1000000 + systemTime.wDay * 10000 + systemTime.wHour * 100 + systemTime.wMinute;
        }

        // `&enumLocal` as a pointer: the enum's own integer cell (GDI+'s GdipGetImageType(image, &type)).
        public static int CrossAssemblyEnumAddress()
        {
            ImageType type = ImageType.Unknown;
            int source = 2;
            Native.CopyImageType(&type, &source, 4);
            return type == ImageType.Metafile ? 1000 + (int)type : -1;
        }

        public static int EnumAddress()
        {
            Shade shade = Shade.None;
            int source = 0x12345678;
            Native.CopyShade(&shade, &source, 4);
            shade = shade == Shade.Dark ? Shade.Light : Shade.None;
            return (int)shade;
        }

        public static int ByteEnumAddress()
        {
            Small small = Small.None;
            byte source = 200;
            Native.CopySmall(&small, &source, 1);
            return (int)small + (small == Small.Some ? 1 : 0);
        }

        public static long LongEnumAddress()
        {
            Wide wide = Wide.None;
            long source = 0x0123456789ABCDEF;
            Native.CopyWide(&wide, &source, 8);
            return (long)wide ^ 0x0F;
        }

        static int Observe(nint value) => (int)value;

        // `using var` over a ref struct: the read-only conversion inside the try, Dispose in the finally.
        public static int ScopedConversion()
        {
            using var scope = new Scope(42);
            return Observe(scope);
        }

        // A static member that writes through its `ref` argument inside the try: a throw could leave a
        // partial write, so decision 0158's exception rule still applies.
        public static int RejectWritingStaticBorrow()
        {
            var scope = new Scope(42);
            try { Scope.Replace(ref scope, 7); }
            finally { scope.Dispose(); }
            return Observe(scope);
        }

        // A borrow after Dispose: the finally's scoped call already took the slot's address before this
        // call, and decision 0158 refuses a borrow once a pointer to the slot exists. `using` never
        // produces this shape (its conversions precede the finally), so it stays diagnosed.
        public static int RejectConversionAfterDispose()
        {
            var scope = new Scope(42);
            int before;
            try { before = Observe(scope); }
            finally { scope.Dispose(); }
            return before * 100 + Observe(scope);
        }
    }
}
