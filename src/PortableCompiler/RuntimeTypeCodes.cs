using PeLibrary;

namespace PortableCompiler
{
    // #315: static Type.GetTypeCode(Type) over runtime descriptors (RuntimeTypeCode). CoreLib's body reaches
    // RuntimeType.GetTypeCodeImpl and Type.GetRuntimeTypeCode, which read CorElementType through the
    // runtime type handle. Each descriptor's TypeCode is fixed when the program is linked instead:
    //
    //   System.DBNull 2, the primitives Boolean..Double 3..14, Decimal 15, DateTime 16, String 18;
    //   an enum takes its underlying integer type's code (SByte..UInt64);
    //   every other class, struct, interface, array, generic definition or closed instantiation is Object (1).
    //
    // That matches GetRuntimeTypeCode. An enum over char or bool, an enum nested in a generic type, or a
    // synthesized descriptor gets no entry; the generated table traps for it rather than answer Object.
    internal static class RuntimeTypeCodes
    {
        private const int Object = 1;
        private static readonly string[] Names =
        {
            "DBNull", "Boolean", "Char", "SByte", "Byte", "Int16", "UInt16", "Int32", "UInt32",
            "Int64", "UInt64", "Single", "Double", "Decimal", "DateTime", "String",
        };
        private static readonly int[] Codes = { 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 18 };

        // Pairs (owner, TypeDef row) of the CoreLib definitions above, -1 where absent; null if an image is malformed.
        internal static int[] Identities(BundleImages bundle)
        {
            var identities = new int[2 * Names.Length];
            for (int i = 0; i < identities.Length; i++) identities[i] = -1;
            var layout = new int[4];
            var heaps = new int[8];
            for (int owner = 0; owner < bundle.Count; owner++)
            {
                byte[] image = bundle.Get(owner);
                if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return null;
                var counts = new int[45];
                int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
                if (first < 0) return null;
                if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) continue;
                for (int row = 1; row <= counts[2]; row++)
                    for (int name = 0; name < Names.Length; name++)
                    {
                        if (!ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, row, "System", Names[name])) continue;
                        identities[2 * name] = owner;
                        identities[2 * name + 1] = row;
                        break;
                    }
            }
            return identities;
        }

        // The TypeCode of the descriptor (owner, row), or -2 when it is not established here.
        internal static int Of(BundleImages bundle, int[] objects, int owner, int row, int[] layout, int[] heaps,
            int[] identities, int[] enumIdentity, int[] parent)
        {
            if (row >= RuntimeTypeTokens.PrimitiveVectorKey)
                return owner == AssemblyBundle.ObjectOwner &&
                    ArrayTypeRefs.Storage(row - RuntimeTypeTokens.PrimitiveVectorKey) != 0 ? Object : -2;
            if (row >= RuntimeTypeTokens.ClosedTypeKey)
            {
                // A closed instantiation or array is never a primitive, String, Decimal or DateTime.
                int kind = RuntimeTypePredicates.ValueKind(bundle, objects, owner, row, layout, heaps,
                    enumIdentity, enumIdentity, parent, BranchIl.RuntimeTypeIsEnum);
                return kind == 0 ? Object : kind == -1 ? -1 : -2;
            }
            if (owner == AssemblyBundle.ObjectOwner) return row == 0 ? Object : -2;
            for (int name = 0; name < Codes.Length; name++)
                if (identities[2 * name] == owner && identities[2 * name + 1] == row) return Codes[name];
            int isEnum = RuntimeTypePredicates.ValueKind(bundle, objects, owner, row, layout, heaps,
                enumIdentity, enumIdentity, parent, BranchIl.RuntimeTypeIsEnum);
            if (isEnum <= 0) return isEnum == 0 ? Object : isEnum;
            byte[] image = bundle.Get(owner);
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            var shape = new int[5];
            int status = ObjectLayouts.ReadShape(image, heaps, layout, row, shape, true);
            if (status <= 0) return status < 0 ? status : -2;
            // ELEMENT_TYPE_I1 (4) .. U8 (0x0b) are TypeCode SByte (5) .. UInt64 (12); EnumStorage rejects the rest.
            int element = EnumStorage.ReadElement(image, heaps, layout, shape[0], shape[1], shape[1] + shape[2]);
            return element < 0 ? element : element + 1;
        }
    }
}
