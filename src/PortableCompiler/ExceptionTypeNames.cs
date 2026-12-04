using PeLibrary;

namespace PortableCompiler
{
    // Decision 0180 diagnostics: a trapping build names the type of a managed exception that escapes the
    // entry point. Objects carry no type header (decision 0143), so the module exports
    // "\0exceptionType" (eqref) -> i32: ref.test against every System.Exception layout, most derived first,
    // returning that layout's index in the "standardwasm.exceptionTypes" custom section (a vector of
    // "Namespace.Name" strings), or -1. The launcher reads the \0object tag's payload through it (#232).
    internal static class ExceptionTypeNames
    {
        internal const string ExportName = "\0exceptionType";
        private const string SectionName = "standardwasm.exceptionTypes";

        // The layouts that derive from System.Exception (and Exception itself), most derived first.
        internal static int[] Find(BundleImages bundle, int[] objects)
        {
            int exception = 0;
            var names = new int[2];
            for (int type = ObjectLayouts.FirstClass; type < ObjectLayouts.FirstClass + objects[0] && exception == 0; type++)
                if (Named(bundle, objects, type, names, "System", "Exception")) exception = type;
            if (exception == 0) return new int[0];
            int count = 0;
            var found = new int[objects[0]];
            var depths = new int[objects[0]];
            for (int type = ObjectLayouts.FirstClass; type < ObjectLayouts.FirstClass + objects[0]; type++)
            {
                if (type != exception && !ObjectLayouts.Inherits(objects, type, exception)) continue;
                int depth = 0;
                for (int parent = ObjectLayouts.Parent(objects, type); parent != 0 && depth < 256; parent = ObjectLayouts.Parent(objects, parent))
                    depth++;
                found[count] = type;
                depths[count++] = depth;
            }
            // Insertion sort by depth, deepest first: a derived layout is tested before its base.
            for (int i = 1; i < count; i++)
                for (int j = i; j > 0 && depths[j] > depths[j - 1]; j--)
                {
                    int t = found[j]; found[j] = found[j - 1]; found[j - 1] = t;
                    t = depths[j]; depths[j] = depths[j - 1]; depths[j - 1] = t;
                }
            var result = new int[count];
            for (int i = 0; i < count; i++) result[i] = found[i];
            return result;
        }

        // The function body (no size prefix): no locals; per layout `local.get 0; ref.test (ref $T);
        // if; i32.const i; return; end`; then `i32.const -1; end`. -3 when `code` is too small.
        internal static int WriteFunction(byte[] code, int used, int[] types)
        {
            if (code.Length - used < 2 + types.Length * 20 + 4) return -3;
            code[used++] = 0; // no local declarations
            for (int i = 0; i < types.Length; i++)
            {
                code[used++] = 0x20; code[used++] = 0;  // local.get 0
                code[used++] = 0xfb; code[used++] = 20; // ref.test (ref T)
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(types[i]));
                code[used++] = 0x04; code[used++] = 0x40; // if
                code[used++] = 0x41; used = WasmBinary.Signed(code, used, i); // i32.const i
                code[used++] = 0x0f; // return
                code[used++] = 0x0b; // end
            }
            code[used++] = 0x41; code[used++] = 0x7f; // i32.const -1
            code[used++] = 0x0b;
            return used;
        }

        // Appends the custom section of names after the module's `size` bytes; returns the new size or -3.
        internal static int AppendNames(byte[] output, int size, BundleImages bundle, int[] objects, int[] types)
        {
            var body = new byte[16 + types.Length * 520];
            int used = WasmBinary.Unsigned(body, 0, types.Length);
            var names = new int[2];
            for (int i = 0; i < types.Length; i++)
            {
                int start = used + 2, at = start;
                // A compiler-made layout has no assembly image (as in Named): its name stays empty.
                int owner = ObjectLayouts.AssemblyOf(objects, types[i]);
                byte[] image = owner >= 0 && owner < bundle.Count ? bundle.Get(owner) : null;
                var layout = new int[4];
                var heaps = new int[8];
                if (image != null && CompressedTables.FindWithHeaps(image, layout, heaps) >= 0 &&
                    ObjectLayouts.TypeDefinitionNames(image, heaps, layout, ObjectLayouts.TypeDef(objects, types[i]), names) >= 0)
                {
                    at = Text(body, at, image, heaps, names[1]);
                    if (at != start) body[at++] = (byte)'.';
                    at = Text(body, at, image, heaps, names[0]);
                }
                int length = at - start;
                body[used] = (byte)(0x80 | length & 0x7f);
                body[used + 1] = (byte)(length >> 7);
                used = at;
            }
            int nameLength = SectionName.Length;
            int total = WasmBinary.UnsignedSize(nameLength) + nameLength + used;
            if (output.Length - size < 1 + WasmBinary.UnsignedSize(total) + total) return -3;
            int cursor = size;
            output[cursor++] = 0; // custom section
            cursor = WasmBinary.Unsigned(output, cursor, total);
            cursor = WasmBinary.Unsigned(output, cursor, nameLength);
            for (int i = 0; i < nameLength; i++) output[cursor++] = (byte)SectionName[i];
            for (int i = 0; i < used; i++) output[cursor++] = body[i];
            return cursor;
        }

        // The entry-manifest record WasmBinary.WriteModule reads for the export: [row u32][name length u32][name].
        internal static byte[] AppendEntry(byte[] entries)
        {
            var grown = new byte[entries.Length + 8 + ExportName.Length];
            for (int i = 0; i < entries.Length; i++) grown[i] = entries[i];
            grown[entries.Length + 4] = (byte)ExportName.Length;
            for (int i = 0; i < ExportName.Length; i++) grown[entries.Length + 8 + i] = (byte)ExportName[i];
            return grown;
        }

        internal static int[] Append(int[] values, int value)
        {
            var grown = new int[values.Length + 1];
            for (int i = 0; i < values.Length; i++) grown[i] = values[i];
            grown[values.Length] = value;
            return grown;
        }

        private static bool Named(BundleImages bundle, int[] objects, int type, int[] names, string space, string name)
        {
            int owner = ObjectLayouts.AssemblyOf(objects, type);
            // Compiler-made layouts (a descriptor or array layout) have no assembly image to name them.
            if (owner < 0 || owner >= bundle.Count) return false;
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            return CompressedTables.FindWithHeaps(image, layout, heaps) >= 0 &&
                ObjectLayouts.TypeDefinitionNames(image, heaps, layout, ObjectLayouts.TypeDef(objects, type), names) >= 0 &&
                ImageBytes.MatchesAscii(image, heaps, (uint)names[0], name) && ImageBytes.MatchesAscii(image, heaps, (uint)names[1], space);
        }

        private static int Text(byte[] body, int at, byte[] image, int[] heaps, int index)
        {
            if (index <= 0 || index >= heaps[3]) return at;
            int from = heaps[2] + index;
            for (int i = 0; i < 500 && image[from + i] != 0; i++) body[at++] = image[from + i];
            return at;
        }
    }
}
