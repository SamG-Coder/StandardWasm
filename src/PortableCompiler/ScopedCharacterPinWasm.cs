using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class ScopedCharacterPinWasm
    {
        internal const int Capacity = StackAllocationWasm.Capacity + 480;

        internal static int Call(byte[] code, int used, int location, int token, int input, int result, int import,
            int chars, int start, int count, int address, int index, int size, int saved, int scratch,
            int sp, int stackBase, int limit)
        {
            used = Prepare(code, used, location, chars, start, count, address, size, saved, scratch, sp, stackBase, limit, index);
            used = Local(code, used, 0x20, token);
            used = Local(code, used, 0x20, input);
            used = Local(code, used, 0x20, address);
            used = Local(code, used, 0x20, count);
            code[used++] = 0x10;
            used = WasmBinary.Unsigned(code, used, import);
            used = Local(code, used, 0x21, result);
            return Finish(code, used, chars, start, count, address, index, saved, sp, limit);
        }

        // Leaves in `address` the linear address the native callee receives: the location's own
        // address when it is native-backed (or null), otherwise a shadow-stack copy of the owner
        // array's suffix from the location's index. `chars` is non-null exactly in the copy case.
        internal static int Prepare(byte[] code, int used, int location, int chars, int start, int count,
            int address, int size, int saved, int scratch, int sp, int stackBase, int limit, int index)
        {
            // A native-backed location already names linear memory. When the
            // location has a traced owner, lend the callback a copy of the
            // suffix and publish its writes before any managed IL resumes.
            used = RefNullChars(code, used);
            used = Local(code, used, 0x21, chars);
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, address);
            used = Const(code, used, -1); // Native-backed or null: no traced extent.
            used = Local(code, used, 0x21, count);
            used = Local(code, used, 0x20, location);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x45; // non-null
            code[used++] = 0x04; code[used++] = 0x40;
            used = ManagedLocationWasm.LoadField(code, used, location, 0);
            code[used++] = 0xfb; code[used++] = 0x17;
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(Chars));
            used = Local(code, used, 0x21, chars);
            used = ManagedLocationWasm.LoadField(code, used, location, 1);
            used = Local(code, used, 0x21, address);
            code[used++] = 0x0b;

            used = IfHasChars(code, used, chars);
            used = Local(code, used, 0x20, address);
            used = Local(code, used, 0x21, start);
            used = Local(code, used, 0x20, chars);
            code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            used = Local(code, used, 0x20, start);
            code[used++] = 0x6b; // length - index, negative suffix fails the unsigned check
            used = Local(code, used, 0x20, start);
            used = Const(code, used, 0);
            code[used++] = 0x48; // i32.lt_s
            code[used++] = 0x04; code[used++] = 0x40; code[used++] = 0x00; code[used++] = 0x0b;
            used = Local(code, used, 0x22, count);
            used = Const(code, used, StackAllocationWasm.Pages << 15);
            code[used++] = 0x4b; // i32.gt_u
            code[used++] = 0x04; code[used++] = 0x40; code[used++] = 0x00; code[used++] = 0x0b;
            used = StackAllocationWasm.Begin(code, used, sp, saved);
            // An empty but non-null location still has a nonzero address.
            used = Local(code, used, 0x20, count);
            used = Const(code, used, 1);
            used = Local(code, used, 0x20, count);
            code[used++] = 0x1b; // select
            used = Const(code, used, 1);
            code[used++] = 0x74; // byte size
            used = Local(code, used, 0x21, size);
            used = StackAllocationWasm.Allocate(code, used, sp, stackBase, limit, size, address, scratch);
            used = Copy(code, used, chars, start, count, address, index, writeBack: false);
            code[used++] = 0x0b;
            return used;
        }

        // Publishes the callee's writes to the owner array and releases the copy, before any
        // managed IL resumes. A native-backed location was written in place.
        internal static int Finish(byte[] code, int used, int chars, int start, int count, int address, int index,
            int saved, int sp, int limit)
        {
            used = IfHasChars(code, used, chars);
            used = Copy(code, used, chars, start, count, address, index, writeBack: true);
            used = StackAllocationWasm.Release(code, used, sp, limit, saved);
            code[used++] = 0x0b;
            return used;
        }

        private static int RefNullChars(byte[] code, int used)
        {
            code[used++] = 0xd0;
            return WasmBinary.Signed(code, used, WasmBinary.HeapType(Chars));
        }

        private static int IfHasChars(byte[] code, int used, int chars)
        {
            used = Local(code, used, 0x20, chars);
            code[used++] = 0xd1; code[used++] = 0x45;
            code[used++] = 0x04; code[used++] = 0x40;
            return used;
        }

        internal static int Copy(byte[] code, int used, int chars, int start, int count, int address, int index, bool writeBack)
        {
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40;
            code[used++] = 0x03; code[used++] = 0x40;
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, count);
            code[used++] = 0x46;
            code[used++] = 0x0d; code[used++] = 1;
            if (writeBack)
            {
                used = ArrayIndex(code, used, chars, start, index);
                used = ByteAddress(code, used, address, index);
                code[used++] = 0x2f; code[used++] = 1; code[used++] = 0; // i32.load16_u
                used = Gc(code, used, 0x0e, Chars); // array.set
            }
            else
            {
                used = ByteAddress(code, used, address, index);
                used = ArrayIndex(code, used, chars, start, index);
                used = Gc(code, used, 0x0d, Chars); // array.get_u
                code[used++] = 0x3b; code[used++] = 1; code[used++] = 0; // i32.store16
            }
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; code[used++] = 0x0b;
            return used;
        }

        private static int ArrayIndex(byte[] code, int used, int chars, int start, int index)
        {
            used = Local(code, used, 0x20, chars);
            used = Local(code, used, 0x20, start);
            used = Local(code, used, 0x20, index);
            code[used++] = 0x6a;
            return used;
        }

        private static int ByteAddress(byte[] code, int used, int address, int index)
        {
            used = Local(code, used, 0x20, address);
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x74; code[used++] = 0x6a;
            return used;
        }
    }
}
