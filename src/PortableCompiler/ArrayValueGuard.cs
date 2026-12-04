using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0218 (amended, Stage 792). Decision 0105 stores a rank-2 int/uint array in the Ints vector and a
    // long/ulong one in Longs, behind a two-element header, so an Array-typed value of exactly that vector may be a
    // rank-2 array that would read as a longer vector. Only those vectors are ambiguous, and only in a module that
    // builds rank-2 arrays of them (BundleImages.MarkRankTwo); every other vector is a CLI vector. Array.Length,
    // Array.Rank and Array.Copy into an Array-typed destination test their value against the ambiguous vectors and
    // trap (`unreachable`) on a match, never guessing a length or rank. Before this amendment the whole module was a
    // located -2 at its first such operation, which made every List<T>.ICollection.CopyTo in WinForms a trap.
    internal static class ArrayValueGuard
    {
        // The module's one helper, (Object value) -> (): traps when the value is an ambiguous vector.
        internal static int WriteBody(byte[] code, int used, BundleImages bundle)
        {
            if (code.Length - used < 32) return -3;
            code[used++] = 0; // no locals
            used = WriteTests(code, used, bundle, 0);
            code[used++] = 0x0b;
            return used;
        }

        // `if (value is an ambiguous vector) unreachable` for the eqref in `local`. Writes nothing when the module
        // builds no rank-2 array.
        internal static int WriteTests(byte[] code, int used, BundleImages bundle, int local)
        {
            if (bundle.RankTwoInts) used = TrapIf(code, used, local, Ints);
            if (bundle.RankTwoLongs) used = TrapIf(code, used, local, Longs);
            return used;
        }

        internal const int TestCapacity = 24;

        private static int TrapIf(byte[] code, int used, int local, int vector)
        {
            used = Local(code, used, 0x20, local);
            code[used++] = 0xfb; code[used++] = 20; // ref.test (ref V)
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(vector));
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x00; // unreachable: possibly a rank-2 array
            code[used++] = 0x0b;
            return used;
        }
    }
}
