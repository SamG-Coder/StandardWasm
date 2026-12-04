using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class EnumFormattingWasm
    {
        internal const int Capacity = 700, NameCapacity = 88, FlagsNameCapacity = 256;

        // `forceFlags` (Stage 901, the "F" format): decompose into flag names even without [Flags].
        internal static int Emit(byte[] code, int used, byte[] literals, int plan, int element,
            int receiver, int result, int chars, int index, int negative, int value, int work, bool forceFlags = false)
        {
            bool signed = (element & 1) == 0;
            used = LoadValue(code, used, element, receiver, value);

            code[used++] = 0x02; // block (result String)
            used = WasmBinary.ValueType(code, used, String);
            int count = Int(literals, plan) & ~EnumFormatting.FlagsBit;
            bool flags = (Int(literals, plan) & EnumFormatting.FlagsBit) != 0 || forceFlags;
            if (count != 0)
            {
                used = UnsignedBits(code, used, signed, element, value, work);
                int entry = plan + EnumFormatting.Header;
                for (int i = 0; i < count; i++, entry += EnumFormatting.Entry)
                {
                    used = Local(code, used, 0x20, work);
                    used = WideConst(code, used, Int(literals, entry), Int(literals, entry + 4));
                    code[used++] = 0x51; // i64.eq
                    used = Begin(code, used, 0x04);
                    used = StringWasm.LoadLiteral(code, used, Int(literals, entry + 16),
                        Int(literals, entry + 8), Int(literals, entry + 12));
                    code[used++] = 0x0c; code[used++] = 1; // return the cached name
                    code[used++] = 0x0b;
                }
                if (flags) used = FlagNames(code, used, literals, plan, count, signed, element, value, work, chars, index);
            }

            int cache = Int(literals, plan + 4), vector = Int(literals, plan + 8);
            used = IsSmall(code, used, value);
            used = Begin(code, used, 0x04);
            used = Global(code, used, 0x23, cache);
            code[used++] = 0xd1; // ref.is_null
            used = Begin(code, used, 0x04);
            used = Const(code, used, EnumFormatting.CacheLimit);
            used = Gc(code, used, 7, vector); // array.new_default
            used = Global(code, used, 0x24, cache);
            code[used++] = 0x0b;
            used = CacheSlot(code, used, cache, value);
            used = Gc(code, used, 0x0b, vector); // array.get
            used = Local(code, used, 0x22, result);
            code[used++] = 0xd1; code[used++] = 0x45; // cached String exists
            used = Begin(code, used, 0x04);
            used = Local(code, used, 0x20, result);
            code[used++] = 0x0c; code[used++] = 2;
            code[used++] = 0x0b;
            code[used++] = 0x0b;

            used = Decimal(code, used, signed, chars, index, negative, value, work);
            used = Local(code, used, 0x21, result);
            used = IsSmall(code, used, value);
            used = Begin(code, used, 0x04);
            used = CacheSlot(code, used, cache, value);
            used = Local(code, used, 0x20, result);
            used = Gc(code, used, 0x0e, vector); // array.set
            code[used++] = 0x0b;
            used = Local(code, used, 0x20, result);
            code[used++] = 0x0b;
            return Local(code, used, 0x21, result);
        }

        // value = the enum's raw `receiver` (i32 or i64 by `element`) as an i64, sign-extended when the type is signed.
        internal static int LoadValue(byte[] code, int used, int element, int receiver, int value)
        {
            bool signed = (element & 1) == 0;
            used = Local(code, used, 0x20, receiver);
            if (element < 10)
            {
                if (element == 4 || element == 6)
                    code[used++] = element == 4 ? (byte)0xc0 : (byte)0xc1; // extend packed signed values
                else if (element < 8)
                {
                    used = Const(code, used, element == 5 ? 255 : 65535);
                    code[used++] = 0x71; // i32.and
                }
                code[used++] = signed ? (byte)0xac : (byte)0xad; // i64.extend_i32_s/u
            }
            return Local(code, used, 0x21, value);
        }

        // work = the unsigned bits of the declared width of `value` (a sign-extended i64).
        internal static int UnsignedBits(byte[] code, int used, bool signed, int element, int value, int work)
        {
            used = Local(code, used, 0x20, value);
            if (signed && element < 10)
            {
                used = WideConst(code, used, element == 4 ? 255 : element == 6 ? 65535 : -1, 0);
                code[used++] = 0x83; // i64.and: compare the unsigned bits of the declared width
            }
            return Local(code, used, 0x21, work);
        }

        // #232: [Flags] Enum.ToString for a value with no exact name, inside Emit's String block (branch depth 0), as the
        // CLR's flag formatting does (System.Drawing formats a FontStyle such as Bold | Italic):
        // - zero and a value the names do not cover fall through to the decimal text;
        // - otherwise the names are picked greedily from the largest non-zero value down, each when all its bits are
        //   still set, and joined in ascending order with ", ".
        // Three unrolled passes over the sorted distinct values: whether the value decomposes, the text's length, then
        // the text, written from the end. `chars` is a Char[] local and `index` an i32 local of Emit's string scratch.
        private static int FlagNames(byte[] code, int used, byte[] literals, int plan, int count, bool signed, int element,
            int value, int work, int chars, int index)
        {
            used = Local(code, used, 0x20, work);
            code[used++] = 0x50; code[used++] = 0x45; // work != 0
            used = Begin(code, used, 0x04);
            used = Decompose(code, used, literals, plan, count, work, -1, chars, index);
            used = Local(code, used, 0x20, work);
            code[used++] = 0x50; // i64.eqz: every bit has a name
            used = Begin(code, used, 0x04);
            used = UnsignedBits(code, used, signed, element, value, work);
            used = Const(code, used, -2); // the first name has no separator before it
            used = Local(code, used, 0x21, index);
            used = Decompose(code, used, literals, plan, count, work, 0, chars, index);
            used = Local(code, used, 0x20, index);
            used = Gc(code, used, 7, Chars); // array.new_default
            used = Local(code, used, 0x21, chars);
            used = UnsignedBits(code, used, signed, element, value, work);
            used = Decompose(code, used, literals, plan, count, work, 1, chars, index);
            used = Local(code, used, 0x20, chars);
            used = StringWasm.Wrap(code, used);
            code[used++] = 0x0c; code[used++] = 2; // the joined names are the result
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            return used;
        }

        // One greedy pass from the largest non-zero value down: for each value whose bits are all set in `work`, clear
        // them and then, by `pass`, nothing (-1), add its name's length and a separator to `index` (0), or write its name
        // at `index` = its start, preceded by ", " unless it is first (1).
        private static int Decompose(byte[] code, int used, byte[] literals, int plan, int count, int work, int pass,
            int chars, int index)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                int entry = plan + EnumFormatting.Header + i * EnumFormatting.Entry;
                int low = Int(literals, entry), high = Int(literals, entry + 4), length = Int(literals, entry + 12);
                if (low == 0 && high == 0) continue;
                used = Local(code, used, 0x20, work);
                used = WideConst(code, used, low, high);
                code[used++] = 0x83; // i64.and
                used = WideConst(code, used, low, high);
                code[used++] = 0x51; // i64.eq: all of this value's bits remain
                used = Begin(code, used, 0x04);
                used = Local(code, used, 0x20, work);
                used = WideConst(code, used, low, high);
                code[used++] = 0x85; // i64.xor
                used = Local(code, used, 0x21, work);
                if (pass == 0)
                {
                    used = Local(code, used, 0x20, index);
                    used = Const(code, used, length + 2);
                    code[used++] = 0x6a; // i32.add
                    used = Local(code, used, 0x21, index);
                }
                else if (pass == 1)
                {
                    used = Local(code, used, 0x20, index);
                    used = Const(code, used, length);
                    code[used++] = 0x6b; // i32.sub
                    used = Local(code, used, 0x21, index); // the name's start
                    used = Local(code, used, 0x20, chars);
                    used = Local(code, used, 0x20, index);
                    used = StringWasm.LoadLiteral(code, used, Int(literals, entry + 16), Int(literals, entry + 8), length);
                    used = StringWasm.Unwrap(code, used);
                    used = Const(code, used, 0);
                    used = Const(code, used, length);
                    used = Gc(code, used, 0x11, Chars); // array.copy
                    used = WasmBinary.Unsigned(code, used, WasmBinary.HeapType(Chars));
                    used = Local(code, used, 0x20, index);
                    used = Begin(code, used, 0x04); // not the first name: ", " before it
                    used = Local(code, used, 0x20, index);
                    used = Const(code, used, 2);
                    code[used++] = 0x6b; // i32.sub
                    used = Local(code, used, 0x21, index);
                    used = Local(code, used, 0x20, chars);
                    used = Local(code, used, 0x20, index);
                    used = Const(code, used, ',');
                    used = Gc(code, used, 0x0e, Chars); // array.set
                    used = Local(code, used, 0x20, chars);
                    used = Local(code, used, 0x20, index);
                    used = Const(code, used, 1);
                    code[used++] = 0x6a; // i32.add
                    used = Const(code, used, ' ');
                    used = Gc(code, used, 0x0e, Chars); // array.set
                    code[used++] = 0x0b;
                }
                code[used++] = 0x0b;
            }
            return used;
        }

        // [] -> [String] for the i64 in `value`: the invariant decimal text of a signed or
        // unsigned primitive (decision 0104). It shares the enum fallback's digit loops.
        internal static int FormatDecimal(byte[] code, int used, bool signed, int chars, int index, int negative, int value, int work) =>
            Decimal(code, used, signed, chars, index, negative, value, work);

        // Two passes allocate the exact immutable UTF-16 payload. Unsigned
        // magnitude arithmetic admits both long.MinValue and ulong.MaxValue.
        private static int Decimal(byte[] code, int used, bool signed, int chars, int index, int negative, int value, int work)
        {
            if (signed)
            {
                used = Local(code, used, 0x20, value);
                used = WideConst(code, used, 0, 0);
                code[used++] = 0x53; // i64.lt_s
                used = Local(code, used, 0x21, negative);
            }
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, index);
            used = Magnitude(code, used, signed, negative, value, work);
            used = Begin(code, used, 0x03);
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            used = NextDigit(code, used, work);
            used = Local(code, used, 0x20, index);
            if (signed)
            {
                used = Local(code, used, 0x20, negative);
                code[used++] = 0x6a;
                used = Local(code, used, 0x22, index);
            }
            used = Gc(code, used, 7, Chars);
            used = Local(code, used, 0x21, chars);

            used = Magnitude(code, used, signed, negative, value, work);
            used = Begin(code, used, 0x03);
            used = Local(code, used, 0x20, chars);
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6b;
            used = Local(code, used, 0x22, index);
            used = Local(code, used, 0x20, work);
            used = WideConst(code, used, 10, 0);
            code[used++] = 0x82; // i64.rem_u
            code[used++] = 0xa7; // i32.wrap_i64
            used = Const(code, used, 48);
            code[used++] = 0x6a;
            used = Gc(code, used, 0x0e, Chars);
            used = NextDigit(code, used, work);
            if (signed)
            {
                used = Local(code, used, 0x20, negative);
                used = Begin(code, used, 0x04);
                used = Local(code, used, 0x20, chars);
                used = Const(code, used, 0);
                used = Const(code, used, 45);
                used = Gc(code, used, 0x0e, Chars);
                code[used++] = 0x0b;
            }
            used = Local(code, used, 0x20, chars);
            return StringWasm.Wrap(code, used);
        }

        private static int Magnitude(byte[] code, int used, bool signed, int negative, int value, int work)
        {
            if (signed)
            {
                used = WideConst(code, used, 0, 0);
                used = Local(code, used, 0x20, value);
                code[used++] = 0x7d; // i64.sub
                used = Local(code, used, 0x20, value);
                used = Local(code, used, 0x20, negative);
                code[used++] = 0x1b; // select
            }
            else used = Local(code, used, 0x20, value);
            return Local(code, used, 0x21, work);
        }

        private static int NextDigit(byte[] code, int used, int work)
        {
            used = Local(code, used, 0x20, work);
            used = WideConst(code, used, 10, 0);
            code[used++] = 0x80; // i64.div_u
            used = Local(code, used, 0x22, work);
            code[used++] = 0x50; code[used++] = 0x45; // work != 0
            code[used++] = 0x0d; code[used++] = 0;
            code[used++] = 0x0b;
            return used;
        }

        private static int IsSmall(byte[] code, int used, int value)
        {
            used = Local(code, used, 0x20, value);
            used = WideConst(code, used, EnumFormatting.CacheLimit, 0);
            code[used++] = 0x54; // i64.lt_u also excludes sign-extended negatives
            return used;
        }

        private static int CacheSlot(byte[] code, int used, int global, int value)
        {
            used = Global(code, used, 0x23, global);
            used = Local(code, used, 0x20, value);
            code[used++] = 0xa7;
            return used;
        }

        private static int Begin(byte[] code, int used, byte instruction)
        {
            code[used++] = instruction;
            code[used++] = 0x40;
            return used;
        }

        private static int Global(byte[] code, int used, byte opcode, int index)
        {
            code[used++] = opcode;
            return WasmBinary.Unsigned(code, used, index);
        }

        private static int Int(byte[] bytes, int at) => unchecked((int)U32(bytes, (uint)at));
    }
}
