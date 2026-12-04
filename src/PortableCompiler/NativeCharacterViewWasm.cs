using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // A null owner on a non-null view or location denotes linear memory.
    // The offset then holds a byte address instead of an array index.
    // Byte views (#273, NumberBuffer's stackalloc digits) use the same shape with
    // one-byte elements, so their element index is also the byte offset.
    internal static class NativeCharacterViewWasm
    {
        internal static int Create(byte[] code, int used, int pointer, int length, int type = WritableCharacterSpan)
        {
            used = Local(code, used, 0x20, length);
            used = Const(code, used, 0);
            code[used++] = 0x48; // i32.lt_s
            used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.ArgumentOutOfRangeTag);
            used = NullOwner(code, used);
            used = Local(code, used, 0x20, pointer);
            used = Local(code, used, 0x20, length);
            return Gc(code, used, 0, type);
        }

        // shift is log2 of the element size: 0 for bytes, 1 for characters, 2 for Int32.
        internal static int ElementLocation(byte[] code, int used, int view, int index, int shift = 1)
        {
            int location = shift == 0 ? WritableByteLocation : shift == 2 ? Int32Location : CharacterLocation;
            used = OpenAccess(code, used, view, index, location);
            used = NullOwner(code, used);
            used = LinearAddress(code, used, view, index, shift);
            used = Gc(code, used, 0, location);
            code[used++] = 0x05; // else: owning array and element index
            used = SpanWasm.CheckedArrayAddress(code, used, Vector(shift), view, index);
            used = Gc(code, used, 0, location);
            code[used++] = 0x0b;
            return used;
        }

        // #232: [] -> [location]: the location of a non-default view's first element, as
        // MemoryMarshal.GetReference's `ref span._reference` gives. No bounds check: the CLR's reference of an
        // empty span is valid to form and only undefined to dereference. A null owner keeps the view's linear
        // address (native views); otherwise the owner array at the view's start index.
        internal static int FirstLocation(byte[] code, int used, int view, int shift)
        {
            int location = shift == 0 ? WritableByteLocation : shift == 2 ? Int32Location : CharacterLocation;
            used = NullOwnerBranch(code, SpanWasm.LoadField(code, used, view, 0), location);
            used = NullOwner(code, used);
            used = SpanWasm.LoadField(code, used, view, 1);
            used = Gc(code, used, 0, location);
            code[used++] = 0x05; // else: owning array and start index
            used = SpanWasm.LoadField(code, used, view, 0);
            code[used++] = 0xfb;
            code[used++] = 0x16; // ref.cast nonnull
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(Vector(shift)));
            used = SpanWasm.LoadField(code, used, view, 1);
            used = Gc(code, used, 0, location);
            code[used++] = 0x0b;
            return used;
        }

        internal static int Read(byte[] code, int used, int view, int index, int shift = 1)
        {
            used = OpenAccess(code, used, view, index, I32);
            // Reuse the consumed index local to hold the address across the null check.
            used = LinearAddress(code, used, view, index, shift);
            used = Local(code, used, 0x21, index);
            used = LinearMemoryWasm.GuardNull(code, used, index);
            // ldind.u1, ldind.u2 or ldind.i4
            used = LinearMemoryWasm.Load(code, Local(code, used, 0x20, index), shift == 0 ? 0x47 : shift == 2 ? 0x4a : 0x49);
            code[used++] = 0x05;
            used = SpanWasm.CheckedArrayAddress(code, used, Vector(shift), view, index);
            // Int32 elements are unpacked (array.get); bytes and characters are packed (array.get_u).
            used = Gc(code, used, shift == 2 ? 0x0b : 0x0d, Vector(shift));
            code[used++] = 0x0b;
            return used;
        }

        internal static int GuardBase(byte[] code, int used, int view)
        {
            used = SpanWasm.LoadField(code, used, view, 1);
            code[used++] = 0x45;
            return ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.NullTag);
        }

        internal static int GuardExtent(byte[] code, int used, int view, int length)
        {
            // Compare the exclusive end in i64 so neither a wasm32 address
            // rollover nor memory.size == 65,536 pages can wrap a bound.
            used = SpanWasm.LoadField(code, used, view, 1);
            code[used++] = 0xad; // i64.extend_i32_u
            used = Local(code, used, 0x20, length);
            code[used++] = 0xad;
            code[used++] = 0x42; code[used++] = 1;
            code[used++] = 0x86; // i64.shl
            code[used++] = 0x7c; // i64.add
            code[used++] = 0x3f; code[used++] = 0; // memory.size 0
            code[used++] = 0xad;
            code[used++] = 0x42; code[used++] = 16;
            code[used++] = 0x86;
            code[used++] = 0x56; // i64.gt_u
            code[used++] = 0x04; code[used++] = 0x40; code[used++] = 0x00; code[used++] = 0x0b;
            return used;
        }

        // The caller has verified that this is a native descriptor and
        // established its non-null base and element bounds.
        internal static int ReadWithinSpan(byte[] code, int used, int view, int index, int shift = 1) =>
            LinearMemoryWasm.Load(code, LinearAddress(code, used, view, index, shift), shift == 2 ? 0x4a : 0x49);

        internal static int ReadLocation(byte[] code, int used, int location)
        {
            used = OpenLocation(code, used, location, I32);
            used = LinearMemoryWasm.Load(code, used, 0x49);
            code[used++] = 0x05;
            used = ManagedLocationWasm.AccessElement(code, used, location, Chars);
            used = Gc(code, used, 0x0d, Chars);
            code[used++] = 0x0b;
            return used;
        }

        // ReadUnaligned<uint>(ref As<char, byte>(ref c)): the unit at the location and the next one, low unit first
        // (little-endian), as the CLR reads them from memory. A native view is one 4-byte load at its address; a
        // managed location reads its Chars owner at index and index + 1, which must both lie in the array (the CLR
        // callers, such as Ordinal.EqualsIgnoreCase_Scalar, read pairs only while two units remain).
        internal static int ReadPair(byte[] code, int used, int location)
        {
            used = OpenLocation(code, used, location, I32);
            used = LinearMemoryWasm.Load(code, used, 0x4b); // ldind.u4
            code[used++] = 0x05;
            used = ManagedLocationWasm.AccessElement(code, used, location, Chars);
            used = Gc(code, used, 0x0d, Chars); // array.get_u: the first unit
            used = ManagedLocationWasm.AccessElement(code, used, location, Chars);
            used = Const(code, used, 1);
            code[used++] = 0x6a; // i32.add
            used = Gc(code, used, 0x0d, Chars); // the second unit
            used = Const(code, used, 16);
            code[used++] = 0x74; // i32.shl
            code[used++] = 0x72; // i32.or
            code[used++] = 0x0b;
            return used;
        }

        // A byte or Int32 location read or write: linear memory for a null owner, otherwise the existing
        // array-backed access, which the caller emits between Open/Else and End.
        internal static int OpenByteLocation(byte[] code, int used, int location, int type) =>
            OpenLocation(code, used, location, type);

        internal static int WriteLocation(byte[] code, int used, int location, int value)
        {
            used = OpenLocation(code, used, location, Void);
            used = LinearMemoryWasm.Store(code, Local(code, used, 0x20, value), 0x53);
            code[used++] = 0x05;
            used = ManagedLocationWasm.AccessElement(code, used, location, Chars);
            used = Gc(code, Local(code, used, 0x20, value), 0x0e, Chars);
            code[used++] = 0x0b;
            return used;
        }

        // #232 (G1b): a native pointer as a `ref byte` or `ref int` (`type`): (null owner, byte address).
        internal static int NativeByteLocation(byte[] code, int used, int pointer, int type = WritableByteLocation)
        {
            used = NullOwner(code, used);
            used = Local(code, used, 0x20, pointer);
            return Gc(code, used, 0, type); // struct.new
        }

        // #232 (G1b): Unsafe.WriteUnaligned<ushort|uint>(ref byte, value), `width` bytes little-endian. A native location
        // stores to linear memory (address 0 throws NullReferenceException); a managed one writes the owner's bytes, and
        // a write past the owner traps (the CLR's would corrupt memory). Without native views every location is managed.
        internal static int WriteUnalignedBytes(byte[] code, int used, bool nativeViews, int location, int value, int width)
        {
            if (nativeViews)
            {
                used = OpenLocation(code, used, location, Void);
                used = LinearMemoryWasm.Store(code, Local(code, used, 0x20, value), width == 2 ? 0x53 : 0x54);
                code[used++] = 0x05;
            }
            for (int index = 0; index < width; index++)
            {
                used = ManagedLocationWasm.AccessElement(code, used, location, Bytes);
                if (index != 0)
                {
                    used = Const(code, used, index);
                    code[used++] = 0x6a; // i32.add
                }
                used = Local(code, used, 0x20, value);
                if (index != 0)
                {
                    used = Const(code, used, index * 8);
                    code[used++] = 0x76; // i32.shr_u
                }
                used = Gc(code, used, 0x0e, Bytes); // array.set keeps the low byte
            }
            if (nativeViews) code[used++] = 0x0b;
            return used;
        }

        private static int OpenAccess(byte[] code, int used, int view, int index, int type)
        {
            used = SpanWasm.CheckIndex(code, used, view, index);
            return NullOwnerBranch(code, SpanWasm.LoadField(code, used, view, 0), type);
        }

        private static int OpenLocation(byte[] code, int used, int location, int type)
        {
            used = GuardNull(code, used, location);
            used = NullOwnerBranch(code, ManagedLocationWasm.LoadField(code, used, location, 0), type);
            used = ManagedLocationWasm.LoadField(code, used, location, 1);
            code[used++] = 0x45; // i32.eqz
            used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.NullTag);
            return ManagedLocationWasm.LoadField(code, used, location, 1);
        }

        private static int NullOwnerBranch(byte[] code, int used, int type)
        {
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; // if
            if (type != Void) return WasmBinary.ValueType(code, used, type);
            code[used++] = 0x40;
            return used;
        }

        private static int Vector(int shift) => shift == 0 ? Bytes : shift == 2 ? Ints : Chars;

        private static int NullOwner(byte[] code, int used)
        {
            code[used++] = 0xd0; // ref.null eq
            code[used++] = 0x6d;
            return used;
        }

        internal static int LinearAddress(byte[] code, int used, int view, int index, int shift = 1)
        {
            used = SpanWasm.LoadField(code, used, view, 1);
            used = Local(code, used, 0x20, index);
            if (shift != 0)
            {
                used = Const(code, used, shift);
                code[used++] = 0x74; // i32.shl
            }
            code[used++] = 0x6a; // i32.add
            return used;
        }
    }
}
