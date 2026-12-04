using PeLibrary;
using static PeLibrary.ImageBytes;
using static PeLibrary.ObjectLayouts;

namespace PortableCompiler
{
    // Decision 0229: a serialized System.Type in a custom attribute blob (ECMA-335 II.23.3): a type name, optionally
    // followed by ", AssemblyName, Version=..., ...". This resolves a non-nested, non-generic class's TypeDef in the bundle
    // and publishes its descriptor. Nested ('+'), generic ('`', '['), array and escaped names, value types, and a name that
    // is missing or matches more than one bundled assembly return -2 (the attribute is then not constructed): never a guess.
    internal static class TypeNames
    {
        internal static int Resolve(BundleImages bundle, int[] objects, int[] globals, byte[] blob, int at, int length)
        {
            int comma = -1;
            for (int i = 0; i < length; i++)
            {
                byte b = blob[at + i];
                if (b == (byte)'+' || b == (byte)'`' || b == (byte)'[' || b == (byte)'\\' || b == (byte)'*' || b == (byte)'&') return -2;
                if (b == (byte)',') { comma = i; break; }
            }
            int typeLength = comma < 0 ? length : comma;
            while (typeLength > 0 && blob[at + typeLength - 1] == (byte)' ') typeLength--;
            int dot = -1;
            for (int i = 0; i < typeLength; i++) if (blob[at + i] == (byte)'.') dot = i;
            string ns = dot < 0 ? "" : Ascii(blob, at, dot);
            string name = Ascii(blob, at + dot + 1, typeLength - dot - 1);
            string assembly = null;
            if (comma >= 0)
            {
                int start = at + comma + 1, end = at + length;
                while (start < end && blob[start] == (byte)' ') start++;
                int stop = start;
                while (stop < end && blob[stop] != (byte)',') stop++;
                while (stop > start && blob[stop - 1] == (byte)' ') stop--;
                assembly = Ascii(blob, start, stop - start);
            }
            if (ns == null || name == null || name.Length == 0 || comma >= 0 && assembly == null) return -2;
            int found = -1, foundRow = 0;
            var layout = new int[4];
            var heaps = new int[8];
            for (int owner = 0; owner < bundle.Count; owner++)
            {
                byte[] image = bundle.Get(owner);
                if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
                if (assembly != null && !AssemblyNamed(image, layout, heaps, assembly)) continue;
                int row = FindTypeDefinition(image, heaps, layout, ns, name);
                if (row == 0) continue;
                if (found >= 0) return -2;
                found = owner;
                foundRow = row;
            }
            if (found < 0) return -2;
            byte[] target = bundle.Get(found);
            if (CompressedTables.FindWithHeaps(target, layout, heaps) < 0) return -1;
            int type = BundleLayouts.RegisterReference(bundle, target, layout, heaps, found, foundRow << 2, objects);
            if (type < FirstClass || IsValueType(objects, type) || ArgumentCount(objects, type) != 0) return type == -1 ? -1 : -2;
            return RuntimeTypeTokens.BindLayout(bundle, objects, type, globals);
        }

        private static string Ascii(byte[] bytes, int at, int length)
        {
            var chars = new char[length];
            for (int i = 0; i < length; i++)
            {
                if (bytes[at + i] >= 0x80) return null;
                chars[i] = (char)bytes[at + i];
            }
            return new string(chars);
        }

        // Whether the image's Assembly row (II.22.2) has simple name `name`.
        private static bool AssemblyNamed(byte[] image, int[] layout, int[] heaps, string name)
        {
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 || counts[32] != 1) return false;
            int table = MetadataTableRows.TableStart(heaps, layout, counts, 32);
            if (table < 0) return false;
            int nameIndex = AttributeConstructors.ReadRowIndex(image, (uint)(table + 4 + 8 + 4 + layout[3]), layout[2]);
            return MatchesAscii(image, heaps, (uint)nameIndex, name);
        }
    }
}
