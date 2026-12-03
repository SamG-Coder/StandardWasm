using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // #273: CoreLib's String.FastAllocateString(nint), and Mono's (int), allocate a string of the
    // given length whose characters are all zero. CoreCLR's managed wrapper obtains the string
    // MethodTable through TypeHandle.TypeHandleOf<string>(), which has no Wasm GC representation,
    // so every remaining call becomes the AllocateString record: array.new_default of that many
    // UTF-16 units, wrapped as a String. That is the same zero-filled object.
    //
    // This runs after the passes that recognize the call (decision 0111's fresh pins,
    // FreshStringMoves, CoreStringConcat and CoreStringCreation). Writes into the fresh string still
    // need one of those exact lowerings; anything else on it keeps its own diagnostic. A negative
    // length, which no CoreLib caller passes, traps in array.new_default instead of raising the CLR's
    // exception.
    internal static class CoreStringAllocation
    {
        // CoreLibCallLowering rule: the match and rewrite at one slot.
        // CoreLibCallLowering precondition: only CoreLib's own bodies, with readable tables.
        internal static bool Prepare(CoreLibCallScan scan)
        {
            int[] counts = scan.Counts();
            return counts != null && PlatformAssemblyIdentity.IsCoreLibDefinition(scan.Image, scan.Heaps, scan.Layout, counts);
        }

        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, records = scan.Records, counts = scan.Counts();
            int first = scan.First;
            if (records[slot] != Call || records[slot + 3] != 0) return;
            int row = records[slot + 1];
            if (!CoreStringRange.IsMethod(image, layout, heaps, counts, first, row,
                    "System", "String", "FastAllocateString", new byte[] { 0, 1, 0x0e, 0x18 }, true) &&
                !CoreStringRange.IsMethod(image, layout, heaps, counts, first, row,
                    "System", "String", "FastAllocateString", new byte[] { 0, 1, 0x0e, 8 }, true)) return;
            records[slot] = AllocateString;
            records[slot + 1] = 0;
        }
    }
}
