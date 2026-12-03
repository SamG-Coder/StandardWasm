using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Decision 0163: the System.Object virtual slots a root (Object-typed) receiver can dispatch.
    // Each is identified by CoreLib's own declaration: instance virtual on System.Object, with the
    // exact name and signature, so an unrelated method of the same name never qualifies.
    internal static class RootObjectSlots
    {
        internal const int None = 0, ToString = 1, Equals = 2, GetHashCode = 3;

        internal static int Identify(byte[] image, int[] heaps, int[] layout, int row)
        {
            if (RuntimeTypeMetadata.IsCoreObjectToString(image, heaps, layout, row)) return ToString;
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x50) != 0x40) return None;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            int kind = MatchesAscii(image, heaps, name, "Equals") ? Equals :
                MatchesAscii(image, heaps, name, "GetHashCode") ? GetHashCode : None;
            if (kind == None) return None;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob > heaps[1] - 5) return None;
            int at = heaps[0] + blob;
            // HASTHIS; Equals: 1 parameter, bool, object. GetHashCode: 0 parameters, int32.
            bool shape = kind == Equals
                ? image[at] == 4 && U32(image, (uint)(at + 1)) == 0x1c020120
                : image[at] == 3 && image[at + 1] == 0x20 && image[at + 2] == 0 && image[at + 3] == 0x08;
            if (!shape) return None;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            return owner > 0 && ObjectLayouts.IsCoreObjectType(image, heaps, layout, owner << 2) ? kind : None;
        }
    }
}
