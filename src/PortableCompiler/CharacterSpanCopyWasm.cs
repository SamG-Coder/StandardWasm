using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Copies a character or (#273) Int32 span into a writable span of the same element type.
    // shift is log2 of the element size: 1 for characters, 2 for Int32.
    internal static class CharacterSpanCopyWasm
    {
        internal const int Capacity = 512;

        // tryCopy (Stage 621, Span<T>.TryCopyTo): a source longer than the destination copies nothing and
        // leaves 0 on the stack; otherwise the copy runs and leaves 1. Without it the shortfall throws
        // ArgumentException, as CopyTo does.
        internal static int Copy(byte[] code, int used, int source, int destination, int length, int index, bool nativeViews,
            int shift = 1, bool tryCopy = false)
        {
            int vector = shift == 2 ? Ints : Chars;
            used = SpanWasm.Length(code, used, source);
            used = Local(code, used, 0x22, length);
            used = SpanWasm.Length(code, used, destination);
            code[used++] = 0x4b; // Source must fit in destination.
            if (tryCopy)
            {
                code[used++] = 0x45; // fits
                code[used++] = 0x04; code[used++] = 0x7f; // if (result i32)
            }
            else used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.ArgumentTag);
            used = Local(code, used, 0x20, length);
            code[used++] = 0x04; code[used++] = 0x40; // Empty copies need no backing owner.
            if (nativeViews)
            {
                used = SpanWasm.LoadField(code, used, source, 0);
                code[used++] = 0xd1;
                code[used++] = 0x04; code[used++] = 0x40;
                used = SpanWasm.LoadField(code, used, destination, 0);
                code[used++] = 0xd1;
                code[used++] = 0x04; code[used++] = 0x40;
                used = NativeCharacterViewWasm.GuardBase(code, used, source);
                used = NativeCharacterViewWasm.GuardBase(code, used, destination);
                used = SpanWasm.LoadField(code, used, destination, 1);
                used = SpanWasm.LoadField(code, used, source, 1);
                used = Local(code, used, 0x20, length);
                used = Const(code, used, shift);
                code[used++] = 0x74; // element bytes
                code[used++] = 0xfc; code[used++] = 0x0a; code[used++] = 0; code[used++] = 0; // memory.copy
                code[used++] = 0x05;
                used = MixedCopy(code, used, source, destination, length, index, true, shift);
                code[used++] = 0x0b;
                code[used++] = 0x05;
                used = SpanWasm.LoadField(code, used, destination, 0);
                code[used++] = 0xd1;
                code[used++] = 0x04; code[used++] = 0x40;
                used = MixedCopy(code, used, source, destination, length, index, false, shift);
                code[used++] = 0x05;
            }
            used = ArrayBase(code, used, destination, vector);
            used = ArrayBase(code, used, source, vector);
            used = Local(code, used, 0x20, length);
            used = Gc(code, used, 0x11, vector); // array.copy preserves overlap.
            used = WasmBinary.Unsigned(code, used, WasmBinary.HeapType(vector));
            if (nativeViews) { code[used++] = 0x0b; code[used++] = 0x0b; }
            code[used++] = 0x0b;
            if (tryCopy)
            {
                used = Const(code, used, 1);
                code[used++] = 0x05; // else: too short, nothing copied
                used = Const(code, used, 0);
                code[used++] = 0x0b;
            }
            return used;
        }

        private static int MixedCopy(byte[] code, int used, int source, int destination, int length, int index, bool nativeSource,
            int shift)
        {
            int vector = shift == 2 ? Ints : Chars;
            // The address spaces are disjoint, so the copy can run forward.
            int nativeView = nativeSource ? source : destination;
            used = NativeCharacterViewWasm.GuardBase(code, used, nativeView);
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40;
            code[used++] = 0x03; code[used++] = 0x40;
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, length);
            code[used++] = 0x46;
            code[used++] = 0x0d; code[used++] = 1;
            if (nativeSource)
            {
                used = SpanWasm.CheckedArrayAddress(code, used, vector, destination, index);
                used = NativeCharacterViewWasm.ReadWithinSpan(code, used, source, index, shift);
                used = Gc(code, used, 0x0e, vector); // array.set
            }
            else
            {
                used = NativeCharacterViewWasm.LinearAddress(code, used, destination, index, shift);
                used = SpanWasm.CheckedArrayAddress(code, used, vector, source, index);
                used = Gc(code, used, shift == 2 ? 0x0b : 0x0d, vector); // array.get or array.get_u
                used = LinearMemoryWasm.Store(code, used, shift == 2 ? 0x54 : 0x53); // stind.i4 or stind.i2
            }
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; code[used++] = 0x0b;
            return used;
        }

        private static int ArrayBase(byte[] code, int used, int span, int vector)
        {
            used = SpanWasm.LoadField(code, used, span, 0);
            code[used++] = 0xfb; code[used++] = 0x16;
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(vector));
            return SpanWasm.LoadField(code, used, span, 1);
        }
    }
}
