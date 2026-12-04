using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // The pair keeps the target alive and reads/writes its current contents.
    // It names the original location even when copied or passed to a callee.
    internal static class ManagedLocationWasm
    {
        internal const int TypeBytes = 6;

        internal static int WriteType(byte[] output, int cursor)
        {
            output[cursor++] = 0x5f; // struct
            output[cursor++] = 2;
            output[cursor++] = 0x6d; // traced owner, eqref
            output[cursor++] = 0;
            output[cursor++] = 0x7f; // element index, i32
            output[cursor++] = 0;
            return cursor;
        }

        internal static int TakeElement(byte[] code, int used, int array, int index, int result)
        {
            used = GuardNull(code, used, array);
            used = GuardArrayIndex(code, used, array, index, false);
            used = Local(code, used, 0x20, array);
            used = Local(code, used, 0x20, index);
            used = Gc(code, used, 0, ObjectLocation); // struct.new
            return Local(code, used, 0x21, result);
        }

        internal static int TakeCell(byte[] code, int used, int cell, int result, int type)
        {
            used = Local(code, used, 0x20, cell);
            used = Const(code, used, 0);
            used = Gc(code, used, 0, type);
            return Local(code, used, 0x21, result);
        }

        internal static int LoadCell(byte[] code, int used, int cell, int vector, int type)
        {
            used = Local(code, used, 0x20, cell);
            used = Const(code, used, 0);
            bool packed = vector == Bytes || vector == Chars;
            used = Gc(code, used, packed ? 0x0d : 0x0b, vector);
            return packed || vector == Ints || vector == Longs || vector == Singles || vector == Doubles || vector == NativeVector
                ? used : CastCellValue(code, used, type);
        }

        internal static int CastCellValue(byte[] code, int used, int representation)
        {
            if (representation == PeLibrary.ObjectLayouts.ObjectReference || PeLibrary.RuntimeTypeMetadata.IsStorage(representation))
                return used;
            code[used++] = 0xfb;
            code[used++] = 0x17; // Restore the typed reference from eqref.
            return WasmBinary.Signed(code, used, WasmBinary.HeapType(representation));
        }

        // Leave [owner, index] for the array instruction. The owner and its
        // bounds were checked when the alias was created. Wasm arrays cannot
        // resize, and only this emitter constructs location values.
        internal static int AccessElement(byte[] code, int used, int location, int array)
        {
            used = GuardNull(code, used, location);
            used = LoadField(code, used, location, 0);
            code[used++] = 0xfb;
            code[used++] = 0x16; // ref.cast, nonnull
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(array));
            return LoadField(code, used, location, 1);
        }

        // type: StaticByteLocation, or (#232 G1b) WritableByteLocation, which keeps its type.
        internal static int OffsetStaticByte(byte[] code, int used, int location, int offset, int type = StaticByteLocation)
        {
            used = SpanWasm.OpenLocation(code, used, location, type);
            used = LoadField(code, used, location, 0);
            used = LoadField(code, used, location, 1);
            used = Local(code, used, 0x20, offset);
            code[used++] = 0x6a; // native-width byte offset
            used = Gc(code, used, 0, type);
            code[used++] = 0x0b;
            return used;
        }

        internal static int OffsetCharacterElements(byte[] code, int used, int location, int offset, bool back = false)
        {
            if (back)
            {
                // Unsafe.Subtract: the same bounds-checked move by the negated element count. The
                // offset is the consumed operand's spill, so it is overwritten in place.
                used = Const(code, used, 0);
                used = Local(code, used, 0x20, offset);
                code[used++] = 0x6b; // i32.sub
                used = Local(code, used, 0x21, offset);
            }
            used = Local(code, used, 0x20, offset);
            code[used++] = 0x45;
            code[used++] = 0x04;
            used = WasmBinary.ValueType(code, used, CharacterLocation);
            used = Local(code, used, 0x20, location);
            code[used++] = 0x05;

            // #232: a null owner is a native view's byte address (MemoryMarshal.GetReference or span[i] over
            // stackalloc'd chars), moved by two bytes per element, as the CLR's pointer arithmetic is.
            used = LoadField(code, used, location, 0);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04;
            used = WasmBinary.ValueType(code, used, CharacterLocation);
            code[used++] = 0xd0;
            code[used++] = 0x6d; // ref.null eq
            used = LoadField(code, used, location, 1);
            used = Local(code, used, 0x20, offset);
            used = Const(code, used, 1);
            code[used++] = 0x74; // i32.shl
            code[used++] = 0x6a;
            used = Gc(code, used, 0, CharacterLocation);
            code[used++] = 0x05;

            // Keep an adjusted location inside its managed owner, including
            // the one-past position. The wider sum rules out index wrap.
            used = LoadField(code, used, location, 1);
            code[used++] = 0xac; // i64.extend_i32_s
            used = Local(code, used, 0x20, offset);
            code[used++] = 0xac;
            code[used++] = 0x7c;
            used = LoadField(code, used, location, 0);
            used = Gc(code, used, 23, Chars); // array ref.cast
            code[used++] = 0xfb; code[used++] = 0x0f;
            code[used++] = 0xad; // i64.extend_i32_u
            code[used++] = 0x56; // i64.gt_u (also rejects a negative sum)
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x00; code[used++] = 0x0b;

            used = LoadField(code, used, location, 0);
            used = LoadField(code, used, location, 1);
            used = Local(code, used, 0x20, offset);
            code[used++] = 0x6a;
            used = Gc(code, used, 0, CharacterLocation);
            code[used++] = 0x0b; // native owner
            code[used++] = 0x0b;
            return used;
        }

        internal static int OffsetCharacter(byte[] code, int used, int location, int offset)
        {
            used = Local(code, used, 0x20, location);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04;
            used = WasmBinary.ValueType(code, used, CharacterLocation);
            // Null plus zero stays null. A nonzero result is an ownerless byte address.
            used = Local(code, used, 0x20, offset);
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x04;
            used = WasmBinary.ValueType(code, used, CharacterLocation);
            code[used++] = 0xd0;
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(CharacterLocation));
            code[used++] = 0x05;
            code[used++] = 0xd0;
            code[used++] = 0x6d; // ref.null eq
            used = Local(code, used, 0x20, offset);
            used = Gc(code, used, 0, CharacterLocation);
            code[used++] = 0x0b;

            code[used++] = 0x05;
            used = LoadField(code, used, location, 0);
            used = LoadField(code, used, location, 1);
            used = LoadField(code, used, location, 0);
            code[used++] = 0xd1; // An absent owner uses byte units.
            code[used++] = 0x04;
            code[used++] = 0x7f;
            used = Local(code, used, 0x20, offset);
            code[used++] = 0x05;
            used = Local(code, used, 0x20, offset);
            used = Const(code, used, 1);
            code[used++] = 0x75; // i32.shr_s: aligned negative offsets remain negative.
            code[used++] = 0x0b;
            code[used++] = 0x6a;
            used = Gc(code, used, 0, CharacterLocation);
            code[used++] = 0x0b;
            return used;
        }

        internal static int TestCharacterAddress(byte[] code, int used, int location)
        {
            // A character location can also encode a native address as [null, address].
            // The first null test is already on the stack, so never read a null carrier.
            code[used++] = 0x04; code[used++] = 0x7f;
            used = Const(code, used, 1);
            code[used++] = 0x05;
            used = LoadField(code, used, location, 0);
            code[used++] = 0xd1;
            used = LoadField(code, used, location, 1);
            code[used++] = 0x45;
            code[used++] = 0x71;
            code[used++] = 0x0b;
            return used;
        }

        // Four adjacent little-endian bytes (Unsafe.ReadUnaligned<uint>(ref byte)).
        internal static int ReadStaticUInt32(byte[] code, int used, int location)
        {
            for (int i = 0; i < 4; i++)
            {
                used = AccessElement(code, used, location, Bytes);
                if (i != 0)
                {
                    used = Const(code, used, i);
                    code[used++] = 0x6a;
                }
                used = Gc(code, used, 0x0d, Bytes); // array.get_u
                if (i != 0)
                {
                    used = Const(code, used, 8 * i);
                    code[used++] = 0x74; // i32.shl
                    code[used++] = 0x72; // i32.or
                }
            }
            return used;
        }

        // Lane A (Stage 840): eight little-endian bytes of a byte location as an i64, at any alignment.
        internal static int ReadStaticUInt64(byte[] code, int used, int location)
        {
            for (int i = 0; i < 8; i++)
            {
                used = AccessElement(code, used, location, Bytes);
                if (i != 0)
                {
                    used = Const(code, used, i);
                    code[used++] = 0x6a;
                }
                used = Gc(code, used, 0x0d, Bytes); // array.get_u
                code[used++] = 0xad; // i64.extend_i32_u
                if (i != 0)
                {
                    code[used++] = 0x42; code[used++] = (byte)(8 * i); // i64.const 8i (below 64: one LEB byte)
                    code[used++] = 0x86; // i64.shl
                    code[used++] = 0x84; // i64.or
                }
            }
            return used;
        }

        internal static int ReadStaticUInt16(byte[] code, int used, int location)
        {
            // Wasm is little-endian. Read two adjacent bytes at any alignment
            // without making the address a pointer into linear memory.
            used = AccessElement(code, used, location, Bytes);
            used = Gc(code, used, 0x0d, Bytes);
            used = AccessElement(code, used, location, Bytes);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Gc(code, used, 0x0d, Bytes);
            used = Const(code, used, 8);
            code[used++] = 0x74;
            code[used++] = 0x72;
            return used;
        }

        internal static int LoadField(byte[] code, int used, int location, byte field)
        {
            used = Local(code, used, 0x20, location);
            used = Gc(code, used, 2, ObjectLocation); // struct.get
            code[used++] = field;
            return used;
        }
    }
}
