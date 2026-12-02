using System.Threading;

namespace StaticInt64Cells
{
    // The shape of System.Threading.Lock's contention counter.
    public sealed class Gate
    {
        private static long s_contentionCount;
        private static long s_total = 40;

        public static long Contended()
        {
            Interlocked.Increment(ref s_contentionCount);
            return Interlocked.Increment(ref s_contentionCount);
        }

        // Ordinary reads and writes of a field that another method addresses use the same cell.
        public static long Reset(long value)
        {
            long previous = s_contentionCount;
            s_contentionCount = value;
            return previous;
        }

        public static long Count => Interlocked.Read(ref s_contentionCount);

        public static long AddTotal(long amount) => Interlocked.Add(ref s_total, amount);

        public static long Total => s_total;
    }

    public static class Counter<T>
    {
        private static long s_count;

        public static long Next() => Interlocked.Increment(ref s_count);
    }

    public sealed class Holder
    {
        public long Value;
    }

    // The shape of System.Threading.Lock's _state word.
    public sealed class LockState
    {
        public uint State = 5;
        public int Count = 5;
    }

    public static class Kernels
    {
        public static long IncrementTwice()
        {
            Gate.Reset(0);
            return Gate.Contended() * 10 + Gate.Count;
        }

        public static long ResetSeesIncrements()
        {
            Gate.Reset(5);
            Gate.Contended();
            return Gate.Reset(-1) * 100 + Gate.Count;
        }

        public static long AddWraps()
        {
            long first = Gate.AddTotal(2);
            long second = Gate.AddTotal(long.MaxValue);
            return first + (second == long.MinValue + 43 ? 1000 : 0) + (Gate.Total < 0 ? 7 : 0);
        }

        private static long s_slot = 11;

        public static long ExchangeAndCompare()
        {
            long old = Interlocked.Exchange(ref s_slot, 20);
            long missed = Interlocked.CompareExchange(ref s_slot, 30, 19);
            long hit = Interlocked.CompareExchange(ref s_slot, 40, 20);
            return old * 1000000 + missed * 10000 + hit * 100 + s_slot;
        }

        private static long s_wide;

        public static long DecrementHighBits()
        {
            s_wide = 0x100000000L;
            Interlocked.Decrement(ref s_wide);
            return s_wide;
        }

        public static long ArrayElement()
        {
            var values = new long[] { 3, 4 };
            Interlocked.Increment(ref values[1]);
            Interlocked.Exchange(ref values[0], -9);
            return values[0] * 10 + values[1];
        }

        public static long ReadLocal()
        {
            // Interlocked.Read reaches CoreLib's Unsafe.AsRef<long>(ref readonly long).
            long value = 0x123456789L;
            var values = new long[] { -5 };
            return Interlocked.Read(ref value) + Interlocked.Read(ref values[0]);
        }

        // Interlocked.Decrement(ref uint) reaches Unsafe.As<uint, int>(ref uint) and ExchangeAdd(ref int, int).
        public static long UnsignedField()
        {
            var state = new LockState();
            long decremented = Interlocked.Decrement(ref state.State);
            long swapped = Interlocked.CompareExchange(ref state.State, 9, 4);
            return decremented * 100 + swapped * 10 + Interlocked.Increment(ref state.State);
        }

        public static long UnsignedWraps()
        {
            uint value = 0;
            return Interlocked.Decrement(ref value);
        }

        // CoreCLR's ExchangeAdd(ref int, int) IL calls itself; it used to compile to an endless loop.
        public static long Int32FieldAdd()
        {
            var state = new LockState();
            return Interlocked.Decrement(ref state.Count) * 100L + Interlocked.Add(ref state.Count, 7);
        }

        // A static field of a generic class keeps its existing boundary: no addressable cell.
        public static long RejectGenericStaticCell() => Counter<string>.Next();

        public static long InstanceField()
        {
            var holder = new Holder { Value = 6 };
            Interlocked.Add(ref holder.Value, 0x200000000L);
            return holder.Value;
        }
    }
}
