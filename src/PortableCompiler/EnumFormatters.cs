using PeLibrary;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Stage 900 (#232: WinForms formats enums through Object.ToString, string.Format and interpolation): one synthesized
    // `(object box) -> string` function per boxed enum, formatting the box's value as the CLR's Enum.ToString() does
    // (its declared names, [Flags] combinations, else the decimal value; EnumFormattingWasm, Stage 689). The CLR's own
    // Enum bodies read names through reflection (GetEnumInfo and a QCall), so they are not compiled. Every dispatch entry
    // that formats an enum box calls these functions: root Object.ToString arms here; the interface members in later
    // stages. A formatter is registered where `box E` binds E's tag (MethodCompiler), so every boxed enum has one unless
    // its names cannot be bound (Covers is then false and the dispatcher keeps its enum trap).
    internal sealed class EnumFormatters
    {
        private const int Max = 4096;
        private readonly int[] types = new int[Max], tags = new int[Max], plans = new int[Max], elements = new int[Max];
        // Call fixup chains, one per formatter (WasmIndexFixups.WriteAt), resolved when the bodies are written.
        private readonly int[] heads = new int[Max];
        private int count;
        private bool failed;

        internal bool Covers => !failed;
        internal int Count => count;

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

        // Dispatcher arms: a primitive box whose tag is a formatted enum's tail-calls that enum's formatter with the
        // receiver (local 0). `boxLayout` is PrimitiveBoxing's layout.
        internal int WriteArms(byte[] code, int used, int boxLayout)
        {
            if (count == 0) return used;
            if (code.Length - used < 8 + count * 24) return -3;
            used = PrimitiveBoxing.TestType(code, used, 0, boxLayout);
            code[used++] = 0x04; code[used++] = 0x40; // if: a primitive box
            for (int i = 0; i < count; i++)
            {
                used = PrimitiveBoxing.TestElement(code, used, 0, boxLayout, tags[i]);
                code[used++] = 0x04; code[used++] = 0x40; // if: this enum's tag
                used = Local(code, used, 0x20, 0);
                code[used++] = 0x12; // return_call
                used = WasmIndexFixups.WriteAt(code, used, 0, heads, i);
                code[used++] = 0x0b;
            }
            code[used++] = 0x0b;
            return used;
        }

        // Writes each called formatter as a function (ObjectReference) -> String after `functions`, and resolves its calls.
        internal int WriteBodies(byte[] code, int[] position, int[] objects, byte[] literals, int[] offsets, int[] signatures,
            int[] sizes, int[] bodyOffsets, int[] arities, int functions, int hostImports)
        {
            int used = position[0];
            int boxLayout = count == 0 ? 0 : PrimitiveBoxing.FindLayout(objects);
            for (int i = 0; i < count; i++)
            {
                if (heads[i] == 0) continue;
                if (functions == arities.Length) return -3;
                int signature = MethodCompiler.NextSignature(offsets, arities, functions);
                if (signature >= signatures.Length - 2) return -3;
                signatures[signature] = String;
                signatures[signature + 1] = ObjectLayouts.ObjectReference;
                offsets[functions] = signature;
                arities[functions] = 1;
                bodyOffsets[functions] = used;
                if (code.Length - used < EnumFormattingWasm.Capacity + 64) return -3;
                int element = elements[i];
                // Locals: 1 the boxed value, 2 the result, 3 the digit buffer, 4-5 index and sign, 6-7 value and work.
                code[used++] = 5;
                code[used++] = 1; code[used++] = EnumFormatting.StackStorage(element) == I64 ? (byte)0x7e : (byte)0x7f;
                code[used++] = 1; used = WasmBinary.ValueType(code, used, String);
                code[used++] = 1; used = WasmBinary.ValueType(code, used, Chars);
                code[used++] = 2; code[used++] = 0x7f;
                code[used++] = 2; code[used++] = 0x7e;
                // The dispatcher's arm proved local 0 a primitive box with this enum's tag.
                used = PrimitiveBoxing.Payload(code, used, 0, element, boxLayout);
                used = Local(code, used, 0x21, 1);
                used = EnumFormattingWasm.Emit(code, used, literals, plans[i], element, 1, 2, 3, 4, 5, 6, 7);
                used = Local(code, used, 0x20, 2);
                code[used++] = 0x0b;
                WasmIndexFixups.Resolve(code, heads[i], hostImports + functions);
                sizes[functions] = used - bodyOffsets[functions];
                functions++;
            }
            position[0] = used;
            return functions;
        }
    }
}
