using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;
using static PortableCompiler.BranchWasm;

namespace PortableCompiler
{
    // Decision 0218: members of System.Array read on any array value, typically one whose static type is
    // System.Array (an eqref, ObjectLayouts.Representation). `call` or `callvirt` of CoreLib's
    // `int32 Array::get_Length()` and `int32 Array::get_Rank()` become ArrayLength records with these
    // operands, either a user MemberRef or CoreLib's own MethodDef (List<T>'s ICollection.CopyTo). Stack
    // transition [array] -> [int32]; a null receiver raises NullReferenceException, as callvirt does.
    //   Length: ref.cast (ref array), then array.len, the actual vector's length.
    //   Rank: 1, since every such value is a CLI vector.
    // A rank-2 array of decision 0105 shares its element type's vector, with a two-element header, so it
    // would read as a longer vector. A module with both is a located -2 at the first of these operations
    // (MethodCompiler's module-end check). Ordinary `ldlen` keeps its own records and operand.
    internal static class ArrayValues
    {
        // ArrayLength operands, distinct from ldlen's 0 and the SZ-array enumerator's I32.
        // MultiDimensionalRank (lane A, Stage 793, #232 row #2654): CoreLib's
        // `static int32 RuntimeHelpers::GetMultiDimensionalArrayRank(Array)` reads the MethodTable's rank, which is 0 for
        // every CLI vector (Array.GetLowerBound/GetUpperBound/GetLength take their SZ-array path on 0). Behind
        // ArrayValueGuard every such value is a vector, so the result is 0.
        internal const int Length = 0x10001, Rank = 0x10002, MultiDimensionalRank = 0x10003;

        internal static bool IsMember(int operand) => operand == Length || operand == Rank || operand == MultiDimensionalRank;

        // CoreLibCallLowering rule: the match and rewrite at one slot.
        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, records = scan.Records;
            int member = 0;
            if (records[slot] == MemberCall && (records[slot + 3] == 0x28 || records[slot + 3] == 0x6f))
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, records[slot + 1], reference) < 0 ||
                    reference[AssemblyReferences.Depth] != 0 ||
                    !SpanMetadata.IsPlatformType(image, layout, heaps, reference[AssemblyReferences.ParentType], "System", "Array"))
                    return;
                member = Identify(image, heaps, (uint)reference[4], reference[5]);
            }
            else if (records[slot] == Call && (records[slot + 3] == 0 || records[slot + 3] == 1))
            {
                int row = records[slot + 1];
                int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (owner < 1) return;
                if (IsCoreType(image, layout, heaps, owner, "System.Runtime.CompilerServices", "RuntimeHelpers"))
                    member = IdentifyRank(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3),
                        MethodDefinitions.ReadColumn(image, layout, row, 4), owner, layout);
                else if (IsCoreArray(image, layout, heaps, owner))
                    member = Identify(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3),
                        MethodDefinitions.ReadColumn(image, layout, row, 4));
            }
            if (member == 0) return;
            records[slot] = ArrayLength;
            records[slot + 1] = member;
            records[slot + 3] = 0;
        }

        // Length or Rank for `instance int32 get_Length()` / `get_Rank()` (blob 20 00 08), else 0.
        private static int Identify(byte[] image, int[] heaps, uint name, int blob)
        {
            int member = MatchesAscii(image, heaps, name, "get_Length") ? Length :
                MatchesAscii(image, heaps, name, "get_Rank") ? Rank : 0;
            if (member == 0 || blob < 1 || !Fits((uint)blob, 4, (uint)heaps[1])) return 0;
            int at = heaps[0] + blob;
            return image[at] == 3 && image[at + 1] == 0x20 && image[at + 2] == 0 && image[at + 3] == 0x08 ? member : 0;
        }

        private static bool IsCoreArray(byte[] image, int[] layout, int[] heaps, int row) =>
            IsCoreType(image, layout, heaps, row, "System", "Array");

        private static bool IsCoreType(byte[] image, int[] layout, int[] heaps, int row, string space, string name)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            return first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, row, space, name);
        }

        // MultiDimensionalRank for `static int32 GetMultiDimensionalArrayRank(class System.Array)`, else 0.
        private static int IdentifyRank(byte[] image, int[] heaps, uint name, int blob, int owner, int[] layout)
        {
            if (!MatchesAscii(image, heaps, name, "GetMultiDimensionalArrayRank")) return 0;
            var cursor = new int[1];
            int end = SignatureReader.ReadStatic(image, heaps, blob, 1, cursor);
            if (end < 0 || !SignatureReader.TakeElement(image, cursor, end, SignatureReader.Int32)) return 0;
            int type = SignatureReader.ReadClass(image, cursor, end);
            if (cursor[0] != end || type <= 0 || (type & 3) != 0) return 0;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            return first >= 0 && ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type >> 2, "System", "Array")
                ? MultiDimensionalRank : 0;
        }

        // [array] -> [int32]. `reference` holds the receiver (any representation), `result` the int32 spill.
        internal static int Emit(byte[] code, int used, int operand, int reference, int result)
        {
            used = GuardNull(code, used, reference);
            if (operand == Rank || operand == MultiDimensionalRank)
                used = Const(code, used, operand == Rank ? 1 : 0);
            else
            {
                used = Local(code, used, 0x20, reference);
                code[used++] = 0xfb; code[used++] = 0x16; code[used++] = 0x6a; // ref.cast (ref array)
                code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            }
            return Local(code, used, 0x21, result);
        }
    }
}
