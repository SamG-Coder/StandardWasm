using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Decision 0180 (trapping mode only): CoreLib's System.Runtime.CompilerServices.Unsafe members
    // are JIT intrinsics. Their IL bodies are placeholders the JIT never runs:
    //   newobj PlatformNotSupportedException::.ctor(); throw
    // optionally after `ldtoken !!T; call GetTypeFromHandle; callvirt ToString; pop` (Add, Subtract).
    // UnsafeCalls lowers the calls it understands; any other call reaches the placeholder and would
    // throw PlatformNotSupportedException, which callers may catch as a feature probe. In trapping
    // mode the placeholder is reported as a located -2 at its newobj instead, so the method becomes a
    // run-time trap that names it. Strict mode keeps compiling the placeholder: a call under a dead
    // `sizeof(T)` guard (SpanHelpers.Reverse<T>) must not fail the build.
    internal static class UnsafePlaceholders
    {
        // The IL offset of the placeholder's newobj when row's body is an Unsafe placeholder, or -1.
        // body is MethodBodies.Read's layout: file offset of the code, then its byte count.
        internal static int Find(byte[] image, int[] layout, int[] heaps, int row, int[] body)
        {
            int size = body[1], at = body[0];
            int newObject = size == 6 ? 0 : size == 22 ? 16 : -1;
            if (newObject < 0 || at < 0 || at + size > image.Length) return -1;
            if (newObject == 16 && (image[at] != 0xd0 || image[at + 5] != 0x28 || image[at + 10] != 0x6f ||
                image[at + 15] != 0x26)) return -1; // ldtoken, call, callvirt, pop
            if (image[at + newObject] != 0x73 || image[at + newObject + 5] != 0x7a) return -1; // newobj, throw
            uint token = U32(image, (uint)(at + newObject + 1));
            if (token >> 24 != 0x06) return -1;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return -1;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (owner < 1 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner,
                "System.Runtime.CompilerServices", "Unsafe")) return -1;
            int constructor = (int)(token & 0xffffff);
            if (constructor < 1 || constructor > counts[6] ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, constructor, 3), ".ctor")) return -1;
            int thrown = ObjectLayouts.Owner(image, heaps, layout, constructor, false);
            return thrown > 0 && ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, thrown,
                "System", "PlatformNotSupportedException") ? newObject : -1;
        }
    }
}
