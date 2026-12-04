using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Swarm G4 (#232, startup trap list): `x.Equals((object)y)` on two values of one enum T, as generic CoreLib
    // code compiles it for an enum instantiation, in ObjectEqualityComparer<T>.Equals and
    // RuntimeHelpers.EnumEquals<T> (EnumEqualityComparer<T>), which every enum-keyed Dictionary or HashSet uses:
    //
    //   ldarga/ldloca x; ldarg/ldloc y; box T; constrained. T callvirt Object::Equals(object)
    //
    // The CLR runs Enum.Equals: true exactly when the box holds the same enum type with an equal value. The box here
    // always holds a T (the same token as the constrained type), so the result is the equality of the two underlying
    // values. Enum values are on the stack as their widened integer storage, extended the same way for one T, so the
    // four records become `ldarg x; ldarg y; nop; ceq`. Any other shape keeps its existing handling.
    internal static class EnumBoxedEquals
    {
        internal static bool Lower(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] records, int[] clauses, int address)
        {
            int value = records[address + 2] * Width;
            if (value >= records.Length || records[value] != Load || ValueOperands.Entry(records, value / Width, clauses)) return false;
            int box = records[value + 2] * Width;
            if (box >= records.Length || records[box] != BoxValue || ValueOperands.Entry(records, box / Width, clauses)) return false;
            int call = records[box + 2] * Width;
            if (call >= records.Length || records[call] != ConstrainedInstance || ValueOperands.Entry(records, call / Width, clauses) ||
                records[call + 1] != records[box + 1]) return false;
            int token = records[call + 1], table = token >> 24, row = token & 0xffffff;
            int type = table == 0x1b
                ? ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps, owner, row, context, objects, methodArguments)
                : table == 1 || table == 2
                    ? BundleLayouts.RegisterType(bundle, image, layout, heaps, owner, row << 2 | (table == 1 ? 1 : 0), objects, true)
                    : 0;
            if (!ObjectLayouts.IsEnumKey(type)) return false;
            var declaration = new int[2];
            if (ConstrainedValueCalls.ResolveObjectDeclaration(bundle, image, layout, heaps, owner, records[call + 3],
                context, methodArguments, objects, declaration) < 0) return false;
            byte[] core = bundle.Get(declaration[0]);
            var coreLayout = new int[4];
            var coreHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(core, coreLayout, coreHeaps) < 0 ||
                RootObjectSlots.Identify(core, coreHeaps, coreLayout, declaration[1]) != RootObjectSlots.Equals) return false;
            records[address] = Load;
            records[box] = Nop;
            records[call] = Binary;
            records[call + 1] = 0x46; // ceq
            records[call + 3] = 0;
            return true;
        }
    }
}
