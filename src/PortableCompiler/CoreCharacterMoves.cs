using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // #232: CoreLib's `call Buffer.Memmove<char>(ref char destination, ref char source, nuint count)` that
    // FreshStringMoves left (a destination other than a string this method allocated) becomes CharacterMove.
    // Unlowered, it reaches SpanHelpers.Memmove(ref byte, ref byte, nuint), whose Block64 copies have no
    // representation here: the first startup trap on G4's list (CoreLib 7869, first JIT 55). CharacterMoveWasm copies
    // unit by unit through the native-or-managed character location read and write, backward when the destination
    // lies after the source in the same storage, so overlapping ranges move exactly as memmove does.
    internal static class CoreCharacterMoves
    {
        // CoreLibCallLowering precondition: only CoreLib's own bodies, with readable tables.
        internal static bool Prepare(CoreLibCallScan scan)
        {
            int[] counts = scan.Counts();
            return counts != null && PlatformAssemblyIdentity.IsCoreLibDefinition(scan.Image, scan.Heaps, scan.Layout, counts);
        }

        // CoreLibCallLowering rule: the match and rewrite at one slot.
        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            int[] records = scan.Records;
            if (records[slot] != MethodSpecCall || records[slot + 3] != 0) return;
            if (!CoreStringRange.IsCharacterMemmove(scan.Image, scan.Layout, scan.Heaps, scan.Counts(), scan.First,
                0x2b000000u | (uint)records[slot + 1])) return;
            records[slot] = CharacterMove;
            records[slot + 1] = 0;
        }
    }

    internal static class CharacterMoveWasm
    {
        // [destination, source, count] -> []. `element` is a free CharacterLocation local, `index` and `value` i32 scratch.
        internal static int Emit(byte[] code, int used, int destination, int source, int count, int element, int index, int value)
        {
            // Backward when both share an owner (both null for native memory) and the destination starts later.
            used = ManagedLocationWasm.LoadField(code, used, destination, 0);
            used = ManagedLocationWasm.LoadField(code, used, source, 0);
            code[used++] = 0xd3; // ref.eq
            used = ManagedLocationWasm.LoadField(code, used, destination, 1);
            used = ManagedLocationWasm.LoadField(code, used, source, 1);
            code[used++] = 0x4b; // i32.gt_u
            code[used++] = 0x71; // i32.and
            code[used++] = 0x04; code[used++] = 0x40; // if backward
            used = Loop(code, used, destination, source, count, element, index, value, true);
            code[used++] = 0x05;
            used = Loop(code, used, destination, source, count, element, index, value, false);
            code[used++] = 0x0b;
            return used;
        }

        private static int Loop(byte[] code, int used, int destination, int source, int count, int element, int index,
            int value, bool backward)
        {
            // index = backward ? count : 0; the backward loop pre-decrements.
            used = backward ? BranchWasm.Local(code, used, 0x20, count) : BranchWasm.Const(code, used, 0);
            used = BranchWasm.Local(code, used, 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40; // block
            code[used++] = 0x03; code[used++] = 0x40; // loop
            if (backward)
            {
                used = BranchWasm.Local(code, used, 0x20, index);
                code[used++] = 0x45; // i32.eqz
                code[used++] = 0x0d; code[used++] = 1;
                used = BranchWasm.Const(code, BranchWasm.Local(code, used, 0x20, index), 1);
                code[used++] = 0x6b; // i32.sub
                used = BranchWasm.Local(code, used, 0x21, index);
            }
            else
            {
                used = BranchWasm.Local(code, used, 0x20, index);
                used = BranchWasm.Local(code, used, 0x20, count);
                code[used++] = 0x4f; // i32.ge_u
                code[used++] = 0x0d; code[used++] = 1;
            }
            used = ElementAt(code, used, source, index, element);
            used = NativeCharacterViewWasm.ReadLocation(code, used, element);
            used = BranchWasm.Local(code, used, 0x21, value);
            used = ElementAt(code, used, destination, index, element);
            used = NativeCharacterViewWasm.WriteLocation(code, used, element, value);
            if (!backward)
            {
                used = BranchWasm.Const(code, BranchWasm.Local(code, used, 0x20, index), 1);
                code[used++] = 0x6a;
                used = BranchWasm.Local(code, used, 0x21, index);
            }
            code[used++] = 0x0c; code[used++] = 0; // continue
            code[used++] = 0x0b; // loop
            code[used++] = 0x0b; // block
            return used;
        }

        // element = the location `index` units after `location`: (owner, index + i), or (null, address + 2i) natively.
        private static int ElementAt(byte[] code, int used, int location, int index, int element)
        {
            used = ManagedLocationWasm.LoadField(code, used, location, 0);
            used = ManagedLocationWasm.LoadField(code, used, location, 1);
            used = ManagedLocationWasm.LoadField(code, used, location, 0);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; code[used++] = 0x7f;
            used = BranchWasm.Const(code, BranchWasm.Local(code, used, 0x20, index), 1);
            code[used++] = 0x74; // i32.shl
            code[used++] = 0x05;
            used = BranchWasm.Local(code, used, 0x20, index);
            code[used++] = 0x0b;
            code[used++] = 0x6a; // i32.add
            used = BranchWasm.Gc(code, used, 0, SignatureTypes.CharacterLocation); // struct.new
            return BranchWasm.Local(code, used, 0x21, element);
        }
    }
}
