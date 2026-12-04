using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #232 (int formatting): CoreLib's integer digit writers into a span,
    // - `Number.TryUInt32ToDecStr<char>(uint value, Span<char> destination, out int charsWritten)` and its ulong twin,
    //   which Int32/UInt32/Int64/UInt64.TryFormat call for a non-negative value and an empty format;
    // - `Number.TryInt32ToHexStr<char>(int value, char hexBase, int digits, Span<char> destination, out int charsWritten)`
    //   and its long twin, behind the "X"/"x" formats.
    // StringBuilder.Append(int), interpolation and TryFormat reach them. Their bodies pin
    // `MemoryMarshal.GetReference(destination)` and write the digits through the pointer from a managed callee
    // (UInt32ToDecChars, Int32ToHexChars), which this target cannot lend a managed array to.
    //
    // Each call lowers to its method's own contract (FormatDecimalIntoSpan, FormatHexIntoSpan): the text is built, then
    // copied to destination[0..n) when n fits, with charsWritten = n and the result true; otherwise nothing is written
    // to destination, charsWritten = 0 and the result is false, as the CLR bodies do.
    // - Decimal text is decision 0104's invariant digit loop (EnumFormattingWasm.FormatDecimal).
    // - Hex text has n = max(digits, the hex digit count of the value as unsigned), with digits clamped to at least 1,
    //   written from the end: nibble + '0' below 10, nibble + hexBase otherwise (Int32ToHexChars).
    // Only the UTF-16 instantiation is lowered; TChar = byte (IUtf8SpanFormattable) keeps its body and diagnostic.
    internal static class IntegerSpanFormatting
    {
        // Record operand: the value's width.
        internal const int Narrow = 0, Wide = 1;
        // Identify results: 0, or one of these plus the operand.
        internal const int DecimalWriter = 1, HexWriter = 3, PaddedDecimalWriter = 5;
        // FormatDecimalIntoSpan's extra for the padded form.
        internal const int Padded = 1;
        internal const int Capacity = EnumFormattingWasm.Capacity + CharacterSpanCopyWasm.Capacity + 96;
        internal const int HexCapacity = CharacterSpanCopyWasm.Capacity + 192;

        // For a MethodSpec whose target is CoreLib's System.Number::TryUInt32ToDecStr or TryUInt64ToDecStr
        // (`bool <TChar>(uint32|uint64, Span<!!0>, int32&)`): DecimalWriter + operand. For TryInt32ToHexStr or
        // TryInt64ToHexStr (`bool <TChar>(int32|int64, char, int32, Span<!!0>, int32&)`): HexWriter + operand. Otherwise 0.
        internal static int Identify(byte[] image, int[] layout, int[] heaps, int[] counts, int[] spec)
        {
            int target = spec[MethodSpecifications.Target];
            if ((target & 1) != 0) return 0; // CoreLib calls its own MethodDef.
            int row = target >> 1;
            if (row < 1 || row > counts[6] || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return 0;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            int writer = MatchesAscii(image, heaps, name, "TryUInt32ToDecStr") ? DecimalWriter + Narrow :
                MatchesAscii(image, heaps, name, "TryUInt64ToDecStr") ? DecimalWriter + Wide :
                MatchesAscii(image, heaps, name, "TryInt32ToHexStr") ? HexWriter + Narrow :
                MatchesAscii(image, heaps, name, "TryInt64ToHexStr") ? HexWriter + Wide : 0;
            if (writer == 0) return 0;
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]);
            int declaring = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (first < 0 || declaring < 1 ||
                !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, declaring, "System", "Number")) return 0;
            bool hex = writer >= HexWriter, wide = writer - (hex ? HexWriter : DecimalWriter) == Wide;
            // #232 (G1b): the precision overload `bool <TChar>(uint32|uint64, int32 digits, Span<!!0>, int32&)` ("D2" and
            // friends): the same decimal text, zero-padded on the left to at least `digits` characters.
            bool padded = false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || !Fits((uint)blob, 1, (uint)heaps[1])) return 0;
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, heaps[0] + heaps[1], next);
            int at = next[0], end = at + size;
            // 10 01 (03|05) 02: generic, one type parameter, three or five parameters, returns bool. Then the value
            // (u4/u8 for decimal, i4/i8 for hex), for hex `char hexBase, int32 digits`, then
            // 15 11 <Span`1> 01 1e 00 (Span<!!0>) and 10 08 (int32&).
            int value = hex ? (wide ? 0x0a : 0x08) : (wide ? 0x0b : 0x09);
            if (!hex && size >= 14 && image[at + 2] == 4 && image[at + 5] == 0x08) padded = true;
            if (size < 13 || end > heaps[0] + heaps[1] || image[at] != 0x10 || image[at + 1] != 1 ||
                image[at + 2] != (hex ? 5 : padded ? 4 : 3) || image[at + 3] != 0x02 || image[at + 4] != value) return 0;
            at += padded ? 6 : 5;
            if (hex)
            {
                if (at + 2 > end || image[at] != 0x03 || image[at + 1] != 0x08) return 0;
                at += 2;
            }
            if (at + 2 > end || image[at] != 0x15 || image[at + 1] != 0x11) return 0;
            int span = CompressedUnsigned(image, at + 2, end, next);
            at = next[0];
            if (span < 0 || !SpanMetadata.IsPlatformType(image, layout, heaps, span, "System", "Span`1") ||
                at + 5 != end || image[at] != 1 || image[at + 1] != 0x1e || image[at + 2] != 0 ||
                image[at + 3] != 0x10 || image[at + 4] != 0x08) return 0;
            return padded ? PaddedDecimalWriter + (wide ? Wide : Narrow) : writer;
        }

        // `text` (a String local) zero-padded on the left to at least `digits` characters, in place. `chars` is a free
        // Chars local and `index` a free i32 local.
        internal static int PadLeft(byte[] code, int used, int text, int digits, int chars, int index)
        {
            // index = digits - text.Length; only a positive shortfall pads.
            used = Local(code, used, 0x20, digits);
            used = StringWasm.Unwrap(code, Local(code, used, 0x20, text));
            code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            code[used++] = 0x6b; // i32.sub
            used = Local(code, used, 0x22, index); // local.tee
            used = Const(code, used, 0);
            code[used++] = 0x4a; // i32.gt_s
            code[used++] = 0x04; code[used++] = 0x40;
            used = Const(code, used, 48); // '0'
            used = Local(code, used, 0x20, digits);
            used = Gc(code, used, 6, Chars); // array.new: digits zeros
            used = Local(code, used, 0x21, chars);
            used = Local(code, used, 0x20, chars);
            used = Local(code, used, 0x20, index);
            used = StringWasm.Unwrap(code, Local(code, used, 0x20, text));
            used = Const(code, used, 0);
            used = StringWasm.Unwrap(code, Local(code, used, 0x20, text));
            code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            used = Gc(code, used, 0x11, Chars); // array.copy chars[index..] <- text
            used = WasmBinary.Unsigned(code, used, WasmBinary.HeapType(Chars));
            used = Local(code, used, 0x20, chars);
            used = StringWasm.Wrap(code, used);
            used = Local(code, used, 0x21, text);
            code[used++] = 0x0b;
            return used;
        }

        // [] -> [] : the String in `text` as a view, TryCopyTo `destination`, charsWritten (the Int32 cell `written`) =
        // the text's length on success or 0, and the Boolean result in `result`. `view` is a free span local, `count`
        // a free I32 local; scratch + 3 and scratch + 4 are the copy's i32 workspace.
        internal static int CopyText(byte[] code, int used, int text, int view, int destination, int written, int result,
            int count, int scratch, bool nativeViews, int bodyStart, ValueFieldProjections projections)
        {
            used = SpanWasm.FromOwner(code, used, text, CharacterSpan, true);
            used = Local(code, used, 0x21, view);
            used = CharacterSpanCopyWasm.Copy(code, used, view, destination, scratch + 3, scratch + 4, nativeViews, 1, tryCopy: true);
            used = Local(code, used, 0x21, result);
            used = SpanWasm.Length(code, used, view);
            used = Const(code, used, 0);
            used = Local(code, used, 0x20, result);
            code[used++] = 0x1b; // select: the length if copied, else 0
            used = Local(code, used, 0x21, count);
            return StoreNarrowCell(code, used, nativeViews, bodyStart, written, count, Int32Location, projections);
        }

        // [] -> [String] for the unsigned i64 in `work` (consumed): Int32ToHexChars' text, `length` =
        // max(digits, hex digit count) characters, each nibble + '0' below 10 and nibble + hexBase otherwise.
        // `digits` is clamped to at least 1 in place; `chars` is a Chars local, `index` and `nibble` free i32 locals.
        internal static int HexText(byte[] code, int used, int work, int hexBase, int digits, int length, int index,
            int nibble, int chars)
        {
            // digits = max(digits, 1)
            used = Local(code, used, 0x20, digits);
            used = Const(code, used, 1);
            used = Local(code, used, 0x20, digits);
            used = Const(code, used, 1);
            code[used++] = 0x4e; // i32.ge_s
            code[used++] = 0x1b; // select
            used = Local(code, used, 0x21, digits);
            // length = max(digits, (67 - clz64(work)) >> 2); a zero value counts 0 here and digits >= 1 covers it.
            used = Const(code, used, 67);
            used = Local(code, used, 0x20, work);
            code[used++] = 0x79; // i64.clz
            code[used++] = 0xa7; // i32.wrap_i64
            code[used++] = 0x6b; // i32.sub
            used = Const(code, used, 2);
            code[used++] = 0x76; // i32.shr_u
            used = Local(code, used, 0x21, length);
            used = Local(code, used, 0x20, digits);
            used = Local(code, used, 0x20, length);
            used = Local(code, used, 0x20, digits);
            used = Local(code, used, 0x20, length);
            code[used++] = 0x4a; // i32.gt_s
            code[used++] = 0x1b; // select
            used = Local(code, used, 0x22, length); // local.tee
            used = Gc(code, used, 7, Chars); // array.new_default
            used = Local(code, used, 0x21, chars);
            used = Local(code, used, 0x20, length);
            used = Local(code, used, 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40; // block
            code[used++] = 0x03; code[used++] = 0x40; // loop: from the last character back to the first
            used = Local(code, used, 0x20, index);
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x0d; code[used++] = 1; // br_if out
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6b; // i32.sub
            used = Local(code, used, 0x21, index);
            used = Local(code, used, 0x20, chars);
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, work);
            code[used++] = 0xa7; // i32.wrap_i64
            used = Const(code, used, 15);
            code[used++] = 0x71; // i32.and
            used = Local(code, used, 0x22, nibble); // local.tee
            used = Const(code, used, 48);
            used = Local(code, used, 0x20, hexBase);
            used = Local(code, used, 0x20, nibble);
            used = Const(code, used, 10);
            code[used++] = 0x49; // i32.lt_u
            code[used++] = 0x1b; // select: '0' below 10, hexBase otherwise
            code[used++] = 0x6a; // i32.add
            used = Gc(code, used, 0x0e, Chars); // array.set
            used = Local(code, used, 0x20, work);
            used = WideConst(code, used, 4, 0);
            code[used++] = 0x88; // i64.shr_u
            used = Local(code, used, 0x21, work);
            code[used++] = 0x0c; code[used++] = 0; // br loop
            code[used++] = 0x0b; // end loop
            code[used++] = 0x0b; // end block
            used = Local(code, used, 0x20, chars);
            return StringWasm.Wrap(code, used);
        }
    }
}
