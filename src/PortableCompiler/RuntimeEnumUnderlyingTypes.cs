using PeLibrary;
using static PortableCompiler.BranchWasm;

namespace PortableCompiler
{
    // Decision 0188 (#329 swarm G4): Type.GetEnumUnderlyingType() on a runtime Type descriptor. The upstream
    // override (RuntimeType.GetEnumUnderlyingType) reads IsActualEnum and Enum.InternalGetUnderlyingType through
    // the runtime type handle, which a descriptor does not have. The answer is fixed by metadata, so the linker
    // writes it as a table over the reached descriptor globals, like RuntimeGenericDefinitions:
    //
    //   an enum descriptor     -> the canonical descriptor of its underlying primitive (typeof(int) identity);
    //   any other descriptor   -> CoreLib's own RuntimeType.ThrowMustBeEnum(), compiled from IL, which throws
    //                             ArgumentException(SR.Arg_MustBeEnum, "enumType") exactly as the CLR does;
    //   an enum whose underlying type the linker cannot establish (an enum nested in a generic type, an enum
    //   over char or bool, a synthesized row) -> unreachable, never a guessed answer.
    //
    // The caller has already raised NullReferenceException for a null receiver (BranchWasm GuardNull).
    internal sealed class RuntimeEnumUnderlyingTypes
    {
        internal readonly int[] Fixups = new int[1];
        private int failure = -1;

        // Registers RuntimeType.ThrowMustBeEnum (static, no parameters, void) from the image that declares
        // System.Type, the owner of the staged GetEnumUnderlyingType member.
        internal int BindFailure(BundleImages bundle, int owner, int[] owners, int[] rows, int[] contexts,
            int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects, int functions)
        {
            if (failure >= 0) return functions;
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            int runtimeType = ObjectLayouts.FindTypeDefinition(image, heaps, layout, "System", "RuntimeType");
            int row = FindThrowMustBeEnum(image, heaps, layout, runtimeType);
            if (row <= 0) return -2;
            if (indices[bases[owner] + row] == 0)
            {
                functions = MethodCompiler.Register(bundle, image, layout, heaps, owner, row, 0, owners, rows, contexts,
                    bases, indices, arities, offsets, signatures, objects, functions);
                if (functions < 0) return functions;
            }
            failure = indices[bases[owner] + row] - 1;
            return functions;
        }

        private static int FindThrowMustBeEnum(byte[] image, int[] heaps, int[] layout, int type)
        {
            var range = new int[2];
            if (type <= 0 || ObjectLayouts.MethodRange(image, heaps, layout, type, range) < 0) return 0;
            var cursor = new int[1];
            for (int row = range[0]; row < range[1]; row++)
            {
                if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0 ||
                    !ImageBytes.MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "ThrowMustBeEnum"))
                    continue;
                int end = SignatureReader.ReadStatic(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4), 0, cursor);
                if (end >= 0 && SignatureReader.TakeElement(image, cursor, end, SignatureReader.Void) && cursor[0] == end)
                    return row;
            }
            return 0;
        }

        // (Type descriptor) -> Type descriptor. One ref.eq arm per enum descriptor and per descriptor whose answer
        // is not established; every other descriptor falls through to ThrowMustBeEnum.
        internal int Write(BundleImages bundle, byte[] code, int used, int[] objects, int[] globals, int hostImports)
        {
            if (failure < 0) return -2;
            if (code.Length - used < 16) return -3;
            code[used++] = 0; // no local declarations
            int[] identities = RuntimeTypeCodes.Identities(bundle);
            if (identities == null) return -1;
            var enumIdentity = new int[2];
            int status = RuntimeTypeTokens.FindCoreType(bundle, "Enum", enumIdentity);
            if (status < 0) return status;
            var layout = new int[4];
            var heaps = new int[8];
            var parent = new int[2];
            // Binding an underlying primitive may add its canonical global. That global is not an enum, so it
            // reaches the ThrowMustBeEnum fallback, as the CLR's typeof(int).GetEnumUnderlyingType() does.
            for (int index = 0; index < globals[0]; index++)
            {
                int key = StaticFields.Owner(globals, index), row = StaticFields.Row(globals, index);
                if (!RuntimeTypeTokens.IsDescriptorOwner(key) || row < 0) continue;
                int module = RuntimeTypeTokens.ModuleSlot(key) - 1;
                int isEnum = RuntimeTypePredicates.ValueKind(bundle, objects, module, row, layout, heaps,
                    enumIdentity, enumIdentity, parent, BranchIl.RuntimeTypeIsEnum);
                if (isEnum == -1) return -1;
                if (isEnum == 0) continue; // not an enum: the shared ThrowMustBeEnum fallback below
                int underlying = isEnum > 0 ? Underlying(bundle, objects, module, row, layout, heaps, identities, enumIdentity, parent, globals) : -2;
                if (underlying < 0 && underlying != -2) return underlying; // malformed (-1) or capacity (-3)
                if (code.Length - used < 24) return -3;
                used = Local(code, used, 0x20, 0);
                used = Global(code, used, index);
                code[used++] = 0xd3; // ref.eq with the canonical descriptor
                code[used++] = 0x04;
                code[used++] = 0x40;
                if (underlying < 0)
                    code[used++] = 0x00; // unestablished underlying type: trap, never guess
                else
                {
                    used = Global(code, used, underlying);
                    code[used++] = 0x0f; // return
                }
                code[used++] = 0x0b;
            }
            if (code.Length - used < 8) return -3;
            code[used++] = 0x10; // call RuntimeType.ThrowMustBeEnum, which always throws
            used = WasmBinary.Unsigned(code, used, hostImports + failure);
            code[used++] = 0x00; // unreachable: ThrowMustBeEnum does not return
            code[used++] = 0x0b;
            return used;
        }

        // The global index of the enum's underlying primitive descriptor, -2 when it is not established, -1 if malformed.
        private static int Underlying(BundleImages bundle, int[] objects, int module, int row, int[] layout, int[] heaps,
            int[] identities, int[] enumIdentity, int[] parent, int[] globals)
        {
            int code = RuntimeTypeCodes.Of(bundle, objects, module, row, layout, heaps, identities, enumIdentity, parent);
            if (code == -1) return -1;
            // TypeCode SByte (5) .. UInt64 (12); RuntimeTypeCodes' Codes[3..10] in the same order.
            if (code < 5 || code > 12) return -2;
            int name = code - 2;
            int owner = identities[2 * name], definition = identities[2 * name + 1];
            if (owner < 0 || definition <= 0) return -2;
            return RuntimeTypeTokens.BindIdentity(globals, owner, definition);
        }

        private static int Global(byte[] code, int used, int index)
        {
            code[used++] = 0x23; // global.get
            return WasmBinary.Unsigned(code, used, index);
        }
    }
}
