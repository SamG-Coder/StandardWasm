using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Swarm G1 (#329): Span<T>.Fill(T) on a writable primitive span, [view, value] -> [].
    // CoreLib calls it as `ldloca span; <value>; call Span<T>::Fill(!0)` in Array.Fill<T> and
    // StringBuilder.Append(char, int). Fill only reads the descriptor, as Clear does (decision 0182),
    // and writes the backing storage every copy of the descriptor shares.
    // - A default (null) descriptor is empty, so Fill does nothing, as on the CLR.
    // - A managed owner is filled with array.fill over [offset, offset + length). A packed i8/i16
    //   array keeps the value's low bits, as the CLR's byte/char/bool element store does.
    // - With native views (#273), a null owner marks linear memory and the offset is a byte address.
    //   A byte or bool view is one memory.fill. A char or int view stores the value element by element,
    //   since memory.fill only repeats one byte. An invalid pointer faults, as SpanHelpers.Fill does.
    // Fill never throws on the CLR, so the record carries no exception tags.
    internal static class SpanFillWasm
    {
        internal const int Capacity = 160;

        internal static bool Supports(int type) => SpanClearWasm.Supports(type);

        // counter: a free I32 local for the native element loop.
        internal static int Emit(byte[] code, int used, int type, int view, int value, int counter, bool nativeViews)
        {
            int vector = type == WritableByteSpan ? Bytes : type == WritableInt32Span ? Ints : Chars;
            used = Local(code, used, 0x20, view);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x04; code[used++] = 0x40; // if: a non-default descriptor
            if (nativeViews)
            {
                used = SpanWasm.LoadField(code, used, view, 0);
                code[used++] = 0xd1; // ref.is_null: a linear-memory view
                code[used++] = 0x04; code[used++] = 0x40;
                if (type == WritableByteSpan)
                {
                    used = SpanWasm.LoadField(code, used, view, 1); // byte address
                    used = Local(code, used, 0x20, value);
                    used = SpanWasm.LoadField(code, used, view, 2);
                    code[used++] = 0xfc; code[used++] = 0x0b; code[used++] = 0; // memory.fill
                }
                else used = NativeElements(code, used, type, view, value, counter);
                code[used++] = 0x05; // else: an owning array
            }
            used = SpanWasm.LoadField(code, used, view, 0);
            code[used++] = 0xfb;
            code[used++] = 0x16; // ref.cast nonnull
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(vector));
            used = SpanWasm.LoadField(code, used, view, 1);
            used = Local(code, used, 0x20, value);
            used = SpanWasm.LoadField(code, used, view, 2);
            used = Gc(code, used, 0x10, vector); // array.fill
            if (nativeViews) code[used++] = 0x0b;
            code[used++] = 0x0b;
            return used;
        }

        // for (counter = 0; counter < length; counter++) store(address + (counter << shift), value)
        private static int NativeElements(byte[] code, int used, int type, int view, int value, int counter)
        {
            int shift = ElementShift(type);
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, counter);
            code[used++] = 0x02; code[used++] = 0x40; // block
            code[used++] = 0x03; code[used++] = 0x40; // loop
            used = Local(code, used, 0x20, counter);
            used = SpanWasm.LoadField(code, used, view, 2);
            code[used++] = 0x4e; // i32.ge_s: the length is never negative
            code[used++] = 0x0d; code[used++] = 1; // br_if out of the block
            used = SpanWasm.LoadField(code, used, view, 1);
            used = Local(code, used, 0x20, counter);
            used = Const(code, used, shift);
            code[used++] = 0x74; // i32.shl
            code[used++] = 0x6a; // i32.add
            used = Local(code, used, 0x20, value);
            // i32.store16 (align 2^1) for char, i32.store (align 2^2) for int; offset 0.
            code[used++] = shift == 1 ? (byte)0x3b : (byte)0x36;
            code[used++] = (byte)shift;
            code[used++] = 0;
            used = Local(code, used, 0x20, counter);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, counter);
            code[used++] = 0x0c; code[used++] = 0; // br to the loop
            code[used++] = 0x0b; // end loop
            code[used++] = 0x0b; // end block
            return used;
        }
    }
}
