using PeLibrary;
using static PeLibrary.ObjectLayouts;

namespace PortableCompiler
{
    // Stage 145 (decision 0073). Whole blittable structs move between memory 0 (Stage 143
    // layout) and the managed aggregate, which is an immutable Wasm GC struct whose null
    // reference means the default value.
    //
    // Plan table: plans[0] = used length. A plan starts with [type, size, count] followed by
    // `count` triples [ordinal offset, ldind opcode or 0, nested plan + 1 or 0], one per
    // stored ordinal of the registry layout (storage-0 ordinals are skipped, as
    // ValueFieldsWasm.Update does).
    internal sealed class NativeAggregatePlans
    {
        internal int[] Plans = new int[] { 1 };
    }

    internal static class NativeAggregates
    {
        private const int Header = 3, Entry = 3;

        // Returns the plan's index, or a negative diagnostic. The table grows by copying.
        //
        // Decision 0164: a word view (NativeValueWords) is keyed by type | WordView, so a lookup by type
        // never returns it. It differs in one rule: an explicit value with no represented member
        // (decision 0137) gets an entry-free plan, because its managed value is always zero. Only the
        // managed-to-native direction may use that plan; a load from memory would drop native bytes.
        internal const int WordView = 0x40000000;

        internal static int Plan(BundleImages bundle, int[] objects, int type, NativeAggregatePlans holder, int depth = 0,
            bool scopedFrame = false, bool wordView = false)
        {
            if (depth > 16 || !IsValueType(objects, type) || IsExplicitValue(objects, type) && !wordView ||
                !scopedFrame && IsByRefLikeValue(objects, type)) return -2;
            int key = wordView ? type | WordView : type;
            int[] plans = holder.Plans;
            for (int at = 1; at < plans[0]; at += Header + plans[at + 2] * Entry)
                if (plans[at] == key) return at;

            int owner = AssemblyOf(objects, type), definition = TypeDef(objects, type);
            var measured = new int[2];
            int status = scopedFrame ? NativeValueLayouts.MeasureFrame(bundle, owner, definition, measured) :
                NativeValueLayouts.Measure(bundle, owner, definition, measured);
            if (status < 0) return status;

            int fields = FieldCount(objects, type), stored = 0;
            for (int i = 0; i < fields; i++) if (FieldTypeAt(objects, type, i) != 0) stored++;
            // An explicit value in a word view: only one with no represented member (always zero).
            if (IsExplicitValue(objects, type) && stored != 0) return -2;
            var entries = new int[stored * Entry];
            int first = FirstRow(objects, type), ordinal = 0;
            bool repeated = IsInlineArray(objects, type);
            int stride = repeated ? measured[0] / fields : 0;
            if (repeated && (stride == 0 || measured[0] % fields != 0)) return -2;
            var field = new int[2];
            // Registry storage uses the declared row index, including gaps
            // for static fields. The Wasm aggregate omits those gaps.
            for (int index = 0; index < fields; index++)
            {
                int storage = FieldTypeAt(objects, type, index);
                if (storage == 0) continue;
                if (!repeated || index == 0)
                    status = NativeValueLayouts.Field(bundle, owner, definition, first + index, field, scopedFrame);
                if (status < 0) return status;
                int nested = 0;
                if (field[1] == 0)
                {
                    nested = Plan(bundle, objects, storage, holder, depth + 1, false, wordView);
                    if (nested < 0) return nested;
                    nested++;
                }
                int slot = ordinal * Entry;
                // Fixed buffers and inline arrays have one metadata field and
                // one native slot per element. Snapshot all elements on copies.
                entries[slot] = field[0] + index * stride;
                entries[slot + 1] = field[1];
                entries[slot + 2] = nested;
                ordinal++;
            }
            if (ordinal != stored) return -2;

            plans = holder.Plans;
            int start = plans[0], need = start + Header + entries.Length;
            if (need > plans.Length)
            {
                var grown = new int[need * 2];
                for (int i = 0; i < plans[0]; i++) grown[i] = plans[i];
                plans = grown;
                holder.Plans = plans;
            }
            plans[start] = key;
            plans[start + 1] = measured[0];
            plans[start + 2] = stored;
            for (int i = 0; i < entries.Length; i++) plans[start + Header + i] = entries[i];
            plans[0] = need;
            return start;
        }

        internal static int Size(int[] plans, int plan) => plans[plan + 1];

        // [address] -> [S]: one load per stored ordinal, nested structs built first.
        internal static int Load(byte[] code, int used, int[] plans, int plan, int address, int offset)
        {
            int count = plans[plan + 2];
            for (int i = 0; i < count; i++)
            {
                int at = plan + Header + i * Entry;
                int fieldOffset = offset + plans[at];
                if (plans[at + 2] != 0)
                    used = Load(code, used, plans, plans[at + 2] - 1, address, fieldOffset);
                else
                {
                    used = BranchWasm.Local(code, used, 0x20, address);
                    used = LinearMemoryWasm.Load(code, used, plans[at + 1], fieldOffset);
                }
            }
            return BranchWasm.Gc(code, used, 0, plans[plan]); // struct.new
        }

        // Decision 0222: [] -> [S] decoded from the byte owner of the span descriptor in `view` (a byte[]'s Bytes vector),
        // starting at byte index `index` + offset: each field is assembled little-endian from array.get_u, exactly as
        // Load reads it from linear memory. The caller ensures the owner is a byte array.
        internal static int LoadBytes(byte[] code, int used, int[] plans, int plan, int view, int index, int offset)
        {
            int count = plans[plan + 2];
            for (int i = 0; i < count; i++)
            {
                int at = plan + Header + i * Entry;
                int fieldOffset = offset + plans[at];
                if (plans[at + 2] != 0) used = LoadBytes(code, used, plans, plans[at + 2] - 1, view, index, fieldOffset);
                else used = BytesField(code, used, plans[at + 1], view, index, fieldOffset);
            }
            return BranchWasm.Gc(code, used, 0, plans[plan]); // struct.new
        }

        // One primitive field (its ldind opcode) of `width` bytes at index + offset.
        private static int BytesField(byte[] code, int used, int opcode, int view, int index, int offset)
        {
            int width = opcode == 0x46 || opcode == 0x47 ? 1 : opcode == 0x48 || opcode == 0x49 ? 2 :
                opcode == 0x4c || opcode == 0x4f ? 8 : 4;
            if (width == 8)
            {
                used = Word(code, used, 4, view, index, offset);
                code[used++] = 0xad; // i64.extend_i32_u
                used = Word(code, used, 4, view, index, offset + 4);
                code[used++] = 0xad;
                code[used++] = 0x42; code[used++] = 32; // i64.const 32
                code[used++] = 0x86; // i64.shl
                code[used++] = 0x84; // i64.or
                if (opcode == 0x4f) code[used++] = 0xbf; // f64.reinterpret_i64
                return used;
            }
            used = Word(code, used, width, view, index, offset);
            if (opcode == 0x46) code[used++] = 0xc0; // i32.extend8_s
            else if (opcode == 0x48) code[used++] = 0xc1; // i32.extend16_s
            else if (opcode == 0x4e) code[used++] = 0xbe; // f32.reinterpret_i32
            return used;
        }

        // [] -> [i32]: `width` (1, 2 or 4) bytes at index + offset, little-endian.
        private static int Word(byte[] code, int used, int width, int view, int index, int offset)
        {
            for (int k = 0; k < width; k++)
            {
                used = SpanWasm.LoadField(code, used, view, 0);
                code[used++] = 0xfb; code[used++] = 0x16; // ref.cast (non-null) Bytes
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(SignatureTypes.Bytes));
                used = BranchWasm.Local(code, used, 0x20, index);
                used = BranchWasm.Const(code, used, offset + k);
                code[used++] = 0x6a; // i32.add
                used = BranchWasm.Gc(code, used, 0x0d, SignatureTypes.Bytes); // array.get_u
                if (k == 0) continue;
                used = BranchWasm.Const(code, used, 8 * k);
                code[used++] = 0x74; // i32.shl
                code[used++] = 0x72; // i32.or
            }
            return used;
        }

        // Stores the aggregate in `value` (already materialized) at address + offset. A nested
        // aggregate uses its own type's spill local at the store's depth: that slot holds the
        // outer struct, so the nested type's bank there is free.
        internal static int Store(byte[] code, int used, int[] plans, int[] objects, int plan, int address, int offset,
            int value, int spills, int maximum, SpillLayout spillFlags, int depth)
        {
            int count = plans[plan + 2], type = plans[plan];
            for (int i = 0; i < count; i++)
            {
                int at = plan + Header + i * Entry;
                int fieldOffset = offset + plans[at];
                int storage = StoredStorage(objects, type, i);
                if (plans[at + 2] != 0)
                {
                    int nestedPlan = plans[at + 2] - 1, nestedType = plans[nestedPlan];
                    int local = BranchWasm.Spill(spills, maximum, spillFlags, nestedType, depth);
                    used = BranchWasm.Local(code, used, 0x20, value);
                    used = BranchWasm.Gc(code, used, FieldAccess.LoadInstruction(storage), type);
                    used = WasmBinary.Unsigned(code, used, i);
                    used = BranchWasm.Local(code, used, 0x21, local);
                    used = ValueFieldsWasm.Materialize(code, used, nestedType, local);
                    used = BranchWasm.Local(code, used, 0x21, local);
                    used = Store(code, used, plans, objects, nestedPlan, address, fieldOffset, local, spills, maximum, spillFlags, depth);
                }
                else
                {
                    used = BranchWasm.Local(code, used, 0x20, address);
                    used = BranchWasm.Local(code, used, 0x20, value);
                    used = BranchWasm.Gc(code, used, FieldAccess.LoadInstruction(storage), type);
                    used = WasmBinary.Unsigned(code, used, i);
                    used = LinearMemoryWasm.Store(code, used, StoreFor(plans[at + 1]), fieldOffset);
                }
            }
            return used;
        }

        // True when no field of the plan is a nested aggregate (Store then needs no spill locals).
        internal static bool IsFlat(int[] plans, int plan)
        {
            int count = plans[plan + 2];
            for (int i = 0; i < count; i++)
                if (plans[plan + Header + i * Entry + 2] != 0) return false;
            return true;
        }

        // initobj S at a native address: zero sizeof(S) bytes.
        internal static int Clear(byte[] code, int used, int[] plans, int plan, int address)
        {
            used = BranchWasm.Local(code, used, 0x20, address);
            used = BranchWasm.Const(code, used, 0);
            used = BranchWasm.Const(code, used, plans[plan + 1]);
            code[used++] = 0xfc; code[used++] = 0x0b; code[used++] = 0; // memory.fill 0
            return used;
        }

        internal static int StoredStorage(int[] objects, int type, int stored)
        {
            int seen = 0;
            for (int i = 0; i < FieldCount(objects, type); i++)
            {
                int storage = FieldTypeAt(objects, type, i);
                if (storage == 0) continue;
                if (seen == stored) return storage;
                seen++;
            }
            return 0;
        }

        private static int StoreFor(int load) =>
            load <= 0x47 ? 0x52 : load <= 0x49 ? 0x53 : load <= 0x4b ? 0x54 : load == 0x4c ? 0x55 :
            load == 0x4e ? 0x56 : load == 0x4f ? 0x57 : 0xdf;
    }
}
