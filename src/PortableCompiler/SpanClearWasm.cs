using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0182: Span<T>.Clear() on a writable primitive span, [view] -> [].
    // Clear only reads the descriptor, so `ldloca span; call Clear` loads the local's descriptor,
    // as get_Length does. The clear then writes to the backing storage that every copy of the
    // descriptor shares.
    // - A default (null) descriptor is empty, so Clear does nothing, as on the CLR.
    // - A managed owner is cleared with array.fill over [offset, offset + length). Each descriptor
    //   was checked against its owner's bounds when it was created or sliced.
    // - With native views (#273), a null owner marks linear memory. The offset is then a byte
    //   address, and the clear is a memory.fill of length << shift bytes. An invalid pointer
    //   faults, as it does in the CLR's SpanHelpers.ClearWithoutReferences.
    // Clear never throws on the CLR, so the record carries no exception tags.
    internal static class SpanClearWasm
    {
        internal const int Capacity = 96;

        internal static bool Supports(int type) =>
            type == WritableByteSpan || type == WritableCharacterSpan || type == WritableInt32Span;

        internal static int Emit(byte[] code, int used, int type, int view, bool nativeViews)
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
                used = SpanWasm.LoadField(code, used, view, 1); // byte address
                used = Const(code, used, 0);
                used = SpanWasm.LoadField(code, used, view, 2);
                int shift = ElementShift(type);
                if (shift != 0)
                {
                    used = Const(code, used, shift);
                    code[used++] = 0x74; // i32.shl: elements to bytes
                }
                code[used++] = 0xfc; code[used++] = 0x0b; code[used++] = 0; // memory.fill
                code[used++] = 0x05; // else: an owning array
            }
            used = SpanWasm.LoadField(code, used, view, 0);
            code[used++] = 0xfb;
            code[used++] = 0x16; // ref.cast nonnull
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(vector));
            used = SpanWasm.LoadField(code, used, view, 1);
            used = Const(code, used, 0);
            used = SpanWasm.LoadField(code, used, view, 2);
            used = Gc(code, used, 0x10, vector); // array.fill
            if (nativeViews) code[used++] = 0x0b;
            code[used++] = 0x0b;
            return used;
        }
    }
}
