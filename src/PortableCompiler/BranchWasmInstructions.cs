using static PortableCompiler.BranchIl;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // BranchWasm, instruction writers: constants, locals, GC prefixes, numeric opcodes, slot
    // normalization and the null and array-index guards the emitter shares.
    internal static partial class BranchWasm
    {
        internal static int GuardNull(byte[] code, int used, int reference, int tag = ExceptionTagsWasm.NullTag)
        {
            used = Local(code, used, 0x20, reference);
            code[used++] = 0xd1; // ref.is_null
            return ExceptionTagsWasm.ThrowIf(code, used, tag);
        }

        internal static int GuardArrayIndex(byte[] code, int used, int reference, int index, bool wrapped)
        {
            // A managed null check precedes this helper, even for negative indices.
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, reference);
            if (wrapped) used = StringWasm.Unwrap(code, used);
            code[used++] = 0xfb;
            code[used++] = 0x0f; // array.len
            // An unsigned comparison rejects negative indices and indices at or above length.
            code[used++] = 0x4f;
            return ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.IndexTag);
        }

        internal static byte NumericOpcode(int instruction, int type) =>
            (byte)(type == I64 ? instruction + (IsComparison(instruction) ? 0x0b : 0x12) : instruction);

        internal static int IsMinAndMinusOne(byte[] code, int used, int type, int left, int right)
        {
            used = Local(code, used, 0x20, left);
            used = type == I64 ? WideConst(code, used, 0, int.MinValue) : Const(code, used, int.MinValue);
            code[used++] = NumericOpcode(0x46, type);
            used = Local(code, used, 0x20, right);
            used = type == I64 ? WideConst(code, used, -1, -1) : Const(code, used, -1);
            code[used++] = NumericOpcode(0x46, type);
            code[used++] = 0x71; // i32.and
            return used;
        }

        internal static int NormalizeSlot(byte[] code, int used, int type)
        {
            if (type == Signed8 || type == Signed16)
                code[used++] = type == Signed8 ? (byte)0xc0 : (byte)0xc1; // i32.extend8_s / extend16_s
            else if (IsNarrow(type))
            {
                used = Const(code, used, type == Unsigned8 ? 255 : 65535);
                code[used++] = 0x71; // i32.and
            }
            return used;
        }

        private static int CastThunk(byte[] code, int used, byte type)
        {
            code[used++] = 0xfb;
            code[used++] = 22; // ref.cast from the shared table's funcref
            code[used++] = type;
            return used;
        }

        internal static int Gc(byte[] code, int used, int instruction, int type)
        {
            code[used++] = 0xfb;
            code[used++] = (byte)instruction;
            return WasmBinary.Unsigned(code, used, WasmBinary.HeapType(type));
        }

        internal static int Const(byte[] code, int used, int value)
        {
            code[used++] = 0x41;
            return WasmBinary.Signed(code, used, value);
        }

        internal static int WideConst(byte[] code, int used, int low, int high)
        {
            code[used++] = 0x42;
            return WasmBinary.Signed64(code, used, low, high);
        }

        internal static int Local(byte[] code, int used, byte instruction, int local)
        {
            code[used++] = instruction;
            return WasmBinary.Unsigned(code, used, local);
        }

        // Decision 0217: the class layout of CoreLib's System.EventArgs (the root every EventArgs subclass extends), or 0.
        internal static int EventArgsClass(int[] objects)
        {
            for (int type = FirstClass; type - FirstClass < objects[0]; type++)
                if (DerivesFromEventArgs(objects, type) && !DerivesFromEventArgs(objects, Parent(objects, type))) return type;
            return 0;
        }

        // stind.i4 or stind.i1 of `source` through an Int32Location or WritableByteLocation `address`. With native
        // views (#273) a null owner is a native byte or Int32 view's location, stored in linear memory; otherwise the
        // cell's owner array is written (StoreIndirect, and FormatDecimalIntoSpan's charsWritten).
        internal static int StoreNarrowCell(byte[] code, int used, bool nativeViews, int bodyStart, int address, int source, int type,
            ValueFieldProjections projections)
        {
            bool ints = type == Int32Location;
            if (!nativeViews) return ValueFieldProjectionWasm.Write(code, used, bodyStart, address, source, ints ? Ints : Bytes, type, projections);
            used = NativeCharacterViewWasm.OpenByteLocation(code, used, address, Void);
            used = LinearMemoryWasm.Store(code, Local(code, used, 0x20, source), ints ? 0x54 : 0x52); // stind.i4 or stind.i1
            code[used++] = 0x05;
            used = ValueFieldProjectionWasm.Write(code, used, bodyStart, address, source, ints ? Ints : Bytes, type, projections);
            code[used++] = 0x0b;
            return used;
        }
    }
}
