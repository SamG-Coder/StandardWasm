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
        // SequenceCompareTo returns an int like SpanHelpers.SequenceCompareTo(ref char, ...): the first differing
        // units' difference (char.CompareTo is this - value), else the length difference.
        // IndexOf (#232, String.MakeSeparatorList's string separators) returns the first start of the right view
        // inside the left one, 0 for an empty right view and -1 when it never occurs, as
        // SpanHelpers.IndexOf(ref char, int, ref char, int) does with ordinal UTF-16 comparison.
        // IndexOfAny (#232) returns the first index of the left view whose unit occurs in the right view, or -1 (an
        // empty right view never matches), as MemoryExtensions.IndexOfAny<char>(span, values) does.
        internal const int SequenceEqual = 0, StartsWith = 1, EndsWith = 2, SequenceCompareTo = 3, IndexOf = 4, IndexOfAny = 5;
        internal const int Capacity = 768; // the ordinal mode reads each view twice

        // result is the candidate start, index the offset inside the right view, and length the left
        // view's index result + index.
        private static int Substring(byte[] code, int used, int left, int right, int result, int length, int index, bool nativeViews)
        {
            used = Local(code, Const(code, used, 0), 0x21, result);
            code[used++] = 0x02; code[used++] = 0x40; // done
            used = SpanWasm.Length(code, used, right);
            code[used++] = 0x45; // i32.eqz: an empty value occurs at 0
            code[used++] = 0x0d; code[used++] = 0;
            code[used++] = 0x03; code[used++] = 0x40; // candidates
            used = Local(code, used, 0x20, result);
            used = SpanWasm.Length(code, used, left);
            used = SpanWasm.Length(code, used, right);
            code[used++] = 0x6b; // i32.sub: the last start, negative when the value is longer
            code[used++] = 0x4a; // i32.gt_s
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, Const(code, used, -1), 0x21, result);
            code[used++] = 0x0c; code[used++] = 2; // out of done
            code[used++] = 0x0b;
            used = Local(code, Const(code, used, 0), 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40; // mismatch
            code[used++] = 0x03; code[used++] = 0x40; // units
            used = Local(code, used, 0x20, index);
            used = SpanWasm.Length(code, used, right);
            code[used++] = 0x46; // i32.eq: every unit matched at result
            code[used++] = 0x0d; code[used++] = 3; // out of done
            used = Local(code, used, 0x20, result);
            used = Local(code, used, 0x20, index);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, length);
            used = CharacterSpanSearchWasm.Read(code, used, left, length, nativeViews);
            used = CharacterSpanSearchWasm.Read(code, used, right, index, nativeViews);
            code[used++] = 0x47; // i32.ne
            code[used++] = 0x0d; code[used++] = 1; // out of units: try the next start
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; // units
            code[used++] = 0x0b; // mismatch
            used = Local(code, used, 0x20, result);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, result);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; // candidates
            code[used++] = 0x0b; // done
            return used;
        }

        private static int Ordinal(byte[] code, int used, int left, int right, int result, int length, int index, bool nativeViews)
        {
            // result = left.Length - right.Length; length = the shorter length.
            used = SpanWasm.Length(code, used, left);
            used = SpanWasm.Length(code, used, right);
            code[used++] = 0x6b; // i32.sub
            used = Local(code, used, 0x22, result);
            used = Const(code, used, 0);
            code[used++] = 0x48; // i32.lt_s
            code[used++] = 0x04; code[used++] = 0x7f; // if (result i32)
            used = SpanWasm.Length(code, used, left);
            code[used++] = 0x05;
            used = SpanWasm.Length(code, used, right);
            code[used++] = 0x0b;
            used = Local(code, used, 0x21, length);
            used = Local(code, Const(code, used, 0), 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40; // done
            code[used++] = 0x03; code[used++] = 0x40; // loop
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, length);
            code[used++] = 0x46; // i32.eq: equal prefix, keep the length difference
            code[used++] = 0x0d; code[used++] = 1;
            used = CharacterSpanSearchWasm.Read(code, used, left, index, nativeViews);
            used = CharacterSpanSearchWasm.Read(code, used, right, index, nativeViews);
            code[used++] = 0x47; // i32.ne
            code[used++] = 0x04; code[used++] = 0x40;
            // The first differing units: their difference (reads have no side effects, so read again).
            used = CharacterSpanSearchWasm.Read(code, used, left, index, nativeViews);
            used = CharacterSpanSearchWasm.Read(code, used, right, index, nativeViews);
            code[used++] = 0x6b; // i32.sub
            used = Local(code, used, 0x21, result);
            code[used++] = 0x0c; code[used++] = 2; // out of done
            code[used++] = 0x0b;
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; // loop
            code[used++] = 0x0b; // done
            return used;
        }

        // #232: for (index over left) for (inner over right) if (left[index] == right[inner]) return index; return -1.
        private static int AnyOf(byte[] code, int used, int left, int right, int result, int index, int inner, bool nativeViews)
        {
            used = Local(code, Const(code, used, -1), 0x21, result);
            used = Local(code, Const(code, used, 0), 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40; // done
            code[used++] = 0x03; code[used++] = 0x40; // outer
            used = Local(code, used, 0x20, index);
            used = SpanWasm.Length(code, used, left);
            code[used++] = 0x4f; // i32.ge_u
            code[used++] = 0x0d; code[used++] = 1; // out of done
            used = Local(code, Const(code, used, 0), 0x21, inner);
            code[used++] = 0x02; code[used++] = 0x40; // next
            code[used++] = 0x03; code[used++] = 0x40; // inner
            used = Local(code, used, 0x20, inner);
            used = SpanWasm.Length(code, used, right);
            code[used++] = 0x4f;
            code[used++] = 0x0d; code[used++] = 1; // out of next
            used = CharacterSpanSearchWasm.Read(code, used, left, index, nativeViews);
            used = CharacterSpanSearchWasm.Read(code, used, right, inner, nativeViews);
            code[used++] = 0x46; // i32.eq
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, Local(code, used, 0x20, index), 0x21, result);
            code[used++] = 0x0c; code[used++] = 4; // out of done
            code[used++] = 0x0b;
            used = Local(code, used, 0x20, inner);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, inner);
            code[used++] = 0x0c; code[used++] = 0; // inner continue
            code[used++] = 0x0b; // inner loop
            code[used++] = 0x0b; // next
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0; // outer continue
            code[used++] = 0x0b; // outer loop
            code[used++] = 0x0b; // done
            return used;
        }

        internal static int Compare(byte[] code, int used, int left, int right, int result, int length, int index,
            bool nativeViews, int mode, int inner = -1)
        {
            if (mode == IndexOfAny) return AnyOf(code, used, left, right, result, index, inner, nativeViews);
            if (mode == SequenceCompareTo) return Ordinal(code, used, left, right, result, length, index, nativeViews);
            if (mode == IndexOf) return Substring(code, used, left, right, result, length, index, nativeViews);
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
