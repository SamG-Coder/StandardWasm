using static PeLibrary.ImageBytes;

namespace PeLibrary
{
    internal static class MonitorMetadata
    {
        internal const int Enter = 1, EnterTaken = 2, Exit = 3;
        // Decision 0144 (Stage 417): the other Monitor members a one-thread launch lowers onto the same
        // changeMonitorDepth import. TryEnterTaken has EnterTaken's signature and the same single-thread
        // meaning; the timeout forms carry an int under the object.
        internal const int TryEnter = 4, TryEnterTimeout = 5, TryEnterTaken = 6, TryEnterTimeoutTaken = 7;
        internal const int Pulse = 8, PulseAll = 9, Wait = 10, WaitTimeout = 11;

        private static bool Member(byte[] image, int[] heaps, uint name) =>
            MatchesAscii(image, heaps, name, "Enter") || MatchesAscii(image, heaps, name, "Exit") ||
            MatchesAscii(image, heaps, name, "TryEnter") || MatchesAscii(image, heaps, name, "Pulse") ||
            MatchesAscii(image, heaps, name, "PulseAll") || MatchesAscii(image, heaps, name, "Wait");

        internal static int Identify(byte[] image, int[] heaps, int[] methods, int row, bool member)
        {
            uint name, blob;
            var counts = new int[45];
            if (member)
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, methods, row, reference) < 0 ||
                    reference[AssemblyReferences.Depth] != 0 ||
                    !MatchesAscii(image, heaps, (uint)reference[2], "Monitor") ||
                    !MatchesAscii(image, heaps, (uint)reference[3], "System.Threading") ||
                    MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                    !PlatformAssemblyIdentity.IsThreadingAssembly(image, heaps, methods, counts,
                        reference[AssemblyReferences.AssemblyRow])) return 0;
                name = (uint)reference[4];
                blob = (uint)reference[5];
            }
            else
            {
                // Original CoreLib callers use a MethodDef in the same image.
                name = (uint)MethodDefinitions.ReadColumn(image, methods, row, 3);
                if (!Member(image, heaps, name)) return 0;
                int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
                if (first < 0 || row < 1 || row > counts[6] ||
                    (MethodDefinitions.ReadColumn(image, methods, row, 2) & 0x10) == 0 ||
                    !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, methods, counts)) return 0;
                int type = ObjectLayouts.Owner(image, heaps, methods, row, false);
                if (!ObjectLayouts.NamedDefinition(image, heaps, methods, counts, first, type, "System.Threading", "Monitor"))
                    return 0;
                blob = (uint)MethodDefinitions.ReadColumn(image, methods, row, 4);
            }
            uint at = (uint)heaps[0] + blob, limit = (uint)heaps[1];
            bool enter = MatchesAscii(image, heaps, name, "Enter"), tryEnter = MatchesAscii(image, heaps, name, "TryEnter");
            bool wait = MatchesAscii(image, heaps, name, "Wait");
            // Signature blobs: length, DEFAULT (0), parameter count, return type, parameters.
            // static void M(object)
            if (Fits(blob, 5, limit) && U32(image, at) == 0x01010004 && image[at + 4] == 0x1c)
                return enter ? Enter : MatchesAscii(image, heaps, name, "Exit") ? Exit :
                    MatchesAscii(image, heaps, name, "Pulse") ? Pulse : MatchesAscii(image, heaps, name, "PulseAll") ? PulseAll : 0;
            // static bool M(object)
            if (Fits(blob, 5, limit) && U32(image, at) == 0x02010004 && image[at + 4] == 0x1c)
                return tryEnter ? TryEnter : wait ? Wait : 0;
            // static bool M(object, int)
            if (Fits(blob, 6, limit) && U32(image, at) == 0x02020005 && U16(image, at + 4) == 0x081c)
                return tryEnter ? TryEnterTimeout : wait ? WaitTimeout : 0;
            // static void M(object, bool&)
            if (Fits(blob, 7, limit) && U32(image, at) == 0x01020006 && U16(image, at + 4) == 0x101c && image[at + 6] == 2)
                return enter ? EnterTaken : tryEnter ? TryEnterTaken : 0;
            // static void TryEnter(object, int, bool&)
            return tryEnter && Fits(blob, 8, limit) && U32(image, at) == 0x01030007 && U32(image, at + 4) == 0x0210081c
                ? TryEnterTimeoutTaken : 0;
        }
    }
}
