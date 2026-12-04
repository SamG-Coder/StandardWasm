using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0238 amendment (#232, swarm G1): the byte projection helpers' branch for a byte view of a value cell (ValueByteViews).
    // A view location's owner is the cell and its index ~(tag << 16 | byte offset); a field projection's selector is nonnegative,
    // so one sign test per access separates them. The byte is read from, or written into, the slot that holds it in the cell's
    // current snapshot (ValueByteViews.ByteLayout proved at most one integer slot holds each byte; padding traps). A write publishes a fresh
    // snapshot to the same cell, so every alias sees it and earlier copies keep their bytes, as for a member store.
    internal static class ValueByteViewsWasm
    {
        // Inside a byte helper, after `parent` holds the location's value cell. `viewBase` is the first view snapshot local; the
        // offset and shift locals follow the view snapshots. Returns from the helper for a view location; falls through otherwise.
        internal static int Dispatch(byte[] code, int used, int[] objects, ValueFieldProjections projections, bool write,
            int address, int replacement, int parent, int viewBase)
        {
            int offset = viewBase + projections.ViewCount, shift = offset + 1;
            used = ManagedLocationWasm.LoadField(code, used, address, 1);
            used = Const(code, used, 0);
            code[used++] = 0x48; // i32.lt_s: a view location
            code[used++] = 0x04; code[used++] = 0x40;
            used = ManagedLocationWasm.LoadField(code, used, address, 1);
            used = Const(code, used, -1);
            code[used++] = 0x73; // i32.xor: tag << 16 | byte offset
            used = Local(code, used, 0x21, offset);
            for (int tag = 0; tag < projections.ViewCount; tag++)
            {
                int type = projections.ViewType(tag), snapshot = viewBase + tag, slots = LayoutFieldCount(objects, type);
                if (code.Length - used < 256 + slots * (write ? 96 + slots * 16 : 64)) return -3;
                used = Local(code, used, 0x20, offset);
                used = Const(code, used, 16);
                code[used++] = 0x76; // i32.shr_u
                used = Const(code, used, tag);
                code[used++] = 0x46; // i32.eq
                code[used++] = 0x04; code[used++] = 0x40;
                used = ManagedValueLocationWasm.ReadLocation(code, used, parent, type, projections);
                used = Local(code, used, 0x21, snapshot);
                used = ValueFieldsWasm.Materialize(code, used, type, snapshot);
                used = Local(code, used, 0x21, snapshot);
                used = Local(code, used, 0x20, offset);
                used = Const(code, used, 0xffff);
                code[used++] = 0x71; // i32.and: the byte offset
                used = Local(code, used, 0x21, offset);
                for (int slot = 0; slot < slots; slot++)
                {
                    int begin = projections.ViewBegin(tag, slot), end = projections.ViewEnd(tag, slot);
                    if (end <= begin) continue;
                    // offset - begin < end - begin (unsigned): this slot holds the byte.
                    used = Local(code, used, 0x20, offset);
                    used = Const(code, used, begin);
                    code[used++] = 0x6b; // i32.sub
                    used = Local(code, used, 0x22, shift);
                    used = Const(code, used, end - begin);
                    code[used++] = 0x49; // i32.lt_u
                    code[used++] = 0x04; code[used++] = 0x40;
                    used = Local(code, used, 0x20, shift);
                    used = Const(code, used, 8);
                    code[used++] = 0x6c; // i32.mul: the byte's bit position in the slot
                    used = Local(code, used, 0x21, shift);
                    int physical = LayoutFieldType(objects, type, slot);
                    bool wide = physical == I64;
                    if (!write)
                    {
                        used = Local(code, used, 0x20, snapshot);
                        used = ExplicitValueWasm.ReadField(code, used, type, slot, physical);
                        used = Local(code, used, 0x20, shift);
                        if (wide)
                        {
                            code[used++] = 0xad; // i64.extend_i32_u
                            code[used++] = 0x88; // i64.shr_u
                            code[used++] = 0xa7; // i32.wrap_i64
                        }
                        else code[used++] = 0x76; // i32.shr_u
                        used = Const(code, used, 0xff);
                        code[used++] = 0x71; // i32.and
                    }
                    else
                    {
                        used = LoadOperand(code, used, parent, ValueLocation(type), ValueLocation(type));
                        for (int other = 0; other < slots; other++)
                        {
                            used = Local(code, used, 0x20, snapshot);
                            used = ExplicitValueWasm.ReadField(code, used, type, other, LayoutFieldType(objects, type, other));
                            if (other == slot) used = ReplaceByte(code, used, wide, shift, replacement);
                        }
                        used = Gc(code, used, 0, type); // struct.new: the snapshot with the byte replaced
                        used = ManagedValueLocationWasm.WriteSnapshot(code, used, projections);
                    }
                    code[used++] = 0x0f; // return
                    code[used++] = 0x0b;
                }
                code[used++] = 0x00; // unreachable: padding no member stores (the bounds check kept the offset below sizeof(T))
                code[used++] = 0x0b;
            }
            code[used++] = 0x00; // unreachable: a negative index belongs to a registered view
            code[used++] = 0x0b;
            return used;
        }

        // [slot value] -> [slot value with the byte at bit `shift` replaced by the low byte of `replacement`].
        private static int ReplaceByte(byte[] code, int used, bool wide, int shift, int replacement)
        {
            if (wide)
            {
                used = WideConst(code, used, 0xff, 0);
                used = Local(code, used, 0x20, shift);
                code[used++] = 0xad; // i64.extend_i32_u
                code[used++] = 0x86; // i64.shl
                used = WideConst(code, used, -1, -1);
                code[used++] = 0x85; // i64.xor: every other bit
                code[used++] = 0x83; // i64.and
                used = Local(code, used, 0x20, replacement);
                used = Const(code, used, 0xff);
                code[used++] = 0x71;
                code[used++] = 0xad; // i64.extend_i32_u
                used = Local(code, used, 0x20, shift);
                code[used++] = 0xad;
                code[used++] = 0x86; // i64.shl
                code[used++] = 0x84; // i64.or
                return used;
            }
            used = Const(code, used, 0xff);
            used = Local(code, used, 0x20, shift);
            code[used++] = 0x74; // i32.shl
            used = Const(code, used, -1);
            code[used++] = 0x73; // i32.xor
            code[used++] = 0x71; // i32.and
            used = Local(code, used, 0x20, replacement);
            used = Const(code, used, 0xff);
            code[used++] = 0x71;
            used = Local(code, used, 0x20, shift);
            code[used++] = 0x74; // i32.shl
            code[used++] = 0x72; // i32.or
            return used;
        }
    }
}
