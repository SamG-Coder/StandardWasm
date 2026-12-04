using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // One table-driven pass for the record rewrites that recognize CoreLib calls and shapes in a decoded
    // method body (#329 consolidation; formerly one hand-written scan per lowering). A rule contributes:
    // - Prepare (optional): a once-per-method precondition. A false result skips the rule.
    // - Visit: its match and rewrite at one slot. Calling CoreLibCallScan.Stop ends the rule for the
    //   rest of this method, as the old pass's `return` did (for example when the metadata tables
    //   cannot be read).
    // - Finish (optional): work after its scan, such as IsaFolding's unreachable-code sweep.
    //
    // A phase is the rules between two 0 entries of a table. Its rules share one scan: at each slot they
    // run in table order. That equals running them as consecutive passes because a fused rule reads
    // and rewrites only its own slot (and the reserved operand records inside its own instruction),
    // never a record another rule of its phase matches. A rule that reads neighbouring records gets a
    // phase of its own. The tables keep the old pass order, and each table runs where its passes ran.
    internal static class CoreLibCallLowering
    {
        internal const int IsaFold = 1, WideMultiplyDivide = 2, PlatformThrows = 3, UnsafeCall = 4, VolatileCall = 5,
            Simd = 6, ArrayCloneCall = 7, Tuples = 8, ArraySort = 9, ArrayBinarySearchCall = 10, ArrayFill = 11,
            ArrayResize = 12, PointerFill = 13, FreshMoves = 14, ByteViews = 15, StringAllocation = 16,
            CopyBlock = 17, AsciiCase = 18, ArrayCopyCall = 19, StringJoin = 20, ProbabilisticMaps = 21,
            ArrayValueMembers = 22, CharacterMoves = 23, ByteMoves = 24, TypeNullComparison = 25;

        // Right after decoding: feature-query folding first, then the call-shape rewrites.
        private static readonly int[] Decoded =
        {
            IsaFold, 0, WideMultiplyDivide, 0, PlatformThrows, 0, ProbabilisticMaps, 0, UnsafeCall, 0,
            VolatileCall, Simd, ArrayCloneCall, ArrayValueMembers, 0, Tuples, 0,
        };

        // After FlatInlineArrays: the generic Array helpers, Array.Resize over a field, static or local,
        // Array.Copy between proven primitive arrays, then the Span<T>(void*, int) fills.
        private static readonly int[] ArrayCalls =
            { ArraySort, ArrayBinarySearchCall, ArrayFill, 0, ArrayResize, 0, ArrayCopyCall, 0, PointerFill, 0 };

        // After the CoreLib string-body lowerings.
        private static readonly int[] FreshStrings = { FreshMoves, 0, ByteViews, 0 };

        // Last, before calls are linked: the CoreLib calls every earlier pass leaves alone.
        private static readonly int[] RemainingCalls = { StringAllocation, CopyBlock, AsciiCase, StringJoin, CharacterMoves, ByteMoves, 0, TypeNullComparison, 0 };

        internal static void LowerDecoded(CoreLibCallScan scan) => Run(scan, Decoded);
        internal static void LowerArrayCalls(CoreLibCallScan scan) => Run(scan, ArrayCalls);
        internal static void LowerFreshStrings(CoreLibCallScan scan) => Run(scan, FreshStrings);
        internal static void LowerRemainingCalls(CoreLibCallScan scan) => Run(scan, RemainingCalls);

        private static void Run(CoreLibCallScan scan, int[] table)
        {
            int[] records = scan.Records;
            for (int start = 0; start < table.Length;)
            {
                int end = start;
                while (table[end] != 0) end++;
                var active = new bool[end - start];
                for (int rule = start; rule < end; rule++) active[rule - start] = Prepare(table[rule], scan);
                for (int slot = 0; slot < records.Length; slot += Width)
                    for (int rule = start; rule < end; rule++)
                    {
                        if (!active[rule - start]) continue;
                        scan.Stopped = false;
                        Visit(table[rule], scan, slot);
                        if (scan.Stopped) active[rule - start] = false;
                    }
                // A stopped rule ended early, as the old pass returned before its post-loop work.
                for (int rule = start; rule < end; rule++)
                    if (active[rule - start]) Finish(table[rule], scan);
                start = end + 1;
            }
        }

        private static bool Prepare(int rule, CoreLibCallScan scan)
        {
            switch (rule)
            {
                case PointerFill: return PointerSpanFill.Prepare(scan);
                case FreshMoves: return FreshStringMoves.Prepare(scan);
                case StringAllocation: return CoreStringAllocation.Prepare(scan);
                case CopyBlock: return CopyBlockToNative.Prepare(scan);
                case StringJoin: return CoreStringJoin.Prepare(scan);
                case CharacterMoves: return CoreCharacterMoves.Prepare(scan);
                case ByteMoves: return CoreByteMoves.Prepare(scan);
                default: return true;
            }
        }

        private static void Visit(int rule, CoreLibCallScan scan, int slot)
        {
            switch (rule)
            {
                case IsaFold: IsaFolding.Visit(scan, slot); break;
                case WideMultiplyDivide: PortableCompiler.WideMultiplyDivide.Visit(scan, slot); break;
                case PlatformThrows: PlatformExceptionThrows.Visit(scan, slot); break;
                case ProbabilisticMaps: ProbabilisticMapCalls.Visit(scan, slot); break;
                case UnsafeCall: UnsafeCalls.Visit(scan, slot); break;
                case VolatileCall: VolatileCalls.Visit(scan, slot); break;
                case Simd: SimdVectors.Visit(scan, slot); break;
                case ArrayCloneCall: ArrayClone.Visit(scan, slot); break;
                case ArrayValueMembers: ArrayValues.Visit(scan, slot); break;
                case Tuples: WideTuples.Visit(scan, slot); break;
                case ArraySort: ArraySortPrimitive.Visit(scan, slot); break;
                case ArrayBinarySearchCall: ArrayBinarySearch.Visit(scan, slot); break;
                case ArrayFill: ArrayFillPrimitive.Visit(scan, slot); break;
                case ArrayResize: ArrayResizeField.Visit(scan, slot); break;
                case ArrayCopyCall: ArrayCopyElements.Visit(scan, slot); break;
                case PointerFill: PointerSpanFill.Visit(scan, slot); break;
                case FreshMoves: FreshStringMoves.Visit(scan, slot); break;
                case ByteViews: StringByteViews.Visit(scan, slot); break;
                case StringAllocation: CoreStringAllocation.Visit(scan, slot); break;
                case CopyBlock: CopyBlockToNative.Visit(scan, slot); break;
                case AsciiCase: AsciiCaseConversions.Visit(scan, slot); break;
                case StringJoin: CoreStringJoin.Visit(scan, slot); break;
                case CharacterMoves: CoreCharacterMoves.Visit(scan, slot); break;
                case ByteMoves: CoreByteMoves.Visit(scan, slot); break;
                case TypeNullComparison: TypeNullComparisons.Visit(scan, slot); break;
            }
        }

        private static void Finish(int rule, CoreLibCallScan scan)
        {
            switch (rule)
            {
                case IsaFold: IsaFolding.Finish(scan); break;
                case UnsafeCall: UnsafeCalls.Finish(scan); break;
                case PointerFill: PointerSpanFill.Finish(scan); break;
            }
        }

        // `call Array::<name><T>(...)` as a one-argument MethodSpec over a single-byte (primitive) element:
        // the element's ELEMENT_TYPE code, with the System.Array member reference read into `member`, or 0.
        // Shared by the Array.Sort, BinarySearch and Fill rules; each then checks its own signature.
        internal static int GenericArrayMethod(CoreLibCallScan scan, int slot, string name, int[] member)
        {
            int[] records = scan.Records;
            if (records[slot] != MethodSpecCall || records[slot + 3] != 0) return 0;
            int[] counts = scan.Counts();
            if (counts == null) { scan.Stop(); return 0; }
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps;
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, records[slot + 1], spec) < 0 ||
                spec[MethodSpecifications.Arity] != 1 ||
                spec[MethodSpecifications.Arguments] + 1 != spec[MethodSpecifications.End]) return 0;
            int element = image[spec[MethodSpecifications.Arguments]];
            int target = spec[MethodSpecifications.Target];
            if ((target & 1) == 0) return 0;
            if (AssemblyReferences.ReadMember(image, heaps, layout, target >> 1, member) < 0 ||
                member[AssemblyReferences.Depth] != 0 || !ImageBytes.MatchesAscii(image, heaps, (uint)member[4], name) ||
                !SpanMetadata.IsPlatformType(image, layout, heaps, member[AssemblyReferences.ParentType], "System", "Array"))
                return 0;
            return element;
        }
    }

    // The per-method state the CoreLib call rules share: the decoded records and the image's metadata
    // table counts, read once on first use, plus the inputs and carried state of particular rules.
    internal sealed class CoreLibCallScan
    {
        internal readonly byte[] Image;
        internal readonly int[] Layout, Heaps, Records, Clauses;
        internal readonly int Parameters;
        internal readonly bool CoreLibBundled;
        internal readonly UnsafeCalls.Context UnsafeContext;
        // Set by Stop during one Visit; the driver then disables that rule for this method.
        internal bool Stopped;
        // Rule state carried from Prepare and Visit to Finish (one owner each).
        internal bool IsaChanged; // IsaFolding
        internal bool BitwiseBranchFolded; // UnsafeCalls: an IsBitwiseEquatable<T> branch became unconditional
        internal int[] PointerSites; // PointerSpanFill: candidate sites
        internal int PointerSiteCount;
        internal bool[] BranchTargets; // FreshStringMoves
        private int[] counts;
        private int first;
        private bool countsRead;

        internal CoreLibCallScan(byte[] image, int[] layout, int[] heaps, int[] records, int[] clauses,
            int parameters, bool coreLibBundled, UnsafeCalls.Context unsafeContext)
        {
            Image = image;
            Layout = layout;
            Heaps = heaps;
            Records = records;
            Clauses = clauses;
            Parameters = parameters;
            CoreLibBundled = coreLibBundled;
            UnsafeContext = unsafeContext;
        }

        // The metadata table row counts, or null when they cannot be read.
        internal int[] Counts()
        {
            if (!countsRead)
            {
                countsRead = true;
                var read = new int[45];
                first = MetadataTableRows.ReadCounts(Image, Heaps[4], Heaps[5], read);
                if (first >= 0) counts = read;
            }
            return counts;
        }

        // The first table row offset returned with the counts (valid once Counts is non-null).
        internal int First => first;

        internal void Stop() => Stopped = true;
    }
}
