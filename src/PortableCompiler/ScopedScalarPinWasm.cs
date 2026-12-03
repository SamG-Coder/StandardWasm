using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0186: lends a pinned Int32, Int64 or native int location to one P/Invoke thunk call.
    //
    // A scalar location is the pair (traced owner, element index). Its owner is either the
    // location's own vector (an array element, or the one-element frame cell of an address-taken
    // local) or, for a field, a projection that ValueFieldProjectionWasm reads and writes. Wasm GC
    // storage has no linear address, so the native callee receives a shadow-stack copy (decision
    // 0065) that is published back before any managed IL resumes:
    //   - a vector owner lends the suffix [index, Length), an exact superset of what the callee may
    //     reach from the element's address on the CLR, where the array does not move while pinned;
    //   - a projected field lends exactly that field's value;
    //   - a null location passes the null address, as the CLR pins a null byref to a null pointer.
    // Untouched elements are copied back unchanged. A suffix larger than the shadow stack traps,
    // the decision 0065 stack-overflow trap.
    internal static class ScopedScalarPinWasm
    {
        // Code bytes for one lend; a call with several pinned arguments emits one per argument.
        internal const int Capacity = StackAllocationWasm.Capacity + 640;

        internal static int CallCapacity(int mask)
        {
            int count = 0;
            for (; mask != 0; mask &= mask - 1) count++;
            return Capacity * (count == 0 ? 1 : count);
        }

        // The scoped-pin scratch block holds one lend (start, count, address, saved) plus shared
        // index, size and scratch locals. Each further pinned argument of one call adds its own four.
        internal const int ExtraLocalsPerPin = 4;

        internal static int MaxPins(int[] records)
        {
            int most = 0;
            for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
            {
                if (records[slot] != BranchIl.CallPinnedScalarNative) continue;
                int count = 0;
                for (int mask = records[slot + 3]; mask != 0; mask &= mask - 1) count++;
                if (count > most) most = count;
            }
            return most;
        }

        // [start, count, address, saved] of the pin-th lend; pin 0 uses the original block.
        internal static void PinLocals(int block, int pin, int[] locals)
        {
            if (pin == 0)
            {
                locals[0] = block + 1;
                locals[1] = block + 2;
                locals[2] = block + 3;
                locals[3] = block + 6;
                return;
            }
            int first = block + 8 + ExtraLocalsPerPin * (pin - 1);
            for (int i = 0; i < ExtraLocalsPerPin; i++) locals[i] = first + i;
        }

        internal static int Vector(int location) =>
            location == Int64Location ? Longs : location == NativeIntLocation ? NativeVector : Ints;

        private static int Width(int vector) => vector == Longs ? 8 : 4;

        // Leaves in `address` the linear address the callee receives. `count` is -1 when nothing
        // was lent (null location), 0 for one projected field, else the lent suffix length.
        internal static int Prepare(byte[] code, int used, int location, int cell, int value, int start, int count,
            int address, int index, int size, int saved, int scratch, int sp, int stackBase, int limit,
            int projectionStart, ValueFieldProjections projections)
        {
            int vector = Vector(cell), width = Width(vector);
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, address);
            used = Const(code, used, -1);
            used = Local(code, used, 0x21, count);
            used = Local(code, used, 0x20, location);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x45; // non-null
            code[used++] = 0x04; code[used++] = 0x40;

            bool projected = projections.Uses(cell);
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, count);
            if (projected)
            {
                // Only a vector owner has neighbouring elements to lend.
                used = ManagedLocationWasm.LoadField(code, used, location, 0);
                code[used++] = 0xfb; code[used++] = 0x14; // ref.test
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(vector));
                code[used++] = 0x04; code[used++] = 0x40;
            }
            used = ManagedLocationWasm.LoadField(code, used, location, 1);
            used = Local(code, used, 0x21, start);
            used = Owner(code, used, location, vector);
            code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            used = Local(code, used, 0x20, start);
            code[used++] = 0x6b; // length - index, at least 1: ldelema checked the index
            used = Local(code, used, 0x22, count);
            used = Const(code, used, (StackAllocationWasm.Pages << 16) / width);
            code[used++] = 0x4b; // i32.gt_u
            code[used++] = 0x04; code[used++] = 0x40; code[used++] = 0x00; code[used++] = 0x0b; // unreachable
            if (projected) code[used++] = 0x0b;

            used = StackAllocationWasm.Begin(code, used, sp, saved);
            // One element for a projected field (count 0), else the suffix.
            used = Local(code, used, 0x20, count);
            used = Const(code, used, 1);
            used = Local(code, used, 0x20, count);
            code[used++] = 0x1b; // select
            used = Const(code, used, width);
            code[used++] = 0x6c; // i32.mul
            used = Local(code, used, 0x21, size);
            used = StackAllocationWasm.Allocate(code, used, sp, stackBase, limit, size, address, scratch);

            used = Local(code, used, 0x20, count);
            code[used++] = 0x04; code[used++] = 0x40;
            used = Copy(code, used, location, vector, start, count, address, index, false);
            code[used++] = 0x05; // else: the projected field
            used = Local(code, used, 0x20, address);
            used = ValueFieldProjectionWasm.Read(code, used, projectionStart, location, vector, cell, projections);
            used = Memory(code, used, vector, true);
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            return used;
        }

        // Publishes the callee's writes and releases the copy. A thunk result may stay on the
        // operand stack below this code; every block here is balanced.
        internal static int Finish(byte[] code, int used, int location, int cell, int value, int start, int count,
            int address, int index, int saved, int sp, int limit, int projectionStart, ValueFieldProjections projections)
        {
            int vector = Vector(cell);
            used = Local(code, used, 0x20, count);
            used = Const(code, used, -1);
            code[used++] = 0x47; // i32.ne
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, used, 0x20, count);
            code[used++] = 0x04; code[used++] = 0x40;
            used = Copy(code, used, location, vector, start, count, address, index, true);
            code[used++] = 0x05;
            used = Local(code, used, 0x20, address);
            used = Memory(code, used, vector, false);
            used = Local(code, used, 0x21, value);
            used = ValueFieldProjectionWasm.Write(code, used, projectionStart, location, value, vector, cell, projections);
            code[used++] = 0x0b;
            used = StackAllocationWasm.Release(code, used, sp, limit, saved);
            code[used++] = 0x0b;
            return used;
        }

        private static int Owner(byte[] code, int used, int location, int vector)
        {
            used = ManagedLocationWasm.LoadField(code, used, location, 0);
            code[used++] = 0xfb; code[used++] = 0x16; // ref.cast, nonnull
            return WasmBinary.Signed(code, used, WasmBinary.HeapType(vector));
        }

        // i32/i64 load or store at the address on the stack, natural alignment, offset 0.
        private static int Memory(byte[] code, int used, int vector, bool store)
        {
            bool wide = vector == Longs;
            code[used++] = store ? (wide ? (byte)0x37 : (byte)0x36) : (wide ? (byte)0x29 : (byte)0x28);
            code[used++] = wide ? (byte)3 : (byte)2;
            code[used++] = 0;
            return used;
        }

        private static int Copy(byte[] code, int used, int location, int vector, int start, int count, int address,
            int index, bool writeBack)
        {
            int width = Width(vector);
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40;
            code[used++] = 0x03; code[used++] = 0x40;
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, count);
            code[used++] = 0x46; // i32.eq
            code[used++] = 0x0d; code[used++] = 1;
            if (writeBack)
            {
                used = Element(code, used, location, vector, start, index);
                used = ByteAddress(code, used, address, index, width);
                used = Memory(code, used, vector, false);
                used = Gc(code, used, 0x0e, vector); // array.set
            }
            else
            {
                used = ByteAddress(code, used, address, index, width);
                used = Element(code, used, location, vector, start, index);
                used = Gc(code, used, 0x0b, vector); // array.get
                used = Memory(code, used, vector, true);
            }
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; code[used++] = 0x0b;
            return used;
        }

        private static int Element(byte[] code, int used, int location, int vector, int start, int index)
        {
            used = Owner(code, used, location, vector);
            used = Local(code, used, 0x20, start);
            used = Local(code, used, 0x20, index);
            code[used++] = 0x6a;
            return used;
        }

        private static int ByteAddress(byte[] code, int used, int address, int index, int width)
        {
            used = Local(code, used, 0x20, address);
            used = Local(code, used, 0x20, index);
            used = Const(code, used, width);
            code[used++] = 0x6c; code[used++] = 0x6a;
            return used;
        }
    }
}
