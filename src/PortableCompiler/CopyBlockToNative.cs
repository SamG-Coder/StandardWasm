using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #273: Unsafe.CopyBlockUnaligned(ref byte destination, ref byte source, uint count) into
    // linear memory, as CoreLib's Number.WriteTwoDigits<TChar> copies digit pairs from its static
    // TwoDigitsBytes data into the caller's native TChar* buffer.
    //
    // The call becomes the CopyBlockUnaligned record, whose stack rule admits two typings:
    //   [native, native, count]                -> memory.copy
    //   [native, StaticByteLocation, count]    -> a byte loop from the static data array
    // Static data and linear memory are disjoint, so the loop's order is unobservable. Any other
    // operand typing is a located -2. CopyBlockUnaligned does no bounds checks on the CLR; here an
    // out-of-range address or index traps in the engine instead of corrupting memory.
    internal static class CopyBlockToNative
    {
        private static readonly byte[] Signature = { 0, 3, 1, 0x10, 5, 0x10, 5, 9 };

        // CoreLibCallLowering rule: the match and rewrite at one slot.
        // CoreLibCallLowering precondition: readable metadata tables.
        internal static bool Prepare(CoreLibCallScan scan) => scan.Counts() != null;

        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, records = scan.Records, counts = scan.Counts();
            int first = scan.First;
            bool match = records[slot] == Call && records[slot + 3] == 0 &&
                CoreStringRange.IsMethod(image, layout, heaps, counts, first, records[slot + 1],
                    "System.Runtime.CompilerServices", "Unsafe", "CopyBlockUnaligned", Signature, true) ||
                records[slot] == MemberCall && records[slot + 3] == 0x28 &&
                    IsReference(image, layout, heaps, counts, records[slot + 1]);
            if (!match) return;
            records[slot] = BranchIl.CopyBlockUnaligned;
            records[slot + 1] = 0;
            records[slot + 3] = 0;
        }

        private static bool IsReference(byte[] image, int[] layout, int[] heaps, int[] counts, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference) < 0 ||
                !MatchesAscii(image, heaps, (uint)reference[4], "CopyBlockUnaligned") ||
                !SpanMetadata.MatchReference(image, layout, heaps, counts, reference, "System.Runtime.CompilerServices", "Unsafe"))
                return false;
            int blob = reference[5];
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            if (size != Signature.Length || size > end - next[0]) return false;
            for (int i = 0; i < size; i++)
                if (image[next[0] + i] != Signature[i]) return false;
            return true;
        }

        // [destination, source, count] spilled to locals; count is consumed as the loop index.
        internal static int Copy(byte[] code, int used, int destination, int source, bool staticSource, int count)
        {
            if (!staticSource)
            {
                used = Local(code, used, 0x20, destination);
                used = Local(code, used, 0x20, source);
                used = Local(code, used, 0x20, count);
                code[used++] = 0xfc; code[used++] = 0x0a; code[used++] = 0; code[used++] = 0; // memory.copy
                return used;
            }
            code[used++] = 0x02; code[used++] = 0x40; // block
            code[used++] = 0x03; code[used++] = 0x40; // loop
            used = Local(code, used, 0x20, count);
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x0d; code[used++] = 1; // done
            used = Local(code, used, 0x20, count);
            used = Const(code, used, 1);
            code[used++] = 0x6b;
            used = Local(code, used, 0x21, count); // count - 1 is now the byte index
            used = Local(code, used, 0x20, destination);
            used = Local(code, used, 0x20, count);
            code[used++] = 0x6a; // destination + index
            used = ManagedLocationWasm.AccessElement(code, used, source, Bytes);
            used = Local(code, used, 0x20, count);
            code[used++] = 0x6a; // location index + byte index
            used = Gc(code, used, 0x0d, Bytes); // array.get_u
            used = LinearMemoryWasm.Store(code, used, 0x52); // stind.i1
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; // loop
            code[used++] = 0x0b; // block
            return used;
        }
    }
}
