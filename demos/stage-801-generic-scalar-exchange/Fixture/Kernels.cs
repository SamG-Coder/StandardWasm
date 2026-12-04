using System.Threading;

namespace GenericScalarExchange
{
    public sealed class Pool { public bool Created; }

    // Interlocked.Exchange(ref bool, bool) and CompareExchange(ref bool, bool, bool) bind to the generic Exchange<T> and
    // CompareExchange<T> (#232: SharedArrayPool<T>.InitializeTlsBucketsAndTrimming's `Exchange(ref _trimCallbackCreated, true)`).
    public static class Kernels
    {
        public static int InstanceField()
        {
            var pool = new Pool();
            bool before = Interlocked.Exchange(ref pool.Created, true);
            bool back = Interlocked.Exchange(ref pool.Created, false);
            return (before ? 100 : 0) + (back ? 10 : 0) + (pool.Created ? 1 : 0);
        }

        public static int CompareExchangeBool()
        {
            bool value = false;
            bool missed = Interlocked.CompareExchange(ref value, true, true);   // comparand true: no store
            int afterMiss = value ? 1 : 0;
            bool hit = Interlocked.CompareExchange(ref value, true, false);     // comparand false: stores true
            return (missed ? 1000 : 0) + afterMiss * 100 + (hit ? 10 : 0) + (value ? 1 : 0);
        }
    }
}
