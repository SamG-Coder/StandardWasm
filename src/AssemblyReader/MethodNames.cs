namespace PeLibrary
{
    internal static class MethodNames
    {
        internal static bool IsInitializer(byte[] image, int[] layout, int[] heaps, int row)
        {
            int offset = MethodDefinitions.ReadColumn(image, layout, row, 3);
            if (offset <= 0 || offset > heaps[3] - 7) return false;
            int start = heaps[2] + offset;
            return ImageBytes.U32(image, (uint)start) == 0x7463632e &&
                ImageBytes.U16(image, (uint)start + 4) == 0x726f && image[start + 6] == 0;
        }

        // The MethodDef row an entry point is looked up by: its name across the module. When several
        // methods share the name (an overload, or a private helper such as a compiler method linked
        // into the same assembly), the one public static method among them is the entry. Returns
        // -1 when no method has the name, and -2 when the name stays ambiguous (no single public
        // static match), an explicit diagnostic rather than a guess.
        internal static int FindRow(byte[] image, byte[] name)
        {
            var layout = new int[4];
            var heaps = new int[8];
            int count = CompressedTables.FindWithHeaps(image, layout, heaps);
            int row = 0, matches = 0, publicRow = 0, publicMatches = 0;
            for (int i = 1; i <= count; i++)
            {
                int offset = MethodDefinitions.ReadColumn(image, layout, i, 3);
                if (offset <= 0 || offset >= heaps[3] || name.Length >= heaps[3] - offset)
                    continue;
                int start = heaps[2] + offset;
                if (image[start + name.Length] != 0)
                    continue;
                int j = 0;
                for (; j < name.Length; j++)
                    if (image[start + j] != name[j])
                        break;
                if (j != name.Length) continue;
                row = i;
                matches++;
                // Flags: member access Public (6) and Static (0x10).
                if ((MethodDefinitions.ReadColumn(image, layout, i, 2) & 0x17) == 0x16)
                {
                    publicRow = i;
                    publicMatches++;
                }
            }
            if (matches == 0) return -1;
            if (matches == 1) return row;
            return publicMatches == 1 ? publicRow : -2;
        }
    }
}
