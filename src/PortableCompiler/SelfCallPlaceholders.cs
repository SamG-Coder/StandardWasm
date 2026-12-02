using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // JIT intrinsics often carry a placeholder IL body that calls the method itself with the same
    // arguments (`ldarg 0..n-1; call <self>; ret`): the JIT replaces the call, so the body never
    // runs on the CLR. Compiled as written it recurses forever, a silent hang. After every
    // lowering pass, a body still of exactly that shape is either
    //   - a memory barrier or GC poll, which is an exact no-op in this single-threaded module
    //     (no other thread can observe ordering, and the collector never needs a safe point), or
    //   - a located -2 at the self call, so the caller sees an explicit diagnostic.
    // Queries that fold to constants (IsSupported, IsHardwareAccelerated) no longer call
    // themselves by this point and are unaffected. Only CoreLib definitions are checked.
    internal static class SelfCallPlaceholders
    {
        internal const int Unchanged = 0, NoOperation = 1;

        // Returns Unchanged, NoOperation (records rewritten to a bare ret), or -2 with
        // location[2] set to the self call's record.
        internal static int Check(byte[] image, int[] layout, int[] heaps, int source, int parameters,
            int[] records, int[] location)
        {
            int call = SelfCall(image, layout, heaps, source, parameters, records);
            if (call < 0) return Unchanged;
            // Only CoreLib's intrinsic placeholders: a user method that calls itself unconditionally
            // is a real infinite recursion (a stack overflow on the CLR too) and stays as written.
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return Unchanged;
            if (parameters == 0 && IsBarrierOrPoll(image, layout, heaps, source))
            {
                for (int slot = 0; slot < records.Length; slot += Width)
                    if (records[slot] != 0 && records[slot] != Return) records[slot] = Nop;
                return NoOperation;
            }
            if (location.Length != 0) location[2] = call / Width;
            return -2;
        }

        // The record of the self call when the live records are exactly ldarg 0..n-1, a call of
        // this method (directly or through a MethodSpec of it), and ret; otherwise -1.
        private static int SelfCall(byte[] image, int[] layout, int[] heaps, int source, int parameters, int[] records)
        {
            int slot = 0, argument = 0, call = -1;
            int steps = 0, count = records.Length / Width;
            while (slot >= 0 && slot < records.Length && steps++ <= count)
            {
                int kind = records[slot];
                if (kind == Nop) { slot = records[slot + 2] * Width; continue; }
                if (call < 0)
                {
                    if (kind == Load && records[slot + 1] == argument && argument < parameters) argument++;
                    else if (argument == parameters && (kind == Call || kind == MethodSpecCall) &&
                        Target(image, layout, heaps, kind, records[slot + 1]) == source) call = slot;
                    else return -1;
                }
                else return kind == Return ? call : -1;
                slot = records[slot + 2] * Width;
            }
            return -1;
        }

        // The MethodDef row a direct call names, or 0.
        private static int Target(byte[] image, int[] layout, int[] heaps, int kind, int operand)
        {
            if (kind == Call) return operand;
            var counts = new int[45];
            var spec = new int[MethodSpecifications.Width];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                MethodSpecifications.Read(image, heaps, layout, counts, operand, spec) < 0) return 0;
            int target = spec[MethodSpecifications.Target];
            return (target & 1) == 0 ? target >> 1 : 0;
        }

        // Interlocked.MemoryBarrier, Volatile.ReadBarrier/WriteBarrier and Thread.FastPollGC in
        // CoreLib: static, no parameters, void.
        private static bool IsBarrierOrPoll(byte[] image, int[] layout, int[] heaps, int row)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            int at = heaps[0] + blob;
            if (blob <= 0 || blob + 3 >= heaps[1] || image[at] != 3 || image[at + 1] != 0 || image[at + 2] != 0 ||
                image[at + 3] != 1) return false; // static void ()
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (owner < 1) return false;
            if (ImageBytes.MatchesAscii(image, heaps, name, "MemoryBarrier"))
                return ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System.Threading", "Interlocked");
            if (ImageBytes.MatchesAscii(image, heaps, name, "ReadBarrier") || ImageBytes.MatchesAscii(image, heaps, name, "WriteBarrier"))
                return ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System.Threading", "Volatile");
            if (ImageBytes.MatchesAscii(image, heaps, name, "FastPollGC"))
                return ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System.Threading", "Thread");
            return false;
        }
    }
}
