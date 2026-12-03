using System;
using System.Runtime.InteropServices;

namespace PinnedScalarParameters
{
    // CoreLib's LibraryImport stubs for `ref int` / `out int` / `out long` / `out IntPtr` parameters
    // (Interop.Globalization.GetLocaleInfoInt, Kernel32.GetProcessTimes, Ole32.CoGetContextToken, ...)
    // do `fixed (int* p = &value) return __PInvoke(..., p, ...);`. The kernel32 Interlocked exports
    // read and write through their pointer and return the old value, so each kernel observes both
    // directions of the lend. The generator emits the same stub shape here as in CoreLib.
    public static partial class Kernels
    {
        [LibraryImport("kernel32", EntryPoint = "InterlockedExchangeAdd")]
        private static partial int ExchangeAdd(ref int target, int value);

        [LibraryImport("kernel32", EntryPoint = "InterlockedExchangeAdd")]
        private static partial uint ExchangeAddUnsigned(ref uint target, uint value);

        [LibraryImport("kernel32", EntryPoint = "InterlockedCompareExchange64")]
        private static partial long CompareExchange64(ref long target, long exchange, long comparand);

        [LibraryImport("kernel32", EntryPoint = "InterlockedExchange")]
        private static partial nint Exchange(ref nint target, nint value);

        // Several pinned parameters of one stub (CoreLib's Kernel32.GetProcessTimes passes four).
        [LibraryImport("kernel32", EntryPoint = "GetProcessTimes")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool GetProcessTimes(nint process, out long creation, out long exit, out long kernel, out long user);

        [LibraryImport("kernel32", EntryPoint = "GetProcessWorkingSetSize")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool GetProcessWorkingSetSize(nint process, out nint minimum, out nint maximum);

        private sealed class Holder
        {
            public int Before = 11;
            public int Value = 7;
            public long Wide = -5;
            public nint Handle = 31;
        }

        private struct Pair
        {
            public int A;
            public int B;
        }

        private static unsafe int* escaped;

        private static int Digest(int[] values)
        {
            int hash = values.Length;
            for (int i = 0; i < values.Length; i++) hash = unchecked(hash * 31 + values[i]);
            return hash;
        }

        // An address-taken local: its one-element frame cell is lent and written back.
        public static int LocalCell()
        {
            int value = 40;
            int old = ExchangeAdd(ref value, 2);
            return old * 1000 + value;
        }

        // An array element: the suffix from the element is lent; other elements stay intact.
        public static int ArrayElement()
        {
            int[] values = { 1, 2, 3, 4, 5 };
            int old = ExchangeAdd(ref values[2], 10);
            return Digest(values) * 31 + old;
        }

        public static int LastArrayElement()
        {
            int[] values = { 9, 8, 7 };
            int old = ExchangeAdd(ref values[values.Length - 1], -20);
            return Digest(values) * 31 + old;
        }

        // A class field: exactly the field is lent; its neighbour is unchanged.
        public static int ClassField()
        {
            var holder = new Holder();
            int old = ExchangeAdd(ref holder.Value, 5);
            return old * 10000 + holder.Value * 100 + holder.Before;
        }

        // A field of a struct local.
        public static int StructField()
        {
            var pair = new Pair { A = 3, B = 4 };
            int old = ExchangeAdd(ref pair.B, 9);
            return old * 10000 + pair.A * 100 + pair.B;
        }

        // Unsigned wraparound through the same int32 cell.
        public static int UnsignedLocal()
        {
            uint value = 0xFFFFFFF0u;
            uint old = ExchangeAddUnsigned(ref value, 0x20u);
            return unchecked((int)(old ^ value * 7u));
        }

        // Successive calls through the same cell.
        public static int RepeatedCalls()
        {
            int value = 1;
            int sum = 0;
            for (int i = 0; i < 6; i++) sum = sum * 3 + ExchangeAdd(ref value, i + 1);
            return sum * 100 + value;
        }

        public static long WideLocalExchanged()
        {
            long value = 0x123456789AL;
            long old = CompareExchange64(ref value, -77, 0x123456789AL);
            return old * 3 + value;
        }

        public static long WideLocalUnchanged()
        {
            long value = long.MinValue + 5;
            long old = CompareExchange64(ref value, 1, 2);
            return old ^ (value >> 1);
        }

        public static long WideArrayElement()
        {
            long[] values = { 10, 20, 0x7000000000000000L, 40 };
            long old = CompareExchange64(ref values[2], 99, 0x7000000000000000L);
            long hash = old;
            for (int i = 0; i < values.Length; i++) hash = unchecked(hash * 1000003 + values[i]);
            return hash;
        }

        public static long WideClassField()
        {
            var holder = new Holder();
            long old = CompareExchange64(ref holder.Wide, 1L << 40, -5);
            return old * 7 + holder.Wide + holder.Value;
        }

        public static int NativeLocal()
        {
            nint value = 123;
            nint old = Exchange(ref value, 456);
            return (int)old * 1000 + (int)value;
        }

        public static int NativeClassField()
        {
            var holder = new Holder();
            nint old = Exchange(ref holder.Handle, -9);
            return (int)old * 10000 + (int)holder.Handle * 100 + holder.Value;
        }

        // Four out longs of the current process (pseudo handle -1). The values are the machine's;
        // the relations prove each one was written back to its own variable.
        public static int SeveralWideOuts()
        {
            bool ok = GetProcessTimes(-1, out long creation, out long exit, out long kernel, out long user);
            return (ok ? 1 : 0) + (creation > 0 ? 10 : 0) + (exit == 0 ? 100 : 0) + (kernel >= 0 ? 1000 : 0) +
                (user >= 0 ? 10000 : 0) + (creation != user ? 100000 : 0);
        }

        // Two out nints into a class's fields and a local.
        public static int SeveralNativeOuts()
        {
            var holder = new Holder();
            bool ok = GetProcessWorkingSetSize(-1, out holder.Handle, out nint maximum);
            return (ok ? 1 : 0) + (holder.Handle > 0 ? 10 : 0) + (maximum > holder.Handle ? 100 : 0) + holder.Value * 1000;
        }

        // The pinned parameter's pointer escapes to a static: still a located diagnostic.
        private static unsafe void Escape(ref int value)
        {
            fixed (int* target = &value)
            {
                escaped = target;
            }
        }

        public static int RejectEscapingPointer()
        {
            int value = 1;
            Escape(ref value);
            return value;
        }
    }
}
