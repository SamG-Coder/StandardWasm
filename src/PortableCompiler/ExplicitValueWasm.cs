using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class ExplicitValueWasm
    {
        internal static int LoadSlot(byte[] code, int used, int[] objects, int type, int projection, int storage, int scratch)
        {
            int slot = projection / ExplicitSlotWidth;
            int physical = LayoutFieldType(objects, type, slot);
            used = ReadField(code, used, type, slot, physical);
            if (physical == ObjectReference)
                return ManagedLocationWasm.CastCellValue(code, used, Representation(objects, storage));
            // A single-scalar member struct (#232 G1b) reads its scalar, then becomes the struct holding it.
            int single = ExplicitValueLayouts.SingleScalar(objects, storage);
            if (single == 0 && IsValueType(objects, storage))
            {
                // A packed member struct (#232 G1b): its bytes start at the projection's offset in the slot.
                used = MoveBits(code, used, projection % ExplicitSlotWidth, 0x88);
                return Unpack(code, Local(code, used, 0x21, scratch), objects, storage, scratch);
            }
            int scalar = single != 0 ? single : storage;
            if (physical == I64 && scalar != I64)
            {
                used = MoveBits(code, used, projection % ExplicitSlotWidth, 0x88);
                used = DecodeScalar(code, used, scalar);
            }
            return single != 0 ? Gc(code, used, 0, storage) : used; // struct.new
        }

        // #232 (Claude, swarm G1; Stage 862): a store into an explicit-layout value at a managed location (a frame cell or an
        // incoming `ref`, Guid(string)'s `ref GuidResult`). The location's snapshot is immutable, as every value snapshot is, so
        // the store reads it into `temporary`, rewrites the overlapping slot (or the packed word) there, and publishes the new
        // snapshot to the same cell. Every alias of the location then reads the new bytes; earlier copies keep the old ones.
        // [] -> []. The caller guarded `location` against null.
        internal static int UpdateAtLocation(byte[] code, int used, int[] objects, int type, int location, int temporary,
            int projection, int storage, int replacement, int replacementType, ValueFieldProjections projections, int start)
        {
            used = ManagedValueLocationWasm.ReadLocation(code, used, location, type, projections, start);
            used = Local(code, used, 0x21, temporary);
            used = HasExplicitSlots(objects, type) ?
                UpdateSlot(code, used, objects, type, temporary, temporary, projection, storage, replacement, replacementType) :
                Update(code, used, objects, type, temporary, projection, storage, replacement, replacementType);
            used = LoadOperand(code, used, location, ValueLocation(type), ValueLocation(type));
            used = Local(code, used, 0x20, temporary);
            return ManagedValueLocationWasm.WriteSnapshot(code, used, projections, start);
        }

        internal static int UpdateSlot(byte[] code, int used, int[] objects, int type, int local,
            int temporary, int projection, int storage, int replacement, int replacementType)
        {
            int target = projection / ExplicitSlotWidth, offset = projection % ExplicitSlotWidth;
            int fields = LayoutFieldCount(objects, type);
            // A single-scalar member struct (#232 G1b) stores its one field's scalar; a packed member struct its packed fields.
            int single = ExplicitValueLayouts.SingleScalar(objects, storage);
            bool packed = single == 0 && IsValueType(objects, storage);
            int scalar = single != 0 ? single : storage;
            used = ValueFieldsWasm.Materialize(code, used, type, local);
            used = Local(code, used, 0x21, temporary);
            for (int slot = 0; slot < fields; slot++)
            {
                int physical = LayoutFieldType(objects, type, slot);
                if (slot != target)
                {
                    used = Local(code, used, 0x20, temporary);
                    used = ReadField(code, used, type, slot, physical);
                }
                else if (physical == I64 && (packed || scalar != I64))
                {
                    int width = packed ? ExplicitValueLayouts.ViewWidth(objects, storage) : ExplicitValueLayouts.Width(scalar);
                    if (width != ExplicitSlotWidth)
                    {
                        used = Local(code, used, 0x20, temporary);
                        used = ReadField(code, used, type, slot, physical);
                        used = KeepOtherBytes(code, used, offset, width);
                        code[used++] = 0x83; // i64.and
                    }
                    if (packed) used = Pack(code, used, objects, storage, replacement);
                    else
                    {
                        used = Replacement(code, used, objects, replacement, replacementType, storage, single);
                        used = EncodeScalar(code, used, scalar);
                    }
                    used = MoveBits(code, used, offset, 0x86);
                    if (width != ExplicitSlotWidth) code[used++] = 0x84; // i64.or
                }
                else
                    used = Replacement(code, used, objects, replacement, replacementType, storage, single);
            }
            // Copies retain the prior scalar bits and traced reference slots.
            used = Gc(code, used, 0, type);
            return Local(code, used, 0x21, local);
        }

        // The stored value: the replacement itself, or a single-scalar struct's one field (a default struct is
        // materialized first, so its field reads zero).
        private static int Replacement(byte[] code, int used, int[] objects, int replacement, int replacementType,
            int storage, int single)
        {
            if (single == 0) return LoadOperand(code, used, replacement, replacementType, storage);
            used = ValueFieldsWasm.Materialize(code, used, storage, replacement);
            return ReadField(code, used, storage, 0, single);
        }

        // The receiver is already materialized, including for default values.
        internal static int Load(byte[] code, int used, int[] objects, int type, int offset, int storage, int scratch)
        {
            used = ReadField(code, used, type, 0, I64);
            used = MoveBits(code, used, offset, 0x88); // i64.shr_u
            if (!IsValueType(objects, storage)) return DecodeScalar(code, used, storage);

            // Use the i64 spill at the replaced evaluation-stack depth. Only
            // the overlay reference was live there on entry to this instruction.
            return Unpack(code, Local(code, used, 0x21, scratch), objects, storage, scratch);
        }

        // The value-type `storage` decoded from the packed bits in `scratch`: its fields in declaration order from bit 0.
        private static int Unpack(byte[] code, int used, int[] objects, int storage, int scratch)
        {
            int start = 0;
            for (int i = 0; i < FieldCount(objects, storage); i++)
            {
                int field = FieldTypeAt(objects, storage, i);
                if (field == 0) continue;
                used = Local(code, used, 0x20, scratch);
                used = MoveBits(code, used, start, 0x88);
                used = DecodeScalar(code, used, field);
                start += ExplicitValueLayouts.Width(field);
            }
            return Gc(code, used, 0, storage);
        }

        internal static int Update(byte[] code, int used, int[] objects, int type, int local, int offset, int storage,
            int replacement, int replacementType)
        {
            int width = ExplicitValueLayouts.ViewWidth(objects, storage);
            if (width != 8)
            {
                used = ValueFieldsWasm.Materialize(code, used, type, local);
                used = ReadField(code, used, type, 0, I64);
                used = KeepOtherBytes(code, used, offset, width);
                code[used++] = 0x83; // i64.and
            }

            if (IsValueType(objects, storage))
                used = Pack(code, used, objects, storage, replacement);
            else
            {
                used = LoadOperand(code, used, replacement, replacementType, storage);
                used = EncodeScalar(code, used, storage);
            }
            used = MoveBits(code, used, offset, 0x86); // i64.shl
            if (width != 8) code[used++] = 0x84; // i64.or

            // Publish a new immutable aggregate so stored copies keep their bytes.
            used = Gc(code, used, 0, type);
            return Local(code, used, 0x21, local);
        }

        private static int Pack(byte[] code, int used, int[] objects, int type, int source)
        {
            used = ValueFieldsWasm.Materialize(code, used, type, source);
            used = Local(code, used, 0x21, source);
            int start = 0, ordinal = 0;
            for (int i = 0; i < FieldCount(objects, type); i++)
            {
                int field = FieldTypeAt(objects, type, i);
                if (field == 0) continue;
                used = Local(code, used, 0x20, source);
                used = ReadField(code, used, type, ordinal++, field);
                used = EncodeScalar(code, used, field);
                used = MoveBits(code, used, start, 0x86);
                if (start != 0) code[used++] = 0x84; // i64.or
                start += ExplicitValueLayouts.Width(field);
            }
            return used;
        }

        private static int DecodeScalar(byte[] code, int used, int storage)
        {
            if (storage == F64)
                code[used++] = 0xbf; // f64.reinterpret_i64
            else if (storage != I64)
            {
                code[used++] = 0xa7; // i32.wrap_i64
                if (storage == F32)
                    code[used++] = 0xbe; // f32.reinterpret_i32
                else if (storage == Signed8 || storage == Signed16)
                    code[used++] = storage == Signed8 ? (byte)0xc0 : (byte)0xc1;
                else if (IsNarrow(storage))
                {
                    used = Const(code, used, storage == Unsigned8 ? 0xff : 0xffff);
                    code[used++] = 0x71; // i32.and
                }
            }
            return used;
        }

        private static int EncodeScalar(byte[] code, int used, int storage)
        {
            if (storage == F64)
                code[used++] = 0xbd; // i64.reinterpret_f64
            else if (storage != I64)
            {
                if (storage == F32) code[used++] = 0xbc; // i32.reinterpret_f32
                code[used++] = 0xad; // i64.extend_i32_u
            }
            if (IsNarrow(storage))
            {
                used = WideConst(code, used, ByteMask(ExplicitValueLayouts.Width(storage)), 0);
                code[used++] = 0x83; // i64.and
            }
            return used;
        }

        private static int KeepOtherBytes(byte[] code, int used, int offset, int width)
        {
            int lowMask = ByteMask(width), highMask = width > 4 ? ByteMask(width - 4) : 0;
            int shift = offset * 8;
            // Split the i64 mask. C# masks shift counts, including a shift by 32.
            int low = shift < 32 ? lowMask << shift : 0;
            int high = shift >= 32 ? lowMask << (shift - 32) :
                shift == 0 ? highMask : (int)((uint)lowMask >> (32 - shift)) | (highMask << shift);
            return WideConst(code, used, ~low, ~high);
        }

        private static int ByteMask(int width) => width >= 4 ? -1 : (1 << (width * 8)) - 1;

        // #232 (swarm G1), UnsafeCalls.OverlayRead: [TFrom value] -> [scalar]. The integer `storage` whose bytes start at
        // byte `shift` of TFrom's slot `slot`. A slot that holds one narrow or 32-bit field is read as i32 and widened, so
        // its bytes sit at the same little-endian positions as in a merged i64 slot. Bits above the slot are never
        // decoded: OverlayRead keeps the field inside the slot.
        internal static int OverlayField(byte[] code, int used, int[] objects, int type, int slot, int shift, int storage)
        {
            int physical = LayoutFieldType(objects, type, slot);
            used = ReadField(code, used, type, slot, physical);
            if (physical != I64) code[used++] = 0xad; // i64.extend_i32_u
            used = MoveBits(code, used, shift, 0x88);  // i64.shr_u
            return DecodeScalar(code, used, storage);
        }

        internal static int ReadField(byte[] code, int used, int type, int ordinal, int storage)
        {
            used = Gc(code, used, FieldAccess.LoadInstruction(storage), type);
            return WasmBinary.Unsigned(code, used, ordinal);
        }

        private static int MoveBits(byte[] code, int used, int offset, byte instruction)
        {
            if (offset == 0) return used;
            used = WideConst(code, used, offset * 8, 0);
            code[used++] = instruction;
            return used;
        }
    }
}
