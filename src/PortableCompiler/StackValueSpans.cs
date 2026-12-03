using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Decision 0211: `Span<T> s = stackalloc T[n]` for a value type T compiles (after sizeof is linked to
    // its constant) to
    //
    //     Constant n; ConvertInteger conv.u; Constant size; CheckedInteger mul.ovf.un; LocalAllocate;
    //     Constant n; newobj Span<T>(void*, int)
    //
    // When exactly that straight-line sequence feeds the constructor, with the same non-negative
    // constant count in both places, no other code can see the pointer: the constructor consumes it.
    // The span then gets a fresh vector of n default cells instead of shadow-stack memory. The CLR
    // zeroes the block when localsinit is set; otherwise its contents are unspecified and zero is a
    // valid refinement (decision 0051). Any other shape keeps the constructor a located -2.
    internal static class StackValueSpans
    {
        // The largest count accepted: a stackalloc this size is already near the CLR's stack limits for
        // 8-byte elements, and a constant beyond it is not a pattern CoreLib or the C# compiler emits.
        private const int MaxCount = 1 << 16;

        // Proves the sequence before the constructor at `constructor` and leaves only the second
        // `Constant n` as the record's [I32 n] input. Returns false, changing nothing, otherwise.
        internal static bool Prove(int[] records, int[] clauses, int constructor)
        {
            int count = RecordWalk.OnlyFallthroughPredecessor(records, clauses, constructor);
            int allocate = Before(records, clauses, count);
            int multiply = Before(records, clauses, allocate);
            int size = Before(records, clauses, multiply);
            int convert = Before(records, clauses, size);
            int first = Before(records, clauses, convert);
            if (first < 0 || !RecordWalk.At(records, count, Constant, -1) || !RecordWalk.At(records, allocate, LocalAllocate, -1) ||
                !RecordWalk.At(records, multiply, CheckedInteger, 0xd9) || !RecordWalk.At(records, size, Constant, -1) ||
                !RecordWalk.At(records, convert, ConvertInteger, 0xe0) || !RecordWalk.At(records, first, Constant, -1))
                return false;
            int elements = records[count + 1];
            if (records[first + 1] != elements || elements < 0 || elements > MaxCount || records[size + 1] <= 0) return false;
            Clear(records, first);
            Clear(records, convert);
            Clear(records, size);
            Clear(records, multiply);
            Clear(records, allocate);
            return true;
        }

        private static void Clear(int[] records, int slot)
        {
            records[slot] = Nop;
            records[slot + 1] = 0;
            records[slot + 3] = 0;
        }

        private static int Before(int[] records, int[] clauses, int slot) =>
            slot < 0 ? -1 : RecordWalk.OnlyFallthroughPredecessor(records, clauses, slot);
    }
}
