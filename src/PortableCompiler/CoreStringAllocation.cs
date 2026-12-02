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
        internal static void Lower(byte[] image, int[] layout, int[] heaps, int[] records)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != Call || records[slot + 3] != 0) continue;
                int row = records[slot + 1];
                if (!CoreStringRange.IsMethod(image, layout, heaps, counts, first, row,
                        "System", "String", "FastAllocateString", new byte[] { 0, 1, 0x0e, 0x18 }, true) &&
                    !CoreStringRange.IsMethod(image, layout, heaps, counts, first, row,
                        "System", "String", "FastAllocateString", new byte[] { 0, 1, 0x0e, 8 }, true)) continue;
                records[slot] = AllocateString;
                records[slot + 1] = 0;
            }
        }
    }
}
