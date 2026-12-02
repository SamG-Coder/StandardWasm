using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #273: MemoryExtensions.SequenceEqual, StartsWith and EndsWith over two char spans
    // (CompareCharacterSpans), as CoreLib's Type.FilterNameImpl tests a name prefix. The generic
    // bodies would reach SpanHelpers.SequenceEqual<T>, whose IEquatable<T> path is a constrained call.
    // Ordinal UTF-16 comparison is exactly what those overloads do for char.
    //
    // StartsWith narrows the left view to its first right.Length units and EndsWith to its last, so
    // all three compare two views of equal length. A shorter left view (or, for SequenceEqual, a
    // different length) gives false without reading. Either view may be native (a null owner over
    // linear memory) or managed.
    internal static class CharacterSpanCompareWasm
    {
        internal const int SequenceEqual = 0, StartsWith = 1, EndsWith = 2;
        internal const int Capacity = 320;

        internal static int Compare(byte[] code, int used, int left, int right, int result, int length, int index,
            bool nativeViews, int mode)
        {
            used = Local(code, Const(code, used, 0), 0x21, result);
            used = Local(code, SpanWasm.Length(code, used, right), 0x22, length);
            used = SpanWasm.Length(code, used, left);
            code[used++] = mode == SequenceEqual ? (byte)0x46 : (byte)0x4d; // i32.eq or i32.le_u
            code[used++] = 0x04; code[used++] = 0x40; // comparable lengths
            if (mode == StartsWith)
            {
                used = Local(code, Const(code, used, 0), 0x21, index);
                used = SpanWasm.Slice(code, used, CharacterSpan, left, index, length, nativeViews);
                used = Local(code, used, 0x21, left);
            }
            else if (mode == EndsWith)
            {
                used = SpanWasm.Length(code, used, left);
                used = Local(code, used, 0x20, length);
                code[used++] = 0x6b; // left.Length - right.Length
                used = Local(code, used, 0x21, index);
                used = SpanWasm.Slice(code, used, CharacterSpan, left, index, -1, nativeViews);
                used = Local(code, used, 0x21, left);
            }
            used = Local(code, Const(code, used, 0), 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40; // differs
            code[used++] = 0x03; code[used++] = 0x40; // loop
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, length);
            code[used++] = 0x46; // i32.eq: every unit matched
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, Const(code, used, 1), 0x21, result);
            code[used++] = 0x0c; code[used++] = 2; // out of the differs block
            code[used++] = 0x0b;
            used = CharacterSpanSearchWasm.Read(code, used, left, index, nativeViews);
            used = CharacterSpanSearchWasm.Read(code, used, right, index, nativeViews);
            code[used++] = 0x47; // i32.ne
            code[used++] = 0x0d; code[used++] = 1; // a differing unit
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; // loop
            code[used++] = 0x0b; // differs
            code[used++] = 0x0b; // comparable lengths
            return used;
        }
    }
}
