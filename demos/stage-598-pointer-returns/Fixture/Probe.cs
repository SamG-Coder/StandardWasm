namespace PointerReturns
{
    // #401 sweep: `ref *p` returns a native address as a managed byref. C# compiles
    // `static ref int Deref(int* p) => ref *p;` to `ldarg.0; ret`, as CoreLib's
    // Overlapped.GCHandleRef returns `ref GCHandle` computed from a NativeOverlapped*. That is valid
    // but unverifiable IL; StandardWasm managed locations have no native address, so it is
    // unsupported (-2), not malformed (-1). The WinForms trapping build reaches GCHandleRef.
    public static unsafe class Probe
    {
        private static int[] cells = { 4, 5, 6 };

        private static ref int Element(int index) => ref cells[index];

        private static ref int Deref(int* pointer) => ref *pointer;

        // Control: a byref to a managed location.
        public static int ManagedReturn()
        {
            ref int cell = ref Element(1);
            cell += 10;
            return cells[1];
        }

        public static int PointerReturn()
        {
            int value = 7;
            ref int alias = ref Deref(&value);
            alias += 1;
            return value;
        }
    }
}
