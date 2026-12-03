using static PeLibrary.ImageBytes;

namespace PeLibrary
{
    internal static class MetadataTableRows
    {
        // A successful read, replayed for the same image, start and size: the tables present and their row
        // counts, and the cursor returned. Readers re-read the same header constantly (a large build reads it
        // millions of times, most from the interface and constraint checks), and the image never changes.
        // Entries are immutable and published whole, so threads compiling in parallel (the census) share the
        // slots safely; a lost or replaced slot only means parsing again. Images are never written after
        // loading, so an entry stays true. The slots are hashed per image and start (MetadataMemo.Slot): a
        // bundle can hold more images than a small round-robin table (WinForms has 58), and readers that loop
        // over every image would otherwise miss on every read. The 256 slots can keep up to 256 images alive
        // after their compile.
        private sealed class CountsEntry
        {
            internal readonly byte[] Image;
            internal readonly int Start, Size, Cursor;
            internal readonly int[] Tables, Values;
            internal CountsEntry(byte[] image, int start, int size, int cursor, int[] tables, int[] values)
            {
                Image = image; Start = start; Size = size; Cursor = cursor; Tables = tables; Values = values;
            }
        }
        // Allocated on first use: a field initializer would give the class a static constructor, whose
        // initialization check then runs on every call into the class (measured in the self-hosted compiler).
        private static CountsEntry[] counted;

        internal static int ReadCounts(byte[] image, int start, int size, int[] counts)
        {
            // The header lists tables 0..44 at most (validHigh above bit 12 is unsupported), so an array of 45
            // or more sees every present table and the same cursor; a shorter one stops early and is not cached.
            bool whole = counts.Length >= 45;
            CountsEntry[] slots = counted;
            if (slots == null) counted = slots = new CountsEntry[MetadataMemo.Slots];
            int index = MetadataMemo.Slot(image, start), free = index;
            if (whole)
                for (int probe = 0; probe < MetadataMemo.Probe; probe++)
                {
                    int slot = (index + probe) & (MetadataMemo.Slots - 1);
                    CountsEntry entry = slots[slot];
                    if (entry == null)
                    {
                        if (free == index && slots[free] != null) free = slot;
                        continue;
                    }
                    if (entry.Image != image || entry.Start != start || entry.Size != size) continue;
                    // As a parse would: only the present tables are written.
                    for (int i = 0; i < entry.Tables.Length; i++) counts[entry.Tables[i]] = entry.Values[i];
                    return entry.Cursor;
                }
            int cursor = Parse(image, start, size, counts);
            if (cursor < 0 || !whole) return cursor;
            uint validLow = U32(image, (uint)start + 8), validHigh = U32(image, (uint)start + 12);
            int present = 0;
            for (int table = 0; table < 45; table++)
                if (((table < 32 ? validLow : validHigh) & (1u << (table & 31))) != 0) present++;
            var tables = new int[present];
            var values = new int[present];
            int at = 0;
            for (int table = 0; table < 45; table++)
                if (((table < 32 ? validLow : validHigh) & (1u << (table & 31))) != 0)
                {
                    tables[at] = table;
                    values[at] = counts[table];
                    at++;
                }
            slots[free] = new CountsEntry(image, start, size, cursor, tables, values);
            return cursor;
        }

        private static int Parse(byte[] image, int start, int size, int[] counts)
        {
            if (start < 0 || size < 24 || !Fits((uint)start, (uint)size, (uint)image.Length))
                return MethodDefinitions.Malformed;
            uint header = (uint)start;
            uint end = (uint)(start + size);
            uint heaps = image[header + 6];
            uint validLow = U32(image, header + 8);
            uint validHigh = U32(image, header + 12);
            // This reader handles ordinary ECMA compressed tables. Pointer and ENC
            // tables require different ownership rules. PDB tables use other layouts.
            const uint unsupportedTables = (1u << 3) | (1u << 5) | (1u << 7) |
                (1u << 19) | (1u << 22) | (1u << 30) | (1u << 31);
            if (image[header + 4] != 2 || (heaps & ~7u) != 0 ||
                (validLow & unsupportedTables) != 0 || (validHigh & ~0x1fffu) != 0)
                return MethodDefinitions.Unsupported;
            uint cursor = header + 24;
            for (int table = 0; table < counts.Length; table++)
            {
                uint mask = table < 32 ? validLow : validHigh;
                if ((mask & (1u << (table & 31))) == 0)
                    continue;
                if (!Fits(cursor, 4, end))
                    return MethodDefinitions.Malformed;
                uint count = U32(image, cursor);
                if (count > 0xffffff)
                    return MethodDefinitions.Malformed;
                counts[table] = (int)count;
                cursor += 4;
            }

            return (int)cursor;
        }

        internal static int TableStart(int[] streams, int[] methods, int[] counts, int table)
        {
            int cursor = methods[0] + counts[6] * methods[1];
            int end = streams[4] + streams[5];
            for (int i = 8; i <= table; i++)
            {
                if (counts[i] == 0) continue;
                int width;
                if (i < 17) width = StandaloneSignatures.Width(counts, i, methods[2], methods[3]);
                else width = LaterWidth(counts, i, methods[2], methods[3]);
                if (width == 0 || counts[i] > (end - cursor) / width) return -1;
                if (i == table) return cursor;
                cursor += counts[i] * width;
            }
            return -1;
        }

        private static int LaterWidth(int[] counts, int table, int strings, int blobs)
        {
            if (table == 17 || table == 27) return blobs;
            if (table == 18) return Width(counts[2]) + Width(counts[20]);
            if (table == 20) return 2 + strings + (counts[2] < 16384 && counts[1] < 16384 && counts[27] < 16384 ? 2 : 4);
            if (table == 21) return Width(counts[2]) + Width(counts[23]);
            if (table == 23) return 2 + strings + blobs;
            if (table == 24) return 2 + Width(counts[6]) + (counts[20] < 32768 && counts[23] < 32768 ? 2 : 4);
            if (table == 25) return Width(counts[2]) + 2 * (counts[6] < 32768 && counts[10] < 32768 ? 2 : 4);
            if (table == 26) return strings;
            if (table == 28) return 2 + (counts[4] < 32768 && counts[6] < 32768 ? 2 : 4) + strings + Width(counts[26]);
            if (table == 29) return 4 + Width(counts[4]);
            if (table == 32) return 16 + blobs + 2 * strings;
            if (table == 33) return 4;
            if (table == 34) return 12;
            if (table == 35) return 12 + 2 * blobs + 2 * strings;
            if (table == 36) return 4 + Width(counts[35]);
            if (table == 37) return 12 + Width(counts[35]);
            if (table == 38) return 4 + strings + blobs;
            if (table == 39 || table == 40)
                return 8 + (table == 39 ? 2 * strings : strings) + ImplementationWidth(counts);
            if (table == 41) return 2 * Width(counts[2]);
            if (table == 42) return 4 + strings + (counts[2] < 32768 && counts[6] < 32768 ? 2 : 4);
            if (table == 44) return Width(counts[42]) +
                (counts[2] < 16384 && counts[1] < 16384 && counts[27] < 16384 ? 2 : 4);
            return table == 43 ? blobs + MethodRefWidth(counts) : 0;
        }

        internal static int ImplementationWidth(int[] counts) =>
            counts[38] < 16384 && counts[35] < 16384 && counts[39] < 16384 ? 2 : 4;

        internal static int MethodRefWidth(int[] counts) => counts[6] < 32768 && counts[10] < 32768 ? 2 : 4;

        private static int Width(int count) => count < 65536 ? 2 : 4;
    }
}
