using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // #273: System.Text.Ascii's UTF-16 case conversions,
    //
    //   OperationStatus ToUpper(ReadOnlySpan<char> source, Span<char> destination, out int charsWritten)
    //   OperationStatus ToLower(ReadOnlySpan<char> source, Span<char> destination, out int charsWritten)
    //   OperationStatus ToUpperInPlace(Span<char> value, out int charsWritten)
    //   OperationStatus ToLowerInPlace(Span<char> value, out int charsWritten)
    //
    // as TextInfo.ChangeCaseCommon reaches them from ordinal-ignore-case hashing (ConcurrentDictionary,
    // Dictionary<string, T> with StringComparer.OrdinalIgnoreCase). CoreLib's bodies reinterpret both spans
    // as bytes for their overlap test (MemoryMarshal.AsBytes) and then run pointer loops over pinned spans,
    // neither of which has a representation for managed char arrays. The direct call becomes the
    // AsciiChangeCase record, whose emitter (AsciiSpanCaseWasm) gives Ascii.ChangeCase's exact results:
    //
    //   - overlapping, non-empty source and destination throw InvalidOperationException
    //     (ThrowHelper.ThrowInvalidOperationException(ExceptionResource.InvalidOperation_SpanOverlappedOperation),
    //     bound at link time) before anything is written;
    //   - n = min(source.Length, destination.Length) units convert in order while they are ASCII (< 0x80);
    //     only 'a'..'z' or 'A'..'Z' change, and nothing past the converted prefix is written;
    //   - charsWritten = the converted count; the status is InvalidData when a non-ASCII unit stopped the
    //     loop, else DestinationTooSmall when the source was longer, else Done.
    //
    // The in-place forms convert their one span the same way and return Done or InvalidData.
    internal static class AsciiCaseConversions
    {
        // Operand bits of the AsciiChangeCase record.
        internal const int Upper = 1, InPlace = 2;
        // OperationStatus values.
        internal const int Done = 0, DestinationTooSmall = 1, InvalidData = 3;

        // Rewrites direct calls in this method's records; run before calls are linked.
        internal static void Lower(byte[] image, int[] layout, int[] heaps, int[] records)
        {
            int[] counts = null;
            int first = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                bool definition = records[slot] == Call && records[slot + 3] == 0;
                bool reference = records[slot] == MemberCall && records[slot + 3] == 0x28;
                if (!definition && !reference) continue;
                if (counts == null)
                {
                    counts = new int[45];
                    first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
                    if (first < 0) return;
                }
                int mode = definition ? IdentifyDefinition(image, layout, heaps, counts, first, records[slot + 1])
                    : IdentifyReference(image, layout, heaps, counts, records[slot + 1]);
                if (mode < 0) continue;
                records[slot] = AsciiChangeCase;
                records[slot + 1] = mode;
                records[slot + 3] = 0;
                // Reserved operand records of the call instruction: the bound throw helper (function + 1) and
                // the ExceptionResource value, filled in when the method's calls are linked.
                records[slot + Width + 1] = 0;
                records[slot + Width + 2] = 0;
            }
        }

        private static int IdentifyDefinition(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int row)
        {
            if (row < 1 || row > counts[6] || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return -1;
            // public static, not special
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x0817) != 0x0016) return -1;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (owner < 1 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System.Text", "Ascii"))
                return -1;
            return Mode(image, layout, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3),
                MethodDefinitions.ReadColumn(image, layout, row, 4));
        }

        private static int IdentifyReference(byte[] image, int[] layout, int[] heaps, int[] counts, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference) < 0 ||
                !SpanMetadata.MatchReference(image, layout, heaps, counts, reference, "System.Text", "Ascii", includeMemory: true))
                return -1;
            return Mode(image, layout, heaps, (uint)reference[4], reference[5]);
        }

        // The record operand for a matching name and signature, else -1.
        private static int Mode(byte[] image, int[] layout, int[] heaps, uint name, int blob)
        {
            int mode = MatchesAscii(image, heaps, name, "ToUpper") ? Upper :
                MatchesAscii(image, heaps, name, "ToLower") ? 0 :
                MatchesAscii(image, heaps, name, "ToUpperInPlace") ? Upper | InPlace :
                MatchesAscii(image, heaps, name, "ToLowerInPlace") ? InPlace : -1;
            if (mode < 0 || blob < 1 || blob >= heaps[1]) return -1;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0];
            if (size < 4 || size > end - at) return -1;
            end = at + size;
            bool inPlace = (mode & InPlace) != 0;
            // static valuetype OperationStatus M(...): default convention, 2 or 3 parameters
            if (image[at] != 0 || image[at + 1] != (inPlace ? 2 : 3) || image[at + 2] != 0x11) return -1;
            CompressedUnsigned(image, at + 3, end, next);
            at = next[0];
            if (!inPlace)
            {
                at = CharacterSpan(image, layout, heaps, at, end, next, writable: false);
                if (at < 0) return -1;
            }
            at = CharacterSpan(image, layout, heaps, at, end, next, writable: true);
            // out int: byref int32, and nothing after it
            return at >= 0 && end - at == 2 && image[at] == 0x10 && image[at + 1] == 0x08 ? mode : -1;
        }

        // genericinst valuetype (ReadOnly)Span`1<char>; returns the offset after it, or -1.
        private static int CharacterSpan(byte[] image, int[] layout, int[] heaps, int at, int end, int[] next, bool writable)
        {
            if (end - at < 6 || image[at] != 0x15 || image[at + 1] != 0x11) return -1;
            int span = CompressedUnsigned(image, at + 2, end, next);
            at = next[0];
            if (span <= 0 || end - at < 2 || image[at] != 1 || image[at + 1] != 0x03 ||
                !SpanMetadata.IsDefinition(image, layout, heaps, span, writable)) return -1;
            return at + 2;
        }

        internal static int BindOverlapFailures(BundleImages bundle, int[] records, int[] depths, int[] owners, int[] rows,
            int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects,
            int functions, int[] location)
        {
            for (int pc = 0; pc < depths.Length; pc++)
            {
                int slot = pc * Width;
                if (records[slot] != AsciiChangeCase || depths[pc] == 0 || (records[slot + 1] & InPlace) != 0 ||
                    records[slot + Width + 1] != 0) continue;
                if (location.Length != 0) location[2] = pc;
                functions = BindOverlapFailure(bundle, records, slot, owners, rows, contexts, bases, indices, arities,
                    offsets, signatures, objects, functions);
                if (functions < 0) return functions;
            }
            return functions;
        }

        // Binds CoreLib's ThrowHelper.ThrowInvalidOperationException(ExceptionResource) and records it and the
        // overlap resource in the record's reserved operand records. Returns the new function count.
        private static int BindOverlapFailure(BundleImages bundle, int[] records, int slot, int[] owners, int[] rows,
            int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects,
            int functions)
        {
            var layout = new int[4];
            var heaps = new int[8];
            for (int owner = 0; owner < bundle.Count; owner++)
            {
                byte[] image = bundle.Get(owner);
                if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
                var counts = new int[45];
                if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return -1;
                if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) continue;
                int resources = ObjectLayouts.FindTypeDefinition(image, heaps, layout, "System", "ExceptionResource");
                int helper = FindHelper(image, layout, heaps, resources);
                int resource = ResourceValue(image, layout, heaps, resources, "InvalidOperation_SpanOverlappedOperation");
                if (helper <= 0 || resource < 0) return -2;
                if (indices[bases[owner] + helper] == 0)
                {
                    functions = MethodCompiler.Register(bundle, image, layout, heaps, owner, helper, 0, owners, rows, contexts,
                        bases, indices, arities, offsets, signatures, objects, functions);
                    if (functions < 0) return functions;
                }
                records[slot + Width + 1] = indices[bases[owner] + helper];
                records[slot + Width + 2] = resource;
                return functions;
            }
            return -2;
        }

        // static void ThrowInvalidOperationException(valuetype ExceptionResource)
        private static int FindHelper(byte[] image, int[] layout, int[] heaps, int resources)
        {
            int type = ObjectLayouts.FindTypeDefinition(image, heaps, layout, "System", "ThrowHelper");
            var range = new int[2];
            if (type <= 0 || resources <= 0 || ObjectLayouts.MethodRange(image, heaps, layout, type, range) < 0) return 0;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            for (int row = range[0]; row < range[1]; row++)
            {
                if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x0010) == 0 ||
                    !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "ThrowInvalidOperationException"))
                    continue;
                int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
                if (blob < 1 || blob >= heaps[1]) continue;
                int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
                int at = next[0];
                if (size < 5 || size > end - at || image[at] != 0 || image[at + 1] != 1 || image[at + 2] != 1 ||
                    image[at + 3] != 0x11) continue;
                int coded = CompressedUnsigned(image, at + 4, end, next);
                if (next[0] == at + size && coded == resources << 2) return row;
            }
            return 0;
        }

        // The value of an ExceptionResource literal, or -1.
        private static int ResourceValue(byte[] image, int[] layout, int[] heaps, int resources, string name)
        {
            if (resources <= 0) return -1;
            var shape = new int[5];
            if (ObjectLayouts.ReadShape(image, heaps, layout, resources, shape, true) <= 0 || shape[2] < 2) return -1;
            var values = new ulong[shape[2]];
            var names = new int[shape[2]];
            var fields = new int[shape[2]];
            if (EnumLiteralMetadata.Read(image, heaps, layout, resources, shape, values, names, fields) < 0) return -1;
            for (int i = 0; i < names.Length; i++)
                if (names[i] < 0 && MatchesAscii(image, heaps, (uint)-names[i], name) && values[i] <= int.MaxValue)
                    return (int)values[i];
            return -1;
        }
    }
}
