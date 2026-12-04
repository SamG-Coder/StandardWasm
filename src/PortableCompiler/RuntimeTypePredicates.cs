using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;

namespace PortableCompiler
{
    internal static class RuntimeTypePredicates
    {
        internal static int Write(BundleImages bundle, byte[] code, int used, int[] objects, int[] globals, int operation)
        {
            if (code.Length - used < 3) return -3;
            code[used++] = 0; // no local declarations
            var enumIdentity = new int[2];
            var valueIdentity = new int[2];
            bool generic = operation == BranchIl.RuntimeTypeIsGeneric || operation == BranchIl.RuntimeTypeIsGenericDefinition;
            bool typeCode = operation == BranchIl.RuntimeTypeCode;
            bool memberType = operation == BranchIl.RuntimeTypeMemberType;
            bool isInterface = operation == BranchIl.RuntimeTypeIsInterface;
            int[] codes = null;
            if (typeCode)
            {
                codes = RuntimeTypeCodes.Identities(bundle);
                if (codes == null) return -1;
            }
            if (!generic && !memberType && !isInterface)
            {
                int status = RuntimeTypeTokens.FindCoreType(bundle, "Enum", enumIdentity);
                if (status < 0) return status;
                if (operation == BranchIl.RuntimeTypeIsValue)
                {
                    status = RuntimeTypeTokens.FindCoreType(bundle, "ValueType", valueIdentity);
                    if (status < 0) return status;
                }
            }
            var layout = new int[4];
            var heaps = new int[8];
            var parent = new int[2];
            for (int index = 0; index < globals[0]; index++)
            {
                int owner = StaticFields.Owner(globals, index), row = StaticFields.Row(globals, index);
                if (!RuntimeTypeTokens.IsDescriptorOwner(owner) || row < 0) continue;
                int module = RuntimeTypeTokens.ModuleSlot(owner) - 1;
                // #315: IsGenericTypeDefinition holds only for a TypeDef descriptor that owns generic parameters
                // (typeof(Nullable<>)); a closed instantiation's descriptor (ClosedTypeKey) is not a definition.
                int result = memberType ? MemberKind(bundle, objects, module, row, layout, heaps) :
                    isInterface ? InterfaceKind(bundle, objects, module, row, layout, heaps) :
                    typeCode ? RuntimeTypeCodes.Of(bundle, objects, module, row, layout, heaps, codes, enumIdentity, parent) :
                    operation == BranchIl.RuntimeTypeIsGenericDefinition ?
                    (row >= RuntimeTypeTokens.ClosedTypeKey ? 0 : RuntimeTypeGenericKind.Definition(bundle, objects, module, row, layout, heaps)) :
                    operation == BranchIl.RuntimeTypeIsGeneric ?
                    RuntimeTypeGenericKind.Definition(bundle, objects, module, row, layout, heaps) :
                    ValueKind(bundle, objects, module, row, layout, heaps, enumIdentity, valueIdentity, parent, operation);
                if (result == -1) return -1;
                if (result < 0) continue;
                if (code.Length - used < 18) return -3;
                used = Local(code, used, 0x20, 0);
                code[used++] = 0x23; // global.get
                used = WasmBinary.Unsigned(code, used, index);
                code[used++] = 0xd3; // ref.eq
                code[used++] = 0x04;
                code[used++] = 0x40;
                used = Const(code, used, typeCode || memberType ? result : result > 0 ? 1 : 0);
                code[used++] = 0x0f;
                code[used++] = 0x0b;
            }
            if (typeCode)
            {
                // Type.GetTypeCode(null) is TypeCode.Empty. A descriptor whose TypeCode was not established
                // above (an enum over char or bool, a synthesized row) traps instead of guessing Object.
                if (code.Length - used < 10) return -3;
                used = Local(code, used, 0x20, 0);
                code[used++] = 0xd1; // ref.is_null
                code[used++] = 0x45; // i32.eqz
                code[used++] = 0x04; code[used++] = 0x40;
                code[used++] = 0x00; // unreachable
                code[used++] = 0x0b;
                used = Const(code, used, 0);
                code[used++] = 0x0b;
                return used;
            }
            code[used++] = 0x00; // An unrepresented descriptor cannot establish a result.
            code[used++] = 0x0b;
            return used;
        }

        // MemberTypes.TypeInfo and MemberTypes.NestedType.
        private const int TypeInfo = 0x20, NestedType = 0x80;

        // Decision 0188 (lane C2, #329): MemberInfo.MemberType on a Type descriptor. RuntimeType answers TypeInfo
        // when IsPublic or IsNotPublic holds, that is when the TypeDef's visibility (TypeAttributes & 7) is
        // NotPublic or Public, and NestedType for the six nested visibilities. A closed generic has its
        // definition's flags. Arrays have no TypeDef: the CLR gives an array the Public visibility whatever its
        // element (checked by Stage 646's oracle), so an array is TypeInfo. A descriptor not handled here
        // (a synthesized row) gets no entry, and the helper traps rather than answer a default.
        internal static int MemberKind(BundleImages bundle, int[] objects, int owner, int row, int[] layout, int[] heaps)
        {
            if (row >= RuntimeTypeTokens.PrimitiveVectorKey)
                return owner == AssemblyBundle.ObjectOwner &&
                    ArrayTypeRefs.Storage(row - RuntimeTypeTokens.PrimitiveVectorKey) != 0 ? TypeInfo : -2;
            if (row >= RuntimeTypeTokens.ClosedTypeKey)
            {
                int type = row - RuntimeTypeTokens.ClosedTypeKey;
                if (type < FirstClass || type - FirstClass >= objects[0]) return -2;
                if (ArrayElementKey(objects, type) != 0) return TypeInfo;
                if (AssemblyOf(objects, type) != owner) return -2;
                row = TypeDef(objects, type);
            }
            if (owner == AssemblyBundle.ObjectOwner) return row == 0 ? TypeInfo : -2;
            if (owner < 0 || owner >= bundle.Count) return -2;
            byte[] image = bundle.Get(owner);
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            // TypeDef row 1 is the module pseudo-type, which has no runtime Type.
            if (row < 2) return -2;
            int flags = TypeDefinitionFlags(image, heaps, layout, row);
            if (flags < 0) return -2;
            return (flags & 7) <= 1 ? TypeInfo : NestedType;
        }

        // Lane A (Stage 811, #232 row #520): Type.IsInterface, RuntimeType's `(GetAttributeFlagsImpl() &
        // ClassSemanticsMask) == Interface` (TypeAttributes 0x20). A closed generic has its definition's flags; arrays,
        // primitive vectors and Object are classes. A descriptor not handled here (a synthesized row) gets no entry, and
        // the helper traps rather than answer a default.
        internal static int InterfaceKind(BundleImages bundle, int[] objects, int owner, int row, int[] layout, int[] heaps)
        {
            if (row >= RuntimeTypeTokens.PrimitiveVectorKey)
                return owner == AssemblyBundle.ObjectOwner &&
                    ArrayTypeRefs.Storage(row - RuntimeTypeTokens.PrimitiveVectorKey) != 0 ? 0 : -2;
            if (row >= RuntimeTypeTokens.ClosedTypeKey)
            {
                int type = row - RuntimeTypeTokens.ClosedTypeKey;
                if (type < FirstClass || type - FirstClass >= objects[0]) return -2;
                if (ArrayElementKey(objects, type) != 0) return 0;
                if (AssemblyOf(objects, type) != owner) return -2;
                row = TypeDef(objects, type);
            }
            if (owner == AssemblyBundle.ObjectOwner) return row == 0 ? 0 : -2;
            if (owner < 0 || owner >= bundle.Count) return -2;
            byte[] image = bundle.Get(owner);
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            if (row < 2) return -2;
            int flags = TypeDefinitionFlags(image, heaps, layout, row);
            if (flags < 0) return -2;
            return (flags & 0x20) != 0 ? 1 : 0;
        }

        internal static int ValueKind(BundleImages bundle, int[] objects, int owner, int row, int[] layout, int[] heaps,
            int[] enumIdentity, int[] valueIdentity, int[] parent, int operation)
        {
            if (row >= RuntimeTypeTokens.PrimitiveVectorKey)
                return owner == AssemblyBundle.ObjectOwner &&
                    ArrayTypeRefs.Storage(row - RuntimeTypeTokens.PrimitiveVectorKey) != 0 ? 0 : -2;
            if (row >= RuntimeTypeTokens.ClosedTypeKey)
            {
                int type = row - RuntimeTypeTokens.ClosedTypeKey;
                if (type < FirstClass || type - FirstClass >= objects[0]) return -2;
                if (ArrayElementKey(objects, type) != 0) return 0;
                if (AssemblyOf(objects, type) != owner) return -2;
                row = TypeDef(objects, type);
            }
            if (owner == AssemblyBundle.ObjectOwner) return row == 0 ? 0 : -2;
            if (owner < 0 || owner >= bundle.Count) return -2;
            byte[] image = bundle.Get(owner);
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            int baseType = TypeDefinitionBase(image, heaps, layout, row);
            if (baseType <= 0) return baseType;

            // Actual value types extend genuine ValueType or Enum. Enum itself
            // is a reference type even though its parent is ValueType.
            bool constructed = (baseType & 3) == 2;
            if (constructed)
            {
                baseType = GenericBase(image, layout, heaps, baseType >> 2);
                if (baseType < 0) return baseType;
            }
            int status = AssemblyBundle.ClassIdentity(bundle, image, layout, heaps, owner, baseType, parent);
            if (status < 0) return status;
            if (parent[0] == enumIdentity[0] && parent[1] == enumIdentity[1]) return constructed ? -2 : 1;
            if (operation == BranchIl.RuntimeTypeIsEnum ||
                parent[0] != valueIdentity[0] || parent[1] != valueIdentity[1] ||
                owner == enumIdentity[0] && row == enumIdentity[1]) return 0;
            return constructed ? -2 : 1;
        }

        private static int GenericBase(byte[] image, int[] layout, int[] heaps, int row)
        {
            int blob = AssemblyReferences.TypeSpecBlob(image, heaps, layout, row);
            if (blob < 0) return blob;
            var cursor = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, limit, cursor);
            int start = cursor[0];
            if (size < 4 || size > limit - start || image[start] != 0x15 || image[start + 1] != 0x12)
                return -2;
            int end = start + size;
            cursor[0] = start + 1;
            var head = new int[2];
            if (SignatureReader.ReadGenericHeader(image, cursor, end, head) < 1 ||
                SignatureExtents.Type(image, start, end) != end) return -1;
            int target = head[0], tag = target & 3;
            if (tag > 1) return -2;
            return tag == 0 && !RuntimeTypeMetadata.ValidDefinition(image, heaps, target >> 2) ? -1 : target;
        }
    }
}
