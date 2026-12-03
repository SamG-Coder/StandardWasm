using static PeLibrary.ImageBytes;

namespace PeLibrary
{
    internal static class CompressedTables
    {
        internal static int Find(byte[] image, int[] layout) =>
            FindWithHeaps(image, layout, new int[8]);

        // A successful find, replayed for the same image: the MethodDef count, the layout and the heaps.
        // Readers locate the same image's tables constantly (every pass of the demand fixed point repeats the
        // interface, constraint and primitive lookups, which loop over every bundle image), and an image is
        // never written after loading. Entries are immutable and published whole, so parallel compiles share
        // the slots safely; a lost or replaced slot only means locating again. Hashed per image
        // (MetadataMemo.Slot). Allocated on first use: a static initializer would add a class
        // initialization check to every call in the self-hosted compiler.
        private sealed class Found
        {
            internal readonly byte[] Image;
            internal readonly int Count;
            internal readonly int[] Layout, Heaps;
            internal Found(byte[] image, int count, int[] layout, int[] heaps)
            {
                Image = image; Count = count; Layout = layout; Heaps = heaps;
            }
        }

        private static Found[] found;

        internal static int FindWithHeaps(byte[] image, int[] layout, int[] heaps)
        {
            Found[] slots = found;
            if (slots == null) found = slots = new Found[MetadataMemo.Slots];
            int index = MetadataMemo.Slot(image, 0), free = index;
            for (int probe = 0; probe < MetadataMemo.Probe; probe++)
            {
                int slot = (index + probe) & (MetadataMemo.Slots - 1);
                Found entry = slots[slot];
                if (entry == null)
                {
                    if (free == index && slots[free] != null) free = slot;
                    continue;
                }
                if (entry.Image != image || layout.Length < 4 || heaps.Length < 8) continue;
                // As a locate would: every heap slot is cleared, then the eight heap words and four layout words written.
                for (int i = 8; i < heaps.Length; i++) heaps[i] = 0;
                for (int i = 0; i < 8; i++) heaps[i] = entry.Heaps[i];
                for (int i = 0; i < 4; i++) layout[i] = entry.Layout[i];
                return entry.Count;
            }
            int count = Locate(image, layout, heaps);
            if (count >= 0 && layout.Length >= 4 && heaps.Length >= 8)
            {
                var keptLayout = new int[4];
                var keptHeaps = new int[8];
                for (int i = 0; i < 4; i++) keptLayout[i] = layout[i];
                for (int i = 0; i < 8; i++) keptHeaps[i] = heaps[i];
                slots[free] = new Found(image, count, keptLayout, keptHeaps);
            }
            return count;
        }

        private static int Locate(byte[] image, int[] layout, int[] heaps)
        {
            for (int i = 0; i < heaps.Length; i++) heaps[i] = 0;
            var root = new int[2];
            if (PeLocator.LocateMetadata(image, root) != 0)
                return MethodDefinitions.Malformed;
            int directory = MetadataStreams.ReadDirectoryStart(image, root[0], root[1]);
            if (directory < 0)
                return MethodDefinitions.Malformed;
            int[] streams = new int[(int)U16(image, (uint)directory - 2) * MetadataStreams.RecordWidth];
            int count = MetadataStreams.Read(image, root[0], root[1], streams);
            if (count < 0)
                return MethodDefinitions.Malformed;

            int compressed = -1, uncompressed = -1;
            for (int i = 0; i < count; i++)
            {
                int slot = i * MetadataStreams.RecordWidth;
                int name = streams[slot];
                // Compare the names #Blob and #Strings as little-endian ASCII words.
                if (streams[slot + 1] == 5 && U32(image, (uint)name) == 0x6f6c4223 && image[name + 4] == 'b')
                {
                    heaps[0] = streams[slot + 2];
                    heaps[1] = streams[slot + 3];
                }
                if (streams[slot + 1] == 8 && U32(image, (uint)name) == 0x72745323 &&
                    U32(image, (uint)name + 4) == 0x73676e69)
                {
                    heaps[2] = streams[slot + 2];
                    heaps[3] = streams[slot + 3];
                }
                if (streams[slot + 1] == 3 && U16(image, (uint)name) == 0x5523 && image[name + 2] == 'S')
                {
                    heaps[6] = streams[slot + 2];
                    heaps[7] = streams[slot + 3];
                }
                if (streams[slot + 1] != 2 || image[name] != '#')
                    continue;
                if (image[name + 1] == '~')
                    compressed = slot;
                else if (image[name + 1] == '-')
                    uncompressed = slot;
            }
            if (uncompressed >= 0)
                return MethodDefinitions.Unsupported;
            if (compressed < 0)
                return MethodDefinitions.Missing;
            heaps[4] = streams[compressed + 2];
            heaps[5] = streams[compressed + 3];
            return MethodDefinitions.ReadLayout(image, heaps[4], heaps[5], layout);
        }
    }
}
