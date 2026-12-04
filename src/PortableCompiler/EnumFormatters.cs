using PeLibrary;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Stages 900 and 901 (#232: WinForms formats enums through Object.ToString, string.Format and interpolation): the
    // CLR's Enum formatting, for boxed enums, by synthesized functions. The CLR's own Enum bodies read names through
    // reflection (GetEnumInfo and a QCall) and the box's raw data, so they are not compiled. Instead:
    // - one formatter per boxed enum, `(object box, int kind) -> string`, built on Stage 689's name formatter
    //   (EnumFormattingWasm): kind G is the declared name, a [Flags] combination or the decimal value; F decomposes into
    //   flag names even without [Flags]; D is the decimal value; X is the unsigned value in upper-case hex, two digits
    //   per byte of the underlying type. These are the four formats Enum accepts (both cases of each letter);
    // - one selector, `(object box, int kind) -> string`, that calls the box's enum's formatter by its tag;
    // - dispatcher entries that call the selector: the root Object.ToString arm (kind G), and the
    //   ISpanFormattable.TryFormat entry, which reads the format span as Enum does (empty, or one of G/g, D/d, X/x, F/f;
    //   anything else throws CoreLib's own Enum.CreateInvalidFormatSpecifierException()) and copies the text into the
    //   destination when it fits, else writes nothing and returns false with charsWritten 0.
    // A formatter is registered where `box E` binds E's tag (MethodCompiler), so every boxed enum has one unless its names
    // cannot be bound (Covers is then false and the dispatcher keeps its enum trap).
    internal sealed class EnumFormatters
    {
        internal const int General = 0, Decimal = 1, Hexadecimal = 2, FlagNames = 3;
        private const int Max = 4096;
        private readonly int[] types = new int[Max], tags = new int[Max], plans = new int[Max], elements = new int[Max];
        private readonly int[] functionOf = new int[Max];
        private int count;
        private bool failed;
        // Call fixups of the selector and of the TryFormat entry, resolved when their bodies are written.
        private readonly int[] selectCalls = new int[1], tryFormatCalls = new int[1], textCalls = new int[1];
        // A TryFormat dispatcher whose signature the entry copies, and CoreLib's Enum.CreateInvalidFormatSpecifierException.
        private int tryFormatShape = -1, textShape = -1, thrower = -1;

        internal bool Covers => !failed;
        // The TryFormat entry throws Enum's FormatException as a managed object: the module needs the Object tag.
        internal bool ThrowsManagedObject => tryFormatCalls[0] != 0 || textCalls[0] != 0;

        // Records the formatter of enum `type`, whose box tag is `tag`. 0 when recorded (or already known), or a negative
        // status. An enum whose names cannot be bound (BindPlan's -2) leaves Covers false.
        internal int Register(BundleImages bundle, int[] objects, int type, int tag, int[] globals, byte[] literals, int[] used)
        {
            for (int i = 0; i < count; i++) if (types[i] == type) return 0;
            if (count == Max) { failed = true; return 0; }
            var plan = new int[1];
            int element = EnumFormatting.BindPlan(bundle, objects, type, globals, literals, used, plan);
            if (element == -2) { failed = true; return 0; }
            if (element < 0) return element;
            types[count] = type;
            tags[count] = tag;
            plans[count] = plan[0];
            elements[count] = element;
            count++;
            return 0;
        }

        // Stage 901: an ISpanFormattable.TryFormat dispatch site can receive an enum box. `dispatcher` is the site's
        // dispatch function, whose signature the entry copies; Enum.CreateInvalidFormatSpecifierException is registered
        // for the invalid-format throw. Returns 0, or a negative status (-2 when CoreLib's helper is unavailable).
        internal int RequireTryFormat(BundleImages bundle, int[] objects, int dispatcher, int[] owners, int[] rows,
            int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, ref int functions)
        {
            if (tryFormatShape < 0) tryFormatShape = dispatcher;
            return RequireThrower(bundle, objects, owners, rows, contexts, bases, indices, arities, offsets, signatures, ref functions);
        }

        // Stage 902: an IFormattable.ToString(string, IFormatProvider) dispatch site can receive an enum box.
        internal int RequireText(BundleImages bundle, int[] objects, int dispatcher, int[] owners, int[] rows,
            int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, ref int functions)
        {
            if (textShape < 0) textShape = dispatcher;
            return RequireThrower(bundle, objects, owners, rows, contexts, bases, indices, arities, offsets, signatures, ref functions);
        }

        // Registers CoreLib's Enum.CreateInvalidFormatSpecifierException, which the format parsers call for an invalid format.
        private int RequireThrower(BundleImages bundle, int[] objects, int[] owners, int[] rows,
            int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, ref int functions)
        {
            if (thrower >= 0) return 0;
            var identity = new int[2];
            int found = RuntimeTypeTokens.FindCoreType(bundle, "Enum", identity);
            if (found < 0) return found == -6 ? -2 : found;
            byte[] image = bundle.Get(identity[0]);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            var range = new int[2];
            int status = VirtualSlotMetadata.ReadMethodRange(image, heaps, layout, identity[1], range);
            if (status < 0) return status;
            int row = 0;
            for (int method = range[0]; method < range[1] && row == 0; method++)
                if (ImageBytes.MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, method, 3),
                    "CreateInvalidFormatSpecifierException")) row = method;
            if (row == 0) return -2;
            int function = MethodCompiler.Lookup(owners, rows, contexts, bases, indices, functions, identity[0], row, 0);
            if (function < 0)
            {
                int registered = MethodCompiler.Register(bundle, image, layout, heaps, identity[0], row, 0,
                    owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions);
                if (registered < 0) return registered;
                function = functions;
                functions = registered;
            }
            thrower = function;
            return 0;
        }

        // Root Object.ToString arm: an enum box tail-calls the selector with kind G.
        internal int WriteToStringArm(byte[] code, int used, int boxLayout)
        {
            if (code.Length - used < 32) return -3;
            used = EnumBoxTest(code, used, boxLayout);
            used = Local(code, used, 0x20, 0);
            used = Const(code, used, General);
            code[used++] = 0x12; // return_call
            used = WasmIndexFixups.Write(code, used, 0, selectCalls);
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            return used;
        }

        // ISpanFormattable.TryFormat arm: an enum box tail-calls the entry with the dispatcher's own arguments.
        internal int WriteTryFormatArm(byte[] code, int used, int boxLayout, int arity) =>
            WriteEntryArm(code, used, boxLayout, arity, tryFormatCalls);

        // Stage 902: IFormattable.ToString(format, provider) arm, the same way.
        internal int WriteTextArm(byte[] code, int used, int boxLayout, int arity) =>
            WriteEntryArm(code, used, boxLayout, arity, textCalls);

        private static int WriteEntryArm(byte[] code, int used, int boxLayout, int arity, int[] calls)
        {
            if (code.Length - used < 32 + arity * 3) return -3;
            used = EnumBoxTest(code, used, boxLayout);
            for (int argument = 0; argument < arity; argument++) used = Local(code, used, 0x20, argument);
            code[used++] = 0x12; // return_call
            used = WasmIndexFixups.Write(code, used, 0, calls);
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            return used;
        }

        // `if` (a primitive box) `if` (its tag names an enum), both left open.
        private static int EnumBoxTest(byte[] code, int used, int boxLayout)
        {
            used = PrimitiveBoxing.TestType(code, used, 0, boxLayout);
            code[used++] = 0x04; code[used++] = 0x40;
            used = PrimitiveBoxing.TestEnum(code, used, 0, boxLayout);
            code[used++] = 0x04; code[used++] = 0x40;
            return used;
        }

        // Writes the formatters, the selector and the TryFormat entry after `functions` when the dispatcher calls them.
        internal int WriteBodies(byte[] code, int[] position, int[] objects, byte[] literals, int[] offsets, int[] signatures,
            int[] sizes, int[] bodyOffsets, int[] arities, int functions, int hostImports, bool nativeViews,
            ValueFieldProjections projections)
        {
            if (selectCalls[0] == 0 && tryFormatCalls[0] == 0 && textCalls[0] == 0) return functions;
            int used = position[0];
            int boxLayout = PrimitiveBoxing.FindLayout(objects);
            if (boxLayout == 0) return -1;
            for (int i = 0; i < count; i++)
            {
                if (functions == arities.Length) return -3;
                if (Declare(offsets, signatures, arities, bodyOffsets, functions, used, String, I32) < 0) return -3;
                if (code.Length - used < 3 * EnumFormattingWasm.Capacity + 256) return -3;
                used = WriteFormatter(code, used, literals, i, boxLayout);
                sizes[functions] = used - bodyOffsets[functions];
                functionOf[i] = functions++;
            }

            // The selector: the box's enum's formatter, by tag.
            int selector = functions;
            if (functions == arities.Length) return -3;
            if (Declare(offsets, signatures, arities, bodyOffsets, functions, used, String, I32) < 0) return -3;
            if (code.Length - used < 32 + count * 24) return -3;
            code[used++] = 0; // no locals
            used = PrimitiveBoxing.TestType(code, used, 0, boxLayout);
            code[used++] = 0x04; code[used++] = 0x40;
            for (int i = 0; i < count; i++)
            {
                used = PrimitiveBoxing.TestElement(code, used, 0, boxLayout, tags[i]);
                code[used++] = 0x04; code[used++] = 0x40;
                used = Local(code, used, 0x20, 0);
                used = Local(code, used, 0x20, 1);
                code[used++] = 0x12; // return_call
                used = WasmBinary.Unsigned(code, used, hostImports + functionOf[i]);
                code[used++] = 0x0b;
            }
            code[used++] = 0x0b;
            code[used++] = 0x00; // unreachable: only an enum box with a formatter is sent here
            code[used++] = 0x0b;
            sizes[functions] = used - bodyOffsets[functions];
            functions++;
            if (selectCalls[0] != 0) WasmIndexFixups.Resolve(code, selectCalls[0], hostImports + selector);

            if (tryFormatCalls[0] != 0)
            {
                if (tryFormatShape < 0 || thrower < 0 || functions == arities.Length) return -1;
                int shape = offsets[tryFormatShape], arity = arities[tryFormatShape];
                int signature = MethodCompiler.NextSignature(offsets, arities, functions);
                if (signature + arity >= signatures.Length) return -3;
                for (int i = 0; i <= arity; i++) signatures[signature + i] = signatures[shape + i];
                offsets[functions] = signature;
                arities[functions] = arity;
                bodyOffsets[functions] = used;
                if (code.Length - used < 512) return -3;
                used = WriteTryFormat(code, used, signatures, shape, selector + hostImports, thrower + hostImports,
                    nativeViews, projections);
                WasmIndexFixups.Resolve(code, tryFormatCalls[0], hostImports + functions);
                sizes[functions] = used - bodyOffsets[functions];
                functions++;
            }
            if (textCalls[0] != 0)
            {
                if (textShape < 0 || thrower < 0 || functions == arities.Length) return -1;
                int shape = offsets[textShape], arity = arities[textShape];
                int signature = MethodCompiler.NextSignature(offsets, arities, functions);
                if (signature + arity >= signatures.Length) return -3;
                for (int i = 0; i <= arity; i++) signatures[signature + i] = signatures[shape + i];
                offsets[functions] = signature;
                arities[functions] = arity;
                bodyOffsets[functions] = used;
                if (code.Length - used < 256) return -3;
                used = WriteText(code, used, selector + hostImports, thrower + hostImports);
                WasmIndexFixups.Resolve(code, textCalls[0], hostImports + functions);
                sizes[functions] = used - bodyOffsets[functions];
                functions++;
            }
            position[0] = used;
            return functions;
        }

        private static int Declare(int[] offsets, int[] signatures, int[] arities, int[] bodyOffsets, int function, int used,
            int result, int second)
        {
            int signature = MethodCompiler.NextSignature(offsets, arities, function);
            if (signature >= signatures.Length - 3) return -3;
            signatures[signature] = result;
            signatures[signature + 1] = ObjectLayouts.ObjectReference;
            signatures[signature + 2] = second;
            offsets[function] = signature;
            arities[function] = 2;
            bodyOffsets[function] = used;
            return 0;
        }

        // (object box, int kind) -> string for formatter `i`. Locals: 2 the raw value, 3 the result, 4 the digit buffer,
        // 5-6 index and sign, 7-8 the value and its unsigned bits, 9-12 hex base, digit count, length and nibble.
        private int WriteFormatter(byte[] code, int used, byte[] literals, int i, int boxLayout)
        {
            int element = elements[i];
            bool signed = (element & 1) == 0;
            code[used++] = 6;
            code[used++] = 1; code[used++] = EnumFormatting.StackStorage(element) == I64 ? (byte)0x7e : (byte)0x7f;
            code[used++] = 1; used = WasmBinary.ValueType(code, used, String);
            code[used++] = 1; used = WasmBinary.ValueType(code, used, Chars);
            code[used++] = 2; code[used++] = 0x7f;
            code[used++] = 2; code[used++] = 0x7e;
            code[used++] = 4; code[used++] = 0x7f;
            // The selector proved local 0 a primitive box with this enum's tag.
            used = PrimitiveBoxing.Payload(code, used, 0, element, boxLayout);
            used = Local(code, used, 0x21, 2);
            used = EnumFormattingWasm.LoadValue(code, used, element, 2, 7);

            used = KindIs(code, used, Decimal);
            used = EnumFormattingWasm.FormatDecimal(code, used, signed, 4, 5, 6, 7, 8);
            code[used++] = 0x0f; // return
            code[used++] = 0x0b;

            used = KindIs(code, used, Hexadecimal);
            used = EnumFormattingWasm.UnsignedBits(code, used, signed, element, 7, 8);
            used = Const(code, used, 'A' - 10);
            used = Local(code, used, 0x21, 9);
            used = Const(code, used, 2 * ElementBytes(element));
            used = Local(code, used, 0x21, 10);
            used = IntegerSpanFormatting.HexText(code, used, 8, 9, 10, 11, 5, 12, 4);
            code[used++] = 0x0f;
            code[used++] = 0x0b;

            bool declaredFlags = (unchecked((int)ImageBytes.U32(literals, (uint)plans[i])) & EnumFormatting.FlagsBit) != 0;
            if (!declaredFlags)
            {
                // F on an enum without [Flags] still decomposes; with [Flags] it is the general text below.
                used = KindIs(code, used, FlagNames);
                used = EnumFormattingWasm.Emit(code, used, literals, plans[i], element, 2, 3, 4, 5, 6, 7, 8, forceFlags: true);
                used = Local(code, used, 0x20, 3);
                code[used++] = 0x0f;
                code[used++] = 0x0b;
            }
            used = EnumFormattingWasm.Emit(code, used, literals, plans[i], element, 2, 3, 4, 5, 6, 7, 8);
            used = Local(code, used, 0x20, 3);
            code[used++] = 0x0b;
            return used;
        }

        private static int KindIs(byte[] code, int used, int kind)
        {
            used = Local(code, used, 0x20, 1);
            used = Const(code, used, kind);
            code[used++] = 0x46; // i32.eq
            code[used++] = 0x04; code[used++] = 0x40; // if
            return used;
        }

        // CLI element widths in bytes (bool, char, the integers) for the hex format's digit count.
        private static int ElementBytes(int element) =>
            element == 0x02 || element == 0x04 || element == 0x05 ? 1 : element == 0x03 || element == 0x06 || element == 0x07 ? 2 :
            element == 0x0a || element == 0x0b ? 8 : 4;

        // ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format,
        // IFormatProvider provider) on an enum box: parameters 0 the box, 1 destination, 2 charsWritten, 3 format,
        // 4 provider. Locals: 5 the kind, 6 the text, 7 its span view, 8 the result, 9 the count, 10-11 copy scratch,
        // 12 a zero index.
        private static int WriteTryFormat(byte[] code, int used, int[] signatures, int shape, int selector, int thrower,
            bool nativeViews, ValueFieldProjections projections)
        {
            int format = 3;
            code[used++] = 4;
            code[used++] = 1; code[used++] = 0x7f;
            code[used++] = 1; used = WasmBinary.ValueType(code, used, String);
            code[used++] = 1; used = WasmBinary.ValueType(code, used, CharacterSpan);
            code[used++] = 5; code[used++] = 0x7f;

            // kind = -1, then G for an empty format, else the single letter's kind.
            used = Const(code, used, -1);
            used = Local(code, used, 0x21, 5);
            used = SpanWasm.Length(code, used, format);
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x04; code[used++] = 0x40;
            used = Const(code, used, General);
            used = Local(code, used, 0x21, 5);
            code[used++] = 0x0b;
            used = SpanWasm.Length(code, used, format);
            used = Const(code, used, 1);
            code[used++] = 0x46; // i32.eq
            code[used++] = 0x04; code[used++] = 0x40;
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, 12);
            used = SpanWasm.Read(code, used, Chars, format, 12);
            used = Const(code, used, 0x20);
            code[used++] = 0x72; // i32.or: either case
            used = Local(code, used, 0x21, 12);
            used = Letters(code, used, 12, 5);
            code[used++] = 0x0b;
            used = ThrowIfInvalid(code, used, 5, thrower);

            used = Local(code, used, 0x20, 0);
            used = Local(code, used, 0x20, 5);
            code[used++] = 0x10; // call the selector
            used = WasmBinary.Unsigned(code, used, selector);
            used = Local(code, used, 0x21, 6);
            // Copy into destination when it fits (charsWritten = the length, true), else nothing (0, false).
            used = IntegerSpanFormatting.CopyText(code, used, 6, 7, 1, 2, 8, 9, 7, nativeViews, 0, projections);
            used = Local(code, used, 0x20, 8);
            code[used++] = 0x0b;
            return used;
        }

        // The format parse: kind = the format for the lower-cased letter in local `letter`; unmatched letters leave it.
        private static int Letters(byte[] code, int used, int letter, int kind)
        {
            used = Letter(code, used, letter, kind, 'g', General);
            used = Letter(code, used, letter, kind, 'd', Decimal);
            used = Letter(code, used, letter, kind, 'x', Hexadecimal);
            return Letter(code, used, letter, kind, 'f', FlagNames);
        }

        private static int Letter(byte[] code, int used, int letterLocal, int kindLocal, char letter, int kind)
        {
            used = Local(code, used, 0x20, letterLocal);
            used = Const(code, used, letter);
            code[used++] = 0x46;
            code[used++] = 0x04; code[used++] = 0x40;
            used = Const(code, used, kind);
            used = Local(code, used, 0x21, kindLocal);
            code[used++] = 0x0b;
            return used;
        }

        // Any format the parse left at kind -1: Enum's own FormatException (Enum.CreateInvalidFormatSpecifierException).
        private static int ThrowIfInvalid(byte[] code, int used, int kind, int thrower)
        {
            used = Local(code, used, 0x20, kind);
            used = Const(code, used, 0);
            code[used++] = 0x48; // i32.lt_s
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x10; // call
            used = WasmBinary.Unsigned(code, used, thrower);
            used = ExceptionTagsWasm.Throw(code, used, ExceptionTagsWasm.ObjectTag); // the returned FormatException
            code[used++] = 0x0b;
            return used;
        }

        // Stage 902: IFormattable.ToString(string format, IFormatProvider provider) on an enum box: parameters 0 the box,
        // 1 the format, 2 the provider. Locals: 3 the kind, 4 the lower-cased letter. A null or empty format is G; one
        // letter of G, D, X or F (either case) is its format; anything else throws Enum's FormatException.
        private static int WriteText(byte[] code, int used, int selector, int thrower)
        {
            code[used++] = 1;
            code[used++] = 2; code[used++] = 0x7f;
            used = Const(code, used, -1);
            used = Local(code, used, 0x21, 3);
            used = Local(code, used, 0x20, 1);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; code[used++] = 0x40;
            used = Const(code, used, General);
            used = Local(code, used, 0x21, 3);
            code[used++] = 0x05; // else
            used = StringWasm.Unwrap(code, Local(code, used, 0x20, 1));
            code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x04; code[used++] = 0x40;
            used = Const(code, used, General);
            used = Local(code, used, 0x21, 3);
            code[used++] = 0x0b;
            used = StringWasm.Unwrap(code, Local(code, used, 0x20, 1));
            code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            used = Const(code, used, 1);
            code[used++] = 0x46; // i32.eq
            code[used++] = 0x04; code[used++] = 0x40;
            used = StringWasm.FirstCodeUnit(code, used, 1);
            used = Const(code, used, 0x20);
            code[used++] = 0x72; // i32.or: either case
            used = Local(code, used, 0x21, 4);
            used = Letters(code, used, 4, 3);
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            used = ThrowIfInvalid(code, used, 3, thrower);
            used = Local(code, used, 0x20, 0);
            used = Local(code, used, 0x20, 3);
            code[used++] = 0x12; // return_call the selector
            used = WasmBinary.Unsigned(code, used, selector);
            code[used++] = 0x0b;
            return used;
        }
    }
}
