using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class ConstrainedValueCalls
    {
        // The constrained token identifies the exact value at the managed
        // receiver location. A concrete implementation keeps that location live and
        // never boxes a copy. Inherited Object bodies still require boxing.
        internal static int Resolve(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int typeToken, int methodToken, int context, int[] methodArguments, int[] objects, int[] target)
        {
            int table = typeToken >> 24, row = typeToken & 0xffffff;
            int type, element = 0;
            if (table == 0x1b)
                type = ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps,
                    owner, row, context, objects, methodArguments);
            else if (table == 1 || table == 2)
            {
                int coded = row << 2 | (table == 1 ? 1 : 0);
                element = ArrayTypeRefs.PrimitiveElement(image, heaps, layout, coded);
                // Swarm G4 (#232): a direct enum token (`constrained. Mode` in a non-generic method) keeps its enum
                // identity, as a generic argument's TypeSpec does, instead of collapsing to its underlying storage.
                type = BundleLayouts.RegisterType(bundle, image, layout, heaps, owner, coded, objects, true,
                    enumIdentity: element <= 0);
            }
            else return -2;
            if (type < 0) return type;
            // Int32 and UInt32 receivers share the four-byte scalar cell (Int32Location); Int64 and UInt64
            // share Stage 650's Int64Location (PrimitiveReceivers.ConstrainedCell).
            int scalar = GenericScalar.IsScalar(type) ? GenericScalar.Element(type) : element;
            // Swarm G4 (#232, startup trap list): `constrained. TEnum callvirt Object::GetHashCode()`, as in
            // Dictionary<TEnum, V>.TryInsert and EnumEqualityComparer<TEnum>. An enum never overrides it, so the CLR
            // runs Enum.GetHashCode, which hashes the underlying integer exactly as that primitive's GetHashCode does.
            // A 4-byte enum (int or uint, I32 storage) and an 8-byte one (long or ulong, I64 storage) share their
            // primitive's receiver cell; int/uint and long/ulong hash their bits identically, so the signedness the
            // storage does not record cannot change the result. Equals and ToString differ from the primitive's (a
            // boxed enum is not an int; the name is printed), and narrow enums keep their own storage: those stay -2.
            int enumStorage = IsEnumKey(type) ? SignatureStorage(objects, type) : 0;
            if (enumStorage == I32) scalar = SignatureReader.Int32;
            else if (enumStorage == I64) scalar = 0x0a; // ELEMENT_TYPE_I8
            if (PrimitiveReceivers.ConstrainedCell(scalar) == 0) scalar = 0;
            bool valueReceiver = IsValueType(objects, type) && !IsExplicitValue(objects, type);
            if (scalar == 0 && !valueReceiver) return -2;

            var declaration = new int[3];
            int status = ResolveDeclaration(bundle, image, layout, heaps, owner, methodToken,
                context, methodArguments, objects, declaration, allowInterface: true);
            if (status < 0) return status;
            int declarationOwner = declaration[0], declarationRow = declaration[1], declared = declaration[2];
            if (enumStorage != 0)
            {
                if (scalar == 0 || declared != ObjectReference) return -2;
                byte[] declarationImage = bundle.Get(declarationOwner);
                var declarationLayout = new int[4];
                var declarationHeaps = new int[8];
                if (CompressedTables.FindWithHeaps(declarationImage, declarationLayout, declarationHeaps) < 0) return -1;
                if (RootObjectSlots.Identify(declarationImage, declarationHeaps, declarationLayout, declarationRow) !=
                    RootObjectSlots.GetHashCode) return -2;
            }
            if (scalar != 0)
            {
                int primitive = declared == ObjectReference
                    ? PrimitiveReceivers.ResolveConstrainedScalarObjectSlot(bundle, objects, declarationOwner, declarationRow, target, scalar)
                    : PrimitiveReceivers.ResolveConstrainedScalarCompare(bundle, objects, declared, declarationOwner, declarationRow, target, scalar);
                if (primitive == -2 && declared != ObjectReference)
                    primitive = PrimitiveReceivers.ResolveConstrainedScalarInterface(bundle, objects, declared, declarationOwner, declarationRow, target, scalar);
                if (primitive != -2) return primitive;
            }
            if (!valueReceiver) return -2;
            if (declared != ObjectReference && !Implements(objects, type, declared))
            {
                // Value layouts do not eagerly load interfaces. Bind the map only
                // when a constrained call needs it, with this closed value context.
                int valueOwner = AssemblyOf(objects, type);
                byte[] valueImage = bundle.Get(valueOwner);
                var valueLayout = new int[4];
                var valueHeaps = new int[8];
                if (CompressedTables.FindWithHeaps(valueImage, valueLayout, valueHeaps) < 0) return -1;
                status = BundleLayouts.RegisterInterfaces(bundle, valueImage, valueLayout, valueHeaps, valueOwner, type, objects);
                if (status < 0) return status;
            }

            int selected = VirtualSlots.SelectVirtualBody(bundle, objects, type, true, declared,
                declarationOwner, declarationRow, target, exactValue: true);
            if (selected == -2 && target.Length > 3 && declared != ObjectReference && Implements(objects, type, declared))
            {
                // The value type inherits the interface's default body (CsWin32's HWND and `object? Wrapper => this`).
                // target[3] tells the caller, which boxes the value for it (LowerDefaultBody).
                var inherits = new int[1];
                InterfaceSlots.SelectBody(bundle, objects, type, declared, declarationOwner, declarationRow, new int[3],
                    valueInherits: inherits);
                target[3] = inherits[0];
            }
            if (selected < 0) return selected;
            if (target[0] == declarationOwner && target[1] == declarationRow) return -2;
            target[2] = HasArguments(objects, type) ? ~type : -1;
            return ValueLocation(type);
        }

        // #232 (CsWin32's PInvoke wrappers, `where T : IHandle<HWND>`: `constrained. T callvirt get_Wrapper` with T = HWND):
        // ECMA-335 III.2.1 says that when a value type T does not implement the method itself, `constrained.` boxes
        // the value and calls through the box, so a default interface body sees the box as `this`. For a method with
        // no arguments the receiver address is the top of the stack, so the fused prefix record becomes
        // `ldobj T; box T` in the prefix's spare record slots (the 6-byte prefix leaves slot + 1..5 unused), and the
        // callvirt moves to its own offset as an ordinary interface call on the box. Returns 1 when lowered, 0 when
        // the shape does not apply.
        internal static int LowerDefaultBody(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int[] records,
            int slot, int methodCount)
        {
            int token = records[slot + 1], method = records[slot + 3];
            int call = slot + 6 * BranchIl.Width;
            if (token >> 24 != 0x1b || call >= records.Length || records[call] != 0 ||
                records[slot + BranchIl.Width] != 0 || records[slot + 2 * BranchIl.Width] != 0 ||
                ConstrainedReferenceCalls.MemberArity(image, layout, heaps, method, methodCount) != 0) return 0;
            bool local = method >> 24 == 6;
            records[call] = local ? BranchIl.Call : BranchIl.MemberCall;
            records[call + 1] = method & 0xffffff;
            records[call + 2] = records[slot + 2];
            records[call + 3] = local ? 1 : 0x6f;
            int load = slot + BranchIl.Width, box = slot + 2 * BranchIl.Width;
            records[box] = BranchIl.BoxValue;
            records[box + 1] = token;
            records[box + 2] = call / BranchIl.Width;
            records[load] = BranchIl.LoadObject;
            records[load + 1] = token;
            records[load + 2] = box / BranchIl.Width;
            records[slot] = BranchIl.Nop;
            records[slot + 1] = 0;
            records[slot + 2] = load / BranchIl.Width;
            records[slot + 3] = 0;
            return 1;
        }

        internal static int ResolveObjectDeclaration(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int methodToken, int context, int[] methodArguments, int[] objects, int[] declaration) =>
            ResolveDeclaration(bundle, image, layout, heaps, owner, methodToken, context, methodArguments,
                objects, declaration, allowInterface: false);

        private static int ResolveDeclaration(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int methodToken, int context, int[] methodArguments, int[] objects, int[] declaration,
            bool allowInterface)
        {
            int declarationOwner = owner, declarationRow = methodToken & 0xffffff;
            int declared = 0;
            if (methodToken >> 24 == 0x0a)
            {
                var member = new int[6];
                int status = AssemblyBundle.Resolve(bundle, image, layout, heaps, owner, declarationRow, 0x6f,
                    false, objects, member, context, 0, allowVirtual: true, callerMethodArguments: methodArguments);
                if (status < 0) return status;
                declarationOwner = member[0];
                declarationRow = member[1];
                declared = member[3];
                image = bundle.Get(declarationOwner);
                layout = new int[4];
                heaps = new int[8];
                if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            }
            else if (methodToken >> 24 != 6) return -2;

            int declaredType = Owner(image, heaps, layout, declarationRow, false);
            if (declaredType < 1) return -1;
            int flags = MethodDefinitions.ReadColumn(image, layout, declarationRow, 2);
            if ((flags & 0x77) == 0x46 && IsCoreObjectType(image, heaps, layout, declaredType << 2))
                declared = ObjectReference;
            else
            {
                if (!allowInterface || (flags & 0x50) != 0x40) return -2;
                if (declared == 0)
                    declared = BundleLayouts.Register(bundle, image, layout, heaps, declarationOwner, declaredType, objects);
                if (declared < 0) return declared;
                if (!IsInterface(objects, declared)) return -2;
            }
            declaration[0] = declarationOwner;
            declaration[1] = declarationRow;
            if (allowInterface) declaration[2] = declared;
            return 0;
        }
    }
}
