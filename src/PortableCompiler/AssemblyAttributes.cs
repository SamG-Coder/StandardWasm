using PeLibrary;
using static PeLibrary.ImageBytes;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0229 (lane A, Stage 841, #232 row #1414: Attribute.GetCustomAttributes(Assembly, Type, bool) @IL_0048, reached
    // by ResourceManager's NeutralResourcesLanguageAttribute and SatelliteContractVersionAttribute lookups).
    //
    // CoreLib's `Attribute.GetCustomAttributes(Assembly element, Type attributeType, bool inherit)` checks its arguments and
    // then runs `(Attribute[])element.GetCustomAttributes(attributeType, inherit)`. RuntimeAssembly's override parses the
    // CustomAttribute table through the runtime's metadata import and returns an `attributeType[]`, which the CLR's array
    // covariance lets the caller view as Attribute[]. Here an Assembly value is the canonical descriptor of its bundle slot,
    // and Wasm arrays are invariant, so the callvirt lowers to one record, AssemblyAttributesCall:
    // [Assembly, Type, bool] -> [Attribute[]], which calls the module's one function (assembly, type) -> Attribute[].
    //
    // That function knows, from the metadata, every assembly-level custom attribute of every bundled assembly:
    //   - the assembly is matched by reference against each slot's canonical Assembly object;
    //   - the requested type matches an attribute when it is the attribute's class or one of its base classes (CoreLib has
    //     already thrown ArgumentException unless the requested type is Attribute or derives from it, so no interface can be
    //     asked for); `inherit` is ignored for assemblies, as on the CLR;
    //   - the matching attributes are counted, then constructed in metadata order into a new Attribute[]: allocated, run
    //     through their real constructor with the blob's fixed arguments, then each named property set through its setter.
    // Blob values are read exactly (ECMA-335 II.23.3): bool, char, the integer and floating types, string (null included),
    // System.Type (a type name resolved in the bundle) and enums (their underlying width). Anything else (an object or array
    // argument, a named field, an unresolvable type name, a constructor or setter shape this cannot call) leaves that
    // attribute without a constructor: the function traps when a request matches it, naming the call site's check trap,
    // never returning a shorter array.
    internal static class AssemblyAttributes
    {
        internal sealed class Plan
        {
            internal readonly int[] Fixups = new int[1];
            internal readonly int[] DefinedFixups = new int[1];
            internal bool Bound;
            internal int Vector, AttributeClass, Check, TrapGlobal = -1;
            // Per attribute: slot (bundle index), class layout, constructor function (-1: unsupported), chain start/count in
            // Chains, operation start/count in Operations.
            internal int[] Cases = new int[64];
            internal int CaseCount;
            internal int[] Chains = new int[64];
            internal int ChainCount;
            // Operations: [kind, a, b] — values pushed in order, then calls.
            internal int[] Operations = new int[256];
            internal int OperationCount;
            internal int[] Classes = new int[16];
            internal int ClassCount;
        }

        internal const int CaseWidth = 7;
        // Operation kinds. Values: I32Value, I64Value (a, b = low, high), F32Value (a = bits), F64Value (a, b = bits),
        // StringValue (a = literal start, b = length), NullValue, TypeValue (a = descriptor global). Then:
        // Construct (a = constructor function), SetProperty (a = setter function).
        internal const int I32Value = 1, I64Value = 2, F32Value = 3, F64Value = 4, StringValue = 5, NullString = 6, TypeValue = 7,
            Construct = 8, SetProperty = 9;

        internal const string CheckMessage =
            "Attribute.GetCustomAttributes(Assembly, Type) traps when a requested attribute has an argument this build cannot " +
            "construct (an object or array value, a named field, a type name outside the bundle, or an unsupported " +
            "constructor or setter shape)";

        private static readonly byte[] Signature = { 0x20, 2, 0x1d, 0x1c }; // instance object[] (Type, bool): checked by name

        // Whether MethodDef `row` of CoreLib is `System.Reflection.Assembly::GetCustomAttributes(Type, bool)`.
        internal static bool IsCall(byte[] image, int[] layout, int[] heaps, int row)
        {
            if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "GetCustomAttributes") ||
                !ResourceStreamOverloads.IsCoreAssemblyMember(image, heaps, layout, row)) return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0];
            // 20 02 1D 1C 12 <Type> 02
            return size >= 6 && image[at] == 0x20 && image[at + 1] == 2 && image[at + 2] == 0x1d && image[at + 3] == 0x1c &&
                image[at + 4] == 0x12 && image[at + size - 1] == 2;
        }

        // Whether MethodDef `row` of CoreLib is `System.Reflection.Assembly::IsDefined(Type, bool)`.
        internal static bool IsDefinedCall(byte[] image, int[] layout, int[] heaps, int row)
        {
            if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "IsDefined") ||
                !ResourceStreamOverloads.IsCoreAssemblyMember(image, heaps, layout, row)) return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0];
            // 20 02 02 12 <Type> 02
            return size >= 5 && image[at] == 0x20 && image[at + 1] == 2 && image[at + 2] == 2 && image[at + 3] == 0x12 &&
                image[at + size - 1] == 2;
        }

        // Every assembly-level attribute of every bundled assembly: layouts, constructors, setters, literals and descriptors,
        // registered during discovery. Returns the updated function count.
        internal static int Bind(BundleImages bundle, int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices,
            int[] arities, int[] offsets, int[] signatures, int[] objects, int[] globals, byte[] literals, int[] literalSize,
            int functions, Plan plan)
        {
            plan.Bound = true;
            var found = new int[2];
            if (InitializerFailures.FindCoreLib(bundle, found) < 0) return -1;
            if (found[0] < 0) return -2;
            byte[] coreLib = bundle.Get(found[0]);
            var coreLayout = new int[4];
            var coreHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(coreLib, coreLayout, coreHeaps) < 0) return -1;
            int attributeRow = FindTypeDefinition(coreLib, coreHeaps, coreLayout, "System", "Attribute");
            if (attributeRow == 0) return -2;
            plan.AttributeClass = BundleLayouts.RegisterReference(bundle, coreLib, coreLayout, coreHeaps, found[0], attributeRow << 2, objects);
            if (plan.AttributeClass < FirstClass) return plan.AttributeClass < 0 ? plan.AttributeClass : -2;
            plan.Vector = RegisterArray(objects, plan.AttributeClass);
            if (plan.Vector < 0) return plan.Vector;
            for (int slot = 0; slot < bundle.Count; slot++)
            {
                functions = BindAssembly(bundle, slot, owners, rows, contexts, bases, indices, arities, offsets, signatures, objects,
                    globals, literals, literalSize, functions, plan);
                if (functions < 0) return functions;
            }
            return functions;
        }

        private static int BindAssembly(BundleImages bundle, int slot, int[] owners, int[] rows, int[] contexts, int[] bases,
            int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects, int[] globals, byte[] literals,
            int[] literalSize, int functions, Plan plan)
        {
            byte[] image = bundle.Get(slot);
            var layout = new int[4];
            var heaps = new int[8];
            var counts = new int[45];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return -1;
            if (counts[12] == 0 || counts[32] == 0) return functions;
            int table = MetadataTableRows.TableStart(heaps, layout, counts, 12);
            if (table < 0) return -1;
            int parentWidth = StandaloneSignatures.HasCustomAttribute(counts);
            int blobWidth = layout[3];
            int width = StandaloneSignatures.Width(counts, 12, layout[2], blobWidth);
            int ctorWidth = width - parentWidth - blobWidth;
            for (int index = 0; index < counts[12]; index++)
            {
                uint at = (uint)(table + index * width);
                if (AttributeConstructors.ReadRowIndex(image, at, parentWidth) != (1 << 5 | 14)) continue; // the Assembly row
                int ctor = AttributeConstructors.ReadRowIndex(image, at + (uint)parentWidth, ctorWidth);
                int blob = AttributeConstructors.ReadRowIndex(image, at + (uint)(width - blobWidth), blobWidth);
                functions = BindAttribute(bundle, slot, image, layout, heaps, ctor, blob, owners, rows, contexts, bases, indices,
                    arities, offsets, signatures, objects, globals, literals, literalSize, functions, plan);
                if (functions < 0) return functions;
            }
            return functions;
        }

        // One attribute: its class (always recorded, so a request for it is answered or traps), and its construction when
        // every part is supported.
        private static int BindAttribute(BundleImages bundle, int slot, byte[] image, int[] layout, int[] heaps, int ctor,
            int blob, int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets,
            int[] signatures, int[] objects, int[] globals, byte[] literals, int[] literalSize, int functions, Plan plan)
        {
            // The constructor's defining (bundle index, MethodDef row).
            int targetOwner, targetRow;
            if ((ctor & 7) == 2) { targetOwner = slot; targetRow = ctor >> 3; }
            else if ((ctor & 7) == 3)
            {
                var symbol = new int[8];
                int status = AssemblyBundle.Resolve(bundle, image, layout, heaps, slot, ctor >> 3, 0x73, false, objects, symbol, 0, 0);
                if (status == -1) return -1;
                if (status < 0) return functions; // a constructor outside the bundle: no class, no answer for it
                targetOwner = symbol[0]; targetRow = symbol[1];
            }
            else return -1;
            byte[] target = bundle.Get(targetOwner);
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps) < 0) return -1;
            int typeRow = Owner(target, targetHeaps, targetLayout, targetRow, false);
            if (typeRow < 2) return -1;
            int type = BundleLayouts.RegisterReference(bundle, target, targetLayout, targetHeaps, targetOwner, typeRow << 2, objects);
            if (type < FirstClass || ArgumentCount(objects, type) != 0 || IsValueType(objects, type)) return type < 0 && type != -2 ? type : functions;
            // The class and its bases, as descriptors the request is compared with.
            int chainStart = plan.ChainCount;
            for (int link = type; link >= FirstClass; link = Parent(objects, link))
            {
                int descriptor = RuntimeTypeTokens.BindLayout(bundle, objects, link, globals);
                if (descriptor == -1) return -1;
                if (descriptor < 0) continue;
                plan.Chains = Grow(plan.Chains, plan.ChainCount + 1);
                plan.Chains[plan.ChainCount++] = descriptor;
                if (link == plan.AttributeClass) break;
            }
            int operationStart = plan.OperationCount;
            int constructor = -1;
            int register = Register(bundle, target, targetLayout, targetHeaps, targetOwner, targetRow, owners, rows, contexts, bases,
                indices, arities, offsets, signatures, objects, functions);
            if (register < 0 && register != -2) return register;
            if (register >= 0)
            {
                functions = register > functions ? register : functions;
                int function = Lookup(owners, rows, contexts, bases, indices, functions, targetOwner, targetRow);
                var box = new int[] { functions };
                int status = function < 0 ? -2 : Arguments(bundle, image, heaps, blob, function, type, arities, offsets, signatures,
                    objects, globals, literals, literalSize, owners, rows, contexts, bases, indices, box, plan);
                functions = box[0];
                if (status == -1) return -1;
                if (status >= 0) constructor = function;
            }
            if (constructor < 0) plan.OperationCount = operationStart; // unsupported: no construction, a trap if requested
            else
            {
                plan.Classes = Grow(plan.Classes, plan.ClassCount + 1);
                plan.Classes[plan.ClassCount++] = type;
            }
            plan.Cases = Grow(plan.Cases, (plan.CaseCount + 1) * CaseWidth);
            int c = plan.CaseCount++ * CaseWidth;
            plan.Cases[c] = slot;
            plan.Cases[c + 1] = type;
            plan.Cases[c + 2] = constructor;
            plan.Cases[c + 3] = chainStart;
            plan.Cases[c + 4] = plan.ChainCount - chainStart;
            plan.Cases[c + 5] = operationStart;
            plan.Cases[c + 6] = plan.OperationCount - operationStart;
            return functions;
        }

        private static int Register(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int row, int[] owners,
            int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects,
            int functions)
        {
            if (indices[bases[owner] + row] - 1 >= 0) return functions;
            return MethodCompiler.Register(bundle, image, layout, heaps, owner, row, 0, owners, rows, contexts, bases, indices,
                arities, offsets, signatures, objects, functions);
        }

        private static int Lookup(int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int functions, int owner,
            int row) => MethodCompiler.Lookup(owners, rows, contexts, bases, indices, functions, owner, row, 0);

        // The blob's fixed arguments as values for `function`'s parameters, then Construct, then each named property's
        // value and SetProperty. -2 for anything unsupported; -1 for a malformed blob.
        private static int Arguments(BundleImages bundle, byte[] image, int[] heaps, int blob, int function, int type,
            int[] arities, int[] offsets, int[] signatures, int[] objects, int[] globals, byte[] literals, int[] literalSize,
            int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] functions, Plan plan)
        {
            if (blob < 1 || blob >= heaps[1]) return -1;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            if (size < 2 || size > end - next[0]) return -1;
            int at = next[0], limit = at + size;
            if (image[at] != 1 || image[at + 1] != 0) return -1;
            at += 2;
            int parameters = arities[function] - 1;
            int[] elements = ParameterElements(bundle, owners[function], rows[function], parameters);
            if (elements == null) return -2;
            for (int i = 0; i < parameters; i++)
            {
                at = Value(bundle, image, at, limit, signatures[offsets[function] + 2 + i], elements[i], objects, globals, literals,
                    literalSize, plan);
                if (at < 0) return at;
            }
            Add(plan, Construct, function, 0);
            if (at + 2 > limit) return -1;
            int named = image[at] | image[at + 1] << 8;
            at += 2;
            for (int i = 0; i < named; i++)
            {
                if (at + 2 > limit) return -1;
                int kind = image[at++];
                if (kind != 0x54) return -2; // 0x53 field: not constructed here
                int element = image[at++];
                if (element == 0x55)
                {
                    at = SkipString(image, at, limit); // the enum's type name; its width comes from the setter
                    if (at < 0) return at;
                }
                else if (element == 0x51 || element == 0x1d) return -2;
                int nameStart = at;
                at = SkipString(image, at, limit);
                if (at < 0) return at;
                int setter = Setter(bundle, objects, type, image, nameStart, owners, rows, contexts, bases, indices, arities, offsets,
                    signatures, functions);
                if (setter < 0) return setter;
                at = Value(bundle, image, at, limit, signatures[offsets[setter] + 2], element, objects, globals, literals, literalSize, plan);
                if (at < 0) return at;
                Add(plan, SetProperty, setter, 0);
            }
            return at == limit ? 0 : -1;
        }

        // One serialized value for a parameter of signature type `type`; `element` is the named argument's
        // FieldOrPropType (0 for a fixed argument, where the parameter type decides). Returns the next position.
        private static int Value(BundleImages bundle, byte[] image, int at, int limit, int type, int element, int[] objects,
            int[] globals, byte[] literals, int[] literalSize, Plan plan)
        {
            if (type == String)
            {
                if (element != 0x0e) return -2;
                if (at >= limit) return -1;
                if (image[at] == 0xff) { Add(plan, NullString, 0, 0); return at + 1; }
                var next = new int[1];
                int length = CompressedUnsigned(image, at, limit, next);
                if (length < 0 || length > limit - next[0]) return -1;
                int start = literalSize[0];
                int units = Utf8Scalars.CopyUtf16(image, next[0], length, literals, start);
                if (units < 0) return units == -3 ? -3 : -2;
                literalSize[0] = start + units;
                Add(plan, StringValue, start, units / 2);
                return next[0] + length;
            }
            // A System.Type parameter: the descriptor type, or CoreLib's Type class, whose slots hold descriptors (decision
            // 0110: one eqref representation).
            if (type == RuntimeTypeMetadata.Type || element == 0x12 && DescriptorKind(objects, type) == RuntimeTypeMetadata.Type)
            {
                if (element != 0x12 && element != 0x50) return -2;
                if (at >= limit || image[at] == 0xff) return -2; // a null Type is a null reference: not modelled here
                var next = new int[1];
                int length = CompressedUnsigned(image, at, limit, next);
                if (length < 0 || length > limit - next[0]) return -1;
                int descriptor = TypeNames.Resolve(bundle, objects, globals, image, next[0], length);
                if (descriptor < 0) return descriptor == -1 ? -1 : -2;
                Add(plan, TypeValue, descriptor, 0);
                return next[0] + length;
            }
            // The blob's width is the element type's (ECMA-335 II.23.3); an enum (0x11 in a constructor signature, 0x55 in
            // a named argument) has its underlying type's width, which the parameter's storage gives.
            int storage = SignatureStorage(objects, type);
            bool enumeration = element == 0x11 || element == 0x55;
            int bytes = enumeration ? StorageBytes(storage) : ElementBytes(element);
            if (bytes == 0) return -2;
            if (!enumeration && StorageBytes(storage) == 0) return -2;
            bool wide = element == 0x0a || element == 0x0b || enumeration && bytes == 8;
            bool single = element == 0x0c, real = element == 0x0d;
            bool signedValue = element == 0x04 || element == 0x06 || enumeration && (storage == Signed8 || storage == Signed16);
            if (at + bytes > limit) return -1;
            if (wide || real)
            {
                int low = (int)U32(image, (uint)at), high = (int)U32(image, (uint)(at + 4));
                Add(plan, real ? F64Value : I64Value, low, high);
            }
            else if (single) Add(plan, F32Value, (int)U32(image, (uint)at), 0);
            else
            {
                int value = bytes == 1 ? (signedValue ? (int)(sbyte)image[at] : (int)image[at]) :
                    bytes == 2 ? (signedValue ? (int)(short)U16(image, (uint)at) : (int)U16(image, (uint)at)) : (int)U32(image, (uint)at);
                Add(plan, I32Value, value, 0);
            }
            return at + bytes;
        }

        private static int StorageBytes(int storage) =>
            storage == I64 || storage == F64 ? 8 : storage == I32 || storage == F32 ? 4 :
            storage == Unsigned8 || storage == Signed8 ? 1 : storage == Signed16 || storage == Unsigned16 || storage == Character ? 2 : 0;

        // The element type of each parameter in `row`'s MethodDef signature: a primitive code, 0x0e (string), 0x11 (a value
        // type, an enum here), 0x12 (a class: System.Type here) or 0 for anything else; null when the blob is not a plain
        // instance signature with `count` parameters.
        private static int[] ParameterElements(BundleImages bundle, int owner, int row, int count)
        {
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return null;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return null;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0], limit = at + size;
            if (size < 3 || size > end - at || image[at] != 0x20 || image[at + 1] != count || image[at + 2] != 1) return null;
            at += 3;
            var elements = new int[count];
            for (int i = 0; i < count; i++)
            {
                if (at >= limit) return null;
                int element = image[at++];
                if (element == 0x11 || element == 0x12)
                {
                    if (CompressedUnsigned(image, at, limit, next) < 0) return null;
                    at = next[0];
                }
                else if (!(element >= 0x02 && element <= 0x0e)) return null;
                elements[i] = element;
            }
            return at == limit ? elements : null;
        }

        private static int ElementBytes(int element) =>
            element == 0x02 || element == 0x04 || element == 0x05 ? 1 : element == 0x03 || element == 0x06 || element == 0x07 ? 2 :
            element == 0x08 || element == 0x09 || element == 0x0c ? 4 : element == 0x0a || element == 0x0b || element == 0x0d ? 8 : 0;

        private static int SkipString(byte[] image, int at, int limit)
        {
            if (at >= limit) return -1;
            if (image[at] == 0xff) return at + 1;
            var next = new int[1];
            int length = CompressedUnsigned(image, at, limit, next);
            return length < 0 || length > limit - next[0] ? -1 : next[0] + length;
        }

        // The registered setter function of the property named at `nameStart` (a SerString) on `type` or a base class.
        private static int Setter(BundleImages bundle, int[] objects, int type, byte[] blobImage, int nameStart, int[] owners,
            int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] functions)
        {
            var next = new int[1];
            int length = CompressedUnsigned(blobImage, nameStart, blobImage.Length, next);
            if (length <= 0) return -2;
            for (int link = type; link >= FirstClass; link = Parent(objects, link))
            {
                int owner = AssemblyOf(objects, link), row = TypeDef(objects, link);
                byte[] image = bundle.Get(owner);
                var layout = new int[4];
                var heaps = new int[8];
                if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
                int setter = PropertySetters.Find(image, layout, heaps, row, blobImage, next[0], length);
                if (setter == -1) return -1;
                if (setter <= 0) continue;
                int registered = Register(bundle, image, layout, heaps, owner, setter, owners, rows, contexts, bases, indices,
                    arities, offsets, signatures, objects, functions[0]);
                if (registered < 0) return registered;
                functions[0] = registered > functions[0] ? registered : functions[0];
                int function = Lookup(owners, rows, contexts, bases, indices, functions[0], owner, setter);
                return function >= 0 && arities[function] == 2 && signatures[offsets[function]] == Void ? function : -2;
            }
            return -2;
        }

        private static void Add(Plan plan, int kind, int a, int b)
        {
            plan.Operations = Grow(plan.Operations, plan.OperationCount + 3);
            plan.Operations[plan.OperationCount++] = kind;
            plan.Operations[plan.OperationCount++] = a;
            plan.Operations[plan.OperationCount++] = b;
        }

        private static int[] Grow(int[] array, int needed)
        {
            if (needed <= array.Length) return array;
            var grown = new int[needed * 2];
            for (int i = 0; i < array.Length; i++) grown[i] = array[i];
            return grown;
        }

        // (assembly, type) -> Attribute[]. `slots` are RuntimeReflectionPlan.Slots; `literals` the module's string data.
        internal static int WriteBody(byte[] code, int used, Plan plan, int[] slots, int[] signatures, int[] offsets, int hostImports)
        {
            const int assembly = 0, type = 1, count = 2, index = 3, result = 4, created = 5;
            if (code.Length - used < 64 + 128 * plan.CaseCount + 64 * plan.ChainCount + 24 * plan.OperationCount) return -3;
            code[used++] = 3;
            code[used++] = 2; code[used++] = 0x7f; // count, index
            code[used++] = 1; code[used++] = 0x63; used = WasmBinary.Signed(code, used, WasmBinary.HeapType(plan.Vector)); // result
            code[used++] = 1; code[used++] = 0x6d; // created
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    used = Local(code, used, 0x20, count);
                    used = Gc(code, used, 7, plan.Vector); // array.new_default
                    used = Local(code, used, 0x21, result);
                }
                for (int c = 0; c < plan.CaseCount * CaseWidth; c += CaseWidth)
                {
                    used = Matches(code, used, plan, c, slots, assembly, type);
                    code[used++] = 0x04; code[used++] = 0x40;
                    if (pass == 0)
                    {
                        if (plan.Cases[c + 2] < 0) used = Trap(code, used, plan); // requested but not constructible
                        used = Local(code, used, 0x20, count);
                        used = Const(code, used, 1);
                        code[used++] = 0x6a;
                        used = Local(code, used, 0x21, count);
                    }
                    else
                    {
                        used = Build(code, used, plan, c, signatures, offsets, hostImports, created);
                        used = Local(code, used, 0x20, result);
                        used = Local(code, used, 0x20, index);
                        used = Local(code, used, 0x20, created);
                        code[used++] = 0xfb; code[used++] = 0x17; // ref.cast (ref null Attribute)
                        used = WasmBinary.Signed(code, used, WasmBinary.HeapType(plan.AttributeClass));
                        used = Gc(code, used, 0x0e, plan.Vector); // array.set
                        used = Local(code, used, 0x20, index);
                        used = Const(code, used, 1);
                        code[used++] = 0x6a;
                        used = Local(code, used, 0x21, index);
                    }
                    code[used++] = 0x0b;
                }
            }
            used = Local(code, used, 0x20, result);
            code[used++] = 0x0b;
            return used;
        }

        // (assembly, type) -> i32: whether any attribute matches. Nothing is constructed, as on the CLR, so an attribute
        // whose arguments this build cannot construct still answers exactly.
        internal static int WriteDefinedBody(byte[] code, int used, Plan plan, int[] slots)
        {
            if (code.Length - used < 32 + 64 * plan.CaseCount + 32 * plan.ChainCount) return -3;
            code[used++] = 0;
            for (int c = 0; c < plan.CaseCount * CaseWidth; c += CaseWidth)
            {
                used = Matches(code, used, plan, c, slots, 0, 1);
                code[used++] = 0x04; code[used++] = 0x40;
                used = Const(code, used, 1);
                code[used++] = 0x0f; // return true
                code[used++] = 0x0b;
            }
            used = Const(code, used, 0);
            code[used++] = 0x0b;
            return used;
        }

        // i32: the case's assembly is `assembly` and `type` is its class or a base.
        private static int Matches(byte[] code, int used, Plan plan, int c, int[] slots, int assembly, int type)
        {
            used = Local(code, used, 0x20, assembly);
            code[used++] = 0x23;
            used = WasmBinary.Unsigned(code, used, slots[(plan.Cases[c] + 1) * RuntimeReflectionPlan.Width + RuntimeReflectionPlan.Assembly]);
            code[used++] = 0xd3;
            used = Const(code, used, 0);
            for (int i = 0; i < plan.Cases[c + 4]; i++)
            {
                used = Local(code, used, 0x20, type);
                code[used++] = 0x23;
                used = WasmBinary.Unsigned(code, used, plan.Chains[plan.Cases[c + 3] + i]);
                code[used++] = 0xd3;
                code[used++] = 0x72; // i32.or
            }
            code[used++] = 0x71; // i32.and
            return used;
        }

        // Allocates the attribute into `created` and runs its operations: constructor, then property setters.
        private static int Build(byte[] code, int used, Plan plan, int c, int[] signatures, int[] offsets, int hostImports, int created)
        {
            int layoutType = plan.Cases[c + 1];
            used = Gc(code, used, 1, layoutType); // struct.new_default
            used = Local(code, used, 0x21, created);
            bool receiverPushed = false;
            for (int o = plan.Cases[c + 5]; o < plan.Cases[c + 5] + plan.Cases[c + 6]; o += 3)
            {
                int kind = plan.Operations[o], a = plan.Operations[o + 1], b = plan.Operations[o + 2];
                if (!receiverPushed)
                {
                    used = Local(code, used, 0x20, created);
                    code[used++] = 0xfb; code[used++] = 0x16; // ref.cast (ref C)
                    used = WasmBinary.Signed(code, used, WasmBinary.HeapType(layoutType));
                    receiverPushed = true;
                }
                if (kind == Construct || kind == SetProperty)
                {
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, hostImports + a);
                    receiverPushed = false;
                }
                else if (kind == I32Value) used = Const(code, used, a);
                else if (kind == I64Value)
                {
                    code[used++] = 0x42;
                    used = WasmBinary.Signed64(code, used, a, b);
                }
                else if (kind == F32Value)
                {
                    code[used++] = 0x43;
                    for (int i = 0; i < 4; i++) code[used++] = (byte)(a >> (8 * i));
                }
                else if (kind == F64Value)
                {
                    code[used++] = 0x44;
                    for (int i = 0; i < 4; i++) code[used++] = (byte)(a >> (8 * i));
                    for (int i = 0; i < 4; i++) code[used++] = (byte)(b >> (8 * i));
                }
                else if (kind == StringValue)
                {
                    used = Const(code, used, a);
                    used = Const(code, used, b);
                    code[used++] = 0xfb; code[used++] = 9; code[used++] = 4; code[used++] = 0; // array.new_data Char[]
                    used = StringWasm.Wrap(code, used);
                }
                else if (kind == NullString)
                {
                    code[used++] = 0xd0;
                    used = WasmBinary.Signed(code, used, WasmBinary.HeapType(String));
                }
                else if (kind == TypeValue)
                {
                    code[used++] = 0x23;
                    used = WasmBinary.Unsigned(code, used, a);
                }
            }
            return used;
        }

        private static int Trap(byte[] code, int used, Plan plan)
        {
            if (plan.TrapGlobal >= 0 && plan.Check > 0)
            {
                used = Const(code, used, plan.Check);
                code[used++] = 0x24;
                used = WasmBinary.Unsigned(code, used, plan.TrapGlobal);
            }
            code[used++] = 0x00;
            return used;
        }
    }
}
