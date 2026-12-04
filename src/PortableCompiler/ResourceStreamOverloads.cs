using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Swarm G4 (#232): the (Type, string) overload of RuntimeAssembly.GetManifestResourceStream, found beside the bound
    // (string) overload (RuntimeReflectionPlan.ResourceOpen) in CoreLib's RuntimeAssembly.
    internal static class ResourceStreamOverloads
    {
        // Whether `row` is a `GetManifestResourceStream(string)` instance method (the (string) overload of any declaring
        // type; the caller has already fixed the receiver).
        internal static bool IsStringOverloadCall(byte[] image, int[] heaps, int[] layout, int row)
        {
            if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "GetManifestResourceStream"))
                return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1] - 3) return false;
            var cursor = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, heaps[0] + heaps[1], cursor);
            int start = cursor[0];
            return size >= 4 && image[start] == 0x20 && image[start + 1] == 1 && image[start + size - 1] == 0x0e;
        }

        // Whether `row` is declared by CoreLib's System.Reflection.Assembly.
        internal static bool IsCoreAssemblyMember(byte[] image, int[] heaps, int[] layout, int row)
        {
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            return owner > 0 && first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System.Reflection", "Assembly");
        }

        // The row of `instance class Stream GetManifestResourceStream(class Type, string)` in the type that declares
        // `open`, 0 when there is none, or -1 for malformed metadata.
        internal static int FindTyped(byte[] image, int[] heaps, int[] layout, int open)
        {
            int owner = ObjectLayouts.Owner(image, heaps, layout, open, false);
            if (owner < 1) return -1;
            var range = new int[2];
            if (ObjectLayouts.MethodRange(image, heaps, layout, owner, range) < 0) return -1;
            var cursor = new int[1];
            int found = 0;
            for (int row = range[0]; row < range[1]; row++)
            {
                if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "GetManifestResourceStream"))
                    continue;
                int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
                if (blob < 1 || blob >= heaps[1]) continue;
                int size = CompressedUnsigned(image, heaps[0] + blob, heaps[0] + heaps[1], cursor);
                int start = cursor[0];
                // HASTHIS, two parameters, returns a class, then a class parameter and a string.
                if (size < 6 || image[start] != 0x20 || image[start + 1] != 2 || image[start + 2] != 0x12) continue;
                int end = start + size;
                if (CompressedUnsigned(image, start + 3, end, cursor) <= 0 || cursor[0] >= end || image[cursor[0]] != 0x12) continue;
                if (CompressedUnsigned(image, cursor[0] + 1, end, cursor) <= 0 || cursor[0] != end - 1 || image[end - 1] != 0x0e) continue;
                if (found != 0) return -1;
                found = row;
            }
            return found;
        }
    }
}
