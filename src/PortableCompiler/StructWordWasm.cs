using static PortableCompiler.BranchWasm;

namespace PortableCompiler
{
    // #232 (G1b): the little-endian Int32 at `offset` of a struct value in `local`, from the integer fields that exactly cover
    // those bytes in its native plan (StructWordReads checks the cover): OR of (field & mask) << 8 * (field offset - offset).
    internal static class StructWordWasm
    {
        internal static int Read(byte[] code, int used, int[] objects, int[] plans, int plan, int offset, int local)
        {
            int type = plans[plan];
            bool first = true;
            for (int i = 0; i < plans[plan + 2]; i++)
            {
                int at = plan + 3 + i * 3, start = plans[at], size = StructWordReads.IntegerSize(plans[at + 1]);
                if (start < offset || start >= offset + 4) continue;
                int storage = NativeAggregates.StoredStorage(objects, type, i);
                used = Local(code, used, 0x20, local);
                used = Gc(code, used, FieldAccess.LoadInstruction(storage), type);
                used = WasmBinary.Unsigned(code, used, i);
                if (size < 4)
                {
                    used = Const(code, used, size == 1 ? 0xff : 0xffff);
                    code[used++] = 0x71; // i32.and
                }
                if (start != offset)
                {
                    used = Const(code, used, 8 * (start - offset));
                    code[used++] = 0x74; // i32.shl
                }
                if (!first) code[used++] = 0x72; // i32.or
                first = false;
            }
            return used;
        }
    }
}
