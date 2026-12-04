using PeLibrary;
using static PortableCompiler.BranchIl;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #232 (G1b): an element of a fixed buffer in a value type's own instance, as CoreLib's BitVector256 (`fixed uint
    // _values[8]`, the bitmap behind SearchValues of Latin-1 characters) sets and tests bits:
    //
    //   ldarg.0; ldflda _values; ldflda FixedElementField; <byte offset>; add; [dup;] ldind.u4 [...; stind.i4]
    //
    // The buffer is an inline-array struct of N primitive fields (ObjectLayouts.ReadSizedShape), and Wasm GC struct
    // fields cannot be indexed at run time. As FlatInlineArrays does for class fields, the element address becomes an
    // i32 holding the byte offset (a FixedElementLocation), always over `this`: argument 0, which the method never stores
    // (the verifier rejects starg.0), so `this` at the access is `this` at the address.
    //   ldind reads `this`'s current buffer and selects field offset / w;
    //   stind builds the buffer with that one field replaced and stores it into `this` (its local, or the location
    //     `this` refers to), as a field store does; other copies keep their values.
    // An offset that is not a multiple of w inside [0, N * w) traps: on the CLR it reads or writes outside the buffer
    // (undefined behaviour). Only exactly this shape is lowered; anything else keeps the -2.
    internal static class FixedBufferElements
    {
        // FixedElementLocation tags: Base + buffer field ordinal * 4 + log2(element width). Free between the flat
        // inline-array locations (up to 63791) and the value locations (65536).
        private const int Base = 63800, MaxOrdinal = 255, MaxElements = 64;

        internal static bool IsLocation(int type) => type >= Base && type < Base + (MaxOrdinal + 1) * 4;

        internal static int Location(int ordinal, int width) =>
            Base + ordinal * 4 + (width == 1 ? 0 : width == 2 ? 1 : width == 4 ? 2 : 3);

        internal static int Ordinal(int location) => (location - Base) / 4;

        internal static int Width(int location) => 1 << ((location - Base) & 3);

        // The width an ldind/stind opcode reads or writes, or 0.
        internal static int OpcodeWidth(int opcode) =>
            opcode == 0x46 || opcode == 0x47 || opcode == 0x52 ? 1 : opcode == 0x48 || opcode == 0x49 || opcode == 0x53 ? 2 :
            opcode == 0x4a || opcode == 0x4b || opcode == 0x54 ? 4 : opcode == 0x4c || opcode == 0x55 ? 8 : 0;

        internal static void Lower(byte[] image, int[] layout, int[] heaps, int[] objects, int[] frame, int[] records, int[] clauses)
        {
            if (frame.Length == 0) return;
            int receiver = IsValueLocation(frame[0]) ? frame[0] - ValueLocation(0) : frame[0];
            if (receiver < ObjectLayouts.FirstClass || !ObjectLayouts.IsValueType(objects, receiver) ||
                ObjectLayouts.IsExplicitValue(objects, receiver)) return;
            for (int slot = 0; slot < records.Length; slot += Width_)
            {
                if (records[slot] != Load || records[slot + 1] != 0) continue;
                int buffer = Next(records, slot, clauses);
                if (buffer < 0 || records[buffer] != FieldAddress || records[buffer + 3] != 0) continue;
                int ordinal = ObjectLayouts.FieldOrdinal(objects, receiver, records[buffer + 1]);
                if (ordinal < 0 || ordinal > MaxOrdinal) continue;
                int inline = ObjectLayouts.FieldType(objects, receiver, records[buffer + 1]);
                if (!ObjectLayouts.IsValueType(objects, inline) || !ObjectLayouts.IsInlineArray(objects, inline) ||
                    ObjectLayouts.FieldCount(objects, inline) > MaxElements) continue;
                // Four- and eight-byte elements only: an ldind of either signedness reads the same bits.
                int width = ExplicitValueLayouts.Width(ObjectLayouts.FieldTypeAt(objects, inline, 0));
                int element = Next(records, buffer, clauses);
                if (width != 4 && width != 8 || element < 0 || records[element] != FieldAddress || records[element + 3] != 0 ||
                    ObjectLayouts.Owner(image, heaps, layout, records[element + 1], true) != ObjectLayouts.TypeDef(objects, inline)) continue;
                int add = OffsetAdd(records, element, clauses);
                if (add < 0) continue;
                records[slot] = Nop;
                records[buffer] = Nop;
                records[element] = Nop;
                records[add] = FixedElementAddress;
                records[add + 1] = 0;
                records[add + 3] = Location(ordinal, width);
            }
        }

        private const int Width_ = BranchIl.Width;

        // The `add` that combines the element address with a value-only byte offset computed after it, or -1.
        private static int OffsetAdd(int[] records, int address, int[] clauses)
        {
            int depth = 1;
            for (int at = Next(records, address, clauses), steps = 0; at >= 0 && steps < 16; at = Next(records, at, clauses), steps++)
            {
                int kind = records[at];
                if (kind == Load || kind == Constant || kind == WideConstant) depth++;
                else if (kind == ConvertInteger || kind == Nop) { if (depth < 2) return -1; }
                else if (kind == Binary)
                {
                    if (depth < 2) return -1;
                    if (depth == 2) return records[at + 1] == 0x6a ? at : -1; // the add of the offset to the address
                    depth--;
                }
                else return -1;
            }
            return -1;
        }

        private static int Next(int[] records, int slot, int[] clauses)
        {
            int next = records[slot + 2] * Width_;
            return next > slot && next < records.Length && !ValueOperands.Entry(records, next / Width_, clauses) ? next : -1;
        }

        // The current buffer struct of `this` into `buffer` (materialized).
        private static int LoadBuffer(byte[] code, int used, int[] objects, int receiverType, int ordinal, int value, int buffer,
            ValueFieldProjections projections, int start)
        {
            bool located = IsValueLocation(receiverType);
            int type = located ? receiverType - ValueLocation(0) : receiverType;
            int inline = BufferType(objects, type, ordinal);
            used = located ? ManagedValueLocationWasm.ReadLocation(code, used, 0, type, projections, start) : Local(code, used, 0x20, 0);
            used = Local(code, used, 0x21, value);
            used = ValueFieldsWasm.Materialize(code, used, type, value);
            used = Gc(code, used, FieldAccess.LoadInstruction(inline), type);
            used = WasmBinary.Unsigned(code, used, ordinal);
            used = Local(code, used, 0x21, buffer);
            used = ValueFieldsWasm.Materialize(code, used, inline, buffer);
            return Local(code, used, 0x21, buffer);
        }

        internal static int BufferType(int[] objects, int type, int ordinal)
        {
            int seen = 0;
            for (int i = 0; i < ObjectLayouts.FieldCount(objects, type); i++)
            {
                int storage = ObjectLayouts.FieldTypeAt(objects, type, i);
                if (storage == 0) continue;
                if (seen++ == ordinal) return storage;
            }
            return 0;
        }

        // Traps unless `offset` is k * width for an element k.
        private static int CheckOffset(byte[] code, int used, int offset, int width, int count)
        {
            used = Local(code, used, 0x20, offset);
            used = Const(code, used, count * width);
            code[used++] = 0x4f; // i32.ge_u
            used = Local(code, used, 0x20, offset);
            used = Const(code, used, width - 1);
            code[used++] = 0x71; // i32.and
            code[used++] = 0x72; // i32.or
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x00; // unreachable
            code[used++] = 0x0b;
            return used;
        }

        // [] -> [element] for ldind through FixedElementLocation `location` at offset local `offset`: a nested
        // if/else over the elements (the offset check guarantees one matches).
        internal static int Read(byte[] code, int used, int[] objects, int receiverType, int location, int offset,
            int value, int buffer, ValueFieldProjections projections, int start)
        {
            int ordinal = Ordinal(location), width = Width(location);
            int type = IsValueLocation(receiverType) ? receiverType - ValueLocation(0) : receiverType;
            int inline = BufferType(objects, type, ordinal), count = ObjectLayouts.FieldCount(objects, inline);
            int storage = ObjectLayouts.FieldTypeAt(objects, inline, 0);
            used = CheckOffset(code, used, offset, width, count);
            used = LoadBuffer(code, used, objects, receiverType, ordinal, value, buffer, projections, start);
            for (int k = 0; k < count; k++)
            {
                if (k < count - 1)
                {
                    used = Local(code, used, 0x20, offset);
                    used = Const(code, used, k * width);
                    code[used++] = 0x46; // i32.eq
                    code[used++] = 0x04; // if (result element)
                    used = WasmBinary.ValueType(code, used, StackType(storage));
                }
                used = Local(code, used, 0x20, buffer);
                used = Gc(code, used, FieldAccess.LoadInstruction(storage), inline);
                used = WasmBinary.Unsigned(code, used, k);
                if (k < count - 1) code[used++] = 0x05; // else
            }
            for (int k = 0; k < count - 1; k++) code[used++] = 0x0b;
            return used;
        }

        // stind of `source` through FixedElementLocation `location` at offset local `offset`.
        internal static int Write(byte[] code, int used, int[] objects, int receiverType, int location, int offset, int source,
            int value, int buffer, ValueFieldProjections projections, int start)
        {
            int ordinal = Ordinal(location), width = Width(location);
            bool located = IsValueLocation(receiverType);
            int type = located ? receiverType - ValueLocation(0) : receiverType;
            int inline = BufferType(objects, type, ordinal), count = ObjectLayouts.FieldCount(objects, inline);
            int storage = ObjectLayouts.FieldTypeAt(objects, inline, 0);
            used = CheckOffset(code, used, offset, width, count);
            used = LoadBuffer(code, used, objects, receiverType, ordinal, value, buffer, projections, start);
            for (int k = 0; k < count; k++)
            {
                used = Local(code, used, 0x20, source);
                used = Local(code, used, 0x20, buffer);
                used = Gc(code, used, FieldAccess.LoadInstruction(storage), inline);
                used = WasmBinary.Unsigned(code, used, k);
                used = Local(code, used, 0x20, offset);
                used = Const(code, used, k * width);
                code[used++] = 0x46; // i32.eq
                code[used++] = 0x1b; // select: the new value at element k, the old one elsewhere
            }
            used = Gc(code, used, 0, inline); // struct.new
            used = Local(code, used, 0x21, buffer);
            return ValueFieldsWasm.Update(code, used, objects, type, 0, value, ordinal, buffer, inline, located,
                projections: projections, start: start);
        }
    }
}
