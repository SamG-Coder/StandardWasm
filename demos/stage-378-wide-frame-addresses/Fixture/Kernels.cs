namespace WideFrameAddresses
{
    // Each kernel takes the address of a long/ulong local (ldloca; conv.u) and passes it as a pointer:
    // the shape of kernel32's QueryUnbiasedInterruptTime(ulong*) in the WinForms closure (#342).
    public static unsafe class Kernels
    {
        private static void Fill(ulong* target) { *target = 0x100000002UL; }
        private static void Add(long* target, long amount) { *target += amount; }
        private static ulong Read(ulong* source) => *source;

        public static long InterruptTimeShape() { ulong value; Fill(&value); return (long)(value >> 32) * 1000 + (long)(value & 0xffffffff); } // 1002
        public static long FourLocalsLastAddressed()
        {
            ulong a = 1, b = 2, c = 3, d = 4;
            Fill(&d);
            return (long)(a + b + c) * 1000 + (long)(d >> 32); // 6001
        }
        public static long SignedAddAfterWrite()
        {
            long value = -5;
            Add(&value, 12);
            value += 100;
            Add(&value, 1);
            return value; // 108
        }
        public static long ReadThroughPointer() { ulong value = 0xFFFFFFFF00000001UL; ulong* p = &value; value = value + 1; return (long)(Read(p) & 0xff) + (long)(*p >> 60); } // 2 + 15 = 17
        public static long LoopWrites()
        {
            ulong total = 0;
            for (int i = 0; i < 3; i++) { ulong step; Fill(&step); total += step; }
            return (long)(total >> 32) * 10 + (long)(total & 0xff); // 36
        }
    }
}