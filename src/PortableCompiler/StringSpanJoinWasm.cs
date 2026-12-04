using static PortableCompiler.BranchWasm;

namespace PortableCompiler
{
    // #232 (swarm G1): String.JoinCore(ReadOnlySpan<char> separator, ReadOnlySpan<string?> values), which every
    // String.Join over strings reaches. CoreLib's body builds the result through `ref Unsafe.Add(ref
    // result._firstChar, n)` and Span<char>(ref char, int), which have no representation here, so the call
    // is lowered (JoinStringSpans) to the same result, following that body:
    //   no values           -> String.Empty
    //   one value           -> that value itself, or String.Empty for null (no copy)
    //   otherwise           -> null values count as empty; the separator goes between every two values;
    //                          a zero total returns String.Empty, any other total one fresh string.
    // As decision 0104's String.Concat(string[]): a total above Int32.MaxValue throws OutOfMemoryException
    // on the CLR and traps (`unreachable`) here; no engine can hold the inputs that would reach it.
    // The values are decision 0213's ReadOnlySpan<string> (owner: string[]'s vector). The separator is any
    // character span, read unit by unit through the native-or-managed path (CharacterSpanSearchWasm.Read).
    internal static class StringSpanJoinWasm
    {
        internal static int Emit(byte[] code, int used, int vector, int values, int separator, int empty,
            int chars, int element, int unit, int index, int total, int position, bool nativeViews)
        {
            code[used++] = 0x02; // block (result String)
            used = WasmBinary.ValueType(code, used, SignatureTypes.String);

            used = SpanWasm.Length(code, used, values);
            code[used++] = 0x45; // i32.eqz
            used = Begin(code, used);
            used = StringWasm.LoadLiteral(code, used, empty, 0, 0);
            code[used++] = 0x0c; code[used++] = 1; // return String.Empty
            code[used++] = 0x0b;

            used = Const(code, used, 0);
            used = Local(code, used, 0x21, index);
            used = SpanWasm.Length(code, used, values);
            used = Const(code, used, 1);
            code[used++] = 0x46; // i32.eq
            used = Begin(code, used);
            used = ElementAt(code, used, vector, values, index);
            code[used++] = 0xd1;
            code[used++] = 0x04; // if (result String): values[0] ?? String.Empty
            used = WasmBinary.ValueType(code, used, SignatureTypes.String);
            used = StringWasm.LoadLiteral(code, used, empty, 0, 0);
            code[used++] = 0x05;
            used = ElementAt(code, used, vector, values, index);
            code[used++] = 0x0b;
            code[used++] = 0x0c; code[used++] = 1;
            code[used++] = 0x0b;

            // First pass: the total in i64, so neither the lengths nor (count - 1) * separator can wrap. A negative
            // separator local is String.Concat(ReadOnlySpan<string>): no separator.
            if (separator < 0) used = WideConst(code, used, 0, 0);
            else
            {
                used = SpanWasm.Length(code, used, values);
                used = Const(code, used, 1);
                code[used++] = 0x6b; // i32.sub
                code[used++] = 0xad; // i64.extend_i32_u
                used = SpanWasm.Length(code, used, separator);
                code[used++] = 0xad;
                code[used++] = 0x7e; // i64.mul
            }
            used = Local(code, used, 0x21, total);
            used = Each(code, used, vector, values, separator, index, element, unit, false, total, chars, position, nativeViews);

            used = Local(code, used, 0x20, total);
            used = WideConst(code, used, int.MaxValue, 0);
            code[used++] = 0x56; // i64.gt_u
            used = Begin(code, used);
            code[used++] = 0x00; // unreachable: the CLR throws OutOfMemoryException
            code[used++] = 0x0b;

            used = Local(code, used, 0x20, total);
            code[used++] = 0x50; // i64.eqz
            used = Begin(code, used);
            used = StringWasm.LoadLiteral(code, used, empty, 0, 0);
            code[used++] = 0x0c; code[used++] = 1;
            code[used++] = 0x0b;

            // Second pass: each non-null value, then the separator unless it was the last value.
            used = Local(code, used, 0x20, total);
            code[used++] = 0xa7; // i32.wrap_i64
            used = Gc(code, used, 7, SignatureTypes.Chars); // array.new_default
            used = Local(code, used, 0x21, chars);
            used = WideConst(code, used, 0, 0);
            used = Local(code, used, 0x21, position);
            used = Each(code, used, vector, values, separator, index, element, unit, true, total, chars, position, nativeViews);

            used = Local(code, used, 0x20, chars);
            used = StringWasm.Wrap(code, used);
            code[used++] = 0x0b; // end result block
            return used;
        }

        // for (index = 0; index < values.Length; index++) { measure or copy values[index] when non-null;
        // when copying and index < values.Length - 1, copy the separator }. The first pass adds only the
        // value lengths; the separators were counted up front.
        private static int Each(byte[] code, int used, int vector, int values, int separator, int index, int element,
            int unit, bool copy, int total, int chars, int position, bool nativeViews)
        {
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40; // block
            code[used++] = 0x03; code[used++] = 0x40; // loop
            used = Local(code, used, 0x20, index);
            used = SpanWasm.Length(code, used, values);
            code[used++] = 0x4f; // i32.ge_u
            code[used++] = 0x0d; code[used++] = 1; // br_if out of the loop

            used = ElementAt(code, used, vector, values, index);
            code[used++] = 0xd1;
            code[used++] = 0x45; // non-null value
            used = Begin(code, used);
            used = ElementAt(code, used, vector, values, index);
            used = StringWasm.Unwrap(code, used);
            used = Local(code, used, 0x21, element);
            if (copy)
            {
                used = Local(code, used, 0x20, chars);
                used = Local(code, used, 0x20, position);
                code[used++] = 0xa7;
                used = Local(code, used, 0x20, element);
                used = Const(code, used, 0);
                used = Local(code, used, 0x20, element);
                code[used++] = 0xfb; code[used++] = 0x0f; // array.len
                used = Gc(code, used, 0x11, SignatureTypes.Chars); // array.copy Char[] <- Char[]
                used = WasmBinary.Unsigned(code, used, WasmBinary.HeapType(SignatureTypes.Chars));
                used = Advance(code, used, position, element);
            }
            else used = Advance(code, used, total, element);
            code[used++] = 0x0b;

            if (copy && separator >= 0)
            {
                // index < values.Length - 1: copy the separator one UTF-16 unit at a time.
                used = Local(code, used, 0x20, index);
                used = SpanWasm.Length(code, used, values);
                used = Const(code, used, 1);
                code[used++] = 0x6b; // i32.sub
                code[used++] = 0x48; // i32.lt_s
                used = Begin(code, used);
                used = Const(code, used, 0);
                used = Local(code, used, 0x21, unit);
                code[used++] = 0x02; code[used++] = 0x40; // block
                code[used++] = 0x03; code[used++] = 0x40; // loop
                used = Local(code, used, 0x20, unit);
                used = SpanWasm.Length(code, used, separator);
                code[used++] = 0x4f; // i32.ge_u
                code[used++] = 0x0d; code[used++] = 1;
                used = Local(code, used, 0x20, chars);
                used = Local(code, used, 0x20, position);
                code[used++] = 0xa7;
                used = Local(code, used, 0x20, unit);
                code[used++] = 0x6a; // i32.add
                used = CharacterSpanSearchWasm.Read(code, used, separator, unit, nativeViews);
                used = Gc(code, used, 0x0e, SignatureTypes.Chars); // array.set
                used = Local(code, used, 0x20, unit);
                used = Const(code, used, 1);
                code[used++] = 0x6a;
                used = Local(code, used, 0x21, unit);
                code[used++] = 0x0c; code[used++] = 0; // continue
                code[used++] = 0x0b; // loop
                code[used++] = 0x0b; // block
                used = Local(code, used, 0x20, position);
                used = SpanWasm.Length(code, used, separator);
                code[used++] = 0xad;
                code[used++] = 0x7c; // i64.add
                used = Local(code, used, 0x21, position);
                code[used++] = 0x0b;
            }

            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0; // continue
            code[used++] = 0x0b; // loop
            code[used++] = 0x0b; // block
            return used;
        }

        private static int Advance(byte[] code, int used, int counter, int element)
        {
            used = Local(code, used, 0x20, counter);
            used = Local(code, used, 0x20, element);
            code[used++] = 0xfb; code[used++] = 0x0f;
            code[used++] = 0xad; // i64.extend_i32_u
            code[used++] = 0x7c; // i64.add
            return Local(code, used, 0x21, counter);
        }

        // [] -> [String or null]: values[index] through the span's owner and start (index < Length).
        private static int ElementAt(byte[] code, int used, int vector, int values, int index)
        {
            used = SpanWasm.CheckedArrayAddress(code, used, vector, values, index);
            return Gc(code, used, 0x0b, vector); // array.get
        }

        private static int Begin(byte[] code, int used)
        {
            code[used++] = 0x04; code[used++] = 0x40;
            return used;
        }
    }
}
