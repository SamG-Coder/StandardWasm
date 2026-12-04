using static PeLibrary.ImageBytes;

namespace PeLibrary
{
    internal static class FrameworkFacadeVersions
    {
        // The selected pure facade may satisfy a known older framework contract (netstandard 2.0 against 2.1).
        // Decision 0038 amendment (#232, lane G): a .NET 9.0 reference to a platform framework assembly binds to the
        // selected 10.0 assembly of the same name, as CoreCLR's TPA binder accepts any requested version up to the one it
        // has. The 10.0.10 shared framework's own System.Text.Encodings.Web references System.Runtime, System.Threading
        // and System.Memory 9.0.0.0, and only System.Runtime is a pure facade. The normal public-key and neutral-culture
        // checks still apply.
        internal static bool Allows(byte[] source, int[] heaps, int[] methods, int[] reference,
            byte[] candidate, uint definition, int[] candidateCounts)
        {
            bool facade = candidateCounts[2] == 1 && candidateCounts[4] == 0 && candidateCounts[6] == 0 &&
                candidateCounts[39] != 0;
            uint version = (uint)reference[0];
            if (U32(source, version + 4) != 0 || U32(candidate, definition + 8) != 0)
                return false;
            uint requested = U32(source, version), selected = U32(candidate, definition + 4);
            bool netstandard = facade && requested == 2 && selected == 0x00010002;
            bool runtime = requested == 9 && selected == 10;
            if (!netstandard && !runtime) return false;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(source, heaps[4], heaps[5], counts) < 0) return false;
            int row = reference[AssemblyReferences.AssemblyRow];
            // netstandard keeps its platform identity; a 9.0 reference needs a framework public-key token and neutral culture.
            return netstandard ? PlatformAssemblyIdentity.IsPlatformAssembly(source, heaps, methods, counts, row, netstandardOnly: true)
                : PlatformAssemblyIdentity.IsFrameworkAssembly(source, heaps, methods, counts, row, null);
        }
    }
}
