using PeLibrary;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class StaticPrimitiveSpans
    {
        internal static int Lower(byte[] image, int[] layout, int[] heaps, int[] records, int[] clauses,
            byte[] data, int[] used, int[] location)
        {
            int[] counts = null, spec = null, backing = null;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != FieldToken) continue;
                int call = records[slot + 2] * Width;
                if (call >= records.Length || records[call] != MethodSpecCall || records[call + 3] != 0 ||
                    ValueOperands.Entry(records, call / Width, clauses)) continue;
                if (counts == null)
                {
                    counts = new int[45];
                    int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
                    if (first < 0) return first;
                    spec = new int[MethodSpecifications.Width];
                    backing = new int[1];
                }
                int element = StaticSpanMetadata.CreateSpanElement(image, layout, heaps, counts, records[call + 1], spec);
                // #401: uint tables (DateTime.DaysToMonth365/366) share the int32 layout.
                if (element == 9) element = 8;
                // #232 (G1b): ulong tables (FormattingHelpers.CountDigits(ulong)) share the int64 layout.
                if (element == 0x0b) element = 0x0a;
                // #232 (G1b, Stage 875): short tables (Grisu3's CachedPowersDecimalExponent) fill the packed 16-bit vector
                // that ReadOnlyInt16Span reads with sign extension (ldind.i2).
                if (element != 6 && element != 8 && element != 0x0a) continue;

                // The original field handle is consumed by the intrinsic.
                // Keep the descriptor scoped to immutable, naturally aligned RVA data.
                // #273: int and long tables (CountDigits reads a ReadOnlySpan<long>).
                int elementBytes = element == 6 ? 2 : element == 8 ? 4 : 8;
                int spanType = element == 6 ? ReadOnlyInt16Span : element == 8 ? ReadOnlyInt32Span : ReadOnlyInt64Span;
                if (location.Length != 0) location[2] = slot / Width;
                int source = ArrayInitializerMetadata.FindStaticData(image, heaps, layout, records[slot + 1], 0,
                    backing, alignment: elementBytes);
                if (source < 0) return source;
                int count = backing[0] / elementBytes;
                int bytes = count * elementBytes, offset = used[0];
                if (bytes > data.Length - offset) return -3;
                for (int i = 0; i < bytes; i++) data[offset + i] = image[source + i];
                used[0] = offset + bytes;

                records[slot] = LoadStaticPrimitiveSpan;
                records[slot + 1] = offset;
                records[slot + 2] = records[call + 2];
                records[slot + 3] = spanType;
                // These records are inside the field token operand.
                records[slot + Width + 1] = count;
                records[slot + Width + 2] = element == 6 ? Chars : element == 8 ? Ints : Longs;
                records[call] = 0;
                if (element != 6)
                    ElementThroughReference(image, layout, heaps, counts, records, clauses, records[slot + 2] * Width, spanType);
            }
            return 0;
        }

        // #232 (G1b): `MemoryMarshal.GetReference(table); <index>; Unsafe.Add(ref, index); ldind` straight after the table, as
        // FormattingHelpers.CountDigits(ulong) reads its ulong table: the same element read as table[index] (SpanRead).
        // Unsafe.Add does not check the index; SpanRead does, so an index outside the table throws instead of reading past it.
        private static void ElementThroughReference(byte[] image, int[] layout, int[] heaps, int[] counts, int[] records,
            int[] clauses, int reference, int spanType)
        {
            if (reference < 0 || reference >= records.Length || records[reference] != MethodSpecCall ||
                ValueOperands.Entry(records, reference / Width, clauses) ||
                !IsPlatformMethod(image, layout, heaps, counts, records[reference + 1], "System.Runtime.InteropServices", "MemoryMarshal",
                    "GetReference")) return;
            int index = RecordWalk.Following(records, reference, clauses);
            if (index < 0 || records[index] != Load && records[index] != Constant) return;
            int add = RecordWalk.Following(records, index, clauses);
            // UnsafeCalls has already lowered CoreLib's own Unsafe.Add<T> to OffsetLocation (extra 0; Subtract is 1).
            if (add < 0 || (records[add] != OffsetLocation || records[add + 3] != 0) && (records[add] != MethodSpecCall ||
                !IsPlatformMethod(image, layout, heaps, counts, records[add + 1], "System.Runtime.CompilerServices", "Unsafe", "Add"))) return;
            int load = RecordWalk.Following(records, add, clauses);
            int indirect = spanType == ReadOnlyInt64Span ? 0x4c : 0x4a;
            if (load < 0 || records[load] != LoadIndirect ||
                records[load + 1] != indirect && !(indirect == 0x4a && records[load + 1] == 0x4b)) return;
            records[reference] = Nop;
            records[add] = SpanRead;
            records[add + 1] = spanType == ReadOnlyInt64Span ? Longs : Ints;
            records[add + 2] = records[load + 2];
            records[add + 3] = spanType;
            records[load] = 0;
        }

        // A MethodSpec instantiating the named static method of the named CoreLib or referenced platform type.
        private static bool IsPlatformMethod(byte[] image, int[] layout, int[] heaps, int[] counts, int token, string space,
            string type, string name)
        {
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, token, spec) < 0) return false;
            int target = spec[MethodSpecifications.Target], method = target >> 1;
            if ((target & 1) == 0)
            {
                int owner = ObjectLayouts.Owner(image, heaps, layout, method, false);
                return owner > 0 && ImageBytes.MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, method, 3), name) &&
                    SpanMetadata.IsPlatformType(image, layout, heaps, owner << 2, space, type);
            }
            var member = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, method, member) >= 0 &&
                ImageBytes.MatchesAscii(image, heaps, (uint)member[4], name) &&
                SpanMetadata.MatchReference(image, layout, heaps, counts, member, space, type);
        }
    }
}
