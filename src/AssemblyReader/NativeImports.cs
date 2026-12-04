using static PeLibrary.ImageBytes;

namespace PeLibrary
{
    internal static class NativeImports
    {
        // Return the unique MethodDef imported under this module and entry name.
        // The managed method name can differ, particularly in generated stubs.
        internal static int Find(byte[] image, int[] heaps, int[] methods, int[] counts, string module, string entry, int method = 0, int attributes = -1)
        {
            if (counts[28] == 0) return 0;
            int map = MetadataTableRows.TableStart(heaps, methods, counts, 28);
            int modules = MetadataTableRows.TableStart(heaps, methods, counts, 26);
            if (map < 0 || modules < 0) return -1;
            int strings = methods[2];
            int memberWidth = counts[4] < 32768 && counts[6] < 32768 ? 2 : 4;
            int moduleWidth = counts[26] < 65536 ? 2 : 4;
            int width = 2 + memberWidth + strings + moduleWidth;
            int found = 0;
            for (int i = 0; i < counts[28]; i++)
            {
                uint at = (uint)(map + i * width);
                uint name = Index(image, at + (uint)(2 + memberWidth), strings);
                if (!MatchesAscii(image, heaps, name, entry)) continue;
                uint scope = Index(image, at + (uint)(2 + memberWidth + strings), moduleWidth);
                if (scope == 0 || scope > (uint)counts[26]) return -1;
                uint scopeName = Index(image, (uint)(modules + ((int)scope - 1) * strings), strings);
                // A Windows DLL name is case-insensitive: LibraryImport stubs spell "kernel32.dll" where CsWin32
                // spells "KERNEL32.dll". Other scopes (QCall, Unix library names) still compare exactly.
                if (!(IsWindowsLibrary(module) ? ImageBytes.MatchesAsciiIgnoringCase(image, heaps, scopeName, module) :
                    MatchesAscii(image, heaps, scopeName, module))) continue;

                uint member = Index(image, at + 2, memberWidth);
                int row = (int)(member >> 1);
                if (method != 0 && (row != method || (member & 1) != 1)) continue;
                if (attributes >= 0 && U16(image, at) != (uint)attributes) continue;
                // MemberForwarded tag 1 identifies MethodDef. A matching field
                // or duplicate mapping cannot identify the managed call target.
                if ((member & 1) != 1 || row < 1 || row > counts[6] || found != 0) return -1;
                if (MethodDefinitions.ReadColumn(image, methods, row, 0) != 0 ||
                    (MethodDefinitions.ReadColumn(image, methods, row, 2) & 0x2010) != 0x2010)
                    return -1;
                found = row;
            }
            return found;
        }

        private static bool IsWindowsLibrary(string module) =>
            module.Length > 4 && module[module.Length - 4] == '.' &&
            (module[module.Length - 3] | 32) == 'd' && (module[module.Length - 2] | 32) == 'l' &&
            (module[module.Length - 1] | 32) == 'l';

        // Stage 156 (decision 0083): the ImplMap row of a P/Invoke MethodDef. result receives the
        // mapping flags, the entry-point name and the module name (string heap indices).
        // Returns 1 when found, 0 when the method has no mapping, or -1 for malformed metadata.
        internal static int ForMethod(byte[] image, int[] heaps, int[] methods, int[] counts, int row, int[] result)
        {
            if (counts[28] == 0) return 0;
            int map = MetadataTableRows.TableStart(heaps, methods, counts, 28);
            int modules = MetadataTableRows.TableStart(heaps, methods, counts, 26);
            if (map < 0 || modules < 0) return -1;
            int strings = methods[2];
            int memberWidth = counts[4] < 32768 && counts[6] < 32768 ? 2 : 4;
            int moduleWidth = counts[26] < 65536 ? 2 : 4;
            int width = 2 + memberWidth + strings + moduleWidth;
            for (int i = 0; i < counts[28]; i++)
            {
                uint at = (uint)(map + i * width);
                uint member = Index(image, at + 2, memberWidth);
                // MemberForwarded: tag 1 is MethodDef.
                if ((member & 1) != 1 || (int)(member >> 1) != row) continue;
                uint scope = Index(image, at + (uint)(2 + memberWidth + strings), moduleWidth);
                if (scope == 0 || scope > (uint)counts[26]) return -1;
                result[0] = (int)U16(image, at);
                result[1] = (int)Index(image, at + (uint)(2 + memberWidth), strings);
                result[2] = (int)Index(image, (uint)(modules + ((int)scope - 1) * strings), strings);
                if ((uint)result[1] >= (uint)heaps[3] || (uint)result[2] >= (uint)heaps[3]) return -1;
                return 1;
            }
            return 0;
        }

        private static uint Index(byte[] image, uint at, int width) => width == 2 ? U16(image, at) : U32(image, at);
    }
}
