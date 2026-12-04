using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // #232 (swarm G1): `call String.JoinCore(ReadOnlySpan<char>, ReadOnlySpan<string?>)` inside CoreLib (every
    // String.Join over strings) becomes JoinStringSpans, which StringSpanJoinWasm emits with the body's result.
    // The body itself writes into its fresh string through `ref Unsafe.Add(ref result._firstChar, n)` and
    // Span<char>(ref char, int), which stay located -2. The empty-string literal operand is bound at link time.
    internal static class CoreStringJoin
    {
        // CoreLibCallLowering precondition: only CoreLib's own bodies, with readable tables.
        internal static bool Prepare(CoreLibCallScan scan)
        {
            int[] counts = scan.Counts();
            return counts != null && PlatformAssemblyIdentity.IsCoreLibDefinition(scan.Image, scan.Heaps, scan.Layout, counts);
        }

        // CoreLibCallLowering rule: the match and rewrite at one slot.
        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            int[] records = scan.Records;
            if (records[slot] != Call || records[slot + 3] != 0) return;
            bool concat = IsConcatSpans(scan.Image, scan.Layout, scan.Heaps, scan.Counts(), scan.First, records[slot + 1]);
            if (!concat && !IsJoinCore(scan.Image, scan.Layout, scan.Heaps, scan.Counts(), scan.First, records[slot + 1])) return;
            records[slot] = JoinStringSpans;
            records[slot + 1] = 0;
            records[slot + 3] = concat ? NoSeparator : 0;
        }

        // Operand 3 of JoinStringSpans for String.Concat(ReadOnlySpan<string?>): [values] -> [String], the join with an
        // empty separator (the bodies agree case for case).
        internal const int NoSeparator = 1;

        // static string String.Concat(ReadOnlySpan<string>) in CoreLib: 00 01 0e 15 11 <ReadOnlySpan`1> 01 0e.
        private static bool IsConcatSpans(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int row)
        {
            if (row < 1 || row > counts[6] || (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0 ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "Concat"))
                return false;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            return owner >= 1 && ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System", "String") &&
                IsConcatSignature(image, layout, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4));
        }

        // #232: a MemberRef to System.String.Concat(ReadOnlySpan<string>) from any assembly (C# 13 `params` spans).
        internal static bool IsConcatSpansReference(byte[] image, int[] layout, int[] heaps, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, member, reference) >= 0 &&
                MatchesAscii(image, heaps, (uint)reference[4], "Concat") &&
                SpanMetadata.IsPlatformType(image, layout, heaps, reference[AssemblyReferences.ParentType], "System", "String") &&
                IsConcatSignature(image, layout, heaps, reference[5]);
        }

        private static bool IsConcatSignature(byte[] image, int[] layout, int[] heaps, int blob)
        {
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int at = next[0], end = at + size;
            if (size < 3 || size > limit - at || image[at] != 0 || image[at + 1] != 1 || image[at + 2] != 0x0e) return false;
            return ReadOnlySpanOf(image, layout, heaps, at + 3, end, 0x0e, next) == end;
        }

        // static string String.JoinCore(ReadOnlySpan<char>, ReadOnlySpan<string>):
        // 00 02 0e, then twice 15 11 <ReadOnlySpan`1> 01 <element>, with elements char (03) and string (0e).
        private static bool IsJoinCore(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int row)
        {
            if (row < 1 || row > counts[6] || (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0 ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "JoinCore"))
                return false;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (owner < 1 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System", "String"))
                return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int at = next[0], end = at + size;
            if (size < 3 || size > limit - at || image[at] != 0 || image[at + 1] != 2 || image[at + 2] != 0x0e) return false;
            at = ReadOnlySpanOf(image, layout, heaps, at + 3, end, 0x03, next);
            if (at < 0) return false;
            at = ReadOnlySpanOf(image, layout, heaps, at, end, 0x0e, next);
            return at == end;
        }

        // The end of `15 11 <coded ReadOnlySpan`1> 01 <element>` at `at`, or -1.
        private static int ReadOnlySpanOf(byte[] image, int[] layout, int[] heaps, int at, int end, byte element, int[] next)
        {
            if (end - at < 5 || image[at] != 0x15 || image[at + 1] != 0x11) return -1;
            int span = CompressedUnsigned(image, at + 2, end, next);
            at = next[0];
            if (span <= 0 || end - at < 2 || image[at] != 1 || image[at + 1] != element ||
                !SpanMetadata.IsDefinition(image, layout, heaps, span, false)) return -1;
            return at + 2;
        }
    }
}
