using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;

namespace PortableCompiler
{
    // Decision 0164: a blittable value type passed by value to a native import. The x86 ABI (stdcall
    // and cdecl alike) copies the value's native bytes onto the argument stack in 4-byte slots, so the
    // import takes ceil(size / 4) i32 words, word k holding bytes 4k..4k+3 in little-endian order.
    // Padding bytes are zero here, where the CLR leaves whatever the copy held; a callee must not read
    // them.
    //
    //   [S] -> [i32 x words]   per word: i32.const 0, then OR in each leaf field overlapping the word
    //
    // The layout is the word view of NativeAggregates (Stage 143 offsets). Sequential layouts keep
    // fields naturally aligned, so a 1-, 2- or 4-byte leaf lies inside one word and an 8-byte leaf
    // fills two. An explicit value with no represented member (CsWin32's VARIANT union) contributes
    // zero bytes, which is its only managed value (decision 0137).
    internal static class NativeValueWords
    {
        // Large enough for a VARIANT (4) or a RECT (4); a larger by-value struct stays diagnosed.
        internal const int MaximumWords = 16;

        // The word-view plan of `type`, or a negative diagnostic: -2 when the CLR would marshal the
        // value rather than copy it, or when its layout is not reproduced exactly.
        internal static int Plan(BundleImages bundle, int[] objects, int type, NativeAggregatePlans holder)
        {
            if (type < FirstClass || !IsValueType(objects, type) || IsByRefLikeValue(objects, type)) return -2;
            int copied = NativeValueLayouts.IsCopiedUnchanged(bundle, AssemblyOf(objects, type), TypeDef(objects, type));
            if (copied <= 0) return copied < 0 ? copied : -2;
            int plan = NativeAggregates.Plan(bundle, objects, type, holder, 0, false, true);
            if (plan < 0) return plan;
            return Count(holder.Plans, plan) <= MaximumWords ? plan : -2;
        }

        // The word view planned for `type`, or -1 (a one-word wrapper or enum, decision 0107).
        internal static int Find(int[] plans, int type)
        {
            int key = type | NativeAggregates.WordView;
            for (int at = 1; at < plans[0]; at += 3 + plans[at + 2] * 3)
                if (plans[at] == key) return at;
            return -1;
        }

        internal static int Count(int[] plans, int plan) => (NativeAggregates.Size(plans, plan) + 3) / 4;

        // Pushes the words of the value in local `value`. Nested aggregates use their own type's spill
        // local at `depth`, as NativeAggregates.Store does: that slot holds the outer value, so the
        // nested type's bank there is free.
        internal static int Emit(byte[] code, int used, int[] plans, int[] objects, int plan, int value,
            int spills, int maximum, SpillLayout spillFlags, int depth)
        {
            int type = plans[plan] & ~NativeAggregates.WordView;
            // A null reference is the default value; field reads need the zero aggregate.
            used = ValueFieldsWasm.Materialize(code, used, type, value);
            used = Local(code, used, 0x21, value);
            int words = Count(plans, plan);
            for (int word = 0; word < words; word++)
            {
                used = Const(code, used, 0);
                used = Word(code, used, plans, objects, plan, value, 0, word, spills, maximum, spillFlags, depth);
            }
            return used;
        }

        // [i32] -> [i32]: ORs in every leaf of `plan` (placed at byte `offset`) that overlaps `word`.
        private static int Word(byte[] code, int used, int[] plans, int[] objects, int plan, int value, int offset,
            int word, int spills, int maximum, SpillLayout spillFlags, int depth)
        {
            int type = plans[plan] & ~NativeAggregates.WordView, count = plans[plan + 2];
            int low = 4 * word, high = low + 4;
            for (int i = 0; i < count; i++)
            {
                int at = plan + 3 + i * 3;
                int fieldOffset = offset + plans[at];
                int storage = NativeAggregates.StoredStorage(objects, type, i);
                if (plans[at + 2] != 0)
                {
                    int nestedPlan = plans[at + 2] - 1;
                    if (plans[nestedPlan + 2] == 0) continue; // no represented member: zero bytes
                    if (fieldOffset >= high || fieldOffset + NativeAggregates.Size(plans, nestedPlan) <= low) continue;
                    int nestedType = plans[nestedPlan] & ~NativeAggregates.WordView;
                    int local = Spill(spills, maximum, spillFlags, nestedType, depth);
                    used = Local(code, used, 0x20, value);
                    used = Gc(code, used, FieldAccess.LoadInstruction(storage), type);
                    used = WasmBinary.Unsigned(code, used, i);
                    used = Local(code, used, 0x21, local);
                    used = ValueFieldsWasm.Materialize(code, used, nestedType, local);
                    used = Local(code, used, 0x21, local);
                    used = Word(code, used, plans, objects, nestedPlan, local, fieldOffset, word, spills, maximum,
                        spillFlags, depth);
                    continue;
                }
                int load = plans[at + 1];
                int width = Width(load);
                if (fieldOffset >= high || fieldOffset + width <= low) continue;
                used = Local(code, used, 0x20, value);
                used = Gc(code, used, FieldAccess.LoadInstruction(storage), type);
                used = WasmBinary.Unsigned(code, used, i);
                if (width == 8)
                {
                    // Stage 143 aligns an 8-byte field to 8, so it fills exactly two words.
                    if (load == 0x4f) code[used++] = 0xbd; // i64.reinterpret_f64
                    if (fieldOffset < low)
                    {
                        code[used++] = 0x42; code[used++] = 32; // i64.const 32
                        code[used++] = 0x88;                     // i64.shr_u
                    }
                    code[used++] = 0xa7; // i32.wrap_i64
                }
                else
                {
                    if (load == 0x4e) code[used++] = 0xbc; // i32.reinterpret_f32
                    if (width < 4)
                    {
                        used = Const(code, used, width == 1 ? 0xff : 0xffff);
                        code[used++] = 0x71; // i32.and: the field's own bytes
                    }
                    if (fieldOffset != low)
                    {
                        used = Const(code, used, 8 * (fieldOffset - low));
                        code[used++] = 0x74; // i32.shl
                    }
                }
                code[used++] = 0x72; // i32.or
            }
            return used;
        }

        // Bytes read by an ldind opcode (NativeValueLayouts.LoadOpcode).
        private static int Width(int load) =>
            load == 0x46 || load == 0x47 ? 1 : load == 0x48 || load == 0x49 ? 2 : load == 0x4c || load == 0x4f ? 8 : 4;
    }
}
