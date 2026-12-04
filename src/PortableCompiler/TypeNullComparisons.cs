using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Swarm G4 (#232, ManifestBasedResourceGroveler.CreateResourceSet @0x112, the ResourceManager path:
    // `if (_mediator.UserResourceSet == null)`): `ldnull; call Type::op_Equality(Type, Type)` (or op_Inequality).
    // CoreLib's operator is `ReferenceEquals(left, right) || left is not null && right is not null && left.Equals(right)`,
    // so with a null right operand it is exactly `left is null`, whatever the left value's representation: a Type
    // descriptor, a Type subclass instance or null (decision 0110 keeps those apart, so the call itself was a located
    // -2 for a class-held Type). The pair becomes the reference comparison the CLI defines for that test: ceq for ==,
    // and `cgt.un` against null for != (the form C# emits for `x != null`).
    internal static class TypeNullComparisons
    {
        // CoreLibCallLowering rule: the match and rewrite at one slot. It reads the previous record (its own phase).
        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            int[] records = scan.Records;
            int kind = records[slot];
            bool definition = kind == Call && records[slot + 3] == 0;
            bool member = kind == MemberCall && records[slot + 3] == 0x28;
            if (!definition && !member || slot < Width || records[slot - Width] != NullLiteral ||
                records[slot - Width + 2] * Width != slot || ValueOperands.Entry(records, slot / Width, scan.Clauses)) return;
            int[] counts = scan.Counts();
            if (counts == null) return;
            int equality = Operator(scan.Image, scan.Layout, scan.Heaps, counts, scan.First, records[slot + 1], member);
            if (equality == 0) return;
            records[slot] = Binary;
            records[slot + 1] = equality > 0 ? 0x46 : 0x4b; // ceq, or cgt.un against null
            records[slot + 3] = 0;
        }

        // 1 for System.Type's static op_Equality(Type, Type), -1 for op_Inequality, 0 otherwise.
        private static int Operator(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int row, bool member)
        {
            uint name;
            int blob, parent;
            if (member)
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference) < 0 ||
                    reference[AssemblyReferences.Depth] != 0) return 0;
                name = (uint)reference[4];
                blob = reference[5];
                parent = reference[AssemblyReferences.ParentType];
            }
            else
            {
                if (row < 1 || row > counts[6] || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                    (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0) return 0;
                int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (owner < 1) return 0;
                name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
                parent = owner << 2;
            }
            int result = MatchesAscii(image, heaps, name, "op_Equality") ? 1 : MatchesAscii(image, heaps, name, "op_Inequality") ? -1 : 0;
            if (result == 0 || !SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "Type")) return 0;
            // DEFAULT, two parameters, returns bool, then two class parameters (both System.Type).
            if (blob < 1 || !Fits((uint)blob, 4, (uint)heaps[1])) return 0;
            int at = heaps[0] + blob;
            return image[at + 1] == 0 && image[at + 2] == 2 && image[at + 3] == 2 ? result : 0;
        }
    }
}
