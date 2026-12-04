using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Swarm G4 (#232, the Icon(Stream) path): CoreLib's `call SpanHelpers.Memmove(ref byte destination, ref byte source,
    // nuint length)` and `Buffer.Memmove<byte>` become ByteMove. Compiled as written, SpanHelpers.Memmove's Block64 copies
    // have no representation, so every body that calls it was a whole-method trap: UnmanagedMemoryStream.ReadCore (every
    // Stream.Read of a manifest resource stream) copies `ref *(_mem + position)` into the caller's span this way.
    // Either operand may be a byte location (a byte[] element, or a native view's address when its owner is null) or a
    // native address passed as `ref byte` (valid but unverifiable IL). ByteMoveWasm copies byte by byte, backward when the
    // destination lies after the source in the same storage, so overlapping ranges move exactly as memmove does.
    internal static class CoreByteMoves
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
            bool matched =
                records[slot] == Call && records[slot + 3] == 0 &&
                    CoreStringRange.IsMethod(scan.Image, scan.Layout, scan.Heaps, scan.Counts(), scan.First, records[slot + 1],
                        "System", "SpanHelpers", "Memmove", new byte[] { 0, 3, 1, 0x10, 5, 0x10, 5, 0x19 }, true) ||
                records[slot] == MethodSpecCall && records[slot + 3] == 0 &&
                    CoreStringRange.IsClosedMethod(scan.Image, scan.Layout, scan.Heaps, scan.Counts(), scan.First,
                        0x2b000000u | (uint)records[slot + 1], "System", "Buffer", "Memmove", new byte[] { 5 },
                        new byte[] { 0x10, 1, 3, 1, 0x10, 0x1e, 0, 0x10, 0x1e, 0, 0x19 });
            if (!matched) return;
            records[slot] = ByteMove;
            records[slot + 1] = 0;
        }
    }

    internal static class ByteMoveWasm
    {
        // [destination, source, length] -> []. Both operands are byte locations by now: a native address arrives as the
        // null-owner location NativeCharacterViewWasm.NativeByteLocation built (BranchWasm). `index` and `value` are i32
        // scratch.
        internal static int Emit(byte[] code, int used, int destination, int source, int length, int index, int value)
        {
            used = BranchWasm.GuardNull(code, used, destination);
            used = BranchWasm.GuardNull(code, used, source);
            // A nonzero length from or to a null address is the CLR's access violation (decision 0060).
            for (int side = 0; side < 2; side++)
            {
                int location = side == 0 ? destination : source;
                used = ManagedLocationWasm.LoadField(code, used, location, 0);
                code[used++] = 0xd1; // ref.is_null
                used = ManagedLocationWasm.LoadField(code, used, location, 1);
                code[used++] = 0x45; // i32.eqz
                code[used++] = 0x71; // i32.and
                used = BranchWasm.Local(code, used, 0x20, length);
                code[used++] = 0x45;
                code[used++] = 0x45; // length != 0
                code[used++] = 0x71;
                code[used++] = 0x04; code[used++] = 0x40; code[used++] = 0x00; code[used++] = 0x0b; // if: unreachable
            }
            // Backward when both share storage (both null for linear memory) and the destination starts later.
            used = ManagedLocationWasm.LoadField(code, used, destination, 0);
            used = ManagedLocationWasm.LoadField(code, used, source, 0);
            code[used++] = 0xd3; // ref.eq
            used = ManagedLocationWasm.LoadField(code, used, destination, 1);
            used = ManagedLocationWasm.LoadField(code, used, source, 1);
            code[used++] = 0x4b; // i32.gt_u
            code[used++] = 0x71; // i32.and
            code[used++] = 0x04; code[used++] = 0x40; // if backward
            used = Loop(code, used, destination, source, length, index, value, true);
            code[used++] = 0x05;
            used = Loop(code, used, destination, source, length, index, value, false);
            code[used++] = 0x0b;
            return used;
        }

        private static int Loop(byte[] code, int used, int destination, int source, int length, int index, int value, bool backward)
        {
            // index = backward ? length : 0; the backward loop pre-decrements.
            used = backward ? BranchWasm.Local(code, used, 0x20, length) : BranchWasm.Const(code, used, 0);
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
                used = BranchWasm.Local(code, used, 0x20, length);
                code[used++] = 0x4f; // i32.ge_u
                code[used++] = 0x0d; code[used++] = 1;
            }
            used = Read(code, used, source, index);
            used = BranchWasm.Local(code, used, 0x21, value);
            used = Write(code, used, destination, index, value);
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

        // The byte at index past the location: i32.load8_u from linear memory for a null owner, otherwise array.get_u of
        // the owner as a byte[] (any other owner fails the cast and traps, never a guessed byte).
        private static int Read(byte[] code, int used, int location, int index)
        {
            used = ManagedLocationWasm.LoadField(code, used, location, 0);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; code[used++] = 0x7f; // if (result i32)
            used = Address(code, used, location, index);
            code[used++] = 0x2d; code[used++] = 0; code[used++] = 0; // i32.load8_u
            code[used++] = 0x05;
            used = Element(code, used, location, index);
            used = BranchWasm.Gc(code, used, 13, SignatureTypes.Bytes); // array.get_u
            code[used++] = 0x0b;
            return used;
        }

        private static int Write(byte[] code, int used, int location, int index, int value)
        {
            used = ManagedLocationWasm.LoadField(code, used, location, 0);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; code[used++] = 0x40; // if
            used = Address(code, used, location, index);
            used = BranchWasm.Local(code, used, 0x20, value);
            code[used++] = 0x3a; code[used++] = 0; code[used++] = 0; // i32.store8
            code[used++] = 0x05;
            used = Element(code, used, location, index);
            used = BranchWasm.Local(code, used, 0x20, value);
            used = BranchWasm.Gc(code, used, 14, SignatureTypes.Bytes); // array.set
            code[used++] = 0x0b;
            return used;
        }

        private static int Address(byte[] code, int used, int location, int index)
        {
            used = ManagedLocationWasm.LoadField(code, used, location, 1);
            used = BranchWasm.Local(code, used, 0x20, index);
            code[used++] = 0x6a; // i32.add
            return used;
        }

        private static int Element(byte[] code, int used, int location, int index)
        {
            used = ManagedLocationWasm.LoadField(code, used, location, 0);
            code[used++] = 0xfb; code[used++] = 0x16; // ref.cast (non-null)
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(SignatureTypes.Bytes));
            return Address(code, used, location, index);
        }
    }
}
