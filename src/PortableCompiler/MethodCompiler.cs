using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static partial class MethodCompiler
    {
        internal static int Compile(byte[] image, int row, byte[] output) =>
            CompileSingle(image, row, output, new int[0]);

        internal static int CompileDetailed(byte[] image, int row, byte[] output, int[] location)
        {
            if (location.Length < CompileLocation.Size) return -3;
            return CompileSingle(image, row, output, location);
        }

        private static int CompileSingle(byte[] image, int row, byte[] output, int[] location)
        {
            var entries = new byte[11];
            entries[0] = unchecked((byte)row);
            entries[1] = unchecked((byte)(row >> 8));
            entries[2] = unchecked((byte)(row >> 16));
            entries[3] = unchecked((byte)(row >> 24));
            entries[4] = 3;
            entries[8] = 0x72;
            entries[9] = 0x75;
            entries[10] = 0x6e;
            return CompileProgram(BundleImages.Single(image), entries, output, location, 0, new MissingAssemblyStubs());
        }

        internal static int CompileExports(byte[] image, byte[] entries, byte[] output) =>
            CompileProgram(BundleImages.Single(image), entries, output, new int[0], 0, new MissingAssemblyStubs());

        internal static int CompileModuleDetailed(byte[] image, byte[] entries, byte[] output, int[] location)
        {
            if (location.Length < CompileLocation.Size) return -3;
            return CompileProgram(BundleImages.Single(image), entries, output, location, 0, new MissingAssemblyStubs());
        }

        internal static int CompileBundle(byte[] bundle, byte[] entries, byte[] output) =>
            CompileBundleCore(bundle, entries, output, new int[0]);

        // Whether callerRow is an instance constructor of `type`, a layout of the caller's own assembly: the method in
        // which ECMA-335 II.16.1.2 lets an init-only instance field of that type be written or addressed.
        private static bool IsOwnInstanceConstructor(byte[] image, int[] layout, int[] heaps, int[] objects, int owner,
            int callerRow, int type) =>
            ObjectLayouts.IsConstructor(image, heaps, layout, callerRow) && ObjectLayouts.AssemblyOf(objects, type) == owner &&
            ObjectLayouts.TypeDef(objects, type) == ObjectLayouts.Owner(image, heaps, layout, callerRow, false);

        internal static int CompileBundleDetailed(byte[] bundle, byte[] entries, byte[] output, int[] location)
        {
            if (location.Length < CompileLocation.Size) return -3;
            return CompileBundleCore(bundle, entries, output, location);
        }

        // Internal experiment. Normal application compilation does not expose the root table.
        internal static int CompileBundleWithRootProbe(byte[] bundle, byte[] entries, byte[] output, int[] location)
        {
            if (location.Length < CompileLocation.Size) return -3;
            CompileLocation.Clear(location);
            BundleImages images = BundleImages.Unpack(bundle);
            return images == null ? -1 : CompileProgram(images, entries, output, location, 0, new MissingAssemblyStubs(), true);
        }

        private static int CompileBundleCore(byte[] bundle, byte[] entries, byte[] output, int[] location)
        {
            CompileLocation.Clear(location);
            BundleImages images = BundleImages.Unpack(bundle);
            return images == null ? -1 : CompileProgram(images, entries, output, location, 0, new MissingAssemblyStubs());
        }

        // Issue #299 (opt in): a method whose body needs an assembly missing from the bundle (-4)
        // compiles to a stub that fails on entry, as the CLR's JIT fails that method and the
        // call site throws FileNotFoundException. Each -4 names the method being compiled; it is
        // recorded and the program is recompiled. warnings receives [count, then
        // (assembly, MethodDef row, IL offset) per stubbed method].
        internal static int CompileBundleDeferred(byte[] bundle, byte[] entries, byte[] output, int[] location, int[] warnings)
        {
            if (location.Length < CompileLocation.Size || warnings.Length < 1) return -3;
            BundleImages images = BundleImages.Unpack(bundle);
            if (images == null) return -1;
            images.DeferMissing = true;
            int capacity = (warnings.Length - 1) / 3;
            var stubs = new MissingAssemblyStubs();
            warnings[0] = 0;
            while (true)
            {
                images.MissingReference = null;
                int status = CompileProgram(images, entries, output, location, 0, stubs);
                if (status != -4 || location[1] <= 0) return status;
                // No progress (a stub could not be lowered), no exact display name, or no room:
                // report the strict located diagnostic.
                if (stubs.Find(location[0], location[1]) >= 0 || stubs.Count == capacity) return status;
                int offset = location[2];
                if (!stubs.Add(location[0], location[1], images)) return status;
                int count = stubs.Count - 1;
                warnings[1 + 3 * count] = location[0];
                warnings[2 + 3 * count] = location[1];
                warnings[3 + 3 * count] = offset;
                warnings[0] = stubs.Count;
            }
        }

        // Decision 0180 (opt in): whole-program compilation where a method whose compile is a
        // located -2 becomes a located run-time trap: a stub that throws CoreLib's
        // InvalidProgramException naming the method and the unsupported site, recompiled in the
        // same pass. -1 (malformed) and every other failure still fail the build. warnings
        // receives [count, then (bundle index, MethodDef row, site bundle index, site MethodDef
        // row, site IL offset, message length) per trapped method, while they fit]; messages
        // receives each trap's ASCII message, concatenated, while it fits.
        // instructionMethods (decision 0221 amendment): the methods that take instruction traps, as
        // MissingAssemblyStubs.InstructionMethods; null keeps whole-method traps everywhere.
        internal static int CompileBundleTrapping(byte[] bundle, byte[] entries, byte[] output, int[] location,
            int[] warnings, byte[] messages, bool collectStops = false, int[] instructionMethods = null)
        {
            if (location.Length < CompileLocation.Size || warnings.Length < 1) return -3;
            CompileLocation.Clear(location);
            BundleImages images = BundleImages.Unpack(bundle);
            if (images == null) return -1;
            var stubs = new MissingAssemblyStubs();
            stubs.Trapping = true;
            stubs.CollectStops = collectStops;
            stubs.InstructionMethods = instructionMethods;
            int status = CompileProgram(images, entries, output, location, 0, stubs);
            int capacity = (warnings.Length - 1) / TrapWarningWidth;
            warnings[0] = stubs.Count;
            int written = 0;
            for (int trap = 0; trap < stubs.Count && trap < capacity; trap++)
            {
                int at = 1 + TrapWarningWidth * trap;
                int length = stubs.NameLength[trap];
                if (written + length > messages.Length) length = 0;
                for (int i = 0; i < length; i++) messages[written + i] = (byte)stubs.Units[stubs.NameStart[trap] + i];
                written += length;
                warnings[at + 5] = length;
                warnings[at] = stubs.Owners[trap];
                warnings[at + 1] = stubs.Rows[trap];
                warnings[at + 2] = stubs.Sites[3 * trap];
                warnings[at + 3] = stubs.Sites[3 * trap + 1];
                warnings[at + 4] = stubs.Sites[3 * trap + 2];
            }
            return status;
        }

        internal const int TrapWarningWidth = 6;

        // Decision 0180 amendment (discovery only, for the census): as CompileBundleTrapping, but a
        // method that fails with any status other than -3 is recorded as a trap too (its message names
        // the status), so one pass lists every remaining stop. The module is a report artefact, not a
        // build: -1 (malformed) stays a build failure everywhere else.
        internal static int CompileBundleCollectingStops(byte[] bundle, byte[] entries, byte[] output, int[] location,
            int[] warnings, byte[] messages) =>
            CompileBundleTrapping(bundle, entries, output, location, warnings, messages, true);

        // The stub body (decision for #299): ldstr message; ldstr fileName; newobj CoreLib
        // FileNotFoundException::.ctor(string, string); throw. Pre-linked, so it bypasses IL decode.
        private static int LinkStub(BundleImages bundle, MissingAssemblyStubs stubs, int stub, int[] records,
            int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets,
            int[] signatures, int[] objects, int functions, byte[] literals, int[] literalSize, int[] globals)
        {
            var found = new int[2];
            bool trap = stubs.IsTrap(stub);
            if (trap ? MissingAssemblyStubs.FindTrapConstructor(bundle, found) < 0 || found[0] < 0
                : MissingAssemblyStubs.FindConstructor(bundle, found) < 0 || found[0] < 0) return trap ? -2 : -4;
            byte[] coreLib = bundle.Get(found[0]);
            var coreLayout = new int[4];
            var coreHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(coreLib, coreLayout, coreHeaps) < 0) return -1;
            int constructor = indices[bases[found[0]] + found[1]] - 1;
            if (constructor < 0)
            {
                functions = Register(bundle, coreLib, coreLayout, coreHeaps, found[0], found[1], 0, owners, rows, contexts,
                    bases, indices, arities, offsets, signatures, objects, functions);
                if (functions < 0) return functions;
                constructor = functions - 1;
            }
            if (trap)
            {
                // Decision 0180: ldstr message; newobj InvalidProgramException::.ctor(string); throw.
                int trapGlobal = StaticFields.Register(globals, MissingAssemblyStubs.TrapOwner, 0, SignatureTypes.I32);
                if (trapGlobal < 0) return trapGlobal;
                MissingAssemblyStubs.TrapRecords(records, constructor, stub, trapGlobal);
                int trapLength = stubs.WriteTrapLiteral(stub, literals, literalSize[0] + StringLiterals.HeaderSize);
                if (trapLength < 0) return trapLength;
                int trapStatus = StringLiterals.LowerPrepared(records, 2 * BranchIl.Width, literals, literalSize, globals, trapLength);
                return trapStatus < 0 ? trapStatus : functions;
            }
            MissingAssemblyStubs.Records(records, constructor);
            int messageLength = stubs.WriteLiteral(stub, true, literals, literalSize[0] + StringLiterals.HeaderSize);
            if (messageLength < 0) return messageLength;
            int status = StringLiterals.LowerPrepared(records, 0, literals, literalSize, globals, messageLength);
            if (status < 0) return status;
            int nameLength = stubs.WriteLiteral(stub, false, literals, literalSize[0] + StringLiterals.HeaderSize);
            if (nameLength < 0) return nameLength;
            status = StringLiterals.LowerPrepared(records, 2 * BranchIl.Width, literals, literalSize, globals, nameLength);
            return status < 0 ? status : functions;
        }


        // Stage 156 (decision 0083): records the import for a native method, binds CoreLib's
        // DllNotFoundException(string) and EntryPointNotFoundException(string) for a host that
        // lacks the library or the entry, writes their message literals and the thunk records.
        private static int LinkNativeThunk(BundleImages bundle, NativeImportTable natives, int nativeBase, int current,
            int owner, int source, int kind, byte[] module, byte[] name, byte[] types, int[] shape, int description,
            int[] records, int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities,
            int[] offsets, int[] signatures, int[] objects, int functions, byte[] literals, int[] literalSize,
            NativeAggregatePlans nativePlans)
        {
            int moduleLength = description & 0xffff, nameLength = description >> 16;
            if (shape[0] != arities[current]) return -1;
            // Decision 0107: a by-value value type crosses as the Wasm word of its lowered type.
            for (int i = 0; i < shape[0]; i++)
                if (types[i] == NativeThunks.ValueWord)
                {
                    int word = NativeValueWord(objects, signatures[offsets[current] + 1 + i]);
                    if (word < 0) return -2;
                    types[i] = (byte)word;
                }
            if (shape[1] == NativeThunks.ValueWord)
            {
                shape[1] = NativeValueWord(objects, signatures[offsets[current]]);
                if (shape[1] < 0) return -2;
            }
            // Decision 0164: a copied by-value struct crosses as the i32 words of its native bytes, so
            // the import's parameter list is longer than the method's. BranchWasm's CallNative finds
            // each word view by type when it emits the arguments.
            int importArity = 0;
            for (int i = 0; i < shape[0]; i++)
            {
                if (types[i] != NativeThunks.ValueWords) { importArity++; continue; }
                int plan = NativeValueWords.Plan(bundle, objects, signatures[offsets[current] + 1 + i], nativePlans);
                if (plan < 0) return plan == -1 ? -1 : -2;
                importArity += NativeValueWords.Count(nativePlans.Plans, plan);
            }
            byte[] importTypes = types;
            if (importArity != shape[0])
            {
                importTypes = new byte[importArity];
                for (int i = 0, at = 0; i < shape[0]; i++)
                {
                    int words = types[i] != NativeThunks.ValueWords ? 1 : NativeValueWords.Count(nativePlans.Plans,
                        NativeValueWords.Find(nativePlans.Plans, signatures[offsets[current] + 1 + i]));
                    for (int k = 0; k < words; k++) importTypes[at++] = types[i] != NativeThunks.ValueWords ? types[i] : (byte)0x7f;
                }
            }
            int entry = natives.Add(owner, source, module, moduleLength, name, nameLength, importTypes, importArity, shape[1]);
            int present = natives.Helper(NativeImportTable.PresentHelper);
            int library = natives.Helper(NativeImportTable.LibraryHelper);
            int clear = -1, save = -1;
            if (shape[2] != 0)
            {
                clear = nativeBase + natives.Helper(NativeImportTable.ClearErrorHelper);
                save = nativeBase + natives.Helper(NativeImportTable.SaveErrorHelper);
            }
            var found = new int[2];
            if (InitializerFailures.FindCoreLib(bundle, found) < 0) return -1;
            if (found[0] < 0) return -2; // no CoreLib: a missing entry could not raise its exception
            byte[] coreLib = bundle.Get(found[0]);
            var coreLayout = new int[4];
            var coreHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(coreLib, coreLayout, coreHeaps) < 0) return -1;
            var missing = new int[6];
            var message = new byte[160 + moduleLength + nameLength];
            for (int which = 0; which < 2; which++)
            {
                string exceptionName = which == 0 ? "DllNotFoundException" : "EntryPointNotFoundException";
                int type = ObjectLayouts.FindTypeDefinition(coreLib, coreHeaps, coreLayout, "System", exceptionName);
                int row = type == 0 ? 0 : NativeThunks.FindMessageConstructor(coreLib, coreHeaps, coreLayout, type);
                if (row == 0) return -2;
                int constructor = indices[bases[found[0]] + row] - 1;
                if (constructor < 0)
                {
                    functions = Register(bundle, coreLib, coreLayout, coreHeaps, found[0], row, 0, owners, rows, contexts,
                        bases, indices, arities, offsets, signatures, objects, functions);
                    if (functions < 0) return functions;
                    constructor = functions - 1;
                }
                int messageBytes = which == 0
                    ? NativeThunks.LibraryMessage(module, moduleLength, kind, message)
                    : NativeThunks.Message(module, moduleLength, kind, name, nameLength, message);
                int messageStart = literalSize[0];
                int units = Utf8Scalars.CopyUtf16(message, 0, messageBytes, literals, messageStart);
                if (units < 0) return units;
                literalSize[0] = messageStart + units;
                missing[3 * which] = messageStart;
                missing[3 * which + 1] = units / 2;
                missing[3 * which + 2] = constructor;
            }
            NativeThunks.Records(records, current, shape[0], entry, nativeBase + present, nativeBase + library,
                nativeBase + entry, clear, save, missing, kind);
            return functions;
        }

        // The Wasm value type a by-value value type crosses a native import as: an enum's lowered
        // integer, or the single int or nint field of a sequential one-word wrapper such as HWND
        // (UnmanagedCallbackSignatures.AbiWord). -1 for anything else, which stays a located -2.
        private static int NativeValueWord(int[] objects, int type)
        {
            if (type == SignatureTypes.I64) return 0x7e;
            if (SignatureTypes.IsInteger(type) || type == SignatureTypes.Native) return 0x7f;
            if (type < ObjectLayouts.FirstClass) return -1;
            int word = UnmanagedCallbackSignatures.AbiWord(objects, type);
            return word == SignatureTypes.I32 || word == SignatureTypes.Native ? 0x7f : -1;
        }

        // Imported functions precede defined functions. Discovery can add
        // a host feature, so re-emit with its function indices reserved.
        internal const int Reemit = -1000;

        // The IL offset of the first live record that loads, stores or addresses a local whose
        // type could not be laid out (decision 0104), or -1.
        private static int UnresolvedLocalUse(int[] records, bool[] unresolved, int parameters)
        {
            if (unresolved == null) return -1;
            bool any = false;
            for (int i = 0; i < unresolved.Length; i++) any |= unresolved[i];
            if (!any) return -1;
            for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
            {
                int kind = records[slot];
                if (kind != BranchIl.Load && kind != BranchIl.Store && kind != BranchIl.FrameAddress) continue;
                int local = records[slot + 1] - parameters;
                if (local >= 0 && local < unresolved.Length && unresolved[local]) return slot / BranchIl.Width;
            }
            return -1;
        }

        private static int CompileProgram(BundleImages bundle, byte[] entries, byte[] output, int[] location,
            long hostFeatures, MissingAssemblyStubs stubs, bool rootProbe = false)
        {
            // Finalization is an internal runtime feature and has no host import indices.
            var features = new long[] { hostFeatures, rootProbe ? 1 : 0, 0 };
            var natives = new NativeImportTable();
            var addressedFields = new AddressedFields();
            var typeCalls = new RuntimeTypeCalls();
            var readOnlyCharacters = new ReadOnlyCharacterCalls();
            var reach = new CollectionReach(keepConservative: rootProbe);
            var spillFallbacks = new SpillFallbacks();
            int status = Reemit;
            while (status == Reemit)
                status = CompileProgramPass(bundle, entries, output, location, features, addressedFields, typeCalls, stubs, rootProbe, natives,
                    readOnlyCharacters, reach, spillFallbacks);
            return status;
        }

        private static int CompileProgramPass(BundleImages bundle, byte[] entries, byte[] output, int[] location,
            long[] features, AddressedFields addressedFields, RuntimeTypeCalls typeCalls, MissingAssemblyStubs stubs, bool rootProbe, NativeImportTable natives,
            ReadOnlyCharacterCalls readOnlyCharacters, CollectionReach reach, SpillFallbacks spillFallbacks)
        {
            long hostFeatures = features[0];
            int knownSpillFallbacks = spillFallbacks.Count;
            var spillMiss = new bool[1];
            bool tracksFinalizers = features[1] != 0;
            int knownAddressedFields = addressedFields.Count;
            // Native discovery participates in the same fixed point as the fixed host groups.
            int reservedNatives = natives.Count;
            int nativeBase = WasmImports.FixedFunctionCount(hostFeatures);
            int hostImports = WasmImports.FunctionCount(hostFeatures, natives);
            var nativeModule = new byte[512];
            var nativeName = new byte[512];
            var nativeTypes = new byte[64];
            var nativeShape = new int[3];
            CompileLocation.Clear(location);
            byte[] image = bundle.Get(0);
            var entryOffsets = new int[entries.Length / 9];
            int exportCount = EntryPoints.Read(entries, entryOffsets);
            if (exportCount < 0)
                return exportCount;
            // Decision 0232: the host-property record is skipped, so keep exactly one offset per export (appended
            // exports extend this array and must line up with `exports`).
            if (exportCount != entryOffsets.Length)
            {
                var trimmed = new int[exportCount];
                for (int i = 0; i < exportCount; i++) trimmed[i] = entryOffsets[i];
                entryOffsets = trimmed;
            }
            var exports = new int[exportCount];
            var layout = new int[4];
            var heaps = new int[8];
            CompileLocation.Set(location, 0, 0, -1);
            int count = CompressedTables.FindWithHeaps(image, layout, heaps);
            if (count < 0)
                return count == MethodDefinitions.Unsupported ? -2 : -1;
            int mainInitialization = TypeInitializers.CheckModuleInitializer(image, layout, heaps, count);
            if (mainInitialization < 0) return mainInitialization;

            // A MethodDef row is local to its image. Give every row a disjoint
            // range in the global symbol index and record its owner on the queue.
            int modules = bundle.Count;
            var bases = new int[modules + 1];
            bases[1] = count;
            var interfaceTable = new int[3];
            int interfaces = InterfaceImplementations.ReadTable(image, heaps, layout, interfaceTable);
            if (interfaces < 0) return interfaces;
            for (int module = 1; module < modules; module++)
            {
                CompileLocation.Set(location, module, 0, -1);
                byte[] dependency = bundle.Get(module);
                var dependencyLayout = new int[4];
                var dependencyHeaps = new int[8];
                int size = CompressedTables.FindWithHeaps(dependency, dependencyLayout, dependencyHeaps);
                if (size < 0) return size == MethodDefinitions.Unsupported ? -2 : -1;
                int dependencyInterfaces = InterfaceImplementations.ReadTable(dependency, dependencyHeaps, dependencyLayout, interfaceTable);
                if (dependencyInterfaces < 0) return dependencyInterfaces;
                interfaces += dependencyInterfaces;
                int dependencyInitialization = TypeInitializers.CheckModuleInitializer(dependency, dependencyLayout, dependencyHeaps, size);
                if (dependencyInitialization < 0) return dependencyInitialization;
                if (size >= int.MaxValue - bases[module]) return -2;
                bases[module + 1] = bases[module] + size;
            }
            int symbols = bases[modules];
            // Field rows occupy at least six bytes. Each InterfaceImpl row
            // reserves up to two extra cells for the nominal edge.
            int imageBytes = bundle.Length == 0 ? image.Length : bundle.Length;
            // Closed instantiations have distinct field slices and argument
            // vectors even when they share a CLI definition.
            var objects = new int[ObjectLayouts.FieldMapStart + imageBytes / 6 + interfaces * 2 + output.Length / 4];
            if (typeCalls.DescriptorsWidened) ObjectLayouts.SetDescriptorWidening(objects, ObjectLayouts.DescriptorsWidened);
            var projections = new ValueFieldProjections((int)features[2], objects);
            if (projections.ReferenceVector < 0) return projections.ReferenceVector;
            // One MethodDef can have a body per closed declaring instantiation.
            // Reserve as many specialized bodies as definitions; exceeding that
            // is a reported capacity failure, never a shared approximation.
            if (symbols > int.MaxValue / 2 - 1 - FinalizerSuppressionWasm.End) return -3;
            // Finalizer tracking also defines its heap walker, queue and suppression functions.
            int functionCapacity = symbols * 2 + (tracksFinalizers ? FinalizerSuppressionWasm.End : 0);
            var owners = new int[functionCapacity];
            var rows = new int[functionCapacity];
            reach.BeginPass(owners, rows);
            var contexts = new int[functionCapacity];
            var instantiations = new MethodInstantiations();
            var falseBooleans = new FalseBooleanSpecializations();
            var indices = new int[symbols + 1];
            var arities = new int[functionCapacity];
            var offsets = new int[functionCapacity];
            var sizes = new int[functionCapacity];
            var bodyOffsets = new int[functionCapacity];
            // [count, thunk functions..., then GeneralDelegates thunk keys in the second half]
            var thunks = new int[2 * (functionCapacity + 1)];
            // Stage 204: per delegate key, the fixup chain of its thunk type index in invoke helpers.
            var delegateTypeFixups = new int[DelegateShapes.MaxDelegates];
            var signatures = new int[output.Length];
            var frame = new int[output.Length];
            var virtualTypes = new int[output.Length];
            var virtualUsed = new int[1];
            var moduleCode = new byte[output.Length];
            var literals = new byte[output.Length];
            var literalSize = new int[1];
            var remainderFixup = new int[1];
            var primitiveArrays = new PrimitiveArrayWasm();
            var reflection = new RuntimeReflectionPlan();
            var nativeUtf8 = new NativeUtf8Plan();
            var byteTransfer = new NativeByteTransfer();
            var hostUse = new long[1];
            int functions = 0, length = 0, closedSignaturesThrough = 0;
            // An exported array lets the host supply vectors this module never allocated.
            bool externalVectors = false;
            // Any reachable ldind/stind needs the host-lent memory 0 (decision 0060).
            bool linearMemory = false;
            // Decision 0104's platform exception trap applies only without a bundled CoreLib, whose
            // exception classes otherwise throw as ordinary catchable objects.
            var coreLibFound = new int[1];
            bool coreLibBundled = InitializerFailures.FindCoreLib(bundle, coreLibFound) >= 0 && coreLibFound[0] >= 0;
            var dispatch = new VirtualDispatch(output.Length, typeCalls);
            if (stubs.Trapping) dispatch.Traps = stubs; // decision 0196
            dispatch.EnumFormatters = reflection.EnumFormatters; // Stage 900
            if (stubs.Trapping) reflection.ObjectTypes.Traps = stubs; // decision 0196: the GetType() table
            reflection.GenericTypes.Trapping = stubs.Trapping; // decision 0196: the generic type factories
            for (int export = 0; export < exportCount; export++)
            {
                uint row = ImageBytes.U32(entries, (uint)entryOffsets[export]);
                CompileLocation.Set(location, 0, 0, -1);
                if (row == 0 || row > (uint)count)
                    return -1;
                CompileLocation.Set(location, 0, (int)row, -1);
                int index = indices[row] - 1;
                if (index < 0)
                {
                    functions = Register(bundle, image, layout, heaps, 0, (int)row, 0, owners, rows, contexts, bases, indices,
                        arities, offsets, signatures, objects, functions);
                    if (functions < 0) return functions;
                    index = functions - 1;
                }
                // Wasm sees interface parameters as eqref. Keep the host
                // from bypassing the linker's nominal assignment checks.
                for (int parameter = 1; parameter <= arities[index]; parameter++)
                {
                    int type = signatures[offsets[index] + parameter];
                    if (IsArray(ExchangeLeaf(objects, type))) externalVectors = true;
                    if (type == NullPointer || type == Vector128Word || IsManagedLocation(type) || IsValueLocation(type) || IsSpan(type) || RuntimeTypeMetadata.IsStorage(type) || ObjectLayouts.IsInterface(objects, type) || ObjectLayouts.IsValueType(objects, type))
                        return -2;
                }
                int result = signatures[offsets[index]];
                // Decision 0143: classes may cross in either direction. Every managed object the
                // host holds came from this module's allocations, which the dispatch fixed point
                // already covers; a receiver forged by a foreign Wasm instance with canonically
                // equal types reaches a dispatcher's unreachable guard instead of a guessed body.
                if (result == NullPointer || result == Vector128Word || IsManagedLocation(result) || IsValueLocation(result) || IsSpan(result) ||
                    RuntimeTypeMetadata.IsStorage(result) || ObjectLayouts.IsValueType(objects, result)) return -2;
                exports[export] = index;
            }
            // Decision 0232: the launcher's "\0setAppContextData" request compiles CoreLib's AppContext.SetData(string,
            // object) and the String[] layout its export takes; the export body is appended after every function.
            // A bundle without CoreLib's AppContext.SetData (the built-in framework only) has no data store to set: it gets
            // no export, and the launcher sets nothing.
            int appContextSetData = -1, appContextPair = 0;
            var setData = new int[] { -1, 0 };
            if (HostAppContextData.Requested(entries) && HostAppContextData.FindSetData(bundle, setData) < 0) return -1;
            if (setData[0] >= 0)
            {
                byte[] setDataImage = bundle.Get(setData[0]);
                var setDataLayout = new int[4];
                var setDataHeaps = new int[8];
                if (CompressedTables.FindWithHeaps(setDataImage, setDataLayout, setDataHeaps) < 0) return -1;
                appContextSetData = Lookup(owners, rows, contexts, bases, indices, functions,
                    setData[0], setData[1], 0);
                if (appContextSetData < 0)
                {
                    functions = Register(bundle, setDataImage, setDataLayout, setDataHeaps, setData[0], setData[1], 0, owners, rows,
                        contexts, bases, indices, arities, offsets, signatures, objects, functions);
                    if (functions < 0) return functions;
                    appContextSetData = functions - 1;
                }
                appContextPair = ObjectLayouts.RegisterArray(objects, SignatureTypes.String);
                if (appContextPair < 0) return appContextPair;
            }
            var body = new int[6];
            var frameShape = new int[ExceptionDispatchWasm.FrameSlot + ExceptionDispatchWasm.FrameWidth];
            var shadowStack = new int[3]; // $sp, base, limit globals + 1
            var pinRegistry = new int[1]; // the live-pin count global + 1 (decision 0077)
            int handleSlots = -1;
            // Each emitted global needs at least five bytes in the destination.
            var globals = new int[1 + output.Length / 5 * StaticFields.Width];
            int rootCount = tracksFinalizers ? StaticFields.Register(globals, 0, RootStackWasm.GlobalKey, I32) : -1;
            int markedCount = tracksFinalizers ? StaticFields.Register(globals, 0, ReachabilityWasm.GlobalKey, I32) : -1;
            int registeredCount = tracksFinalizers ? StaticFields.Register(globals, 0, FinalizerQueueWasm.RegisteredKey, I32) : -1;
            int pendingCount = tracksFinalizers ? StaticFields.Register(globals, 0, FinalizerQueueWasm.PendingKey, I32) : -1;
            int suppressedCount = tracksFinalizers ? StaticFields.Register(globals, 0, FinalizerSuppressionWasm.GlobalKey, I32) : -1;
            if (tracksFinalizers && (rootCount < 0 || markedCount < 0 || registeredCount < 0 || pendingCount < 0 || suppressedCount < 0)) return -3;
            FinalizerSlots finalizers = null;
            if (tracksFinalizers || bundle.Count > 1)
            {
                finalizers = new FinalizerSlots();
                int rootStatus = finalizers.ReadRoot(bundle);
                if (rootStatus < 0)
                {
                    if (tracksFinalizers) return rootStatus;
                    finalizers = null;
                }
            }
            var initializers = new TypeInitializerPlan(functionCapacity, output.Length / 5 + 1);
            var nativePlans = new NativeAggregatePlans();
            var pointers = new FunctionPointerPlan();
            var callbacks = new UnmanagedCallbackPlan(); // decision 0098 entries
            var delegatePointers = new DelegatePointerPlan(); // decision 0130 retained delegates
            var receiverDemand = new ReceiverBodyDemand(functionCapacity);
            // Reuse local pin metadata across methods. Signature decoding resets each slot.
            var pinned = new int[frame.Length];
            var localElements = new byte[frame.Length];
            var initializerSlot = new int[1];
            int exceptionTags = tracksFinalizers ? ExceptionTypes.ArgumentNull : 0;
            var noCatch = new int[0];
            var sizingBuffer = new byte[0];

            // Width evidence is read lazily, so metadata-only use of an
            // incompatible CoreLib stays available until one of its bodies is lowered.
            var coreLibWidths = new int[modules];
            int activeOwner = 0;
            int methodFailure = 0; // the status a failed method body would return (decision 0180)
            for (int current = 0; ; current++)
            {
                if (current == functions)
                {
                    int expanded = functions;
                    for (int index = 0; index < reflection.ActivationCount; index++)
                    {
                        expanded = reflection.Activations[index].Expand(bundle, objects, globals, owners, rows, contexts,
                            bases, indices, arities, offsets, signatures, expanded, finalizers, dispatch);
                        if (expanded < 0) return expanded;
                    }
                    expanded = reflection.DefaultActivations.Expand(bundle, objects, globals, owners, rows, contexts,
                        bases, indices, arities, offsets, signatures, expanded, finalizers, dispatch);
                    if (expanded < 0) return expanded;
                    // Decisions 0227 and 0228: exceptions the synthesized helpers construct are allocations too, so virtual
                    // dispatch (Message, ToString) includes their overrides.
                    if (reflection.DynamicInvokes.Bound)
                    {
                        DelegateDynamicInvoke.Plan invokes = reflection.DynamicInvokes;
                        if (invokes.WrapConstructor >= 0) dispatch.AddAllocation(invokes.WrapClass);
                        if (invokes.CountConstructor >= 0) dispatch.AddAllocation(invokes.CountClass);
                        for (int i = 0; i < invokes.Fixed.Length; i += 2)
                            if (invokes.Fixed[i] >= 0) dispatch.AddAllocation(invokes.Fixed[i + 1]);
                    }
                    if (reflection.DefaultActivations.WrapConstructor >= 0) dispatch.AddAllocation(reflection.DefaultActivations.WrapClass);
                    if (reflection.DefaultActivations.MissingConstructor >= 0) dispatch.AddAllocation(reflection.DefaultActivations.MissingClass);
                    for (int i = 0; i < reflection.Attributes.ClassCount; i++) dispatch.AddAllocation(reflection.Attributes.Classes[i]);
                    // Decision 0188: IsAssignableFrom's relation table needs a layout for every reached descriptor,
                    // including types only named by typeof (never allocated), before the table is written.
                    if (reflection.TypeRelations.AssignableFromFixups[0] != 0 || reflection.TypeRelations.SubclassOfFixups[0] != 0)
                    {
                        int registered = reflection.TypeRelations.RegisterDescriptorLayouts(bundle, objects, globals);
                        if (registered < 0) return registered;
                    }
                    // Newly selected overrides can allocate additional runtime
                    // classes. Compile them and revisit only the new allocations.
                    expanded = dispatch.Expand(bundle, objects, owners, rows, contexts, bases, indices,
                        arities, offsets, signatures, expanded, location, instantiations, reflection.AggregateBoxes);
                    if (expanded < 0) return expanded;
                    dispatch.ObserveReceiverDemand(receiverDemand, contexts);
                    for (int i = 0; i < exports.Length; i++) receiverDemand.Require(exports[i], contexts);
                    for (int i = 0; i < thunks[0]; i++) receiverDemand.Require(thunks[i + 1], contexts);
                    for (int i = 0; i < pointers.TargetCount; i++) receiverDemand.Require(pointers.Targets[i], contexts);
                    if (expanded == functions)
                    {
                        // A later caller may retain the traced ABI of an earlier
                        // signature slot. Revisit it before finalizing the module.
                        current = receiverDemand.Revisit(functions, contexts, sizes);
                        if (current < 0) break;
                    }
                    else functions = expanded;
                }
                if (rows[current] == 0 || sizes[current] != 0 || !receiverDemand.Needed(current, contexts)) continue;
                readOnlyCharacters.MarkReadOnlyParameters(bases, indices, owners, rows, contexts, offsets, signatures, instantiations, functions);
                int owner = owners[current], source = rows[current], context = contexts[current];
                context = NativeReceiverCalls.DeclaringContext(context);
                int[] methodArguments = instantiations.Arguments(current);
                // Issue #299: a deferred stub replaces this body with a FileNotFoundException throw.
                int stub = stubs.Find(owner, source);
                // Decision 0180: what a failed attempt may clobber before it is retried as a trap.
                int functionsBefore = functions, lengthBefore = length;
                CompileLocation.Set(location, owner, source, -1);
                if (owner != activeOwner)
                {
                    image = bundle.Get(owner);
                    layout = new int[4];
                    heaps = new int[8];
                    count = CompressedTables.FindWithHeaps(image, layout, heaps);
                    if (count < 0) { methodFailure = -1; goto MethodFailed; }
                    activeOwner = owner;
                }
                int compatibility = FrameworkPacks.CheckBodyOwner(image, layout, heaps, coreLibWidths, owner);
                if (compatibility < 0) { methodFailure = compatibility; goto MethodFailed; }
                // #616: CoreLib's Unsafe placeholder bodies (`throw new PlatformNotSupportedException()`, which the JIT
                // replaces) never run on the CLR. A call no lowering took reaches one, so the body is a located -2 at
                // IL 0 (a trap in a trapping build) instead of throwing. Its callers still compile; only a path that
                // calls it fails, and the trap list and the trap-method export name it.
                if (stub < 0 && UnsafeCalls.IsPlaceholder(image, layout, heaps, source))
                {
                    CompileLocation.Set(location, owner, source, 0);
                    methodFailure = -2;
                    goto MethodFailed;
                }
                // #232 audit: any other CoreLib [Intrinsic] body the JIT always replaces (it only throws, or calls itself
                // with its own instantiation) is the same located -2, at IL 0 or at the self call (IntrinsicPlaceholders).
                int estimate = stub < 0 ? IntrinsicEstimates.Identify(image, layout, heaps, source) : 0;
                if (estimate != 0)
                {
                    if (moduleCode.Length - length < 32) return -3;
                    bodyOffsets[current] = length;
                    length = IntrinsicEstimates.WriteBody(moduleCode, length, estimate);
                    sizes[current] = length - bodyOffsets[current];
                    continue;
                }
                int intrinsicPlaceholder = stub < 0 ? IntrinsicPlaceholders.Find(image, layout, heaps, source) : -1;
                if (intrinsicPlaceholder >= 0)
                {
                    CompileLocation.Set(location, owner, source, intrinsicPlaceholder);
                    methodFailure = -2;
                    goto MethodFailed;
                }
                // Stage 129 (decision 0057): an initializer body runs behind its guard. A
                // static method or constructor of a precise (non-BeforeFieldInit) type runs
                // the type's initializer on entry, after the caller evaluated the arguments.
                int initializerGuard = -1, initializerPrologue = -1;
                if (MethodNames.IsInitializer(image, layout, heaps, source))
                {
                    initializerGuard = initializers.Guard(current);
                    if (initializerGuard < 0) { methodFailure = -1; goto MethodFailed; }
                }
                else if (stub < 0)
                {
                    int declaringType = ObjectLayouts.Owner(image, heaps, layout, source, false);
                    if (declaringType < 1) { methodFailure = -1; goto MethodFailed; }
                    var initializerFlags = new int[1];
                    int initializer = TypeInitializers.Find(image, layout, heaps, declaringType, initializerFlags);
                    if (initializer < 0) { methodFailure = initializer; goto MethodFailed; }
                    int memberFlags = MethodDefinitions.ReadColumn(image, layout, source, 2);
                    if (initializer != 0 && initializerFlags[0] == 0 &&
                        ((memberFlags & 0x10) != 0 || ObjectLayouts.IsConstructor(image, heaps, layout, source)))
                    {
                        functions = initializers.Ensure(bundle, owner, declaringType, initializer, owners, rows, contexts,
                            bases, indices, arities, offsets, signatures, objects, globals, functions, initializerSlot, context);
                        if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                        initializerPrologue = initializerSlot[0];
                    }
                }
                int status = 0;
                if (stub < 0 && initializerPrologue < 0)
                {
                    if (arities[current] == 1 && signatures[offsets[current]] == String &&
                        signatures[offsets[current] + 1] == String &&
                        AsciiCaseMetadata.IsOriginalLowercase(bundle, image, layout, heaps, owner, source, objects))
                    {
                        int empty = StringLiterals.Empty(globals);
                        if (empty < 0) { methodFailure = empty; goto MethodFailed; }
                        if (moduleCode.Length - length < AsciiCaseWasm.BodyCapacity) return -3;
                        bodyOffsets[current] = length;
                        length = AsciiCaseWasm.Lowercase(moduleCode, length, empty);
                        sizes[current] = length - bodyOffsets[current];
                        exceptionTags |= ExceptionTypes.NullReference;
                        continue;
                    }
                    int intrinsic = PlatformMembers.CoreMathInternalCall(image, heaps, layout, source);
                    if (intrinsic != 0)
                    {
                        if (moduleCode.Length - length < 96) return -3;
                        bodyOffsets[current] = length;
                        length = MathWasm.WriteBody(moduleCode, length, intrinsic);
                        sizes[current] = length - bodyOffsets[current];
                        if (MathWasm.CanOverflow(intrinsic)) exceptionTags |= ExceptionTypes.Overflow;
                        continue;
                    }
                    status = Int32ExchangeWasm.WriteBody(moduleCode, length, image, layout, heaps, source,
                        signatures, offsets[current], arities[current], projections);
                    if (status == length)
                        status = Int64ExchangeWasm.WriteBody(moduleCode, length, image, layout, heaps, source,
                            signatures, offsets[current], arities[current], projections);
                    if (status == length)
                        status = NativeExchangeWasm.WriteBody(moduleCode, length, image, layout, heaps, source,
                            signatures, offsets[current], arities[current], projections);
                    if (status == length)
                        status = ReferenceExchangeWasm.WriteBody(moduleCode, length, image, layout, heaps, source,
                            objects, signatures, offsets[current], arities[current], projections);
                    if (status == length)
                        status = GenericScalarExchangeWasm.WriteBody(moduleCode, length, image, layout, heaps, source,
                            signatures, offsets[current], arities[current], projections);
                    if (status < 0) { methodFailure = status; goto MethodFailed; }
                    if (status != length)
                    {
                        bodyOffsets[current] = length;
                        sizes[current] = status - length;
                        length = status;
                        exceptionTags |= ExceptionTypes.NullReference;
                        continue;
                    }
                }
                if (stub < 0 && IdentityHashWasm.IsTryGetHashCode(image, layout, heaps, source))
                {
                    // Lane A (Stage 799): the assigned identity hash, or 0, without assigning one.
                    if (arities[current] != 1 || signatures[offsets[current]] != I32) return -2;
                    hostUse[0] = hostUse[0] | WasmImports.IdentityHashPeek;
                    if (moduleCode.Length - length < IdentityHashWasm.BodyCapacity) return -3;
                    bodyOffsets[current] = length;
                    length = IdentityHashWasm.WriteBody(moduleCode, length, WasmImports.IdentityHashPeekSlot(hostFeatures),
                        hostImports, initializerPrologue);
                    sizes[current] = length - bodyOffsets[current];
                    continue;
                }
                if (stub < 0 && IdentityHashWasm.IsIdentityHash(image, layout, heaps, source))
                {
                    // Decision 0162: the identity hash comes from the host's table, not the object.
                    if (arities[current] != 1 || signatures[offsets[current]] != I32) return -2;
                    hostUse[0] = hostUse[0] | WasmImports.IdentityHash;
                    if (moduleCode.Length - length < IdentityHashWasm.BodyCapacity) return -3;
                    bodyOffsets[current] = length;
                    length = IdentityHashWasm.WriteBody(moduleCode, length, WasmImports.IdentityHashSlot(hostFeatures),
                        hostImports, initializerPrologue);
                    sizes[current] = length - bodyOffsets[current];
                    continue;
                }
                if (stub < 0 && StringHashWasm.IsStringHash(image, layout, heaps, source))
                {
                    // Decision 0163: Marvin-32 over the packed character array with the host's seed.
                    if (arities[current] != 1 || signatures[offsets[current]] != I32) return -2;
                    hostUse[0] = hostUse[0] | WasmImports.StringHashSeed;
                    if (moduleCode.Length - length < StringHashWasm.BodyCapacity) return -3;
                    bodyOffsets[current] = length;
                    length = StringHashWasm.WriteBody(moduleCode, length, WasmImports.StringHashSeedSlot(hostFeatures),
                        hostImports, initializerPrologue);
                    sizes[current] = length - bodyOffsets[current];
                    continue;
                }
                int dependentOperation = stub < 0 && initializerPrologue < 0 ? DependentHandles.Identify(image, layout, heaps, source) : 0;
                if (dependentOperation != 0)
                {
                    // Decision 0220 amendment: dependent handles in the handle table, marked as ephemerons by a collection.
                    if (!DependentHandles.Matches(dependentOperation, signatures, offsets[current], arities[current]))
                        { methodFailure = -2; goto MethodFailed; }
                    if (handleSlots < 0)
                    {
                        handleSlots = StaticFields.Register(globals, 0, GcHandleWasm.GlobalKey, I32);
                        if (handleSlots < 0) { methodFailure = handleSlots; goto MethodFailed; }
                    }
                    int failureMethod = GcHandleBinding.FindFailure(image, layout, heaps, "ThrowInvalidOperationException_HandleIsNotInitialized");
                    if (failureMethod == 0) { methodFailure = -2; goto MethodFailed; }
                    int failureIndex = indices[bases[owner] + failureMethod] - 1;
                    if (failureIndex < 0)
                    {
                        functions = Register(bundle, image, layout, heaps, owner, failureMethod, 0, owners, rows, contexts,
                            bases, indices, arities, offsets, signatures, objects, functions);
                        if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                        failureIndex = functions - 1;
                    }
                    int objectCells = ObjectLayouts.RegisterArray(objects, ObjectLayouts.ObjectReference);
                    if (objectCells < 0) { methodFailure = objectCells; goto MethodFailed; }
                    bodyOffsets[current] = length;
                    length = DependentHandles.WriteBody(moduleCode, length, dependentOperation, handleSlots, hostImports + failureIndex,
                        objectCells, arities[current] == 2 ? signatures[offsets[current] + 2] : 0, projections);
                    if (length < 0) { methodFailure = length; goto MethodFailed; }
                    sizes[current] = length - bodyOffsets[current];
                    continue;
                }
                int handleOperation = stub < 0 && initializerPrologue < 0 ? GcHandleBinding.Identify(image, layout, heaps, source) : 0;
                if (handleOperation != 0)
                {
                    if (!GcHandleWasm.Matches(handleOperation, signatures, offsets[current], arities[current])) { methodFailure = -2; goto MethodFailed; }
                    if (handleSlots < 0)
                    {
                        handleSlots = StaticFields.Register(globals, 0, GcHandleWasm.GlobalKey, I32);
                        if (handleSlots < 0) { methodFailure = handleSlots; goto MethodFailed; }
                    }
                    bool allocatesHandle = handleOperation == GcHandleBinding.Allocate;
                    string name = allocatesHandle ? "ThrowNotSupportedException" : "ThrowInvalidOperationException_HandleIsNotInitialized";
                    int method = GcHandleBinding.FindFailure(image, layout, heaps, name);
                    if (method == 0) { methodFailure = -2; goto MethodFailed; }
                    int index = indices[bases[owner] + method] - 1;
                    if (index < 0)
                    {
                        functions = Register(bundle, image, layout, heaps, owner, method, 0, owners, rows, contexts,
                            bases, indices, arities, offsets, signatures, objects, functions);
                        if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                        index = functions - 1;
                    }
                    bodyOffsets[current] = length;
                    length = GcHandleWasm.WriteBody(moduleCode, length, handleOperation, handleSlots, hostImports + index);
                    if (length < 0) { methodFailure = length; goto MethodFailed; }
                    sizes[current] = length - bodyOffsets[current];
                    continue;
                }
                if (stub < 0 && (MethodDefinitions.ReadColumn(image, layout, source, 2) & 0x2000) != 0)
                {
                    // MethodShape proved the named native leaf and both sides
                    // of the ABI. Keep the SDK's managed caller and error logic.
                    int implementation = MethodDefinitions.ReadColumn(image, layout, source, 1);
                    if (DebuggerNativeMetadata.IsAttachmentQuery(image, heaps, layout, source, implementation))
                    {
                        hostUse[0] = hostUse[0] | WasmImports.Debugger;
                        if (moduleCode.Length - length < RuntimeDebuggerWasm.BodyCapacity) return -3;
                        bodyOffsets[current] = length;
                        length = RuntimeDebuggerWasm.WriteBody(moduleCode, length, WasmImports.DebuggerSlot(hostFeatures), hostImports, initializerPrologue);
                        sizes[current] = length - bodyOffsets[current];
                        continue;
                    }
                    int import = Win32ModuleBinding.FindImport(image, heaps, layout, source, implementation, bundle, owner);
                    if (import == Win32NamedBinding.EnumThreadWindows)
                    {
                        // Stage 361: the callback crosses as a decision 0098 host-callable token.
                        var callback = new int[EnumThreadWindowsWasm.CallbackParameters + 1];
                        if (!EnumThreadWindowsWasm.ReadCallbackTypes(bundle, image, layout, heaps, owner, source, objects, callback))
                            { methodFailure = -2; goto MethodFailed; }
                        var emission = new int[2];
                        emission[0] = functions;
                        emission[1] = length;
                        int entry = RegisterUnmanagedCallback(callbacks, pointers, objects, callback,
                            EnumThreadWindowsWasm.CallbackParameters, owner, context, owners, rows, contexts, arities, offsets,
                            signatures, bodyOffsets, sizes, moduleCode, emission);
                        if (entry < 0) { methodFailure = entry; goto MethodFailed; }
                        functions = emission[0];
                        length = emission[1];
                        if (moduleCode.Length - length < EnumThreadWindowsWasm.Capacity) return -3;
                        bodyOffsets[current] = length;
                        length = EnumThreadWindowsWasm.WriteBody(moduleCode, length, signatures, offsets[current],
                            nativeBase + EnumThreadWindowsWasm.Register(natives, import), callbacks.Slots[entry],
                            initializerPrologue < 0 ? -1 : hostImports + initializerPrologue);
                        sizes[current] = length - bodyOffsets[current];
                        continue;
                    }
                    if (import != 0)
                    {
                        // New Win32 leaves use the typed import table so they do not consume fixed feature bits.
                        bool named = import > Win32ModuleBinding.Count;
                        int slot = named ? nativeBase + Win32NamedBinding.Register(natives, import) :
                            WasmImports.Win32NativeSlot(hostFeatures, import);
                        bool capture = named ? Win32NamedBinding.CapturesLastError(image, heaps, layout, source) :
                            Win32ModuleBinding.UsesLastError(import);
                        if (!named) hostUse[0] = hostUse[0] | WasmImports.Win32NativeFeature(import);
                        if (named && Win32NamedBinding.NeedsMemory(import)) hostUse[0] = hostUse[0] | WasmImports.Memory;
                        if (capture) hostUse[0] = hostUse[0] | WasmImports.Win32Errors;
                        if (moduleCode.Length - length < Win32ModuleWasm.BodyCapacity(import)) return -3;
                        bodyOffsets[current] = length;
                        int shape = offsets[current];
                        length = Win32ModuleWasm.WriteBody(moduleCode, length, signatures, shape, import,
                            slot, hostImports, initializerPrologue, WasmImports.Win32ErrorBase(hostFeatures), projections, capture);
                        sizes[current] = length - bodyOffsets[current];
                        continue;
                    }
                }
                int scopedPath = stub < 0 ? ScopedPathBinding.FindWrapper(image, layout, heaps, source) : 0;
                if (scopedPath != 0)
                {
                    hostUse[0] = hostUse[0] | WasmImports.Win32NativeFeature(scopedPath) | WasmImports.Win32Errors;
                    int stackStatus = StackAllocationWasm.Register(globals, shadowStack);
                    if (stackStatus < 0) { methodFailure = stackStatus; goto MethodFailed; }
                    if (moduleCode.Length - length < ScopedPathWasm.Capacity) return -3;
                    bodyOffsets[current] = length;
                    length = ScopedPathWasm.WriteBody(moduleCode, length, WasmImports.Win32NativeSlot(hostFeatures, scopedPath),
                        WasmImports.Win32ErrorBase(hostFeatures), initializerPrologue, hostImports, shadowStack,
                        scopedPath == Win32ModuleBinding.GetFullPathName);
                    sizes[current] = length - bodyOffsets[current];
                    continue;
                }
                if (stub < 0 && DpiQueryBinding.IsWrapper(image, heaps, layout, source))
                {
                    int member = Win32ModuleBinding.GetProcessAwareness;
                    int shape = offsets[current];
                    if (!Win32ModuleBinding.MatchesSignature(bundle, objects, member, signatures, shape, arities[current]))
                        { methodFailure = -2; goto MethodFailed; }
                    hostUse[0] = hostUse[0] | WasmImports.Win32NativeFeature(member);
                    exceptionTags |= ExceptionTypes.NullReference;
                    if (moduleCode.Length - length < Win32ModuleWasm.DpiQueryBodyCapacity) return -3;
                    bodyOffsets[current] = length;
                    length = Win32ModuleWasm.WriteBody(moduleCode, length, signatures, shape, member,
                        WasmImports.Win32NativeSlot(hostFeatures, member), hostImports, initializerPrologue, 0, projections);
                    sizes[current] = length - bodyOffsets[current];
                    continue;
                }
                if (stub < 0 && RuntimeTerminationMetadata.IsMonoFailFast(image, heaps, layout, source))
                {
                    if (moduleCode.Length - length < RuntimeTerminationWasm.BodyCapacity) return -3;
                    int write = nativeBase + RuntimeTerminationWasm.RegisterWrite(natives);
                    int terminate = nativeBase + RuntimeTerminationWasm.RegisterTerminate(natives);
                    int initialize = initializerPrologue < 0 ? -1 : hostImports + initializerPrologue;
                    bodyOffsets[current] = length;
                    length = RuntimeTerminationWasm.WriteBody(moduleCode, length, write, terminate, initialize);
                    sizes[current] = length - bodyOffsets[current];
                    continue;
                }
                if (stub < 0 && CoreExceptionTextMetadata.IsLookup(image, heaps, layout, source))
                {
                    if (moduleCode.Length - length < CoreExceptionTextWasm.BodyCapacity) return -3;
                    int empty = StringLiterals.Empty(globals);
                    if (empty < 0) { methodFailure = empty; goto MethodFailed; }
                    int initialize = initializerPrologue < 0 ? -1 : hostImports + initializerPrologue;
                    bodyOffsets[current] = length;
                    length = CoreExceptionTextWasm.WriteBody(moduleCode, length, literals, literalSize, empty, initialize);
                    if (length < 0) { methodFailure = length; goto MethodFailed; }
                    sizes[current] = length - bodyOffsets[current];
                    continue;
                }
                // Decision 0130: GetFunctionPointerForDelegate<TDelegate> retains the delegate in the host.
                int delegateRetain = -1;
                if (stub < 0 && DelegatePointers.IsGenericPointer(image, layout, heaps, source))
                {
                    int key = methodArguments != null && methodArguments.Length == 1 ? methodArguments[0] : 0;
                    // A delegate whose Invoke does not cross as ABI words has no host-callable entry.
                    if (!DelegatePointers.HasWordSignature(objects, key)) { methodFailure = -2; goto MethodFailed; }
                    var emission = new int[2];
                    emission[0] = functions;
                    emission[1] = length;
                    delegateRetain = RegisterDelegatePointer(delegatePointers, pointers, natives, nativeBase, hostImports,
                        objects, key, owner, owners, rows, contexts, arities, offsets, signatures, bodyOffsets, sizes,
                        moduleCode, emission);
                    if (delegateRetain < 0) { methodFailure = delegateRetain; goto MethodFailed; }
                    functions = emission[0];
                    length = emission[1];
                }
                uint rva = 0;
                int nativeKind = stub >= 0 || delegateRetain >= 0 ? NativeThunks.None : NativeThunks.Kind(image, heaps, layout, source);
                int nativeDescription = 0;
                if (stub >= 0)
                {
                    // The CLR fails the JIT before the method runs, so a stub triggers no type
                    // initializer. Its body is four synthetic instructions with a stack of two.
                    initializerPrologue = -1;
                    body[0] = 0; body[1] = 6; body[2] = 2; body[3] = 0; body[4] = 0; body[5] = 0;
                }
                else if (nativeKind != NativeThunks.None)
                {
                    // Stage 156 (decision 0083): a host import behind a synthetic thunk. The type
                    // initializer prologue stays: the CLR runs it before a precise type's P/Invoke.
                    nativeDescription = NativeThunks.Describe(image, heaps, layout, source, nativeKind,
                        nativeModule, nativeName, nativeTypes, nativeShape, bundle, owner);
                    if (nativeDescription < 0) { methodFailure = nativeDescription; goto MethodFailed; }
                    if (nativeKind == NativeThunks.SymbolLookup || nativeKind == NativeThunks.LocalePointerInvoke ||
                        nativeKind == NativeThunks.HeapInvoke)
                        hostUse[0] = hostUse[0] | WasmImports.Memory;
                    body[0] = 0;
                    body[1] = NativeThunks.RecordCount(nativeShape[0], nativeShape[2] != 0, nativeKind);
                    body[2] = nativeShape[0] > 1 ? nativeShape[0] : 1;
                    body[3] = 0; body[4] = 0; body[5] = 0;
                }
                else if (delegateRetain >= 0)
                {
                    body[0] = 0; body[1] = DelegatePointers.RecordCount; body[2] = DelegatePointers.MaximumStack;
                    body[3] = 0; body[4] = 0; body[5] = 0;
                }
                else
                {
                    rva = unchecked((uint)MethodDefinitions.ReadColumn(image, layout, source, 0));
                    status = MethodBodies.Read(image, rva, body);
                    if (status != 0)
                        { methodFailure = status == MethodBodies.Malformed ? -1 : -2; goto MethodFailed; }
                    // Decision 0180: in trapping mode a CoreLib Unsafe JIT-intrinsic placeholder that a
                    // call still reaches becomes a located trap, not a PlatformNotSupportedException.
                    int placeholder = stubs.Trapping && stub < 0 ? UnsafePlaceholders.Find(image, layout, heaps, source, body) : -1;
                    if (placeholder >= 0)
                    {
                        CompileLocation.Set(location, owner, source, placeholder);
                        { methodFailure = -2; goto MethodFailed; }
                    }
                }
                int[] catchRegion = noCatch;
                int[] filterEnds = null, filters = noCatch;
                bool hasFinally = false;
                if (body[5] != 0)
                {
                    int regions = ExceptionRegions.Count(image, rva, body);
                    if (regions < 0) { methodFailure = regions; goto MethodFailed; }
                    if (regions == 0) { methodFailure = -2; goto MethodFailed; }
                    catchRegion = new int[regions * ExceptionClauses.Width];
                    int read = ExceptionRegions.Read(image, rva, body, catchRegion);
                    if (read < 0) { methodFailure = read; goto MethodFailed; }
                    for (int clause = 0; clause < catchRegion.Length; clause += ExceptionRegions.Width)
                    {
                        if (location.Length != 0) location[2] = catchRegion[clause + 3];
                        if (catchRegion[clause] == 2)
                        {
                            hasFinally = true;
                            continue; // The reader publishes zero in the union field.
                        }
                        if (catchRegion[clause] == 1)
                        {
                            if (filterEnds == null)
                            {
                                filterEnds = new int[body[1]];
                                filters = new int[regions * ExceptionFilters.Width];
                            }
                            int start = catchRegion[clause + 5], end = catchRegion[clause + 3];
                            int filtered = ExceptionFilters.Bind(bundle, image, layout, heaps, owner,
                                body[0] + start, body[0] + end, objects, filters, clause / ExceptionRegions.Width * ExceptionFilters.Width,
                                ObjectLayouts.Owner(image, heaps, layout, source, false));
                            if (filtered < 0) { methodFailure = filtered; goto MethodFailed; }
                            if (start == 0) { methodFailure = -1; goto MethodFailed; }
                            for (int offset = 0; offset < end; offset++)
                                if (filterEnds[offset] > start) { methodFailure = -1; goto MethodFailed; }
                            filterEnds[start] = end;
                            catchRegion[clause] = 0;
                            catchRegion[clause + 5] = filtered;
                            continue;
                        }
                        if (catchRegion[clause] != 0) { methodFailure = -2; goto MethodFailed; }
                        // Fixed-tag bits, plus the object tag and caught class when the
                        // clause type is a linked class (decision 0054).
                        int mask = ManagedExceptionClauses.ClauseMask(bundle, image, layout, heaps, owner,
                            catchRegion[clause + 5], objects);
                        if (mask < 0) { methodFailure = mask; goto MethodFailed; }
                        if (mask == 0) { methodFailure = -2; goto MethodFailed; }
                        catchRegion[clause + 5] = mask;
                    }
                    if (location.Length != 0) location[2] = -1;
                    // Every protected region also catches the object tag, so a finally
                    // cannot be skipped by a thrown managed object (decision 0054).
                    exceptionTags |= ExceptionTypes.Supported | ExceptionTypes.Object;
                }

                typeCalls.ApplyDescriptorSignatures(bases, indices, offsets, signatures);
                typeCalls.ApplyClosedSignatures(bundle, owners, rows, contexts, instantiations, offsets, signatures, objects, closedSignaturesThrough, functions);
                closedSignaturesThrough = functions;
                int parameters = arities[current];
                int signature = offsets[current];
                int result = signatures[signature];
                bool resourceOpen = stub < 0 && reflection.ResourceOwner == owner && reflection.ResourceOpen == source;
                // The Wasm result of a value constructor is its receiver's final
                // value. Its IL returns void, so stack analysis checks void.
                bool valueConstructor = IsValueConstructor(image, layout, heaps, source, signatures, signature, parameters, objects);
                if (valueConstructor) result = Void;
                bool locationReceiver = parameters > 0 && IsValueLocation(signatures[signature + 1]) &&
                    (MethodDefinitions.ReadColumn(image, layout, source, 2) & 0x10) == 0;
                // Snapshot receivers retain the existing read-only ABI.
                bool valueMethod = !valueConstructor && !locationReceiver &&
                    IsValueMethod(image, layout, heaps, source, signatures, signature, parameters, objects);
                bool scalar = result == I32;
                int narrowParameters = 0;
                for (int i = 0; i < parameters; i++)
                {
                    int type = signatures[signature + i + 1];
                    frame[i] = type;
                    if (type != I32) scalar = false;
                    if (IsNarrow(type)) narrowParameters++;
                }
                int locals = 0, localBlob = 0;
                bool[] unresolvedLocals = null;
                if (resourceOpen)
                {
                    locals = ResourceOpenIl.Frame(frame, parameters);
                    if (locals < 0) { methodFailure = locals; goto MethodFailed; }
                }
                else if (body[3] != 0)
                {
                    localBlob = StandaloneSignatures.BlobIndex(image, heaps, layout, count, body[3]);
                    if (localBlob < 0)
                        { methodFailure = -1; goto MethodFailed; }
                    // Sized by the signature's own local count: a frame-sized array per method cost
                    // most of a large build (allocating and scanning millions of flags each time).
                    unresolvedLocals = new bool[SignatureTypes.LocalCount(image, heaps, localBlob)];
                    locals = SignatureTypes.Read(bundle, image, heaps, localBlob, frame, parameters, -1, layout, objects, owner, context, methodArguments, pinned, filters, localElements,
                        unresolvedLocals);
                    if (locals < 0)
                        { methodFailure = locals; goto MethodFailed; }
                    // CorILMethod_InitLocals (body[4]) is deliberately not required. Without it
                    // ECMA-335 II.25.4.4 leaves local contents unspecified, and the CLR still zeroes
                    // GC references. Every Wasm local starts at zero or null, and value-type locals
                    // use null as their zeroed aggregate, so [SkipLocalsInit] bodies get zeroed locals
                    // too: a valid refinement of "unspecified". localloc (stackalloc) memory is not a
                    // Wasm local; it is not decoded and stays an explicit diagnostic (decision 0051).
                }
                if (body[1] > (int.MaxValue - 32) / 64)
                    { methodFailure = -2; goto MethodFailed; }

                var code = new byte[body[1] * 4 + 2];
                int used = stub < 0 && nativeKind == NativeThunks.None && delegateRetain < 0 && scalar && locals == 0 && catchRegion.Length == 0 && initializerPrologue < 0
                    ? StraightLineIl.Translate(image, body, parameters, code) : -2;
                if (used < 0)
                {
                    var records = new int[body[1] * BranchIl.Width];
                    byte[] handlerSlots = null;
                    if (stub >= 0)
                    {
                        functions = LinkStub(bundle, stubs, stub, records, owners, rows, contexts, bases, indices,
                            arities, offsets, signatures, objects, functions, literals, literalSize, globals);
                        if (functions < 0)
                        {
                            // No bindable CoreLib FileNotFoundException: keep the located diagnostic.
                            location[0] = owner; location[1] = source; location[2] = 0;
                            { methodFailure = functions; goto MethodFailed; }
                        }
                    }
                    else if (nativeKind == NativeThunks.HeapInvoke)
                    {
                        // Decision 0138: the module's own heap serves the allocator entry.
                        int heapGlobal = StaticFields.Register(globals, NativeMemoryMembers.HeapOwner, 0, I32);
                        if (heapGlobal < 0) { methodFailure = heapGlobal; goto MethodFailed; }
                        NativeThunks.HeapRecords(records, parameters,
                            NativeHeapImports.Identify(image, heaps, layout, source), heapGlobal);
                    }
                    else if (nativeKind != NativeThunks.None)
                    {
                        functions = LinkNativeThunk(bundle, natives, nativeBase, current, owner, source, nativeKind,
                            nativeModule, nativeName, nativeTypes, nativeShape, nativeDescription, records, owners, rows,
                            contexts, bases, indices, arities, offsets, signatures, objects, functions, literals, literalSize,
                            nativePlans);
                        if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                    }
                    else if (delegateRetain >= 0)
                    {
                        functions = LinkDelegatePointer(bundle, current, hostImports + delegateRetain, records, owners, rows,
                            contexts, bases, indices, arities, offsets, signatures, objects, functions, literals, literalSize);
                        if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                    }
                    else if (resourceOpen) status = ResourceOpenIl.Decode(image, body, records, location, parameters);
                    else if (CoreScalarBitCast.Lower(image, layout, heaps, source, methodArguments, body, records,
                        parameters == 1 ? frame[0] : 0, objects)) status = 0;
                    else if (parameters == 3 && locals == 1 && frame[parameters] == Native &&
                        CoreStringRange.Lower(image, layout, heaps, source, body, records)) status = 0;
                    else if (parameters == 2 && locals == 0 && frame[0] == String && frame[1] == String &&
                        CoreStringEquality.Lower(image, layout, heaps, source, body, records)) status = 0;
                    else if (parameters == 2 && locals == 0 && frame[0] == String &&
                        CoreStringSearch.Lower(image, layout, heaps, source, body, records)) status = 0;
                    else
                    {
                        status = BranchIl.Decode(image, body[0], body[1], parameters, locals, records,
                            location, catchRegion.Length != 0, filterEnds: filterEnds);
                        // Decision 0108: read handler slot uses before any pass rewrites the records.
                        if (status >= 0)
                            handlerSlots = ProtectedValueConstruction.MarkHandlerSlots(records, catchRegion, parameters + locals);
                    }
                    if (status < 0)
                        { methodFailure = status; goto MethodFailed; }
                    // Decision 0221: an earlier attempt's instruction traps replace their records before any pass reads
                    // them, so no lowering matches through a trapped instruction.
                    if (stub < 0 && stubs.HasInstructionTraps(owner, source))
                    {
                        int trapGlobal = StaticFields.Register(globals, MissingAssemblyStubs.TrapOwner, 0, I32);
                        if (trapGlobal < 0) { methodFailure = trapGlobal; goto MethodFailed; }
                        if (!stubs.ApplyInstructionTraps(owner, source, records, trapGlobal, catchRegion))
                        {
                            CompileLocation.Set(location, owner, source, stubs.FirstInstructionTrap(owner, source));
                            methodFailure = -2;
                            goto MethodFailed;
                        }
                    }
                    // Decision 0222: SpanReader<T>'s private UnsafeAdvance is `_unread = _unread.Slice(count)`.
                    if (status >= 0 && body[1] == 26) SpanReaderAdvance.Lower(image, layout, heaps, source, body, records, objects, context);
                    // Decision 0222: Unsafe.ReadUnaligned<T>(ref GetReference(ReadOnlySpan<byte>)) of a blittable struct.
                    if (status >= 0) ByteStructReads.Lower(bundle, image, layout, heaps, owner, context, methodArguments, objects,
                        records, catchRegion, nativePlans);
                    // #232 (G1b): fixed-buffer elements of `this` (BitVector256.Set and Contains).
                    if (status >= 0) FixedBufferElements.Lower(image, layout, heaps, objects, frame, records, catchRegion);
                    // #232 (G1b): a blittable struct read as Int32 words through a `ref int` alias (Guid.GetHashCode, EqualsCore).
                    if (status >= 0) StructWordReads.Lower(bundle, image, layout, heaps, owner, context, methodArguments, objects, frame,
                        records, catchRegion, nativePlans);
                    // Decision 0222: ReadOnlySpan<T> of a blittable struct over bytes (StructByteSpan) and its element reads.
                    if (status >= 0) StructByteSpans.Lower(bundle, image, layout, heaps, owner, context, methodArguments, objects, frame,
                        records, catchRegion, nativePlans);
                    // Lane C2 (#329): a `ref Span<T>` range temporary reads its span local's address instead.
                    ByrefSpanLocals.Lower(records, frame, unresolvedLocals, parameters, catchRegion);
                    // The CoreLib call and shape rewrites (CoreLibCallLowering), in table order. Decision 0104:
                    // constant-false hardware feature queries prune accelerated paths first.
                    var coreLibCalls = new CoreLibCallScan(image, layout, heaps, records, catchRegion, parameters,
                        coreLibBundled, new UnsafeCalls.Context(bundle, owner, context, methodArguments, objects));
                    CoreLibCallLowering.LowerDecoded(coreLibCalls);
                    status = FlatInlineArrays.Lower(image, layout, heaps, owner, objects, records, catchRegion, frame,
                        parameters, location);
                    if (status < 0)
                    {
                        if (location.Length != 0) { location[0] = owner; location[1] = source; }
                        { methodFailure = status; goto MethodFailed; }
                    }
                    // Decision 0105 and #528: the Array helpers, Array.Resize, Array.Copy, then pointer span fills.
                    CoreLibCallLowering.LowerArrayCalls(coreLibCalls);
                    // Decision 0111: 1 + the record of a fresh-string pin whose evaluation stack was rewritten.
                    int freshStringPin = 0;
                    // Decision 0105: proved alias-free pins of primitive arrays.
                    if (pinned != null)
                    {
                        // fixed (char* p = span) over a Span<char>(void*, int): the span's native address.
                        NativeSpanPins.Lower(bundle, image, layout, heaps, owner, context, methodArguments, objects,
                            records, pinned, frame, parameters, locals, catchRegion);
                        // Lane C2 (#329): BufferScope<char>'s pin (PInvokeCore.GetWindowText), native views only.
                        status = NativeSpanPins.LowerScopedBuffers(bundle, image, layout, heaps, owner, source, context, methodArguments,
                            objects, records, pinned, frame, parameters, locals, catchRegion, stubs, globals);
                        if (status < 0) { methodFailure = status; goto MethodFailed; }
                        status = PinnedArrays.Lower(bundle, image, layout, heaps, owner, records, pinned, frame,
                            parameters, locals, catchRegion, globals, location, objects, methodArguments);
                        if (status < 0)
                        {
                            if (location.Length != 0) { location[0] = owner; location[1] = source; }
                            { methodFailure = status; goto MethodFailed; }
                        }
                        // Decision 0111: copy-pins of fresh FastAllocateString results.
                        freshStringPin = FreshStringPins.Lower(image, heaps, layout, records, pinned, frame,
                            parameters, locals, catchRegion, globals);
                        if (freshStringPin < 0) { methodFailure = freshStringPin; goto MethodFailed; }
                    }
                    // Decision 0138: a constant moveable-handle LocalAlloc request is diagnosed at the call.
                    // A JIT-intrinsic placeholder that still calls itself would recurse forever.
                    status = SelfCallPlaceholders.Check(image, layout, heaps, source, parameters, records, location);
                    if (status < 0)
                    {
                        if (location.Length != 0) { location[0] = owner; location[1] = source; }
                        { methodFailure = status; goto MethodFailed; }
                    }
                    status = NativeHeapImports.CheckConstantLocalAllocFlags(image, heaps, layout, records, catchRegion, location);
                    if (status < 0)
                    {
                        if (location.Length != 0) { location[0] = owner; location[1] = source; }
                        { methodFailure = status; goto MethodFailed; }
                    }
                    // Decision 0104: a placeholder local must be unreachable after the folds above.
                    int unresolvedUse = UnresolvedLocalUse(records, unresolvedLocals, parameters);
                    if (unresolvedUse >= 0)
                    {
                        if (location.Length != 0) { location[0] = owner; location[1] = source; location[2] = unresolvedUse; }
                        { methodFailure = -2; goto MethodFailed; }
                    }
                    if (contexts[current] == CoreVersionByref.ContextKey)
                    {
                        status = CoreVersionByref.Lower(bundle, image, layout, heaps, owner, source, records, natives, nativeBase, current);
                        if (status < 0) { methodFailure = status; goto MethodFailed; }
                    }
                    status = GcHandleBinding.RestrictPinned(image, layout, heaps, source, body, records, catchRegion);
                    if (status < 0) { methodFailure = status; goto MethodFailed; }
                    if (parameters == 2 && frame[0] == String && frame[1] == WritableCharacterSpan)
                        CoreStringSpanCopy.Lower(bundle, image, layout, heaps, owner, source, records, objects, catchRegion);
                    CoreStringCreation.Lower(bundle, image, layout, heaps, owner, source, methodArguments,
                        frame, records, objects, catchRegion);
                    CoreStringPointer.Lower(image, layout, heaps, source, body, records);
                    CoreStringConcat.Lower(image, layout, heaps, source, frame, parameters, locals, records, catchRegion);
                    // Buffer.Memmove<char> into a fresh FastAllocateString result (String.Insert and friends).
                    CoreLibCallLowering.LowerFreshStrings(coreLibCalls);
                    CoreStringPointerConstructor.LowerCopy(image, layout, heaps, source, frame, parameters, locals, records, catchRegion);
                    if (falseBooleans.IsClone(bases[owner] + source, current))
                    {
                        bool instance = (MethodDefinitions.ReadColumn(image, layout, source, 2) & 0x10) == 0;
                        FalseBooleanSpecializations.FoldFalseGuard(image, body, instance, records, catchRegion);
                    }
                    RuntimeTypeBranches.FoldClosedTypeBranches(bundle, image, layout, heaps, owner, context,
                        methodArguments, objects, frame, records, catchRegion, count);
                    RuntimeTypeBranches.FoldClosedSizeBranches(bundle, image, layout, heaps, owner,
                        context, methodArguments, objects, records, catchRegion);
                    EnumFlagTests.Lower(bundle, image, layout, heaps, owner, objects, records, catchRegion);
                    ExactManagedReads.FoldExactManagedReads(bundle, image, layout, heaps, owner, context,
                        methodArguments, objects, frame, records, catchRegion);
                    ExactManagedReads.FoldExplicitFieldReads(bundle, image, layout, heaps, owner, source,
                        context, methodArguments, objects, globals, records, catchRegion);
                    status = CurrentThreadBinding.Lower(image, heaps, layout, owner, source,
                        records, catchRegion, frame, parameters, locals, body[2], objects, globals);
                    if (status < 0) { methodFailure = status; goto MethodFailed; }
                    byte[] frameRoots = null;
                    // Decision 0106: a function that cannot reach a collection publishes no roots.
                    if (tracksFinalizers && reach.MayCollect(current))
                    {
                        if (location.Length != 0) location[2] = -1;
                        frameRoots = RootStackWasm.MapFrame(records, frame, parameters + locals, catchRegion.Length != 0, parameters, filters);
                        if (frameRoots == null) { methodFailure = -2; goto MethodFailed; }
                    }
                    if (filterEnds != null)
                    {
                        status = ExceptionFilters.ValidateLocals(records, filters, parameters, locals, location);
                        if (status < 0) { methodFailure = status; goto MethodFailed; }
                    }
                    status = ArrayInitializers.Lower(bundle, image, heaps, layout, owner, context, methodArguments,
                        objects, records, catchRegion, literals, literalSize, location);
                    if (status < 0)
                        { methodFailure = status; goto MethodFailed; }
                    status = ArrayInitializers.LowerRankTwo(bundle, image, heaps, layout, records, catchRegion, literals, literalSize, location);
                    if (status < 0) { methodFailure = status; goto MethodFailed; }
                    // #273: before the static span passes, which would take a stackalloc initializer's field.
                    status = StackallocInitializers.Lower(image, layout, heaps, records, catchRegion, literals, literalSize, location);
                    if (status < 0) { methodFailure = status; goto MethodFailed; }
                    status = StaticByteSpans.Lower(bundle, image, layout, heaps, owner, context, methodArguments,
                        records, objects, catchRegion, literals, literalSize, location);
                    if (status < 0) { methodFailure = status; goto MethodFailed; }
                    status = StaticPrimitiveSpans.Lower(image, layout, heaps, records, catchRegion, literals, literalSize, location);
                    if (status < 0) { methodFailure = status; goto MethodFailed; }
                    if (locals != 0 && !resourceOpen)
                    {
                        PinnedByteSpans.Lower(bundle, image, heaps, layout, owner, context, methodArguments,
                            objects, records, pinned, frame, parameters, locals, catchRegion, literals);
                        // #273: CoreLib read-only fixed strings, proved before decision 0077's copy applies.
                        if (pinned != null)
                        {
                            var pinScope = new PointerWordWraps.Scope(bundle, owner, context, ObjectLayouts.Owner(image, heaps, layout, source, false),
                                objects, parameters);
                            ReadOnlyStringPins.Lower(image, heaps, layout, records, pinned, parameters, locals, catchRegion, methodArguments,
                                pinScope);
                            // Decision 0222 amendment: read-only pins of struct spans (Graphics.DrawLines/FillRectangles).
                            StructByteSpans.LowerPins(bundle, image, layout, heaps, owner, context, methodArguments, objects, frame, records,
                                pinned, parameters, locals, catchRegion, nativePlans, pinScope);
                        }
                        status = PinnedStrings.Lower(image, heaps, layout, records, pinned, parameters, locals, location);
                        if (status < 0) { methodFailure = status; goto MethodFailed; }
                        status = ScopedStaticPointerPins.Lower(bundle, image, layout, heaps, owner, source, count,
                            records, catchRegion, pinned, frame, parameters, locals, location);
                        if (status < 0) { methodFailure = status; goto MethodFailed; }
                        ScopedValuePins.Lower(bundle, image, layout, heaps, owner, source, count, localBlob,
                            records, catchRegion, frame, parameters, locals, objects, nativePlans);
                    }
                    // #273: remaining CoreLib FastAllocateString calls, after every pass that matches them.
                    // CopyBlockUnaligned, and #273: Ascii UTF-16 case conversions, before calls are linked.
                    CoreLibCallLowering.LowerRemainingCalls(coreLibCalls);
                    virtualUsed[0] = 0;
                    var inlineLocations = new int[parameters + locals];
                    var frameCells = new int[parameters + locals];
                    int[] scopedCalls = null;
                    int scopedReceiver = 0;
                    if (NativeReceiverCalls.IsNativeKey(contexts[current]))
                    {
                        int type = context;
                        if (type == 0)
                        {
                            int definition = ObjectLayouts.Owner(image, heaps, layout, source, false);
                            type = ObjectLayouts.Find(objects, owner, definition, new int[0]);
                        }
                        if (ObjectLayouts.IsByRefLikeValue(objects, type))
                        {
                            scopedReceiver = type;
                            ScopedNativeReceivers.LowerThisBorrow(bundle, image, layout, heaps, owner, type, context,
                                methodArguments, objects, globals, records, catchRegion);
                        }
                    }
                    if (locals != 0)
                    {
                        NativeFrameFieldPaths.Lower(bundle, image, layout, heaps, owner, source, context, methodArguments,
                            objects, globals, records, catchRegion, frame, parameters);
                        NativeAggregateFieldPointers.Lower(bundle, image, layout, heaps, owner, source, context,
                            methodArguments, objects, globals, records, catchRegion, frame, parameters);
                        scopedCalls = ScopedNativeReceivers.FindCalls(bundle, image, layout, heaps, owner, source,
                            context, methodArguments, objects, globals, records, catchRegion, frame, parameters);
                        scopedCalls = CoreVersionByref.MarkCalls(bundle, image, layout, heaps, owner, count,
                            objects, records, catchRegion, frame, parameters, scopedCalls);
                        NativeAggregateConstructors.Lower(bundle, image, layout, heaps, owner, source, context,
                            methodArguments, objects, globals, records, catchRegion, frame, scopedCalls);
                    }
                    // Decision 0186 managed-lend amendment: a call to a lending stub must pass an exclusive frame local.
                    int lendViolation = ManagedValueLends.CheckCallers(bundle, image, layout, heaps, owner, source, context,
                        bases[owner + 1] - bases[owner], records, catchRegion, parameters, frame, objects);
                    if (lendViolation >= 0)
                    {
                        if (location.Length != 0) { location[0] = owner; location[1] = source; location[2] = lendViolation / BranchIl.Width; }
                        { methodFailure = -2; goto MethodFailed; }
                    }
                    status = NativeFrameWasm.BindAddresses(bundle, image, layout, heaps, bases[owner + 1] - bases[owner],
                        objects, nativePlans, records, catchRegion, frame, parameters, localElements, frameCells, location, scopedCalls,
                        new TransientPointerScope(bundle, owner, source, context, methodArguments, objects));
                    if (status < 0) { methodFailure = status; goto MethodFailed; }
                    if (frameRoots != null) NativeFrameWasm.ExcludeNativeRoots(frameRoots, frameCells);
                    if (stub < 0 && nativeKind == NativeThunks.None && delegateRetain < 0)
                    {
                        functions = LowerDynamicInvokes(bundle, stubs, image, layout, heaps, owner, source, records, owners, rows,
                            contexts, bases, indices, arities, offsets, signatures, objects, functions, globals, literals, literalSize,
                            reflection);
                        if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                        functions = LinkOperands(bundle, image, layout, heaps, count, owner, source, context,
                            parameters == 0 ? 0 : signatures[signature + 1], valueConstructor || valueMethod || locationReceiver, valueMethod, valueConstructor, records, owners, rows, contexts,
                            bases, indices, arities, offsets, signatures, objects, thunks, globals, literals, literalSize, functions, location, frame, catchRegion, hostUse, virtualTypes, virtualUsed,
                            initializers, reflection, typeCalls, instantiations, methodArguments, inlineLocations, frameCells, parameters, signatures[signature],
                            nativePlans, addressedFields, localElements, pointers, finalizers, tracksFinalizers, scopedReceiver, falseBooleans,
                            reflection.MonoAssemblyNameBodies != null &&
                            reflection.MonoAssemblyNameBodies[bases[owner] + source] == current + 1, nativeUtf8, byteTransfer, dispatch,
                            handlerSlots);
                        // Decision 0158: a borrowed native-frame value is written back by a direct call only.
                        for (int borrow = 0; functions >= 0 && borrow + BranchIl.Width < records.Length; borrow += BranchIl.Width)
                        {
                            if (records[borrow] != BranchIl.BorrowNativeValue && records[borrow] != BranchIl.BorrowConstructorField &&
                                records[borrow] != BranchIl.BorrowConstructorThis) continue;
                            int consumer = ((records[borrow] == BranchIl.BorrowConstructorThis ? records[borrow + 1] :
                                records[borrow + BranchIl.Width + 1]) - 1) * BranchIl.Width;
                            if (consumer < 0 || consumer >= records.Length || records[consumer] != BranchIl.Call)
                            {
                                if (location.Length != 0) { location[0] = owner; location[1] = source; location[2] = borrow / BranchIl.Width; }
                                { methodFailure = -2; goto MethodFailed; }
                            }
                        }
                        // Decision 0158: a borrow whose consuming call does not link is diagnosed at the
                        // ldloca, as for a consumer that links to anything but a direct call. (For example,
                        // a native-frame struct's address as the receiver of a constructor with side effects.)
                        if (functions == -2 && location.Length != 0)
                        {
                            int borrowed = NativeFrameWasm.BorrowConsumedAt(records, location[2]);
                            if (borrowed >= 0) location[2] = borrowed;
                        }
                        if (functions == Reemit)
                        {
                            // Allocation can precede the first reachable suppression call.
                            // Re-emit every body so its registration and roots agree.
                            features[0] = hostFeatures | hostUse[0];
                            features[1] = 1;
                            return Reemit;
                        }
                        if (functions < 0)
                            { methodFailure = functions; goto MethodFailed; }
                        functions = LinkCallIndirect(bundle, image, heaps, layout, count, owner, context, records, owners, rows,
                            contexts, arities, offsets, signatures, objects, functions, pointers, location, natives, nativeBase);
                        if (functions < 0)
                            { methodFailure = functions; goto MethodFailed; }
                        // Decisions 0105 and 0191: a resized location must be a plain class field,
                        // static global or Wasm local of a supported array type.
                        int resized = ArrayResizeField.Validate(records, objects, frame, frameCells, inlineLocations);
                        if (resized >= 0)
                        {
                            if (location.Length != 0) { location[0] = owner; location[1] = source; location[2] = resized; }
                            { methodFailure = -2; goto MethodFailed; }
                        }
                    }

                    var pinThunks = new ScopedCharacterPins.Thunks(bundle, owners, rows, arities, offsets, signatures, objects, nativePlans);
                    bool pinsLowered = ScopedCharacterPins.Lower(records, frame, pinned, parameters, locals, catchRegion, frameCells,
                        natives, nativeBase, pinThunks);
                    // Decision 0186 managed-lend amendment: CsWin32's SendMessage<THwnd, TLParam> stub.
                    if (pinned != null && ManagedValueLends.LowerStub(records, frame, pinned, parameters, locals, catchRegion,
                        frameCells, pinThunks)) pinsLowered = true;
                    if (pinsLowered && frameRoots != null)
                    {
                        frameRoots = RootStackWasm.MapFrame(records, frame, parameters + locals, catchRegion.Length != 0, parameters, filters);
                        if (frameRoots == null) { methodFailure = -2; goto MethodFailed; }
                        NativeFrameWasm.ExcludeNativeRoots(frameRoots, frameCells);
                    }
                    for (int local = 0; local < frameCells.Length; local++)
                        if (frameCells[local] != 0 && inlineLocations[local] != 0) { methodFailure = -2; goto MethodFailed; }
                    readOnlyCharacters.MarkReadOnlyParameters(bases, indices, owners, rows, contexts, offsets, signatures, instantiations, functions);
                    typeCalls.ApplyDescriptorSignatures(bases, indices, offsets, signatures);
                    typeCalls.ApplyClosedSignatures(bundle, owners, rows, contexts, instantiations, offsets, signatures, objects, closedSignaturesThrough, functions);
                    closedSignaturesThrough = functions;
                    if (result != RuntimeTypeMetadata.Type &&
                        RuntimeTypeLocals.IsLinkedSystemType(bundle, objects, result) &&
                        !falseBooleans.IsClone(bases[owner] + source, current) &&
                        reflection.AssemblyTypes.ReturnsLookupResult(records, catchRegion) &&
                        typeCalls.RequireResult(bundle, owner, source, result, objects,
                            contexts[current] != 0 || methodArguments != null)) return Reemit;
                    RuntimeTypeLocals.Specialize(bundle, records, frame, parameters, locals, objects, catchRegion, signatures, offsets, virtualTypes);
                    status = RuntimeTypeArrays.Specialize(bundle, records, frame, parameters, locals, objects, catchRegion);
                    if (status < 0) { methodFailure = status; goto MethodFailed; }
                    if (location.Length != 0) location[2] = -1;
                    int maximum = body[2];
                    // ElementCompareExchange keeps an element address's array and index as two stack slots up to its call.
                    for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
                        if (records[slot] == BranchIl.CompareExchangeElement) { maximum++; break; }
                    if (maximum > 0 && body[1] > int.MaxValue / maximum)
                        { methodFailure = -2; goto MethodFailed; }
                    var depths = new int[body[1]];
                    var states = new int[body[1] * maximum];
                    bool hasNull = false, hasBranch = false, hasAggregateBox = false, hasReferenceBox = false;
                    for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
                    {
                        int kind = records[slot];
                        if (kind == BranchIl.NullLiteral || kind == BranchIl.ConvertInteger &&
                            records[slot + 3] == BranchIl.ProvenNativeZero) hasNull = true;
                        if (kind == BranchIl.Branch || kind == BranchIl.Conditional || kind == BranchIl.Switch)
                            hasBranch = true;
                        if (kind == BranchIl.BoxAggregate) hasAggregateBox = true;
                        if (kind == BranchIl.WidenReference && records[slot + 1] != ObjectReference) hasReferenceBox = true;
                    }
                    var outgoingNulls = new byte[hasNull ? states.Length : 0];
                    // Without a control-flow edge into a shared successor, the
                    // producer's spill type already matches the next consumer.
                    var outgoingReferences = new int[hasBranch ? states.Length : 0];
                    var allocatedStates = new byte[virtualUsed[0] != 0 ? states.Length : 0];
                    int exceptionLocals = 0;
                    var fixedObjects = new int[ExceptionDispatchWasm.FrameWidth];
                    for (int i = 0; i < fixedObjects.Length; i += 2) fixedObjects[i] = -1;
                    if (catchRegion.Length != 0)
                    {
                        exceptionLocals = ExceptionClauses.Validate(records, catchRegion, location);
                        if (exceptionLocals < 0) { methodFailure = exceptionLocals; goto MethodFailed; }
                        functions = BindCaughtExceptions(bundle, catchRegion, location, owners, rows, contexts, bases, indices,
                            arities, offsets, signatures, objects, functions, fixedObjects);
                        if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                    }
                    if (hasAggregateBox)
                    {
                        status = AggregateBoxAssignments.Bind(bundle, objects, records, frame, result, catchRegion, location,
                            arities, offsets, signatures, virtualTypes);
                        if (status < 0) { methodFailure = status; goto MethodFailed; }
                    }
                    if (hasReferenceBox)
                        ReferenceBoxCalls.Bind(objects, records, catchRegion, arities, offsets, signatures, virtualTypes);
                    var descriptorMismatch = new int[RuntimeTypeCalls.MismatchWidth];
                    ObjectLayouts.SetDescriptorWidening(objects, ObjectLayouts.DescriptorWidening(objects) & ~ObjectLayouts.WideningAllowed);
                    // Decision 0110 retries: 0 = strict, 1 = descriptors widened, 2 = verification-only probe.
                    // Each retry reruns the whole loop below, including readonly local retyping.
                    int retry = 0, firstStatus = 0, firstAt = -1, strictWidening = 0;
                    // Decision 0110 (#329 swarm G4): a widened retry that stops at a located -2 proves the body is valid
                    // IL needing an unsupported conversion, so the strict pass's -1 is not reported as malformed.
                    bool retryUnsupported = false;
                analyze:
                    while (true)
                    {
                        for (int i = 0; i < descriptorMismatch.Length; i++) descriptorMismatch[i] = 0;
                        status = StackDepths.Analyze(records, depths, states, maximum, frame,
                            result, signatures, offsets, arities, location, catchRegion, outgoingNulls, outgoingReferences,
                            objects, virtualTypes, allocatedStates, descriptorMismatch, contexts);
                        int borrowedLocal = descriptorMismatch[ReadOnlyCharacterCalls.Local] - 1;
                        if (status >= 0 || borrowedLocal < parameters || borrowedLocal >= parameters + locals ||
                            pinned[borrowedLocal - parameters] != 0 || frameCells[borrowedLocal] != 0) break;
                        frame[borrowedLocal] = ReadOnlyCharacterLocation;
                        for (int i = 0; i < depths.Length; i++) depths[i] = 0;
                        for (int i = 0; i < allocatedStates.Length; i++) allocatedStates[i] = 0;
                    }
                    if (status < 0)
                    {
                        int borrowedCall = descriptorMismatch[ReadOnlyCharacterCalls.Target] - 1;
                        int[] borrowedArguments = borrowedCall < 0 ? null : instantiations.Arguments(borrowedCall);
                        if (borrowedCall >= 0 && rows[borrowedCall] > 0 && contexts[borrowedCall] == 0 &&
                            !IsExported(exports, borrowedCall) && (borrowedArguments != null ||
                            indices[bases[owners[borrowedCall]] + rows[borrowedCall]] == borrowedCall + 1) &&
                            readOnlyCharacters.Require(bundle, owners[borrowedCall], rows[borrowedCall],
                                descriptorMismatch[ReadOnlyCharacterCalls.Argument], borrowedArguments))
                        {
                            features[0] = hostFeatures | hostUse[0];
                            return Reemit;
                        }
                        int fieldSlot = descriptorMismatch[4] - 1;
                        if (fieldSlot >= 0 && bundle.TypeFields.RequireInstance(bundle, image, heaps, layout,
                            owner, source, objects, records[fieldSlot + 3], records[fieldSlot + 1], false))
                        {
                            features[0] = hostFeatures | hostUse[0];
                            return Reemit;
                        }
                        int fieldRead = descriptorMismatch[5] - 1;
                        if (fieldRead >= 0 && bundle.TypeFields.RequireInstance(bundle, image, heaps, layout,
                            owner, source, objects, records[fieldRead + 3], records[fieldRead + 1], true))
                        {
                            features[0] = hostFeatures | hostUse[0];
                            return Reemit;
                        }
                        int virtualSlot = descriptorMismatch[3] - 1;
                        if (virtualSlot >= 0)
                        {
                            int argument = descriptorMismatch[1];
                            int expected = virtualTypes[records[virtualSlot + 1] + 1 + argument];
                            if (typeCalls.RequireVirtualArgument(bundle, records[virtualSlot + BranchIl.Width + 1],
                                records[virtualSlot + BranchIl.Width + 3], argument, expected, objects))
                            {
                                features[0] = hostFeatures | hostUse[0];
                                return Reemit;
                            }
                        }
                        int resultSource = descriptorMismatch[2] - 1;
                        if (resultSource >= 0 && !IsExported(exports, resultSource) &&
                            typeCalls.RequireResult(bundle, owners[resultSource], rows[resultSource], signatures[offsets[resultSource]],
                                objects, contexts[resultSource] != 0 || instantiations.Arguments(resultSource) != null))
                        {
                            features[0] = hostFeatures | hostUse[0];
                            return Reemit;
                        }
                        int target = descriptorMismatch[0] - 1;
                        if (target >= 0 && contexts[target] == 0 && instantiations.Arguments(target) == null &&
                            !IsExported(exports, target))
                        {
                            int argument = descriptorMismatch[1];
                            if (typeCalls.Require(bundle, owners[target], rows[target], argument,
                                signatures[offsets[target] + 1 + argument], objects))
                            {
                                features[0] = hostFeatures | hostUse[0];
                                return Reemit;
                            }
                        }
                        // Decision 0110: withdraw a descriptor demand this body or call cannot meet.
                        int refusedCall = descriptorMismatch[RuntimeTypeCalls.RefusedTarget] - 1;
                        if (descriptorMismatch[RuntimeTypeCalls.RefusedResult] != 0 && typeCalls.Refuse(owner, source, -1) ||
                            refusedCall >= 0 && rows[refusedCall] > 0 &&
                            typeCalls.Refuse(owners[refusedCall], rows[refusedCall], descriptorMismatch[RuntimeTypeCalls.RefusedArgument]))
                        {
                            features[0] = hostFeatures | hostUse[0];
                            return Reemit;
                        }
                        // Decision 0110 (#315): no descriptor demand applies. Verify once more with
                        // descriptors widened to the linked Type class, which shares their eqref, and then
                        // with the verification-only probe for an unsupported representation.
                        // Decision 0111: a shape-B fresh-string pin dropped the string's stack copies. If the
                        // body then fails to verify, it used that copy in a way the rewrite cannot express.
                        if (status == -1 && freshStringPin > 0)
                        {
                            if (location.Length != 0) location[2] = freshStringPin - 1;
                            { methodFailure = -2; goto MethodFailed; }
                        }
                        if (retry == 0)
                        {
                            strictWidening = ObjectLayouts.DescriptorWidening(objects);
                            if (status != -1 || (strictWidening & (ObjectLayouts.WideningAllowed | ObjectLayouts.RepresentationProbe |
                                ObjectLayouts.ArrayCovarianceProbe)) != 0)
                                { methodFailure = resourceOpen && status == -1 ? -2 : status; goto MethodFailed; }
                            firstStatus = status;
                            firstAt = location.Length != 0 ? location[2] : -1;
                            retry = ObjectLayouts.HasDescriptorReference(objects) ? 1 : 2;
                        }
                        else
                        {
                            // A retry under widening got past the strict failure and stopped at an unsupported
                            // operation (-2), such as a refused descriptor return demand: a Type[] element returned
                            // where a caller compares the result as a descriptor (WinForms' FindClosestStockType).
                            if (status == -2) retryUnsupported = true;
                            if (retry == 1) retry = 2;
                            else
                            {
                                // Neither retry verifies: report the original failure where it occurred.
                                ObjectLayouts.SetDescriptorWidening(objects, strictWidening);
                                if (location.Length != 0) location[2] = firstAt;
                                { methodFailure = retryUnsupported || resourceOpen && firstStatus == -1 ? -2 : firstStatus; goto MethodFailed; }
                            }
                        }
                        ObjectLayouts.SetDescriptorWidening(objects, strictWidening | (retry == 1 ? ObjectLayouts.WideningAllowed :
                            ObjectLayouts.ArrayCovarianceProbe |
                            (ObjectLayouts.HasTypeReferenceClass(objects) ? ObjectLayouts.RepresentationProbe : 0)));
                        for (int i = 0; i < depths.Length; i++) depths[i] = 0;
                        for (int i = 0; i < allocatedStates.Length; i++) allocatedStates[i] = 0;
                        goto analyze;
                    }
                    if (retry == 2)
                    {
                        // Valid IL that needs an unsupported conversion: a descriptor as a Type class with
                        // its own struct (Mono's Type stores _impl), or a covariant reference-array view
                        // (#334). Report it at the original failure.
                        ObjectLayouts.SetDescriptorWidening(objects, strictWidening);
                        if (location.Length != 0) location[2] = firstAt;
                        { methodFailure = -2; goto MethodFailed; }
                    }
                    if (retry == 1 && !typeCalls.DescriptorsWidened)
                    {
                        // Earlier bodies were checked without the guards for widened descriptors.
                        typeCalls.DescriptorsWidened = true;
                        features[0] = hostFeatures | hostUse[0];
                        return Reemit;
                    }
                    if (reflection.AssemblyMetadata.Vector != 0)
                    {
                        dispatch.AddAllocation(reflection.AssemblyMetadata.Vector);
                        exceptionTags |= ExceptionTypes.ArgumentNull;
                    }
                    if (reflection.NeutralResources.Attribute != 0)
                    {
                        dispatch.AddAllocation(reflection.NeutralResources.Attribute);
                        exceptionTags |= ExceptionTypes.ArgumentNull;
                    }
                    ValueObjectOperands.LowerManaged(records, depths, states, maximum);
                    status = projections.BindReachable(records, depths, states, maximum, objects, location);
                    if (status < 0) { methodFailure = status; goto MethodFailed; }
                    // Lane C3b (#232): a T& that may own a T[] vector must not leave this body.
                    int escape = ClassElementLocations.Escape(records, depths, states, maximum, objects);
                    if (escape >= 0)
                    {
                        if (location.Length != 0) { location[0] = owner; location[1] = source; location[2] = escape; }
                        methodFailure = -2;
                        goto MethodFailed;
                    }
                    if (resourceOpen)
                    {
                        hostUse[0] = hostUse[0] | WasmImports.Resources;
                        exceptionTags |= ExceptionTypes.Argument | ExceptionTypes.ArgumentNull;
                    }
                    functions = NativeReceiverCalls.Bind(bundle, records, depths, states, maximum, owners, rows,
                        contexts, bases, indices, arities, offsets, signatures, objects, functions, location, instantiations, scopedCalls);
                    if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                    // #273: each reached Ascii conversion with two spans binds the overlap failure helper.
                    functions = AsciiCaseConversions.BindOverlapFailures(bundle, records, depths, owners, rows, contexts, bases,
                        indices, arities, offsets, signatures, objects, functions, location);
                    if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                    // Decision 0218: a copy into an Array-typed destination may raise CoreLib's ArrayTypeMismatchException.
                    functions = reflection.ArrayCopies.BindFailures(bundle, records, depths, states, maximum, owners, rows, contexts,
                        bases, indices, arities, offsets, signatures, objects, functions, location);
                    if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                    if (virtualUsed[0] != 0)
                    {
                        functions = LinkVirtualCalls(bundle, records, depths, states, allocatedStates, maximum, virtualTypes,
                            owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions, location,
                            dispatch, owner, source, instantiations, reflection);
                        if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                    }

                    receiverDemand.ObserveCalls(records, depths, contexts);
                    if (location.Length != 0) location[2] = -1;
                    int capacity = body[1] * 64 + 32;
                    // Decision 0106: one leader block per state at most (2 bytes) and a br_table entry
                    // of at most 3 bytes per IL offset.
                    capacity += body[1] * 8 + 32;
                    if (tracksFinalizers)
                    {
                        var finalizerTarget = new int[2];
                        for (int pc = 0; pc < depths.Length; pc++)
                        {
                            int slot = pc * BranchIl.Width;
                            if (depths[pc] == 0 || records[slot] != BranchIl.NewObject) continue;
                            int constructor = records[slot + 1];
                            int type = signatures[offsets[constructor] + 1];
                            if (type < FirstClass || IsValueType(objects, type) || finalizers.Callback(type) >= 0) continue;
                            status = finalizers.Includes(bundle, objects, type, finalizerTarget);
                            if (status == 0) continue;
                            if (location.Length != 0) location[2] = pc;
                            if (status < 0) { methodFailure = status; goto MethodFailed; }
                            int finalizerOwner = finalizerTarget[0], finalizerRow = finalizerTarget[1];
                            byte[] finalizerImage = bundle.Get(finalizerOwner);
                            var finalizerLayout = new int[4];
                            var finalizerHeaps = new int[8];
                            if (CompressedTables.FindWithHeaps(finalizerImage, finalizerLayout, finalizerHeaps) < 0) { methodFailure = -1; goto MethodFailed; }
                            int declaringRow = ObjectLayouts.Owner(finalizerImage, finalizerHeaps, finalizerLayout, finalizerRow, false);
                            int declaring = type;
                            while (declaring >= FirstClass && (AssemblyOf(objects, declaring) != finalizerOwner ||
                                TypeDef(objects, declaring) != declaringRow)) declaring = Parent(objects, declaring);
                            if (declaring < FirstClass) { methodFailure = -2; goto MethodFailed; }
                            int finalizerContext = HasArguments(objects, declaring) ? declaring : 0;
                            int callback = Lookup(owners, rows, contexts, bases, indices, functions, finalizerOwner, finalizerRow, finalizerContext);
                            if (callback < 0)
                            {
                                functions = Register(bundle, finalizerImage, finalizerLayout, finalizerHeaps, finalizerOwner,
                                    finalizerRow, finalizerContext, owners, rows, contexts, bases, indices, arities, offsets,
                                    signatures, objects, functions, allowVirtual: true);
                                if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                                callback = functions - 1;
                            }
                            finalizers.BindCallback(type, callback);
                            if (location.Length != 0) location[2] = -1;
                        }
                        int handlers = catchRegion.Length / ExceptionClauses.Width;
                        long extra = (long)body[1] * (96L + 20L * (parameters + locals + maximum + handlers));
                        if (initializerPrologue >= 0) extra += 112L + 20L * parameters;
                        if (initializerGuard >= 0) extra += 48;
                        if (extra > int.MaxValue - capacity) return -3;
                        capacity += (int)extra;
                    }
                    for (int local = parameters; local < inlineLocations.Length; local++)
                    {
                        if (inlineLocations[local] == 0) continue;
                        if (capacity > int.MaxValue - 24) return -3;
                        capacity += 24;
                    }
                    bool allocates = false, pins = false, readsLine = false;
                    for (int slot = 0; slot < frameCells.Length; slot++)
                    {
                        if (frameCells[slot] == 0) continue;
                        int cellBytes = NativeFrameWasm.IsCell(frameCells[slot]) ? NativeFrameWasm.Capacity : 32;
                        if (capacity > int.MaxValue - cellBytes) return -3;
                        capacity += cellBytes;
                        if (!NativeFrameWasm.IsCell(frameCells[slot])) continue;
                        status = StackAllocationWasm.Register(globals, shadowStack);
                        if (status < 0) { methodFailure = status; goto MethodFailed; }
                        allocates = true;
                        linearMemory = true;
                    }
                    if (catchRegion.Length != 0)
                    {
                        // One dispatch per fixed tag plus the object dispatch, whose clause arms add a
                        // nominal ref.test and clear the other kind's saved reference (decision 0054).
                        int handlerBytes = 32 + (ExceptionTagsWasm.Count + 1) * 20 +
                            catchRegion.Length / ExceptionClauses.Width * (48 * (ExceptionTagsWasm.Count + 1));
                        if (tracksFinalizers) handlerBytes += (ExceptionTagsWasm.Count + 1) * 32;
                        handlerBytes += ExceptionFilters.FormulaBytes(filters); // Stage 691
                        if (capacity > int.MaxValue - handlerBytes) return -3;
                        capacity += handlerBytes;
                    }
                    if (locals > (int.MaxValue - capacity) / 3)
                        return -3;
                    capacity += locals * 3;
                    if (narrowParameters > (int.MaxValue - capacity) / 16)
                        return -3;
                    capacity += narrowParameters * 16;
                    if (initializerGuard >= 0 || initializerPrologue >= 0)
                        capacity += TypeInitializerWasm.Capacity;
                    // Issue #170: an initializer body wraps an escaping managed exception in CoreLib's
                    // TypeInitializationException when the bundle supplies it.
                    int[] failure = null;
                    bool wrapsFailure = false;
                    if (initializerGuard >= 0)
                    {
                        failure = new int[TypeInitializerWasm.FailureWidth];
                        functions = BindInitializerFailure(bundle, image, heaps, layout, owner, source, context, owners, rows, contexts,
                            bases, indices, arities, offsets, signatures, objects, functions, globals, literals, literalSize, failure);
                        if (functions < 0) { methodFailure = functions; goto MethodFailed; }
                        wrapsFailure = failure[TypeInitializerWasm.FailureCache] != 0;
                        if (wrapsFailure)
                        {
                            failure[TypeInitializerWasm.FailureCache] = failure[TypeInitializerWasm.FailureCache] - 1; // stored as index + 1
                            failure[TypeInitializerWasm.FailureConstructor] = failure[TypeInitializerWasm.FailureConstructor] + hostImports;
                            for (int i = 0; i < TypeInitializerWasm.FixedFailureCount; i++)
                                if (failure[TypeInitializerWasm.FailureFixed + 2 * i] >= 0)
                                    failure[TypeInitializerWasm.FailureFixed + 2 * i] = failure[TypeInitializerWasm.FailureFixed + 2 * i] + hostImports;
                            // Every tag the guard catches must be declared by the module.
                            exceptionTags |= ExceptionTypes.Object | ExceptionTypes.Supported;
                            if (capacity > int.MaxValue - 192) return -3;
                            capacity += 192;
                        }
                    }
                    if (resourceOpen)
                    {
                        if (capacity > int.MaxValue - 320) return -3;
                        capacity += 320;
                    }
                    frameShape[21] = 0;
                    frameShape[22] = addressedFields.Pages();
                    int classBytes = objects[0] * 12;
                    if (classBytes > int.MaxValue - capacity) return -3;
                    capacity += classBytes;
                    for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
                    {
                        int kind = records[slot];
                        if (kind == BranchIl.Monitor && depths[slot / BranchIl.Width] != 0)
                        {
                            if (capacity > int.MaxValue - MonitorWasm.Capacity) return -3;
                            capacity += MonitorWasm.Capacity;
                            exceptionTags |= ExceptionTypes.Argument | ExceptionTypes.ArgumentNull | ExceptionTypes.SynchronizationLock;
                            if (MonitorWasm.IsMember(records[slot + 3])) exceptionTags |= ExceptionTypes.ArgumentOutOfRange;
                        }
                        if (kind == BranchIl.ConsoleReadLine && depths[slot / BranchIl.Width] != 0)
                        {
                            readsLine = true;
                            if (capacity > int.MaxValue - ConsoleInputWasm.ReadCapacity) return -3;
                            capacity += ConsoleInputWasm.ReadCapacity;
                        }
                        if (kind == BranchIl.ConsoleWrite && depths[slot / BranchIl.Width] != 0)
                        {
                            if (capacity > int.MaxValue - ConsoleWasm.WriteCapacity) return -3;
                            capacity += ConsoleWasm.WriteCapacity;
                        }
                        if (kind == BranchIl.RemoveHandler && depths[slot / BranchIl.Width] != 0)
                        {
                            // The structured search and copy expand a single IL call.
                            if (capacity > int.MaxValue - 320) return -3;
                            capacity += 320;
                        }
                        if ((kind == BranchIl.SetCurrentThreadHandle || kind == BranchIl.LoadMonoCurrentThread) &&
                            depths[slot / BranchIl.Width] != 0)
                        {
                            if (capacity > int.MaxValue - CurrentThreadWasm.Capacity) return -3;
                            capacity += CurrentThreadWasm.Capacity;
                        }
                        int pc = slot / BranchIl.Width;
                        int operation = records[slot + 1];
                        if ((kind == BranchIl.CallNativeIndirect || kind == BranchIl.CallComCookieLookup || kind == BranchIl.CallDynamicNative) && depths[pc] != 0)
                            linearMemory = true;
                        if ((kind == BranchIl.Load || kind == BranchIl.Store) && frameCells[operation] < 0 && depths[pc] != 0)
                        {
                            // Native layout nesting is bounded to 16 levels. Each stored leaf
                            // needs at most one load or store sequence per level.
                            long bytes = 128L + 768L * NativeAggregates.Size(nativePlans.Plans, -frameCells[operation]);
                            if (bytes > int.MaxValue - capacity) return -3;
                            capacity += (int)bytes;
                        }
                        if (kind == BranchIl.BorrowConstructorField && depths[pc] != 0)
                        {
                            // Stage 640: the lent cell reads one field; the consuming call rebuilds the constructor's
                            // value with it (one field load or store per field of each value).
                            long bytes = 256L + 64L * (ObjectLayouts.FieldCount(objects, frame[0]) +
                                ObjectLayouts.FieldCount(objects, records[slot + 3]));
                            if (bytes > int.MaxValue - capacity) return -3;
                            capacity += (int)bytes;
                        }
                        if (kind == BranchIl.BorrowNativeValue && frameCells[operation] < 0 && depths[pc] != 0)
                        {
                            // Decision 0158: the lent cell loads the whole slot, and the consuming call
                            // stores it back, so reserve both sequences at the bound above. Without this, a
                            // large nested slot (NONCLIENTMETRICSW: five LOGFONTWs with their fixed char
                            // buffers) overran the function's code buffer instead of returning -3.
                            long bytes = 2 * (128L + 768L * NativeAggregates.Size(nativePlans.Plans, -frameCells[operation]));
                            if (bytes > int.MaxValue - capacity) return -3;
                            capacity += (int)bytes;
                        }
                        if (kind == BranchIl.CallNative && depths[pc] != 0)
                        {
                            // Decision 0164: each word ORs in its leaves; a leaf reloads its nesting path
                            // (at most 16 levels), and an 8-byte leaf is emitted for two words.
                            for (int i = 0; i < arities[operation]; i++)
                            {
                                int view = NativeValueWords.Find(nativePlans.Plans, signatures[offsets[operation] + 1 + i]);
                                if (view < 0) continue;
                                int bytes = 64 + 512 * NativeAggregates.Size(nativePlans.Plans, view);
                                if (capacity > int.MaxValue - bytes) return -3;
                                capacity += bytes;
                            }
                        }
                        if ((kind == BranchIl.CopyBlockUnaligned || kind == BranchIl.InitializeBlock ||
                            kind == BranchIl.StaticDataCopy) && depths[pc] != 0) linearMemory = true;
                        if ((kind == BranchIl.LoadIndirect || kind == BranchIl.StoreIndirect) && depths[pc] != 0)
                        {
                            int address = pc * maximum + depths[pc] - (kind == BranchIl.LoadIndirect ? 2 : 3);
                            if (IsNativeInteger(states[address])) linearMemory = true;
                        }
                        // Decision 0194: stobj into a value constructor's own receiver replaces local 0.
                        bool receiverStore = kind == BranchIl.StoreObject && depths[pc] >= 3 &&
                            states[pc * maximum + depths[pc] - 3] == ConstructorAddress;
                        if ((kind == BranchIl.LoadObject || kind == BranchIl.StoreObject || kind == BranchIl.InitializeNative) &&
                            depths[pc] != 0 && !receiverStore)
                        {
                            linearMemory = true;
                            int fields = ObjectLayouts.FieldCount(objects, records[slot + 1]);
                            // A load or store per field, nested structs included (bounded by size).
                            int bytes = 64 + 24 * (fields + NativeAggregates.Size(nativePlans.Plans, records[slot + 3] - 1));
                            if (capacity > int.MaxValue - bytes) return -3;
                            capacity += bytes;
                        }
                        // Stage 143 (decision 0071): p->F loads and stores also address memory 0.
                        bool fieldStore = kind == BranchIl.SetField || kind == BranchIl.UpdateConstructorField;
                        bool nativeField = (kind == BranchIl.GetField || fieldStore) && depths[pc] != 0 &&
                            records.Length > slot + 2 * BranchIl.Width + 3 && records[slot + 2 * BranchIl.Width + 2] != 0 &&
                            IsNativeInteger(states[pc * maximum + depths[pc] - 1 - (fieldStore ? 2 : 1)]);
                        if (nativeField) linearMemory = true;
                        // Decision 0105: a pin copies into the native heap even when its address is only compared.
                        if (kind == BranchIl.PinArray || kind == BranchIl.PinByteSpan) linearMemory = true;
                        // Decision 0222: a native view decodes from linear memory.
                        if ((kind == BranchIl.ReadByteValue || kind == BranchIl.ReadByteElement) && depths[pc] != 0) linearMemory = true;
                        if (depths[pc] != 0 && (kind == BranchIl.NativeUtf16Length || kind == BranchIl.CopyNativeConstructionString))
                        {
                            linearMemory = true;
                            if (capacity > int.MaxValue - Utf16MemoryWasm.ConstructionCapacity) return -3;
                            capacity += Utf16MemoryWasm.ConstructionCapacity;
                        }
                        // Lane C2 (#329): a guarded span pin reads its flag parameter as a plain Wasm local.
                        if (kind == BranchIl.PinCharacterSpan && CharacterSpanPinWasm.GuardedLocal(records[slot + 1]) >= 0)
                        {
                            int guarded = CharacterSpanPinWasm.GuardedLocal(records[slot + 1]);
                            if (guarded >= parameters + locals || frameCells[guarded] != 0 || inlineLocations[guarded] != 0 ||
                                StackType(frame[guarded]) != I32)
                            {
                                if (location.Length != 0) location[2] = pc;
                                { methodFailure = -2; goto MethodFailed; }
                            }
                        }
                        if ((kind == BranchIl.LocalAllocate || kind == BranchIl.PinString || kind == BranchIl.PinStaticBytes ||
                            kind == BranchIl.CallPinnedCharacterNative || kind == BranchIl.CallPinnedScalarNative || kind == BranchIl.PinScopedValue ||
                            kind == BranchIl.CallPinnedValueNative || kind == BranchIl.LendValueBegin || kind == BranchIl.JoinPinnedValue ||
                            kind == BranchIl.LendScalarBegin || kind == BranchIl.PinCharacterSpan ||
                            kind == BranchIl.PinStructByteSpan) && depths[pc] != 0)
                        {
                            // An initializer's guard and a shadow-stack frame both wrap the
                            // body; combining them is not supported yet.
                            if (initializerGuard >= 0)
                            {
                                if (location.Length != 0) location[2] = pc;
                                { methodFailure = -2; goto MethodFailed; }
                            }
                            linearMemory = true;
                            allocates = true;
                            status = StackAllocationWasm.Register(globals, shadowStack);
                            if (status < 0) { methodFailure = status; goto MethodFailed; }
                            if (kind == BranchIl.PinString)
                            {
                                pins = true;
                                if (pinRegistry[0] == 0)
                                {
                                    int global = StaticFields.Register(globals, 0, PinRegistryWasm.GlobalKey, I32);
                                    if (global < 0) { methodFailure = global; goto MethodFailed; }
                                    pinRegistry[0] = global + 1;
                                }
                            }
                            int allocationBytes = kind == BranchIl.PinString ? Utf16MemoryWasm.PinCapacity :
                                kind == BranchIl.CallPinnedCharacterNative ? ScopedCharacterPinWasm.Capacity :
                                kind == BranchIl.CallPinnedScalarNative ? ScopedScalarPinWasm.CallCapacity(records[slot + 3]) :
                                kind == BranchIl.LendScalarBegin ? ScopedScalarPinWasm.Capacity :
                                kind == BranchIl.PinCharacterSpan ? CharacterSpanPinWasm.Capacity : StackAllocationWasm.Capacity;
                            // Decision 0222 amendment: the struct span pin stores one element through T's plan in a loop.
                            if (kind == BranchIl.PinStructByteSpan) allocationBytes = CharacterSpanPinWasm.Capacity + 
                                NativeAggregates.Size(nativePlans.Plans, records[slot + 1]) * 32;
                            if (kind == BranchIl.PinScopedValue || kind == BranchIl.CallPinnedValueNative || kind == BranchIl.LendValueBegin ||
                                kind == BranchIl.JoinPinnedValue)
                            {
                                // Both directions walk the verified native aggregate.
                                int size = NativeAggregates.Size(nativePlans.Plans,
                                    kind == BranchIl.CallPinnedValueNative || kind == BranchIl.JoinPinnedValue ? records[slot + 3] >> 5 : records[slot + 3]);
                                if (size > (int.MaxValue - allocationBytes) / 32) return -3;
                                allocationBytes += size * 32;
                            }
                            if (capacity > int.MaxValue - allocationBytes) return -3;
                            capacity += allocationBytes;
                        }
                        if (depths[pc] != 0 && (kind == BranchIl.LoadNativeStatic || kind == BranchIl.StoreNativeStatic ||
                            kind == BranchIl.StaticFieldAddress || kind == BranchIl.LoadStaticRvaPointer))
                        {
                            linearMemory = true;
                            int region = StaticFields.Register(globals, 0, int.MinValue + 16, I32);
                            if (region < 0) { methodFailure = region; goto MethodFailed; }
                            frameShape[21] = region + 1;
                            int plan = records[slot + BranchIl.Width + 1];
                            int bytes = kind == BranchIl.LoadStaticRvaPointer || plan == NativeStaticWasm.PointerWordPlan ? 160 :
                                160 + 24 * (ObjectLayouts.FieldCount(objects, records[slot + 3]) + NativeAggregates.Size(nativePlans.Plans, plan));
                            if (capacity > int.MaxValue - bytes) return -3;
                            capacity += bytes;
                        }
                        if (kind == BranchIl.LoadStaticField || kind == BranchIl.StoreStaticField ||
                            kind == BranchIl.StaticInt32 || kind == BranchIl.StaticReference || kind == BranchIl.StaticValue)
                        {
                            if (capacity > int.MaxValue - TypeInitializerWasm.TriggerCapacity) return -3;
                            capacity += TypeInitializerWasm.TriggerCapacity;
                        }
                        if (kind == BranchIl.NewObject && depths[pc] != 0)
                        {
                            int allocated = signatures[offsets[operation] + 1];
                            if (allocated >= ObjectLayouts.FirstClass && !ObjectLayouts.IsValueType(objects, allocated))
                                dispatch.AddAllocation(allocated);
                        }
                        if (kind == BranchIl.ArrayLength && ArrayValues.IsMember(operation) && depths[pc] != 0 &&
                            reflection.ArrayValueRead[0] < 0)
                            CompileLocation.Set(reflection.ArrayValueRead, owner, source, pc);
                        if (kind == BranchIl.ArrayCopy && depths[pc] != 0 && reflection.ArrayValueRead[0] < 0 &&
                            (records[slot + 3] & ArrayCopyMetadata.BlockCopy) == 0)
                        {
                            int start = pc * maximum + depths[pc] - 1 - operation; // depths[pc] is the depth plus one
                            if (ArrayCopyInto.IsDynamic(objects, states[start], states[start + (operation == 3 ? 1 : 2)]))
                                CompileLocation.Set(reflection.ArrayValueRead, owner, source, pc);
                        }
                        if (depths[pc] != 0)
                        {
                            if (depths[pc] > 1)
                            {
                                int top = states[pc * maximum + depths[pc] - 2];
                                dispatch.ObserveReceiver(top);
                                if (kind == BranchIl.ReadReflection)
                                {
                                    if (ObjectLayouts.IsDescriptorReference(objects, top) && reflection.TypeClassRead[0] < 0)
                                        CompileLocation.Set(reflection.TypeClassRead, owner, source, pc);
                                    if (operation == ReflectionMembers.TypeFullName && reflection.FullNameRead[0] < 0)
                                        CompileLocation.Set(reflection.FullNameRead, owner, source, pc);
                                }
                                // The public Wasm ABI exposes storage supertypes.
                                // A foreign array can lack the managed allocation's type ID.
                                if (externalVectors && kind == BranchIl.GetObjectType && (top == ObjectReference || IsArray(top)))
                                {
                                    CompileLocation.Set(location, owner, source, pc);
                                    { methodFailure = -2; goto MethodFailed; }
                                }
                            }
                            if (kind == BranchIl.NewArray || kind == BranchIl.InitializedArray)
                            {
                                int element = records[slot + BranchIl.Width + 1];
                                if (element != 0)
                                {
                                    reflection.ObjectTypes.IncludePrimitiveArray(element);
                                    dispatch.AddPrimitiveArray(element);
                                }
                                else if (ObjectLayouts.ArrayElementKey(objects, operation) != 0)
                                    dispatch.AddAllocation(operation);
                            }
                            if (kind == BranchIl.BoxValue) dispatch.AddBox(operation);
                            if (kind == BranchIl.BoxAggregate || kind == BranchIl.BoxAggregateToInterface)
                                reflection.AggregateBoxes.Include(kind == BranchIl.BoxAggregate ? operation : FieldAccess.Owner(operation), records[slot + 3]);
                            if (hasNull || hasBranch)
                            {
                                capacity = StackSpillWasm.Transfer(sizingBuffer, capacity, records, pc,
                                    depths, states, outgoingNulls, outgoingReferences, maximum, 0);
                                if (capacity == int.MaxValue) return -3;
                            }
                            if (hasFinally && kind == BranchIl.Leave)
                            {
                                int unwindBytes = catchRegion.Length / ExceptionClauses.Width * 32;
                                if (capacity > int.MaxValue - unwindBytes) return -3;
                                capacity += unwindBytes;
                            }
                            if (kind == BranchIl.UpdateValue || kind == BranchIl.UpdateConstructorField || kind == BranchIl.ClearInteriorField ||
                                kind == BranchIl.SetField && IsValueLocation(states[pc * maximum + depths[pc] - 3]))
                            {
                                int fields = ObjectLayouts.FieldCount(objects, FieldAccess.Owner(records[slot + 3]));
                                if (fields > (int.MaxValue - capacity) / 16) return -3;
                                capacity += fields * 16;
                            }
                            if (kind == BranchIl.UpdateNestedConstructorField)
                            {
                                int fields = ObjectLayouts.FieldCount(objects, frame[0]) +
                                    ObjectLayouts.FieldCount(objects, FieldAccess.Owner(records[slot + 3]));
                                if (capacity > int.MaxValue - 96 || fields > (int.MaxValue - capacity - 96) / 20)
                                    return -3;
                                capacity += 96 + fields * 20;
                            }
                            if (kind == BranchIl.ReadReflection && !ReflectionMembers.IsTypeText(operation))
                            {
                                int bytes = reflection.BodyCapacity(int.MaxValue - capacity);
                                if (bytes < 0) { methodFailure = bytes; goto MethodFailed; }
                                capacity += bytes;
                            }
                            if (kind == BranchIl.MultiplyHighUInt64)
                            {
                                if (capacity > int.MaxValue - WideMultiplyDivide.Capacity) return -3;
                                capacity += WideMultiplyDivide.Capacity;
                            }
                            if (kind == BranchIl.PinArray || kind == BranchIl.PinByteSpan || kind == BranchIl.Return ||
                                kind == BranchIl.UnpinByteSpan || kind == BranchIl.Store && records[slot + 3] == PinnedLocals.Array)
                            {
                                // A pin copies in; every unpinning store and ret copies each pin back.
                                int pinBytes = kind == BranchIl.PinArray || kind == BranchIl.PinByteSpan
                                    ? PinnedArraysWasm.PinCapacity + 40 * PinnedArraysWasm.CountPins(records) :
                                    PinnedArraysWasm.UnpinCapacity * PinnedArraysWasm.CountPins(records);
                                if (capacity > int.MaxValue - pinBytes) return -3;
                                capacity += pinBytes;
                            }
                            if (kind == BranchIl.GetRankTwo || kind == BranchIl.NewRankTwo || kind == BranchIl.SetRankTwo)
                            {
                                if (capacity > int.MaxValue - MdArrays.Capacity) return -3;
                                capacity += MdArrays.Capacity;
                            }
                            if (kind == BranchIl.FlatIndex || kind == BranchIl.GetField || kind == BranchIl.SetField)
                            {
                                if (capacity > int.MaxValue - FlatInlineArrays.Capacity) return -3;
                                capacity += FlatInlineArrays.Capacity;
                            }
                            if (kind == BranchIl.WideOp)
                            {
                                if (capacity > int.MaxValue - WideTuples.Capacity(operation)) return -3;
                                capacity += WideTuples.Capacity(operation);
                            }
                            if (kind == BranchIl.CloneArray)
                            {
                                if (capacity > int.MaxValue - ArrayClone.Capacity) return -3;
                                capacity += ArrayClone.Capacity;
                            }
                            if (kind == BranchIl.SimdOp)
                            {
                                int simdBytes = SimdVectors.Capacity(operation) + (slot == 0 ? SimdVectors.InitializeBytes(frame, parameters, locals) : 0);
                                if (capacity > int.MaxValue - simdBytes) return -3;
                                capacity += simdBytes;
                            }
                            if (kind == BranchIl.BinarySearchPrimitiveArray)
                            {
                                if (capacity > int.MaxValue - ArrayBinarySearch.Capacity) return -3;
                                capacity += ArrayBinarySearch.Capacity;
                            }
                            if (kind == BranchIl.FailFast)
                            {
                                if (capacity > int.MaxValue - ProcessExit.FailFastCapacity) return -3;
                                capacity += ProcessExit.FailFastCapacity;
                            }
                            if (kind == BranchIl.SpanFill)
                            {
                                if (capacity > int.MaxValue - SpanFillWasm.Capacity) return -3;
                                capacity += SpanFillWasm.Capacity;
                            }
                            if (kind == BranchIl.SpanClear)
                            {
                                if (capacity > int.MaxValue - SpanClearWasm.Capacity) return -3;
                                capacity += SpanClearWasm.Capacity;
                            }
                            if (kind == BranchIl.NativeSpanFill)
                            {
                                if (capacity > int.MaxValue - PointerSpanFill.Capacity) return -3;
                                capacity += PointerSpanFill.Capacity;
                                linearMemory = true;
                            }
                            if (kind == BranchIl.ResizeArrayField)
                            {
                                if (capacity > int.MaxValue - ArrayResizeField.Capacity) return -3;
                                capacity += ArrayResizeField.Capacity;
                            }
                            if (kind == BranchIl.FillPrimitiveArray)
                            {
                                if (capacity > int.MaxValue - ArrayFillPrimitive.Capacity) return -3;
                                capacity += ArrayFillPrimitive.Capacity;
                            }
                            if (kind == BranchIl.SortPrimitiveArray)
                            {
                                if (capacity > int.MaxValue - ArraySortPrimitive.Capacity) return -3;
                                capacity += ArraySortPrimitive.Capacity;
                            }
                            if (kind == BranchIl.MultiplyDivideUInt64)
                            {
                                if (capacity > int.MaxValue - WideMultiplyDivide.Capacity) return -3;
                                capacity += WideMultiplyDivide.Capacity;
                            }
                            if (kind == BranchIl.NativeMemoryCall)
                            {
                                if (capacity > int.MaxValue - NativeMemoryMembers.Capacity) return -3;
                                capacity += NativeMemoryMembers.Capacity;
                            }
                            if (kind == BranchIl.ReadTimestamp || kind == BranchIl.ReadFrequency)
                            {
                                if (capacity > int.MaxValue - PlatformClock.Capacity) return -3;
                                capacity += PlatformClock.Capacity;
                            }
                            if (kind == BranchIl.CharacterCall)
                            {
                                if (capacity > int.MaxValue - CharacterMembers.Capacity) return -3;
                                capacity += CharacterMembers.Capacity;
                            }
                            if (kind == BranchIl.JoinManyStrings)
                            {
                                // One two-string join per extra operand (StringWasm.Copy, under 160 bytes).
                                if (capacity > int.MaxValue - 480) return -3;
                                capacity += 480;
                            }
                            if (kind == BranchIl.FormatPrimitive || kind == BranchIl.JoinStringArray || kind == BranchIl.JoinStringSpans)
                            {
                                if (capacity > int.MaxValue - EnumFormattingWasm.Capacity) return -3;
                                capacity += EnumFormattingWasm.Capacity;
                            }
                            if (kind == BranchIl.FormatEnum)
                            {
                                int names = unchecked((int)PeLibrary.ImageBytes.U32(literals, (uint)operation));
                                // #232: a [Flags] enum (EnumFormatting.FlagsBit) adds three unrolled passes per name.
                                int perName = EnumFormattingWasm.NameCapacity +
                                    ((names & EnumFormatting.FlagsBit) != 0 ? EnumFormattingWasm.FlagsNameCapacity : 0);
                                names &= ~EnumFormatting.FlagsBit;
                                if (capacity > int.MaxValue - EnumFormattingWasm.Capacity ||
                                    names > (int.MaxValue - capacity - EnumFormattingWasm.Capacity) / perName) return -3;
                                capacity += EnumFormattingWasm.Capacity + names * perName;
                            }
                            int inlineLocal = kind == BranchIl.Load || kind == BranchIl.Store ? operation :
                                kind == BranchIl.ConstructValue ? records[slot + 3] : -1;
                            if (inlineLocal >= 0 && inlineLocations[inlineLocal] != 0)
                            {
                                int cells = ObjectLayouts.FieldCount(objects, frame[inlineLocal]);
                                if (cells > (int.MaxValue - capacity) / 40) return -3;
                                capacity += cells * 40;
                            }
                            int tags = 0;
                            if (kind == BranchIl.CheckedInteger || kind == BranchIl.CheckedConversion || kind == BranchIl.NewArray ||
                                (kind == BranchIl.MathCall && MathWasm.CanOverflow(operation)))
                                tags = ExceptionTypes.Overflow;
                            else if (kind == BranchIl.NewDelegate || (kind == BranchIl.MathCall && MathWasm.ThrowsArgument(operation)))
                                tags = ExceptionTypes.Argument;
                            else if (kind == BranchIl.LoadVirtualFunction)
                                tags = ExceptionTypes.NullReference;
                            else if (kind == BranchIl.UnboxValue || kind == BranchIl.UnboxAggregate || kind == BranchIl.UnboxAggregateAddress ||
                                kind == BranchIl.UnboxNullableValue)
                                tags = ExceptionTypes.InvalidCast | ExceptionTypes.NullReference;
                            else if (kind == BranchIl.CastClass || kind == BranchIl.CastHandler)
                                tags = ExceptionTypes.InvalidCast;
                            else if (kind == BranchIl.CombineHandler || kind == BranchIl.RemoveHandler)
                                tags = ExceptionTypes.Argument; // decision 0092: mismatched nominal types
                            else if (kind == BranchIl.NativeCharacterSpan || kind == BranchIl.NativeByteSpan ||
                                kind == BranchIl.NativeInt32Span || kind == BranchIl.SpanSlice ||
                                kind == BranchIl.WritableByteArraySpan || kind == BranchIl.ReadOnlyByteArraySpan ||
                                kind == BranchIl.ValueArrayRangeSpan || kind == BranchIl.ArrayTailSpan ||
                                kind == BranchIl.StringAsSpan && operation != 0)
                                tags = ExceptionTypes.ArgumentOutOfRange;
                            else if (kind == BranchIl.TryCopyCharacterSpan)
                            {
                                // TryCopyTo never throws for length; a native view with a null base still does.
                                if ((hostFeatures & WasmImports.NativeCharacterViews) != 0) tags = ExceptionTypes.NullReference;
                                if (capacity > int.MaxValue - CharacterSpanCopyWasm.Capacity) return -3;
                                capacity += CharacterSpanCopyWasm.Capacity;
                            }
                            else if (kind == BranchIl.FormatDecimalIntoSpan || kind == BranchIl.FormatHexIntoSpan)
                            {
                                // #232: as TryCopyTo, a shortfall returns false; a native view with a null base throws.
                                if ((hostFeatures & WasmImports.NativeCharacterViews) != 0) tags = ExceptionTypes.NullReference;
                                int bytes = kind == BranchIl.FormatHexIntoSpan ? IntegerSpanFormatting.HexCapacity : IntegerSpanFormatting.Capacity;
                                if (capacity > int.MaxValue - bytes) return -3;
                                capacity += bytes;
                            }
                            else if (kind == BranchIl.CopyCharacterSpan)
                            {
                                tags = ExceptionTypes.Argument;
                                if ((hostFeatures & WasmImports.NativeCharacterViews) != 0) tags |= ExceptionTypes.NullReference;
                                if (capacity > int.MaxValue - CharacterSpanCopyWasm.Capacity) return -3;
                                capacity += CharacterSpanCopyWasm.Capacity;
                            }
                            else if (kind == BranchIl.AsciiChangeCase)
                            {
                                // The overlap helper raises a managed InvalidOperationException; a native view with a
                                // null base raises NullReferenceException, as its element accesses do.
                                tags = ExceptionTypes.Object;
                                if ((hostFeatures & WasmImports.NativeCharacterViews) != 0) tags |= ExceptionTypes.NullReference;
                                if (capacity > int.MaxValue - AsciiSpanCaseWasm.Capacity) return -3;
                                capacity += AsciiSpanCaseWasm.Capacity;
                            }
                            else if (kind == BranchIl.CompareCharacterSpans)
                            {
                                // The narrowing Slice is in range by construction but keeps its checks.
                                tags = ExceptionTypes.ArgumentOutOfRange;
                                if ((hostFeatures & WasmImports.NativeCharacterViews) != 0) tags |= ExceptionTypes.NullReference;
                                if (capacity > int.MaxValue - CharacterSpanCompareWasm.Capacity) return -3;
                                capacity += CharacterSpanCompareWasm.Capacity;
                            }
                            else if (kind == BranchIl.FindCharacterInSpan)
                            {
                                if ((hostFeatures & WasmImports.NativeCharacterViews) != 0) tags = ExceptionTypes.NullReference;
                                if (capacity > int.MaxValue - CharacterSpanSearchWasm.Capacity) return -3;
                                capacity += CharacterSpanSearchWasm.Capacity;
                            }
                            else if (kind == BranchIl.EqualCharacterSpans)
                            {
                                if (capacity > int.MaxValue - SpanWasm.EqualityCapacity) return -3;
                                capacity += SpanWasm.EqualityCapacity;
                            }
                            else if (kind == BranchIl.ArrayClear)
                            {
                                tags = ExceptionTypes.ArgumentNull | ExceptionTypes.IndexOutOfRange;
                                if (capacity > int.MaxValue - ArrayClearWasm.Capacity) return -3;
                                capacity += ArrayClearWasm.Capacity;
                            }
                            else if (kind == BranchIl.ArrayCopy)
                            {
                                tags = ExceptionTypes.ArgumentNull | ExceptionTypes.ArgumentOutOfRange | ExceptionTypes.Argument;
                                if (capacity > int.MaxValue - ArrayCopyWasm.Capacity) return -3;
                                capacity += ArrayCopyWasm.Capacity;
                            }
                            else if (kind == BranchIl.JoinStringArray)
                                tags = ExceptionTypes.ArgumentNull; // String.Concat(null)
                            else if (kind == BranchIl.NativeMemoryCall)
                                tags = ExceptionTypes.Argument | ExceptionTypes.ArgumentOutOfRange; // alignment; MemoryCopy size
                            else if (kind == BranchIl.MultiplyDivideUInt64)
                                tags = ExceptionTypes.DivideByZero; // UInt128 division by zero
                            else if (kind == BranchIl.SortPrimitiveArray || kind == BranchIl.BinarySearchPrimitiveArray)
                                tags = ExceptionTypes.ArgumentNull; // Array.Sort(null), Array.BinarySearch(null, v)
                            else if (kind == BranchIl.FillPrimitiveArray)
                                tags = ExceptionTypes.ArgumentNull | ExceptionTypes.ArgumentOutOfRange;
                            else if (kind == BranchIl.ResizeArrayField)
                                tags = ExceptionTypes.ArgumentOutOfRange | ExceptionTypes.NullReference;
                            else if (kind == BranchIl.NativeSpanFill)
                                tags = ExceptionTypes.ArgumentOutOfRange;
                            else if (kind == BranchIl.CloneArray)
                                tags = ExceptionTypes.NullReference;
                            else if (kind == BranchIl.PinArray && (records[slot + 3] & PinnedArrays.ReferencePin) != 0)
                                tags = ExceptionTypes.NullReference; // MemoryMarshal.GetArrayDataReference(null)
                            else if (kind == BranchIl.WideOp)
                                tags = operation == WideTuples.SortRange
                                    ? ExceptionTypes.ArgumentNull | ExceptionTypes.ArgumentOutOfRange | ExceptionTypes.Argument
                                    : operation == WideTuples.NewTupleArray ? ExceptionTypes.Overflow
                                    : operation == WideTuples.StoreElement || operation == WideTuples.ElementItem2
                                        ? ExceptionTypes.NullReference | ExceptionTypes.IndexOutOfRange : 0;
                            else if (kind == BranchIl.SimdOp && operation == SimdVectors.GetElement)
                                tags = ExceptionTypes.ArgumentOutOfRange;
                            else if (kind == BranchIl.GetRankTwo || kind == BranchIl.SetRankTwo)
                                tags = ExceptionTypes.IndexOutOfRange | ExceptionTypes.NullReference;
                            else if (kind == BranchIl.NewRankTwo)
                                tags = ExceptionTypes.Overflow;
                            else if (kind == BranchIl.ArrayDataReference)
                                tags = ExceptionTypes.NullReference; // GetArrayDataReference(null)
                            else if (kind == BranchIl.ThrowFrameworkArgument)
                                tags = operation == PlatformExceptionThrows.Trap || PlatformExceptionThrows.IsInstructionTrap(operation) ? 0 :
                                    operation == ExceptionTagsWasm.ArgumentTag ? ExceptionTypes.Argument :
                                    operation == ExceptionTagsWasm.InvalidCastTag ? ExceptionTypes.InvalidCast :
                                    operation == ExceptionTagsWasm.ArgumentNullTag
                                    ? ExceptionTypes.ArgumentNull : ExceptionTypes.ArgumentOutOfRange;
                            else if (kind == BranchIl.StringFromSpan)
                                tags = (hostFeatures & WasmImports.NativeCharacterViews) != 0 ? ExceptionTypes.NullReference : 0;
                            else if (kind == BranchIl.SpanRead || kind == BranchIl.SpanAddress || kind == BranchIl.SpanToArray ||
                                kind == BranchIl.CharacterMove || kind == BranchIl.ReadByteElement)
                                tags = ExceptionTypes.IndexOutOfRange |
                                    ((hostFeatures & WasmImports.NativeCharacterViews) != 0 ? ExceptionTypes.NullReference : 0);
                            else if (kind == BranchIl.ArrayGet || kind == BranchIl.ArraySet || kind == BranchIl.StringCharacter ||
                                kind == BranchIl.ObjectElementAddress || kind == BranchIl.ByteMove ||
                                kind == BranchIl.CompareExchangeElement)
                                tags = ExceptionTypes.IndexOutOfRange | ExceptionTypes.NullReference;
                            else if (kind == BranchIl.RuntimeTypeDisplayName || kind == BranchIl.RuntimeTypeIsGeneric || kind == BranchIl.RuntimeTypeIsEnum ||
                                kind == BranchIl.RuntimeTypeIsGenericDefinition || kind == BranchIl.RuntimeTypeMemberType ||
                                kind == BranchIl.RuntimeTypeGenericDefinition || kind == BranchIl.RuntimeTypeEnumUnderlying ||
                                kind == BranchIl.RuntimeTypeAssignableFrom || kind == BranchIl.RuntimeTypeSubclassOf ||
                                kind == BranchIl.RuntimeTypeGenericArguments || kind == BranchIl.RuntimeTypeIsValue || kind == BranchIl.RuntimeTypeIsInterface || kind == BranchIl.ArrayLength || kind == BranchIl.GetField ||
                                kind == BranchIl.SetField || kind == BranchIl.ClearInteriorField || kind == BranchIl.TakeProjectedFieldAddress ||
                                kind == BranchIl.NativeFieldPointer ||
                                nativeField || kind == BranchIl.StringLength || kind == BranchIl.StringFirstCodeUnit ||
                                kind == BranchIl.TakeReadOnlyCharacterLocation && records[slot + 3] == String ||
                                kind == BranchIl.GetReferenceField || kind == BranchIl.SetReferenceField || kind == BranchIl.TakeReferenceFieldAddress ||
                                kind == BranchIl.StringRange || kind == BranchIl.StringContainsCodeUnit || kind == BranchIl.InvokeDelegate ||
                                kind == BranchIl.ThrowNull || kind == BranchIl.ReadReflection || kind == BranchIl.GetObjectType ||
                                (kind == BranchIl.EqualRuntimeDescriptors && operation == RuntimeTypeMetadata.Assembly) ||
                                kind == BranchIl.LoadIndirect || kind == BranchIl.ReadStaticUInt16 || kind == BranchIl.StoreIndirect || kind == BranchIl.TakeValueFieldAddress ||
                                kind == BranchIl.CopyBlockUnaligned ||
                                kind == BranchIl.LoadManagedCell || kind == BranchIl.StoreManagedCell || kind == BranchIl.ClearManagedCell ||
                                kind == BranchIl.SetCurrentThreadHandle ||
                                kind == BranchIl.LoadObjectIndirect || kind == BranchIl.StoreObjectIndirect ||
                                kind == BranchIl.LoadObject || kind == BranchIl.StoreObject || kind == BranchIl.InitializeNative ||
                                (kind == BranchIl.PinString && records[slot + 3] != 0) ||
                                kind == BranchIl.ExchangeHandlerField || (kind == BranchIl.Call && (records[slot + 3] & 1) != 0))
                                tags = ExceptionTypes.NullReference;
                            else if (kind == BranchIl.Binary)
                            {
                                int type = states[pc * maximum + depths[pc] - 2];
                                if (BranchIl.IsIntegerDivision(operation, type))
                                    tags = BranchIl.IsSignedIntegerDivision(operation, type)
                                        ? ExceptionTypes.Arithmetic : ExceptionTypes.DivideByZero;
                            }
                            // A throw may raise a managed object on the object tag (decision 0054).
                            if (kind == BranchIl.ThrowNull) tags |= ExceptionTypes.Object;
                            // Decision 0227: the DynamicInvoke helper catches every fixed tag and throws exception objects.
                            if (kind == BranchIl.DynamicInvokeDelegate) tags |= ExceptionTypes.Supported | ExceptionTypes.Object;
                            // Decision 0229: callvirt's null check before the attribute function.
                            if (kind == BranchIl.AssemblyAttributesCall || kind == BranchIl.AssemblyAttributeDefined) tags |= ExceptionTypes.NullReference;
                            if (tags != 0)
                            {
                                if (capacity > int.MaxValue - 64) return -3;
                                capacity += 64;
                                exceptionTags |= tags;
                            }
                        }
                        if ((kind != BranchIl.Call && kind != BranchIl.NewObject && kind != BranchIl.ConstructValue) ||
                            depths[slot / BranchIl.Width] == 0)
                            continue;
                        int arguments = arities[records[slot + 1]];
                        if (arguments > (int.MaxValue - capacity) / 6)
                            return -3;
                        capacity += arguments * 6;
                    }
                    frameShape[0] = parameters;
                    frameShape[1] = locals;
                    frameShape[2] = maximum;
                    frameShape[3] = result;
                    frameShape[4] = objects[0];
                    frameShape[5] = 0;
                    frameShape[6] = 0;
                    frameShape[7] = length;
                    frameShape[8] = exceptionLocals;
                    frameShape[9] = hasFinally ? catchRegion.Length / ExceptionClauses.Width : 0;
                    frameShape[10] = hostImports;
                    frameShape[20] = WasmImports.Win32ErrorBase(hostFeatures);
                    frameShape[23] = WasmImports.MonitorSlot(hostFeatures);
                    frameShape[11] = valueConstructor ? 1 : 0;
                    frameShape[12] = initializerPrologue + 1;
                    frameShape[13] = initializerGuard + 1;
                    frameShape[14] = initializers.Epoch + 1;
                    frameShape[15] = initializers.Active + 1;
                    frameShape[16] = allocates ? shadowStack[0] : 0;
                    frameShape[17] = allocates ? shadowStack[1] : 0;
                    frameShape[18] = allocates ? shadowStack[2] : 0;
                    frameShape[24] = pins ? pinRegistry[0] : 0;
                    frameShape[25] = (hostFeatures & WasmImports.NativeCharacterViews) != 0 ? 1 : 0;
                    // Stage 151 (decision 0079): readLine's function index + 1, when the body reads a line.
                    frameShape[26] = readsLine ? WasmImports.InputFunction(hostFeatures) + 1 : 0;
                    for (int i = 0; i < ExceptionDispatchWasm.FrameWidth; i++)
                        frameShape[ExceptionDispatchWasm.FrameSlot + i] = fixedObjects[i];
                    frameShape[19] = resourceOpen ? ((hostFeatures & WasmImports.Console) != 0 ? ConsoleWasm.ImportCount + 1 : 1) : 0;
                    for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
                    {
                        int kind = records[slot];
                        // Decision 0104: the clock is a typed kernel32 entry; registering a new entry
                        // grows the native table, which re-emits every body below.
                        if (kind == BranchIl.ReadTimestamp || kind == BranchIl.ReadFrequency)
                            records[slot + 1] = nativeBase + PlatformClock.Register(natives, kind == BranchIl.ReadFrequency);
                        if (kind == BranchIl.JoinStrings || kind == BranchIl.JoinManyStrings || kind == BranchIl.StringFromChars || kind == BranchIl.StringEquals || kind == BranchIl.StringRange ||
                            kind == BranchIl.StringContainsCodeUnit || kind == BranchIl.StringFromSpan || kind == BranchIl.ConsoleWrite ||
                            kind == BranchIl.NativeUtf16Length || kind == BranchIl.CopyNativeConstructionString ||
                            kind == BranchIl.PinString || kind == BranchIl.ConsoleReadLine || kind == BranchIl.CopyCharacterSpan ||
                            kind == BranchIl.TryCopyCharacterSpan ||
                            kind == BranchIl.FindCharacterInSpan || kind == BranchIl.CopyConstructionString ||
                            kind == BranchIl.PinCharacterSpan || kind == BranchIl.CompareCharacterSpans || kind == BranchIl.ReadByteValue ||
                            kind == BranchIl.ReadByteElement || kind == BranchIl.PinStructByteSpan ||
                            kind == BranchIl.AsciiChangeCase || kind == BranchIl.SpanToArray || kind == BranchIl.CharacterMove ||
                            kind == BranchIl.ByteMove) frameShape[5] |= 1;
                        if (kind == BranchIl.CallPinnedCharacterNative || kind == BranchIl.CallPinnedScalarNative ||
                            kind == BranchIl.CallPinnedValueNative || kind == BranchIl.LendValueBegin || kind == BranchIl.JoinPinnedValue || kind == BranchIl.LendScalarBegin ||
                            kind == BranchIl.StringByteView) frameShape[5] |= 2;
                        if (kind == BranchIl.FormatEnum || kind == BranchIl.FormatPrimitive || kind == BranchIl.FormatDecimalIntoSpan ||
                            kind == BranchIl.FormatHexIntoSpan ||
                            kind == BranchIl.JoinStringArray || kind == BranchIl.JoinStringSpans || kind == BranchIl.MultiplyDivideUInt64 ||
                            kind == BranchIl.SortPrimitiveArray || kind == BranchIl.MultiplyHighUInt64 ||
                            kind == BranchIl.NativeMemoryCall || kind == BranchIl.PinArray || kind == BranchIl.PinByteSpan) frameShape[5] |= 5;
                        if (kind == BranchIl.NativeSpanFill || kind == BranchIl.FailFast) frameShape[5] |= 1; // string scratch
                        if (kind == BranchIl.SimdOp || kind == BranchIl.WideOp) { frameShape[5] |= 4; frameShape[6] = 1; } // i64 and i32 scratch
                        // Five i32 loop counters: Array.Sort, the NativeMemory heap and array pins.
                        if (kind == BranchIl.SortPrimitiveArray || kind == BranchIl.NativeMemoryCall || kind == BranchIl.BinarySearchPrimitiveArray ||
                            kind == BranchIl.PinArray || kind == BranchIl.PinByteSpan) frameShape[6] = 1;
                        if (kind == BranchIl.PinScopedValue) frameShape[5] |= 2 | ScopedValuePins.FrameFlag;
                        if (kind == BranchIl.CombineHandler || kind == BranchIl.RemoveHandler || kind == BranchIl.DelegateEquality ||
                            (kind == BranchIl.InvokeDelegate && records[slot + 1] == EventHandlerReference))
                            frameShape[6] = 1;
                    }
                    code = new byte[capacity];
                    if (tracksFinalizers)
                        reach.Record(current, records, initializers.FieldInitializers, frameShape[12] != 0);
                    used = BranchWasm.Emit(records, depths, states, frameShape, frame, signatures, offsets,
                        arities, code, remainderFixup, catchRegion, outgoingNulls, outgoingReferences, objects, initializers.FieldInitializers,
                        reflection, inlineLocations, nativePlans.Plans, filters, frameCells, pointers, rootCount, frameRoots,
                        tracksFinalizers ? finalizers : null, wrapsFailure ? failure : null, primitiveArrays, projections, literals,
                        tracksFinalizers ? reach : null, !spillFallbacks.Contains(owner, source, context), spillMiss);
                    // Its dense spill layout lacked a class: the next pass gives this function one bank per class.
                    if (spillMiss[0])
                    {
                        spillMiss[0] = false;
                        spillFallbacks.Add(owner, source, context);
                    }
                }

                if (used < 0) { methodFailure = used; goto MethodFailed; }
                if (used > moduleCode.Length - length)
                    return -3;
                for (int i = 0; i < used; i++)
                    moduleCode[length + i] = code[i];
                sizes[current] = used;
                bodyOffsets[current] = length;
                length += used;
                continue;
            MethodFailed:
                // Decision 0180: in trapping mode a method whose compile is a located -2 becomes a
                // stub that throws InvalidProgramException naming it and the unsupported site, and the
                // pass compiles it again as that stub. Its abandoned attempt only added callees,
                // literals and globals; none of its code reached moduleCode. Anything else (-1
                // malformed, -3 workspace, -4 missing assembly, Reemit) ends the pass as before.
                // Decision 0180 amendment: the census's discovery mode (CollectStops) also records any other
                // failure but workspace exhaustion as a trap, so one pass reports every stop. Never set for
                // a real build, where -1 stays a build failure.
                // A demand re-emit (Reemit) is never a stop: it restarts the pass in every mode.
                // Decision 0221 amendment: in a trapping build a located -1 (a compiler gap on valid IL) or -6 (an
                // unresolved member) also becomes the method's trap, so instruction traps exposing new callees never end
                // the build. Its message keeps the status, and the census reports it distinctly. Strict builds still fail.
                // Coordinator amendment: a located -5 (an ambiguous member binding) is the same kind of compiler gap, and so is
                // a -4 (an unresolved assembly or generic instantiation) located in this method (#232, the combined run at
                // bcacd393 stopped at -4 [System.Text.Encodings.Web 31, IL 0x08]).
                // Stage 903: a trap that names this method names its instantiation.
                stubs.NameInstantiation(objects, owner, source, context, methodArguments);
                bool locatedHere = location.Length >= CompileLocation.Size && location[0] == owner && location[1] == source;
                bool trappable = methodFailure == -2 || stubs.Trapping && (methodFailure == -1 || methodFailure == -5 || methodFailure == -6 ||
                    methodFailure == -4 && locatedHere) ||
                    stubs.CollectStops && methodFailure != -3 && methodFailure != Reemit;
                // Decision 0221: a -2 located at an instruction of this method traps that instruction instead, and the
                // method compiles again with the trap in place, so its other paths run as on the CLR. A retry that still
                // fails (the same site, a whole-method -2, a site elsewhere, too many sites, or a -1 the rewrite caused)
                // falls back to decision 0180's whole-method trap at the first trapped site.
                // Only a trapping build reads the location; a strict single-image compile may pass none (Verify's Compile).
                bool instructionTrap = stubs.Trapping && stub < 0 && methodFailure == -2 && location.Length >= CompileLocation.Size &&
                    location[0] == owner && location[1] == source &&
                    location[2] >= 0 && stubs.AllowsInstructionTraps(owner, source) &&
                    stubs.AddInstructionTrap(bundle, owner, source, location[2]) > 0;
                if (!instructionTrap && stub < 0 && (methodFailure == -2 || methodFailure == -1 || methodFailure == -5 || methodFailure == -6 ||
                    methodFailure == -4 && locatedHere) &&
                    stubs.HasInstructionTraps(owner, source))
                {
                    int firstSite = stubs.FirstInstructionTrap(owner, source);
                    stubs.RemoveInstructionTraps(bundle, owner, source);
                    CompileLocation.Set(location, owner, source, firstSite);
                    methodFailure = -2;
                    trappable = true;
                }
                bool recorded = instructionTrap || trappable && stub < 0 && stubs.AddTrap(owner, source, bundle, location, methodFailure);
                // Only this method's own trap names its instantiation; a later site trap naming the same definition may
                // come from another instantiation.
                stubs.NameInstantiation(null, -1, 0, 0, null);
                if (!recorded) return methodFailure;
                // The attempt may have registered callees and then lost the count (`functions = Link...`
                // returned the status). Registration appends and always writes a nonzero signature
                // offset, and this pass's tables start zeroed, so the registered count is recovered
                // exactly; those callees stay registered and are compiled like any other.
                functions = functionsBefore;
                while (functions < offsets.Length && offsets[functions] != 0) functions++;
                length = lengthBefore;
                current--;
            }
            // Earlier accesses need the same backing as the address-taking use.
            if ((hostUse[0] & ~hostFeatures) != 0 || addressedFields.Count != knownAddressedFields ||
                natives.Count != reservedNatives || (projections.Kinds & ~projections.KnownKinds) != 0 ||
                spillFallbacks.Count != knownSpillFallbacks)
            {
                features[0] = hostFeatures | hostUse[0];
                features[2] = features[2] | (uint)projections.Kinds;
                return Reemit;
            }
            length = receiverDemand.WriteCarriers(moduleCode, length, functions, contexts, sizes, bodyOffsets);
            if (length < 0) return length;
            // Decision 0218 (amended, Stage 792): Array.Length, Rank and copies into an Array-typed destination test
            // the value against the rank-2 vectors in use (ArrayValueGuard) and trap on a match, so a module that
            // builds rank-2 arrays still compiles them exactly for every other vector.
            if (reflection.ArrayValueGuardFixups[0] != 0)
            {
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 1 >= signatures.Length) return -3;
                signatures[offset] = Void;
                signatures[offset + 1] = ObjectReference;
                arities[functions] = 1;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = ArrayValueGuard.WriteBody(moduleCode, length, bundle);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, reflection.ArrayValueGuardFixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            // Decision 0229 (Stage 841): the assembly attribute function (assembly, type) -> Attribute[].
            if (reflection.Attributes.Fixups[0] != 0)
            {
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 2 >= signatures.Length) return -3;
                signatures[offset] = reflection.Attributes.Vector;
                signatures[offset + 1] = ObjectReference;
                signatures[offset + 2] = ObjectReference;
                arities[functions] = 2;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = AssemblyAttributes.WriteBody(moduleCode, length, reflection.Attributes, reflection.Slots, signatures, offsets,
                    hostImports);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, reflection.Attributes.Fixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            if (reflection.Attributes.DefinedFixups[0] != 0)
            {
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 2 >= signatures.Length) return -3;
                signatures[offset] = I32;
                signatures[offset + 1] = ObjectReference;
                signatures[offset + 2] = ObjectReference;
                arities[functions] = 2;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = AssemblyAttributes.WriteDefinedBody(moduleCode, length, reflection.Attributes, reflection.Slots);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, reflection.Attributes.DefinedFixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            // Decision 0227 (Stage 810): Delegate.DynamicInvoke's helper, written once every delegate key is known.
            if (reflection.DynamicInvokes.Fixups[0] != 0)
            {
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 3 >= signatures.Length) return -3;
                signatures[offset] = ObjectReference;
                signatures[offset + 1] = ObjectLayouts.DelegateReference;
                signatures[offset + 2] = reflection.DynamicInvokes.Vector;
                signatures[offset + 3] = I32;
                arities[functions] = 3;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = DelegateDynamicInvoke.WriteBody(moduleCode, length, objects, reflection.DynamicInvokes, delegateTypeFixups,
                    hostImports);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, reflection.DynamicInvokes.Fixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            // Decision 0110: descriptor reads on Type-class values are exact only while every such
            // value is a descriptor or null.
            if (reflection.TypeClassRead[0] >= 0 && dispatch.AllocatesTypeSubclass(objects))
            {
                CompileLocation.Set(location, reflection.TypeClassRead[0], reflection.TypeClassRead[1], reflection.TypeClassRead[2]);
                return -2;
            }
            // #288: `as RuntimeAssembly` lowers to the descriptor test. With a user Assembly subclass
            // in the program, keep the diagnostic rather than reason about where that object can flow.
            if (reflection.RuntimeAssemblyTest[0] >= 0 && dispatch.AllocatesAssemblySubclass(objects))
            {
                CompileLocation.Set(location, reflection.RuntimeAssemblyTest[0], reflection.RuntimeAssemblyTest[1],
                    reflection.RuntimeAssemblyTest[2]);
                return -2;
            }
            // Decision 0196: trapped dispatch sites record their trap in the "\0trapMethod" global.
            int dispatchTrapGlobal = dispatch.HasTraps
                ? StaticFields.Register(globals, MissingAssemblyStubs.TrapOwner, 0, SignatureTypes.I32) : 0;
            if (dispatchTrapGlobal < 0) return dispatchTrapGlobal;
            length = dispatch.Write(moduleCode, bodyOffsets, sizes, arities, offsets, signatures, objects, length,
                hostImports, location, reflection, primitiveArrays, dispatchTrapGlobal);
            if (length < 0) return length;
            // Stage 900: the enum formatters the dispatcher's arms call.
            var formatterPosition = new[] { length };
            functions = reflection.EnumFormatters.WriteBodies(moduleCode, formatterPosition, objects, literals, offsets, signatures,
                sizes, bodyOffsets, arities, functions, hostImports, (hostFeatures & WasmImports.NativeCharacterViews) != 0, projections);
            if (functions < 0) return functions;
            if (reflection.EnumFormatters.ThrowsManagedObject) exceptionTags |= ExceptionTypes.Supported | ExceptionTypes.Object;
            length = formatterPosition[0];
            var interfacePosition = new[] { length };
            functions = reflection.InterfaceTests.Write(bundle, moduleCode, interfacePosition, objects, reflection.AggregateBoxes,
                reflection.ObjectTypes.HasEnumBoxes, offsets, signatures,
                sizes, bodyOffsets, arities, functions, hostImports);
            if (functions < 0) return functions;
            length = interfacePosition[0];
            if (reflection.ObjectTypes.Fixups[0] != 0)
            {
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 1 >= signatures.Length) return -3;
                signatures[offset] = RuntimeTypeMetadata.Type;
                signatures[offset + 1] = ObjectReference;
                arities[functions] = 1;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                // The GetType() table is whole-program output, not part of any method body. A failure here
                // must not report the last compiled method's site (decision 0196), so it reports no site.
                CompileLocation.Clear(location);
                reflection.ObjectTypes.FailedType = 0;
                length = reflection.ObjectTypes.Write(bundle, moduleCode, length, objects, globals, primitiveArrays, reflection.AggregateBoxes);
                // #232 (swarm G1): no method site, but the failing class's assembly (method row 0, as type traps report).
                if (length < 0 && reflection.ObjectTypes.FailedType != 0)
                    CompileLocation.Set(location, ObjectLayouts.AssemblyOf(objects, reflection.ObjectTypes.FailedType), 0, -1);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, reflection.ObjectTypes.Fixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            // GetType can publish additional argument descriptors before the factories are written.
            if (reflection.GenericTypes.HasFactories)
            {
                exceptionTags |= ExceptionTypes.ArgumentNull | ExceptionTypes.Argument;
                reflection.GenericTypes.FailedOwner = -1;
                length = reflection.GenericTypes.Write(bundle, moduleCode, length, objects, globals, bodyOffsets, sizes);
                // #232 (swarm G1): whole-program output, so no method site; the generic definition's assembly instead.
                if (length < 0 && reflection.GenericTypes.FailedOwner >= 0)
                    CompileLocation.Set(location, reflection.GenericTypes.FailedOwner, 0, -1);
                if (length < 0) return length;
            }
            if (reflection.GenericDefinitions.Fixups[0] != 0)
            {
                exceptionTags |= ExceptionTypes.Object;
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 1 >= signatures.Length) return -3;
                signatures[offset] = RuntimeTypeMetadata.Type;
                signatures[offset + 1] = RuntimeTypeMetadata.Type;
                arities[functions] = 1;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = reflection.GenericDefinitions.Write(bundle, moduleCode, length, objects, globals, hostImports);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, reflection.GenericDefinitions.Fixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            for (int chain = 0; chain < reflection.ArrayCopies.Count; chain++)
            {
                // Decision 0218: one Array.Copy helper per reference-element source vector.
                exceptionTags |= ExceptionTypes.ArgumentNull | ExceptionTypes.ArgumentOutOfRange | ExceptionTypes.Argument |
                    ExceptionTypes.InvalidCast;
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 5 >= signatures.Length) return -3;
                ArrayCopyInto.WriteSignature(signatures, offset, reflection.ArrayCopies.Source(chain));
                arities[functions] = 5;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = reflection.ArrayCopies.Write(moduleCode, length, objects, reflection.ArrayCopies.Source(chain), hostImports, bundle);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, reflection.ArrayCopies.Heads[chain], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            if (reflection.EnumUnderlyingTypes.Fixups[0] != 0)
            {
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 1 >= signatures.Length) return -3;
                signatures[offset] = RuntimeTypeMetadata.Type;
                signatures[offset + 1] = RuntimeTypeMetadata.Type;
                arities[functions] = 1;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = reflection.EnumUnderlyingTypes.Write(bundle, moduleCode, length, objects, globals, hostImports);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, reflection.EnumUnderlyingTypes.Fixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            for (int relation = 0; relation < 2; relation++)
            {
                // Decision 0188: IsAssignableFrom (0) and IsSubclassOf (1) relation tables.
                int[] relationFixups = relation == 0 ? reflection.TypeRelations.AssignableFromFixups : reflection.TypeRelations.SubclassOfFixups;
                if (relationFixups[0] == 0) continue;
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 2 >= signatures.Length) return -3;
                signatures[offset] = I32;
                signatures[offset + 1] = RuntimeTypeMetadata.Type;
                signatures[offset + 2] = RuntimeTypeMetadata.Type;
                arities[functions] = 2;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = reflection.TypeRelations.WriteRelation(bundle, moduleCode, length, objects, globals,
                    literals, literalSize, relation == 1, hostImports);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, relationFixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            if (reflection.GenericArguments.Fixups[0] != 0)
            {
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 1 >= signatures.Length) return -3;
                signatures[offset] = reflection.GenericArguments.Vector;
                signatures[offset + 1] = RuntimeTypeMetadata.Type;
                arities[functions] = 1;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = reflection.GenericArguments.Write(bundle, moduleCode, length, objects, globals);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, reflection.GenericArguments.Fixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            for (int nameForm = RuntimeTypeNames.Display; nameForm <= RuntimeTypeNames.FullName; nameForm++)
            {
                int[] fixups = reflection.TypeTextFixups(nameForm);
                if (fixups[0] == 0) continue;
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 1 >= signatures.Length) return -3;
                signatures[offset] = String;
                signatures[offset + 1] = RuntimeTypeMetadata.Type;
                arities[functions] = 1;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = RuntimeTypeNames.Write(bundle, moduleCode, length, objects, globals, literals, literalSize, nameForm,
                    stubs.Trapping ? stubs : null);
                if (length == -2 && nameForm == RuntimeTypeNames.FullName)
                    CompileLocation.Set(location, reflection.FullNameRead[0], reflection.FullNameRead[1], reflection.FullNameRead[2]);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, fixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            var predicates = new[] { BranchIl.RuntimeTypeIsGeneric, BranchIl.RuntimeTypeIsEnum, BranchIl.RuntimeTypeIsValue, BranchIl.RuntimeTypeIsInterface,
                BranchIl.RuntimeTypeIsGenericDefinition, BranchIl.RuntimeTypeCode, BranchIl.RuntimeTypeMemberType };
            for (int index = 0; index < predicates.Length; index++)
            {
                int predicate = predicates[index];
                int[] fixups = reflection.TypePredicateFixups(predicate);
                if (fixups[0] == 0) continue;
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (offset + 1 >= signatures.Length) return -3;
                signatures[offset] = I32;
                signatures[offset + 1] = RuntimeTypeMetadata.Type;
                arities[functions] = 1;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = RuntimeTypePredicates.Write(bundle, moduleCode, length, objects, globals, predicate);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, fixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            if (reflection.TypeRelations.HasAssignableTo) exceptionTags |= ExceptionTypes.NullReference;
            length = reflection.TypeRelations.Write(bundle, moduleCode, length, objects, globals, bodyOffsets, sizes);
            if (length < 0) return length;
            length = reflection.TypeRelations.WriteAssignableTo(bundle, moduleCode, length, objects, globals,
                reflection.GenericTypes, bodyOffsets, sizes);
            if (length < 0) return length;
            if (reflection.MonoAssemblyHandle >= 0)
            {
                int handle = reflection.MonoAssemblyHandle;
                if (moduleCode.Length - length < 32) return -3;
                bodyOffsets[handle] = length;
                moduleCode[length++] = 0;
                length = RuntimeReflectionWasm.ModuleSlot(moduleCode, length, 0, 0, reflection);
                moduleCode[length++] = 0x0b;
                sizes[handle] = length - bodyOffsets[handle];
            }
            if (nativeUtf8.Measure >= 0)
            {
                exceptionTags |= ExceptionTypes.NullReference | ExceptionTypes.Argument;
                length = NativeUtf8Wasm.WriteLength(moduleCode, length, nativeUtf8.Measure, bodyOffsets, sizes);
                if (length < 0) return length;
            }
            if (byteTransfer.Function >= 0)
            {
                exceptionTags |= ExceptionTypes.ArgumentOutOfRange;
                length = NativeByteTransferWasm.Write(moduleCode, length, byteTransfer.Function, bodyOffsets, sizes);
                if (length < 0) return length;
            }
            length = NativeUtf8Wasm.Write(moduleCode, length, nativeUtf8, bodyOffsets, sizes);
            if (length < 0) return length;
            length = MonoAssemblyIdentityWasm.Write(moduleCode, length, reflection.MonoAssemblyIdentity, bodyOffsets, sizes);
            if (length < 0) return length;
            if (reflection.AssemblyTypes.Function >= 0)
            {
                exceptionTags |= ExceptionTypes.NullReference | ExceptionTypes.ArgumentNull | ExceptionTypes.Argument;
                length = AssemblyTypeLookupWasm.Write(moduleCode, length, reflection.AssemblyTypes,
                    reflection, bodyOffsets, sizes, hostImports);
                if (length < 0) return length;
            }
            length = reflection.AssemblyMetadata.Write(moduleCode, length, bodyOffsets, sizes, hostImports, reflection);
            if (length < 0) return length;
            length = reflection.NeutralResources.Write(moduleCode, length, bodyOffsets, sizes, hostImports, reflection);
            if (length < 0) return length;
            for (int index = 0; index < reflection.ActivationCount; index++)
            {
                exceptionTags |= ExceptionTypes.NullReference;
                length = reflection.Activations[index].Write(moduleCode, length, bodyOffsets, sizes, hostImports, rootCount);
                if (length < 0) return length;
            }
            if (reflection.DefaultActivations.Function >= 0)
            {
                exceptionTags |= ExceptionTypes.Object;
                length = reflection.DefaultActivations.Write(bundle, objects, literals, literalSize, moduleCode, length, bodyOffsets, sizes,
                    hostImports, rootCount);
                if (length < 0) return length;
            }
            if (reflection.RuntimeTypeCastFixups[0] != 0)
            {
                int offset = NextSignature(offsets, arities, functions);
                if (functions >= owners.Length || offset + 1 >= signatures.Length) return -3;
                signatures[offset] = RuntimeTypeMetadata.Type;
                signatures[offset + 1] = ObjectReference;
                arities[functions] = 1;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = RuntimeTypeWasm.WriteCastHelper(moduleCode, length, globals);
                if (length < 0) return length;
                WasmIndexFixups.Resolve(moduleCode, reflection.RuntimeTypeCastFixups[0], hostImports + functions);
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            var projectionHelpers = new int[ValueFieldProjectionWasm.HelperCount];
            for (int helper = 0; helper < projectionHelpers.Length; helper++)
            {
                bool snapshot = ValueFieldProjectionWasm.IsSnapshotHelper(helper);
                if (projections.Fixups[helper] == 0 && !(snapshot && projections.Aggregates)) continue;
                int offset = NextSignature(offsets, arities, functions);
                bool write = (helper & 1) != 0;
                int arity = write ? 2 : 1;
                if (functions >= owners.Length || arity >= signatures.Length - offset) return -3;
                int value = ValueFieldProjectionWasm.ValueType(helper);
                signatures[offset] = write ? Void : value;
                signatures[offset + 1] = snapshot ? ValueLocation(FirstClass) : ObjectLocation;
                if (write) signatures[offset + 2] = value;
                arities[functions] = arity;
                offsets[functions] = offset;
                bodyOffsets[functions] = length;
                length = ValueFieldProjectionWasm.WriteHelper(moduleCode, length, objects, projections, helper);
                if (length < 0) return length;
                projectionHelpers[helper] = hostImports + functions;
                sizes[functions] = length - bodyOffsets[functions];
                functions++;
            }
            // An aggregate accessor can call itself and the other accessor.
            // Resolve after all bodies have published their fixup chains.
            for (int helper = 0; helper < projectionHelpers.Length; helper++)
                WasmIndexFixups.Resolve(moduleCode, projections.Fixups[helper], projectionHelpers[helper]);
            for (int ordinal = 0; ordinal < DelegateShapes.EntryCount(objects); ordinal++)
            {
                int key = DelegateShapes.KeyAt(ordinal), helper = DelegateShapes.InvokeHelper(objects, key);
                if (helper < 0) continue;
                bodyOffsets[helper] = length;
                length = GeneralDelegates.WriteInvokeHelper(moduleCode, length, objects, key, delegateTypeFixups);
                if (length < 0) return length;
                sizes[helper] = length - bodyOffsets[helper];
            }
            // Decision 0148: one exported dispatcher per word ABI among the address-taken targets.
            var dispatchEmission = new int[2];
            dispatchEmission[0] = functions;
            dispatchEmission[1] = length;
            int dispatchStatus = RegisterVtableDispatchers(pointers, objects, owners, rows, contexts, arities, offsets,
                signatures, bodyOffsets, sizes, moduleCode, dispatchEmission);
            if (dispatchStatus < 0) return dispatchStatus;
            functions = dispatchEmission[0];
            length = dispatchEmission[1];
            for (int c = 0; c < pointers.CarrierCount; c++)
            {
                int carrier = pointers.Carriers[c];
                if (moduleCode.Length - length < 3) return -3;
                bodyOffsets[carrier] = length;
                length = FunctionPointerWasm.CarrierBody(moduleCode, length);
                sizes[carrier] = length - bodyOffsets[carrier];
            }
            if (initializers.Epoch >= 0 || shadowStack[0] != 0)
            {
                // Stage 129 (decision 0057): every host export enters through a wrapper
                // that retires initializers interrupted by an earlier raw trap. Internal
                // calls keep the original bodies, so recursion stays in the same epoch.
                for (int export = 0; export < exportCount; export++)
                {
                    if (functions >= owners.Length) return -3;
                    int target = exports[export], arity = arities[target];
                    int offset = NextSignature(offsets, arities, functions);
                    if (arity >= signatures.Length - offset) return -3;
                    for (int i = 0; i <= arity; i++) signatures[offset + i] = signatures[offsets[target] + i];
                    owners[functions] = owners[target];
                    rows[functions] = 0; // synthetic
                    contexts[functions] = contexts[target];
                    arities[functions] = arity;
                    offsets[functions] = offset;
                    bodyOffsets[functions] = length;
                    length = TypeInitializerWasm.ExportEntry(moduleCode, length, initializers.Epoch, initializers.Active,
                        hostImports + target, arity, shadowStack[0] - 1, shadowStack[2] - 1, pinRegistry[0] - 1);
                    if (length < 0) return length;
                    sizes[functions] = length - bodyOffsets[functions];
                    exports[export] = functions++;
                }
            }
            int rootWalker = -1;
            if (tracksFinalizers)
            {
                rootWalker = hostImports + functions;
                WasmIndexFixups.Resolve(moduleCode, finalizers.RegistrationFixups[0], rootWalker + FinalizerQueueWasm.Register);
                WasmIndexFixups.Resolve(moduleCode, finalizers.SuppressionFixups[0], rootWalker + FinalizerSuppressionWasm.Suppress);
                WasmIndexFixups.Resolve(moduleCode, finalizers.DiscoverFixups[0], rootWalker + FinalizerQueueWasm.Discover);
                WasmIndexFixups.Resolve(moduleCode, finalizers.RunNextFixups[0], rootWalker + FinalizerQueueWasm.RunNext);
                for (int entry = 0; entry < FinalizerSuppressionWasm.End; entry++)
                {
                    bool read = entry == 1;
                    if (functions >= owners.Length) return -3;
                    int offset = NextSignature(offsets, arities, functions);
                    int arity = read ? 2 : entry == 0 || entry == ReachabilityWasm.Contains || entry == ReachabilityWasm.Add ||
                        entry == FinalizerQueueWasm.Register || entry == FinalizerSuppressionWasm.Suppress || entry == FinalizerSuppressionWasm.Consume ? 1 : 0;
                    if (arity >= signatures.Length - offset) return -3;
                    signatures[offset] = read || entry == FinalizerQueueWasm.Pop ? ObjectReference :
                        entry == ReachabilityWasm.Clear || entry == ReachabilityWasm.Add || entry == FinalizerQueueWasm.Register ||
                        entry == FinalizerSuppressionWasm.Suppress ? Void : I32;
                    if (arity > 0) signatures[offset + 1] = ObjectReference;
                    if (read) signatures[offset + 2] = I32;
                    arities[functions] = arity;
                    offsets[functions] = offset;
                    bodyOffsets[functions] = length;
                    if (entry < ReachabilityWasm.Mark) length = HeapEdgesWasm.Write(moduleCode, length, objects, read);
                    else if (entry < ReachabilityWasm.End)
                        length = ReachabilityWasm.Write(moduleCode, length, entry, rootWalker, rootCount, markedCount, pendingCount,
                            pinRegistry[0] - 1, handleSlots, globals);
                    else if (entry == FinalizerQueueWasm.RunNext)
                        length = FinalizerDispatchWasm.Write(moduleCode, length, objects, finalizers, rootWalker, hostImports, rootCount);
                    else if (entry < FinalizerQueueWasm.End)
                        length = FinalizerQueueWasm.Write(moduleCode, length, entry, rootWalker, registeredCount, pendingCount, handleSlots);
                    else length = FinalizerSuppressionWasm.Write(moduleCode, length, entry, registeredCount, pendingCount, suppressedCount);
                    if (length < 0) return length;
                    sizes[functions] = length - bodyOffsets[functions];
                    functions++;
                }
            }
            CompileLocation.Clear(location);
            if (linearMemory) hostFeatures |= WasmImports.Memory;
            // Decision 0106: compile again once the exact set of collecting functions is known.
            if (tracksFinalizers && reach.Settle(functions)) return Reemit;
            // Decision 0180 diagnostics: a trapping build exports "\0exceptionType" and names its exception
            // layouts in a custom section, so a launcher can name a managed exception that escapes (ExceptionTypeNames).
            int[] exceptionTypes = stubs.Trapping ? ExceptionTypeNames.Find(bundle, objects) : new int[0];
            if (exceptionTypes.Length != 0)
            {
                if (functions == arities.Length) return -3;
                int signature = NextSignature(offsets, arities, functions);
                if (signature >= signatures.Length - 2) return -3;
                signatures[signature] = SignatureTypes.I32;
                signatures[signature + 1] = ObjectLayouts.ObjectReference;
                offsets[functions] = signature;
                arities[functions] = 1;
                bodyOffsets[functions] = length;
                int end = ExceptionTypeNames.WriteFunction(moduleCode, length, exceptionTypes);
                if (end < 0) return end;
                sizes[functions] = end - length;
                length = end;
                entryOffsets = ExceptionTypeNames.Append(entryOffsets, entries.Length);
                entries = ExceptionTypeNames.AppendEntry(entries);
                exports = ExceptionTypeNames.Append(exports, functions);
                functions++;
            }
            // Decision 0232: "\0setAppContextData"(String[] pair) -> AppContext.SetData(pair[0], pair[1]).
            if (appContextSetData >= 0)
            {
                if (functions == arities.Length) return -3;
                int signature = NextSignature(offsets, arities, functions);
                if (signature >= signatures.Length - 2) return -3;
                signatures[signature] = SignatureTypes.Void;
                signatures[signature + 1] = appContextPair;
                offsets[functions] = signature;
                arities[functions] = 1;
                bodyOffsets[functions] = length;
                int end = HostAppContextData.WriteFunction(moduleCode, length, appContextPair, hostImports + appContextSetData);
                if (end < 0) return end;
                sizes[functions] = end - length;
                length = end;
                entryOffsets = ExceptionTypeNames.Append(entryOffsets, entries.Length);
                entries = HostAppContextData.AppendEntry(entries);
                exports = ExceptionTypeNames.Append(exports, functions);
                functions++;
            }
            int written = WasmBinary.WriteModule(output, arities, offsets, signatures, sizes, bodyOffsets, functions,
                moduleCode, entries, entryOffsets, exports, objects, thunks, literals, literalSize[0], globals, remainderFixup[0], exceptionTags, hostFeatures, reflection.HeapFixups[0], pointers, rootCount, rootWalker, rootProbe, natives,
                primitiveArrays, delegateTypeFixups);
            if (written > 0 && exceptionTypes.Length != 0)
                written = ExceptionTypeNames.AppendNames(output, written, bundle, objects, exceptionTypes);
            // Opt-in profiling names; off by default so modules stay byte-identical. A single-module
            // compile (the self-hosted compiler itself) gets them too.
            if (written > 0 && FunctionNames.EmitNames && bundle.Count != 0)
                written = FunctionNames.Append(output, written, bundle, owners, rows, functions, WasmImports.FunctionCount(hostFeatures, natives));
            return written;
        }

        private static bool IsExported(int[] exports, int target)
        {
            for (int i = 0; i < exports.Length; i++)
                if (exports[i] == target) return true;
            return false;
        }

        private static bool FoldCharacterLocalStore(int[] records, int[] clauses, int address, int value, int local,
            int[] frame)
        {
            if (value >= records.Length || ValueOperands.Entry(records, value / BranchIl.Width, clauses)) return false;
            if (records[value] != BranchIl.Constant &&
                (records[value] != BranchIl.Load || StackType(frame[records[value + 1]]) != I32)) return false;

            int store = records[value + 2] * BranchIl.Width;
            if (store >= records.Length || records[store] != BranchIl.StoreIndirect ||
                records[store + 1] != 0x53 || ValueOperands.Entry(records, store / BranchIl.Width, clauses)) return false;
            records[address] = BranchIl.Nop;
            records[store] = BranchIl.Store;
            records[store + 1] = local;
            records[store + 3] = 0;
            return true;
        }

        private static bool CanOwnCharacterCell(int[] frame, int parameters, int result, int[] objects)
        {
            // Local-backed views may be read and passed by value. A method
            // cannot return a byref-like value or publish it via caller storage.
            if (IsSpan(result) || IsManagedLocation(result) || IsValueLocation(result) ||
                ObjectLayouts.IsByRefLikeValue(objects, result)) return false;
            for (int i = 0; i < parameters; i++)
                if (IsManagedLocation(frame[i]) || IsValueLocation(frame[i])) return false;
            return true;
        }

        // Lane C3b (#232): whether the field address at `slot` is the receiver of a `call` to an instance method of a CoreLib
        // primitive (System.Int64, Int16, ...), after at most one pushed argument (Color.Name's `value.ToString("x")`).
        // The method's parameter count must equal the pushed arguments, so the address is its `this`.
        private static bool PrimitiveInstanceConsumer(byte[] image, int[] layout, int[] heaps, int[] records, int slot, int[] clauses)
        {
            int at = records[slot + 2] * BranchIl.Width, pushed = 0;
            while (at < records.Length && !ValueOperands.Entry(records, at / BranchIl.Width, clauses))
            {
                int kind = records[at];
                if (kind == BranchIl.MemberCall && records[at + 3] == 0x28)
                {
                    var member = new int[AssemblyReferences.SymbolWidth];
                    if (AssemblyReferences.ReadMember(image, heaps, layout, records[at + 1], member) < 0) return false;
                    if (!ImageBytes.MatchesAscii(image, heaps, (uint)member[3], "System") || !IsPrimitiveName(image, heaps, member[2]))
                        return false;
                    int blob = member[5];
                    if (blob < 1 || blob + 2 >= heaps[1]) return false;
                    int signature = heaps[0] + blob;
                    // [length][calling convention: HASTHIS][parameter count] ...
                    return (image[signature + 1] & 0x20) != 0 && image[signature + 2] == pushed;
                }
                if (pushed == 1 || kind != BranchIl.Load && kind != BranchIl.Constant && kind != BranchIl.WideConstant &&
                    kind != BranchIl.LoadString && kind != BranchIl.NullLiteral) return false;
                pushed++;
                at = records[at + 2] * BranchIl.Width;
            }
            return false;
        }

        private static bool IsPrimitiveName(byte[] image, int[] heaps, int name)
        {
            foreach (string primitive in new[] { "Boolean", "Char", "SByte", "Byte", "Int16", "UInt16", "Int32", "UInt32", "Int64",
                "UInt64", "Single", "Double", "IntPtr", "UIntPtr" })
                if (ImageBytes.MatchesAscii(image, heaps, (uint)name, primitive)) return true;
            return false;
        }

        private static bool IsCoreLibImage(byte[] image, int[] heaps, int[] layout)
        {
            var counts = new int[45];
            return MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) >= 0 &&
                PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts);
        }

        private static int LinkOperands(BundleImages bundle, byte[] image, int[] layout,
            int[] heaps, int methodCount, int owner, int callerRow, int context, int callerReceiver, bool valueReceiver, bool readOnlyReceiver, bool valueConstructor, int[] records, int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects, int[] thunks,
            int[] globals, byte[] literals, int[] literalSize, int functions, int[] location, int[] frame, int[] clauses, long[] hostUse, int[] virtualTypes, int[] virtualUsed,
            TypeInitializerPlan initializers, RuntimeReflectionPlan reflection, RuntimeTypeCalls typeCalls,
            MethodInstantiations instantiations, int[] methodArguments,
            int[] inlineLocations, int[] frameCells, int parameterCount, int result, NativeAggregatePlans nativePlans,
            AddressedFields addressedFields, byte[] localElements,
            FunctionPointerPlan pointers, FinalizerSlots finalizers, bool tracksFinalizers, int scopedReceiver, FalseBooleanSpecializations falseBooleans, bool canonicalMonoNameBody, NativeUtf8Plan nativeUtf8, NativeByteTransfer byteTransfer,
            VirtualDispatch dispatch, byte[] handlerSlots)
        {
            int callerType = 0; // The caller's TypeDef, read once when a member needs access checks.
            bool monoAssemblyName = callerReceiver == RuntimeTypeMetadata.Assembly &&
                reflection.MonoAssemblyNameBodies != null &&
                MonoAssemblyNameMetadata.IsRuntimeBody(image, layout, heaps, callerRow);
            bool arrayEnumerator = ArrayElementKey(objects, callerReceiver) != 0 &&
                SzArrayEnumeration.IsFactory(image, layout, heaps, callerRow);
            bool classConstructor = context != 0 && callerReceiver == context && !ObjectLayouts.IsValueType(objects, context) &&
                (MethodDefinitions.ReadColumn(image, layout, callerRow, 2) & 0x1850) == 0x1800 &&
                ObjectLayouts.IsConstructor(image, heaps, layout, callerRow);
            for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
            {
                int kind = records[slot];
                if (kind == 0) continue;
                if (location.Length != 0) location[2] = slot / BranchIl.Width;
                if (NativeByteTransfer.IsCopy(image, layout, heaps, callerRow, methodArguments, records, slot, clauses))
                {
                    functions = byteTransfer.Bind(arities, offsets, signatures, functions);
                    if (functions < 0) return functions;
                    hostUse[0] = hostUse[0] | WasmImports.Memory;
                    byteTransfer.Rewrite(records);
                    slot = NativeByteTransfer.CallSlot;
                    continue;
                }
                if (kind == BranchIl.Call && NativeUtf8Plan.IsLengthCall(image, layout, heaps, callerRow, records, slot, clauses))
                {
                    functions = nativeUtf8.BindLength(arities, offsets, signatures, functions);
                    if (functions < 0) return functions;
                    hostUse[0] = hostUse[0] | WasmImports.Memory;
                    records[slot + 1] = nativeUtf8.Measure;
                    continue;
                }
                if (kind == BranchIl.Call && NativeUtf8Plan.IsDecodePair(image, layout, heaps, callerRow, records, slot, clauses))
                {
                    functions = nativeUtf8.Bind(globals, arities, offsets, signatures, functions);
                    if (functions < 0) return functions;
                    hostUse[0] = hostUse[0] | WasmImports.Memory;
                    records[slot] = BranchIl.Nop;
                    int decode = records[slot + 2] * BranchIl.Width;
                    records[decode + 1] = nativeUtf8.Decoder;
                    slot = decode;
                    continue;
                }
                if (monoAssemblyName && slot == BranchIl.Width)
                {
                    // The verified original wrapper uses this only as the
                    // opaque AssemblyName.Create handle. No CLR pointer escapes.
                    if (kind != BranchIl.GetField) return -2;
                    functions = reflection.BindMonoAssemblyHandle(arities, offsets, signatures, functions);
                    if (functions < 0) return functions;
                    records[slot] = BranchIl.Call;
                    records[slot + 1] = reflection.MonoAssemblyHandle;
                    records[slot + 3] = 0;
                    continue;
                }
                if (canonicalMonoNameBody && slot == 6 * BranchIl.Width && kind == BranchIl.Call)
                {
                    int type = MonoAssemblyNameMetadata.NativeRecord(image, layout, heaps, callerRow, records[slot + 1]);
                    if (type < 0) return type;
                    functions = reflection.MonoAssemblyIdentity.Bind(bundle, owner, type, globals, literals, literalSize,
                        arities, offsets, signatures, functions);
                    if (functions < 0) return functions;
                    hostUse[0] = hostUse[0] | WasmImports.Memory;
                    records[slot + 1] = reflection.MonoAssemblyIdentity.Function;
                    continue;
                }
                if (monoAssemblyName && slot == 13 * BranchIl.Width && kind == BranchIl.Call)
                {
                    int row = records[slot + 1];
                    int[] canonicalIndices = reflection.MonoAssemblyNameIndices(indices.Length);
                    int function = Lookup(owners, rows, contexts, bases, canonicalIndices, functions, owner, row, 0);
                    if (function < 0)
                    {
                        function = functions;
                        functions = Register(bundle, image, layout, heaps, owner, row, 0, owners, rows, contexts, bases,
                            canonicalIndices, arities, offsets, signatures, objects, functions);
                        if (functions < 0) return functions;
                    }
                    records[slot + 1] = function;
                    continue;
                }
                if (monoAssemblyName && slot == 8 * BranchIl.Width)
                {
                    // Browser Mono loads bundled images in memory. The
                    // authenticated CodeBase query returns the null origin.
                    // Both inputs are the proven this load and literal kind.
                    records[6 * BranchIl.Width] = BranchIl.Nop;
                    records[7 * BranchIl.Width] = BranchIl.Nop;
                    records[slot] = BranchIl.NullLiteral;
                    continue;
                }
                if (kind == BranchIl.BoundScopedFieldLoad || kind == BranchIl.BoundScopedFieldStore)
                {
                    // The earlier field-address record already bound the declaring type and ordinal.
                    records[slot] = kind == BranchIl.BoundScopedFieldLoad ? BranchIl.GetField : BranchIl.SetField;
                    continue;
                }
                // A direct CLI call still contains its original MethodDef row.
                // Validate it before reflection recognizers read its metadata.
                if (kind == BranchIl.Call && (records[slot + 1] < 1 || records[slot + 1] > methodCount))
                    return -1;
                if ((kind == BranchIl.Call && records[slot + 3] == 0 ||
                     kind == BranchIl.MemberCall && records[slot + 3] == 0x28) &&
                    Vector128Operations.IsWordBroadcast(image, layout, heaps, records[slot + 1], kind == BranchIl.MemberCall))
                {
                    if (!Vector128Layouts.ProvesWordStorage(bundle)) return -2;
                    records[slot] = BranchIl.Vector128WordCall;
                    records[slot + 1] = Vector128Operations.Broadcast;
                    continue;
                }
                if (kind == BranchIl.Call && ReadOnlyStringBorrow.IsOrdinalInput(image, layout, heaps, callerRow, records[slot + 1]))
                {
                    records[slot] = BranchIl.TakeReadOnlyCharacterLocation;
                    records[slot + 3] = String;
                    continue;
                }
                if ((kind == BranchIl.Call || kind == BranchIl.MemberCall) &&
                    RuntimeTypeTokens.LowerExactHandleGetter(image, layout, heaps, records, slot, clauses)) continue;
                if ((kind == BranchIl.Call || kind == BranchIl.MemberCall && records[slot + 3] != 0x73) &&
                    RuntimeTypeMetadata.IsTypeAssignableTo(image, heaps, layout, records[slot + 1], kind == BranchIl.Call))
                {
                    var helper = new[] { -1 };
                    bool callvirt = records[slot + 3] == (kind == BranchIl.Call ? 1 : 0x6f);
                    functions = reflection.TypeRelations.BindTo(bundle, objects, globals, reflection.GenericTypes,
                        records, slot, clauses, owners, arities, offsets, signatures, functions, helper, callvirt);
                    if (functions < 0) return functions;
                    if (helper[0] >= 0)
                    {
                        records[slot] = BranchIl.Call;
                        records[slot + 1] = helper[0];
                        records[slot + 3] = 0;
                        continue;
                    }
                }
                if (kind == BranchIl.Call && records[slot + 3] == 1 ||
                    kind == BranchIl.MemberCall && records[slot + 3] == 0x6f)
                {
                    if (RuntimeTypeMetadata.IsMakeGenericType(image, heaps, layout, records[slot + 1], kind == BranchIl.Call))
                    {
                        var literalArgument = new[] { -1 };
                        int open = RuntimeGenericTypes.OpenDefinition(bundle, objects, records, slot, clauses, literalArgument);
                        if (open >= 0)
                        {
                            var helper = new int[1];
                            functions = reflection.GenericTypes.Bind(bundle, objects, globals, open, literalArgument[0], owners, arities,
                                offsets, signatures, functions, helper);
                            if (functions < 0) return functions;
                            records[slot] = BranchIl.Call;
                            records[slot + 1] = helper[0];
                            records[slot + 3] = 0;
                            continue;
                        }
                    }
                    if (RuntimeTypeMetadata.IsTypeAssignableFrom(image, heaps, layout, records[slot + 1], kind == BranchIl.Call))
                    {
                        var argument = new[] { -1 };
                        int literalReceiver = RuntimeTypeRelations.LiteralReceiver(records, slot, clauses, argument);
                        if (literalReceiver >= 0)
                        {
                            var helper = new int[1];
                            functions = reflection.TypeRelations.Bind(bundle, objects, globals, literalReceiver, argument[0],
                                owners, arities, offsets, signatures, functions, helper);
                            if (functions < 0) return functions;
                            records[slot] = BranchIl.Call;
                            records[slot + 1] = helper[0];
                            records[slot + 3] = 0;
                            continue;
                        }
                    }
                }
                if (kind == BranchIl.LoadTypeToken)
                {
                    int explicitCall = ExactTypeInitialization.MatchCall(image, layout, heaps, records, slot, clauses);
                    if (explicitCall >= 0)
                    {
                        if (location.Length != 0) location[2] = explicitCall / BranchIl.Width;
                        var initializedType = new int[3];
                        int initializerRow = ExactTypeInitialization.Resolve(bundle, image, layout, heaps, owner,
                            records[slot + 1], context, objects, methodArguments, initializedType);
                        if (initializerRow < 0) return initializerRow;
                        int initializerFunction = -1;
                        if (initializerRow > 0)
                        {
                            var functionSlot = new int[1];
                            functions = initializers.Ensure(bundle, initializedType[0], initializedType[1], initializerRow, owners, rows, contexts,
                                bases, indices, arities, offsets, signatures, objects, globals, functions, functionSlot, initializedType[2]);
                            if (functions < 0) return functions;
                            initializerFunction = functionSlot[0];
                        }
                        ExactTypeInitialization.Rewrite(records, slot, explicitCall, initializerFunction);
                        slot = explicitCall;
                        continue;
                    }
                    int global = RuntimeTypeTokens.Bind(bundle, image, layout, heaps, owner, records[slot + 1],
                        globals, context, objects, methodArguments);
                    if (global < 0) return global;
                    records[slot + 1] = global;
                    continue;
                }
                if (kind == BranchIl.NewArray)
                {
                    int array = ArrayAllocations.Bind(bundle, image, layout, heaps, owner, context, methodArguments, objects, records, slot);
                    if (array < 0) return array;
                    continue;
                }
                if (kind == BranchIl.TestClass &&
                    RuntimeTypeMetadata.IsAssemblyDefinition(image, heaps, layout, records[slot + 1]))
                {
                    int entryMember = ReflectionMembers.CoreEntryAssemblyMember(image, heaps, layout, callerRow);
                    // #288: every Assembly-typed slot holds the canonical descriptor, which is the runtime's
                    // RuntimeAssembly, so `as RuntimeAssembly` is exactly the descriptor test. The Assembly base
                    // itself keeps its diagnostic.
                    bool runtimeAssembly = !RuntimeTypeMetadata.IsAssemblyDefinition(image, heaps, layout, records[slot + 1],
                        includeRuntimeAssembly: false);
                    if (entryMember == ReflectionMembers.EntryGetter || entryMember == ReflectionMembers.EntrySetter || runtimeAssembly)
                    {
                        int status = reflection.Bind(bundle, globals, literals, literalSize);
                        if (status < 0) return status;
                        records[slot + 1] = RuntimeTypeMetadata.Assembly;
                        if (runtimeAssembly && reflection.RuntimeAssemblyTest[0] < 0)
                            CompileLocation.Set(reflection.RuntimeAssemblyTest, owner, callerRow, slot / BranchIl.Width);
                        continue;
                    }
                }
                if ((kind == BranchIl.CastClass || kind == BranchIl.TestClass) &&
                    RuntimeTypeMetadata.IsRuntimeTypeDefinition(image, heaps, layout, records[slot + 1]))
                {
                    records[slot + 1] = RuntimeTypeMetadata.Type;
                    continue;
                }
                if (kind == BranchIl.BoxValue || kind == BranchIl.UnboxValue || kind == BranchIl.UnboxAggregateAddress || kind == BranchIl.TestClass)
                {
                    int operand = records[slot + 1];
                    if (kind == BranchIl.BoxValue && (operand >> 24) == 0x1b)
                    {
                        // #232: `box !!0; isinst I` for a closed value type folds to its compile-time answer.
                        int folded = BoxInterfaceTests.TryFold(bundle, image, layout, heaps, owner, context, methodArguments,
                            objects, records, slot, clauses);
                        if (folded < 0) return folded;
                        if (folded > 0) continue;
                    }
                    if (kind == BranchIl.TestClass)
                    {
                        int tag = operand & 3;
                        int table = tag == 1 ? 1 : tag == 0 ? 2 : 0x1b;
                        operand = table << 24 | operand >> 2;
                    }
                    if (kind == BranchIl.TestClass || kind == BranchIl.UnboxValue)
                    {
                        // NullableBoxing: `isinst Nullable<T>` is `isinst T`; `unbox.any Nullable<T>` wraps `unbox.any T`.
                        int argument = NullableBoxing.Argument(bundle, image, layout, heaps, owner, operand, context,
                            objects, methodArguments);
                        if (argument < 0 && argument != -2) return argument;
                        if (argument != 0)
                        {
                            int nullable = ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps, owner,
                                operand & 0xffffff, context, objects, methodArguments);
                            if (nullable < 0) return nullable;
                            int inner = argument == -2 ? -2 : GenericScalar.IsScalar(argument) ? GenericScalar.Element(argument) :
                                ObjectLayouts.IsEnumKey(argument) ? BoxedEnums.Bind(bundle, objects, argument, globals) : -2;
                            if (inner < 0) return inner;
                            if (kind == BranchIl.UnboxValue && !NullableBoxing.HasFieldOrder(objects, nullable, inner)) return -2;
                            int scalarBox = PrimitiveBoxing.Layout(objects);
                            if (scalarBox < 0) return scalarBox;
                            records[slot] = kind == BranchIl.TestClass ? BranchIl.TestBox : BranchIl.UnboxNullableValue;
                            records[slot + 1] = inner;
                            records[slot + 3] = kind == BranchIl.TestClass ? scalarBox : nullable;
                            continue;
                        }
                    }
                    int element = PrimitiveBoxing.Element(bundle, image, layout, heaps,
                        owner, operand, context, methodArguments, objects);
                    if (element > 0)
                    {
                        if (kind == BranchIl.UnboxAggregateAddress) return -2;
                        int boxing = PrimitiveBoxing.Layout(objects);
                        if (boxing < 0) return boxing;
                        if (kind == BranchIl.TestClass) records[slot] = BranchIl.TestBox;
                        records[slot + 1] = element;
                        records[slot + 3] = boxing;
                        continue;
                    }
                    if (element != -2) return element;
                    // Platform reflection descriptors use their own representation.
                    // Keep their cast diagnostic before probing for a value layout.
                    if (kind == BranchIl.TestClass &&
                        RuntimeTypeMetadata.RequiresReflectionCast(image, heaps, layout, records[slot + 1])) return -2;
                    int type = AggregateBoxing.ValueIdentity(bundle, image, layout, heaps, owner, operand, context, methodArguments, objects);
                    if (type < 0 && type != -2) return type;
                    if (kind == BranchIl.BoxValue && (operand >> 24) == 0x1b)
                    {
                        if ((ObjectLayouts.IsEnumKey(type) || ObjectLayouts.IsValueType(objects, type) &&
                            !ObjectLayouts.IsNullableValueType(objects, type) && !ObjectLayouts.IsByRefLikeValue(objects, type)) &&
                            BoxNullTests.TryFoldBoxNullTest(records, slot, clauses))
                            continue;
                        if (IsObjectReference(type) && !ObjectLayouts.IsValueType(objects, type))
                        {
                            // A closed reference T is already a CLR object. box T widens it and preserves identity.
                            // The result is still typed T, so `box !T; callvirt Base::M` under a class
                            // constraint (decision 0137) passes the receiver check.
                            records[slot] = BranchIl.WidenReference;
                            records[slot + 1] = type;
                            records[slot + 3] = type;
                            continue;
                        }
                    }
                    if (ObjectLayouts.IsEnumKey(type))
                    {
                        if (kind == BranchIl.UnboxAggregateAddress) return -2;
                        int tag = BoxedEnums.Bind(bundle, objects, type, globals);
                        if (tag < 0) return tag;
                        if (kind == BranchIl.BoxValue)
                        {
                            // Stage 900: a boxed enum may reach Object.ToString; its formatter formats it there.
                            int formatter = reflection.EnumFormatters.Register(bundle, objects, type, tag, globals, literals, literalSize);
                            if (formatter < 0) return formatter;
                        }
                        int box = PrimitiveBoxing.Layout(objects);
                        if (box < 0) return box;
                        if (kind == BranchIl.TestClass) records[slot] = BranchIl.TestBox;
                        records[slot + 1] = tag;
                        records[slot + 3] = box;
                        continue;
                    }
                    if (ObjectLayouts.IsValueType(objects, type))
                    {
                        if (kind == BranchIl.BoxValue && ObjectLayouts.IsNullableValueType(objects, type) &&
                            BoxNullTests.TryFoldNullableBoxNullTest(objects, type, records, slot, clauses))
                            continue;
                        if (ObjectLayouts.IsNullableValueType(objects, type) || ObjectLayouts.IsByRefLikeValue(objects, type)) return -2;
                        int box = AggregateBoxing.Layout(objects);
                        if (box < 0) return box;
                        int descriptor = RuntimeTypeTokens.BindLayout(bundle, objects, type, globals);
                        if (descriptor < 0) return descriptor;
                        if (kind != BranchIl.UnboxAggregateAddress)
                            records[slot] = kind == BranchIl.BoxValue ? BranchIl.BoxAggregate :
                                kind == BranchIl.UnboxValue ? BranchIl.UnboxAggregate : BranchIl.TestAggregateBox;
                        records[slot + 1] = type;
                        records[slot + 3] = descriptor;
                        continue;
                    }
                    if (kind == BranchIl.UnboxValue && (operand >> 24) == 0x1b && IsObjectReference(type))
                    {
                        // For a closed reference T, unbox.any T has castclass
                        // semantics, including identity, null and InvalidCastException.
                        if (type == ObjectReference)
                        {
                            records[slot] = BranchIl.WidenReference;
                            records[slot + 1] = type;
                            continue;
                        }
                        kind = BranchIl.CastClass;
                        records[slot] = kind;
                        records[slot + 1] = ((operand & 0xffffff) << 2) | 2; // TypeSpec coded index
                    }
                    else if (kind != BranchIl.TestClass) return -2;
                }
                if ((kind == BranchIl.ArrayGet || kind == BranchIl.ArraySet) && records[slot + 3] != 0)
                {
                    int token = records[slot + 3], table = token >> 24;
                    if (table != 1 && table != 2 && table != 0x1b) return -2;
                    int coded = (token & 0xffffff) << 2 | (table == 1 ? 1 : table == 2 ? 0 : 2);
                    int primitive = table == 0x1b ? -2 : ArrayTypeRefs.PrimitiveElement(image, heaps, layout, coded);
                    int type = primitive > 0 ? GenericScalar.Key(primitive) :
                        ArrayAllocations.TokenIdentity(bundle, image, layout, heaps, owner, context, methodArguments, objects, coded);
                    if (type < 0) return type;
                    if (GenericScalar.IsScalar(type))
                    {
                        int opcode = PrimitiveArrayAccess(GenericScalar.Element(type), kind == BranchIl.ArrayGet);
                        if (opcode == 0) return -2;
                        records[slot + 1] = opcode;
                        records[slot + 3] = 0;
                        continue;
                    }
                    if (ObjectLayouts.IsEnumKey(type))
                    {
                        // Swarm G4 (#232, List<TEnum>.Add/get_Item, SZArrayHelper<TEnum>.get_Item): `ldelem/stelem T` with an enum T
                        // is the underlying integer's ldelem.*/stelem.*. The enum array keeps its own heap, whose storage
                        // EnumArrayStorage gives StackDepths and BranchWasm exactly as for the opcode forms.
                        int underlying = EnumElement(ObjectLayouts.SignatureStorage(objects, type));
                        int enumOpcode = underlying == 0 ? 0 : PrimitiveArrayAccess(underlying, kind == BranchIl.ArrayGet);
                        if (enumOpcode == 0) return -2;
                        records[slot + 1] = enumOpcode;
                        records[slot + 3] = 0;
                        continue;
                    }
                    if (!ObjectLayouts.IsValueType(objects, type) && !IsObjectReference(type))
                        return -2;
                    int vector = ObjectLayouts.RegisterArray(objects, type);
                    if (vector < 0) return vector;
                    records[slot + 1] = vector;
                    records[slot + 3] = type;
                    continue;
                }
                if (kind == BranchIl.ObjectElementAddress || kind == BranchIl.LoadObjectIndirect || kind == BranchIl.StoreObjectIndirect)
                {
                    if (kind == BranchIl.ObjectElementAddress && records[slot + 3] == BranchIl.BoundObjectElement)
                        continue;
                    if (kind == BranchIl.ObjectElementAddress)
                    {
                        int coded = records[slot + 1];
                        int primitive = ArrayTypeRefs.PrimitiveElement(image, heaps, layout, coded);
                        // int/uint and long/ulong elements share the Int32 and Int64 managed cells
                        // (signedness belongs to the loads and stores through the address).
                        if (primitive >= 8 && primitive <= 11)
                        {
                            records[slot + 1] = primitive <= 9 ? Ints : Longs;
                            continue;
                        }
                        // IntPtr[] and UIntPtr[] elements (ScreenDcCache's Interlocked.Exchange(ref s_items[i], 0)) share
                        // the native-word vector; the location admits ldind.i/stind.i, as a native int local's cell does.
                        if (primitive == 0x18 || primitive == 0x19)
                        {
                            records[slot + 1] = NativeVector;
                            continue;
                        }
                        // byte[] elements use the packed byte location. Decision 0105: so do bool[]
                        // elements. The location admits only ldind.u1 and stind.i1, which are the CLR's
                        // bool& accesses, and the element is the same byte either way. sbyte[] needs
                        // ldind.i1 sign extension, so it stays diagnosed.
                        if (primitive == 5 || primitive == 2)
                        {
                            records[slot + 1] = Bytes;
                            continue;
                        }
                        // Decision 0194: char[] and ushort[] elements share the Chars vector. Their location is
                        // the CharacterLocation cell, which admits only ldind.u2 and stind.i2, so a read
                        // zero-extends as the CLR's char&/ushort& loads do. short[] needs ldind.i2 sign
                        // extension through the same vector, so it stays diagnosed.
                        if (primitive == 3 || primitive == 7)
                        {
                            records[slot + 1] = Chars;
                            continue;
                        }
                        int type = ArrayAllocations.TokenIdentity(bundle, image, layout, heaps, owner, context, methodArguments, objects, coded);
                        if (ObjectLayouts.IsValueType(objects, type) && !ObjectLayouts.IsExplicitValue(objects, type))
                        {
                            int vector = ObjectLayouts.RegisterArray(objects, type);
                            if (vector < 0) return vector;
                            records[slot + 1] = vector;
                            records[slot + 3] = type;
                            continue;
                        }
                        // Lane A (Stage 795, #232 row #2672): `[readonly.] ldelema T; args; constrained. T callvirt M` with
                        // a reference T dereferences the element at the call (ECMA-335 III.2.1). The arguments between
                        // are loads and boxes that cannot change the array, so the address folds to ldelem T, as
                        // ConstrainedReferenceCalls folds a local's address (ObjectEqualityComparer<T>.IndexOf).
                        if (type > 0 && IsObjectReference(type) && !ObjectLayouts.IsValueType(objects, type) &&
                            !ObjectLayouts.IsEnumKey(type))
                        {
                            int exchangeVector = ObjectLayouts.FindArray(objects, type);
                            if (exchangeVector > 0 && ElementCompareExchange.Lower(bundle, image, layout, heaps, owner, context, objects, methodArguments,
                                records, slot, exchangeVector, type, clauses) != 0) continue;
                            int folded = ConstrainedReferenceCalls.Lower(bundle, image, layout, heaps, owner, context,
                                objects, methodArguments, records, slot, type, clauses, bases[owner + 1] - bases[owner]);
                            if (folded < 0) return folded;
                            if (folded > 0)
                            {
                                int vector = ObjectLayouts.RegisterArray(objects, type);
                                if (vector < 0) return vector;
                                records[slot] = BranchIl.ArrayGet;
                                records[slot + 1] = vector;
                                records[slot + 3] = type;
                                continue;
                            }
                        }
                        // Lane C3b (#232): `ref keys[i]` on a T[] of a class T is an (owner, index) location over the T[]
                        // vector itself (ClassElementLocations).
                        if (type != ObjectReference && ClassElementLocations.IsElementClass(objects, type))
                        {
                            int vector = ObjectLayouts.RegisterArray(objects, type);
                            if (vector < 0) return vector;
                            records[slot + 1] = vector;
                            continue;
                        }
                        if (type != ObjectReference) return -2;
                    }
                    int array = ObjectLayouts.RegisterArray(objects, ObjectReference);
                    if (array < 0) return array;
                    records[slot + 1] = array;
                    continue;
                }
                if (kind == BranchIl.CastClass || kind == BranchIl.TestClass)
                {
                    // A descriptor is a Type on the CLR, even after widening to Object.
                    // These targets need reflection-aware casts before ordinary layout matching applies.
                    if (RuntimeTypeMetadata.RequiresReflectionCast(image, heaps, layout, records[slot + 1])) return -2;
                    int coded = records[slot + 1];
                    // Decision 0194: every CLR array is a Wasm array, never an instance of the System.Array
                    // class layout, so a heap test against that class would reject every array (a silent
                    // `is Array` == false). Arrays are not assignable to Array-typed slots either, so the
                    // cast stays diagnosed until Array-typed values get an array-aware representation.
                    if (SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Array")) return -2;
                    int type = (coded & 3) == 2
                        ? ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps, owner,
                            coded >> 2, context, objects, methodArguments)
                        : PlatformTypeReferences.IsString(image, heaps, layout, coded) ? String :
                            BundleLayouts.RegisterReference(bundle, image, layout, heaps, owner, coded, objects);
                    if (type < 0) return type;
                    // #232 (Stage 787): castclass/isinst to object, as `isinst !0` with T = object in
                    // EqualityComparer<object>'s IEqualityComparer.Equals: every reference is an object, so the result is
                    // the operand itself (null stays null).
                    if (type == ObjectReference)
                    {
                        records[slot] = BranchIl.WidenReference;
                        records[slot + 1] = type;
                        continue;
                    }
                    // Decision 0105: castclass/isinst T[] for int/uint, long/ulong, float and double. The CLR
                    // treats int[] and uint[] (and long[] and ulong[]) as the same array type for casts, as
                    // their shared vector does. bool[]/byte[]/sbyte[] and char[]/short[]/ushort[] also share
                    // a vector but are not all cast-compatible on the CLR, so they stay diagnosed.
                    if (GenericScalar.IsVector(type))
                    {
                        int vector = GenericScalar.Storage(type);
                        if (vector != Ints && vector != Longs && vector != Singles && vector != Doubles) return -2;
                        type = vector;
                    }
                    if (ObjectLayouts.IsValueType(objects, type)) return -2;
                    if (type == EventHandlerReference || DelegateShapes.IsKey(type))
                    {
                        records[slot] = BranchIl.CastHandler;
                        records[slot + 1] = type;
                        records[slot + 3] = kind == BranchIl.TestClass ? 1 : 0;
                        continue;
                    }
                    else if (ObjectLayouts.IsInterface(objects, type))
                    {
                        int bound = reflection.InterfaceTests.Bind(bundle, objects, type);
                        if (bound == RuntimeInterfaceTests.RequiresExactStackType)
                        {
                            if (kind != BranchIl.CastClass) return -2;
                            records[slot + 3] = ReferenceCastWasm.ProvenInterface;
                        }
                        else
                        {
                            if (bound < 0) return bound;
                            records[slot + 3] = ReferenceCastWasm.CheckedInterface;
                        }
                    }
                    else if (type == EventArgsReference)
                        records[slot + 3] = ReferenceCastWasm.EventArgsTest; // decision 0217 (#232: InvokeMarshaledCallbackDo)
                    else if (IsUnsealedReferenceVector(objects, type))
                        records[slot + 3] = ReferenceCastWasm.CovariantVector; // Stage 794: exact vector, else trap
                    else if (type != String && type != Ints && type != Longs && type != Singles && type != Doubles &&
                        (type < ObjectLayouts.FirstClass || type - ObjectLayouts.FirstClass >= objects[0] ||
                        ObjectLayouts.ArrayElement(objects, type) != 0 && !IsSealedReferenceVector(objects, type))) return -2;
                    records[slot + 1] = type;
                    continue;
                }
                if (valueReceiver && (kind == BranchIl.Load || kind == BranchIl.Store) && records[slot + 1] == 0)
                {
                    // starg.0 would replace the address itself.
                    if (kind == BranchIl.Store) return -2;
                    if (valueConstructor)
                    {
                        int inline = InlineObjectAddresses.BindConstructorStore(bundle, image, layout, heaps, owner,
                            context, methodArguments, records, slot, frame[0], objects, clauses);
                        if (inline < 0) return inline;
                        if (inline != 0) continue;
                    }
                    // A traced receiver is already a real managed byref.
                    // Keep it on the evaluation stack for ordinary field operations and calls.
                    if (IsValueLocation(callerReceiver))
                    {
                        // #232 (G1b, Stage 699): `this._union.PackedColor.Extract()`, a field chain with no projection, read as values.
                        int chain = records[slot + 2] * BranchIl.Width;
                        if (chain < records.Length && records[chain] == BranchIl.FieldAddress &&
                            ValueOperands.FieldChainCall(image, layout, heaps, records, chain, clauses, owner, objects)) continue;
                        int reset = ValueOperands.BindReceiverInitialization(bundle, image, layout, heaps, owner,
                            records, slot, callerReceiver, objects, clauses, context, methodArguments);
                        if (reset < 0) return reset;
                        continue;
                    }
                    if (valueConstructor && !ObjectLayouts.IsExplicitValue(objects, frame[0]))
                    {
                        // Stage 694: a value constructor calling its own property setter (CsWin32's RegionScope:
                        // `Region = ...`) passes `this` to a method that writes it, which decision 0049's snapshot
                        // receiver cannot express. Lend the whole value as a cell to that one direct call, outside any
                        // protected region, as Stage 690 lends a field; the call's cell becomes the constructor's value.
                        int lending = NativeFrameWasm.ConstructorFieldCall(image, layout, heaps, bases[owner + 1] - bases[owner],
                            records, slot, clauses);
                        if (lending >= 0 && (records[lending] == BranchIl.Call && records[lending + 3] == 0 &&
                            IsOwnSetter(image, layout, heaps, records[lending + 1], callerRow) ||
                            records[lending] == BranchIl.MemberCall && records[lending + 3] == 0x28 &&
                            IsOwnGenericSetter(image, layout, heaps, records[lending + 1], callerRow)))
                        {
                            records[slot] = BranchIl.BorrowConstructorThis;
                            records[slot + 1] = lending / BranchIl.Width + 1;
                            records[slot + 3] = frame[0];
                            continue;
                        }
                    }
                    int lowered = ValueOperands.LowerReceiver(bundle, image, layout, heaps,
                        owner, bases[owner + 1] - bases[owner], records, slot, frame, objects, clauses, readOnlyReceiver, context, methodArguments);
                    if (lowered == -2 && valueConstructor)
                        records[slot] = BranchIl.LoadConstructorAddress;
                    else if (lowered < 0)
                        return ManagedObjectCopy(records, slot, location, lowered);
                    continue;
                }
                if (kind == BranchIl.JoinStringSpans)
                {
                    // #232: CoreStringJoin's record takes the String.Empty literal it may return.
                    int empty = StringLiterals.Empty(globals);
                    if (empty < 0) return empty;
                    records[slot + 1] = empty;
                    continue;
                }
                if (kind == BranchIl.FrameAddress)
                {
                    // The value-type this argument is already a managed address.
                    // ldarga.0 would instead take the address of that argument slot.
                    if (valueReceiver && records[slot + 1] == 0) return -2;
                    int local = records[slot + 1];
                    int type = frame[local];
                    int next = records[slot + 2] * BranchIl.Width;
                    // #232: ldloca x; initobj T on a primitive local is `x = default(T)` (generic CoreLib code).
                    int scalarDefault = ScalarDefaults.Fold(bundle, image, layout, heaps, owner, records, slot, type, objects,
                        clauses, context, methodArguments);
                    if (scalarDefault != 0)
                    {
                        if (scalarDefault < 0) return scalarDefault;
                        continue;
                    }
                    if (type == I32 && PrimitiveHashCalls.LowerFrame(bundle, image, layout, heaps, owner,
                        context, methodArguments, objects, records, clauses, slot)) continue;
                    if (EnumBoxedEquals.Lower(bundle, image, layout, heaps, owner, context, methodArguments, objects,
                        records, clauses, slot)) continue;
                    // #326: ldloca x; call {Int32,UInt32,Int64,UInt64}::ToString() formats the loaded value.
                    if ((type == I32 || type == I64 || IsNarrow(type)) &&
                        PrimitiveFormatting.FoldValueReceiver(image, heaps, layout, records, next, clauses, type))
                    {
                        records[slot] = BranchIl.Load;
                        continue;
                    }
                    int enumFormatting = EnumFormatting.LowerFrame(bundle, image, layout, heaps, owner,
                        context, methodArguments, objects, records, clauses, slot, type, globals, literals, literalSize);
                    if (enumFormatting != 0)
                    {
                        if (enumFormatting < 0) return enumFormatting;
                        continue;
                    }
                    if (IsObjectReference(type) && !ObjectLayouts.IsValueType(objects, type))
                    {
                        int constrained = ConstrainedReferenceCalls.Lower(bundle, image, layout, heaps, owner, context,
                            objects, methodArguments, records, slot, type, clauses, bases[owner + 1] - bases[owner]);
                        if (constrained != 0)
                        {
                            if (constrained < 0) return constrained;
                            continue;
                        }
                    }
                    int singleSpan = type == ObjectReference ? ObjectSpan :
                        // Swarm G1 (#329): a char parameter too (String.Split(char separator, ...) builds
                        // `new ReadOnlySpan<char>(ref separator)`). Its cell starts as the argument, and every
                        // later ldarg/starg uses the cell, so the view and the parameter stay one location.
                        type == Character ? CharacterSpan : 0;
                    if (singleSpan != 0 && next < records.Length &&
                        records[next] == BranchIl.MemberCall && records[next + 3] == 0x73 &&
                        !ValueOperands.Entry(records, next / BranchIl.Width, clauses) &&
                        SpanMetadata.IsSingleElementConstructor(bundle, image, layout, heaps, owner,
                            records[next + 1], context, methodArguments, objects, singleSpan))
                    {
                        if (singleSpan == CharacterSpan &&
                            !CanOwnCharacterCell(frame, parameterCount, result, objects)) return -2;
                        int vector = singleSpan == CharacterSpan ? Chars : ObjectLayouts.RegisterArray(objects, ObjectReference);
                        if (vector < 0) return vector;
                        frameCells[local] = vector;
                        records[slot] = BranchIl.Nop;
                        records[next] = BranchIl.LoadSingleFrameSpan;
                        records[next + 1] = local;
                        records[next + 3] = singleSpan;
                        continue;
                    }
                    // A plain indirect write through a local alias updates the
                    // same cell as stloc. Neither the address nor an alias escapes.
                    if (type == Character && local >= parameterCount &&
                        FoldCharacterLocalStore(records, clauses, slot, next, local, frame)) continue;
                    // A bool local, or (#232 G1b) a bool parameter, whose cell starts as the argument.
                    bool booleanSlot = type == I32 && (local >= parameterCount
                        ? localElements[local - parameterCount] == SignatureReader.Boolean
                        : ManagedReferenceSignatures.IsBooleanParameter(image, layout, heaps, callerRow, local, context, objects, methodArguments));
                    if (booleanSlot && next < records.Length &&
                        (records[next] == BranchIl.MemberCall && records[next + 3] == 0x28 ||
                            records[next] == BranchIl.Call && records[next + 3] == 0) &&
                        !ValueOperands.Entry(records, next / BranchIl.Width, clauses) &&
                        MonitorWasm.TakesFlag(MonitorMetadata.Identify(image, heaps, layout, records[next + 1],
                            records[next] == BranchIl.MemberCall)))
                    {
                        // The call consumes this address. Emission updates the
                        // same Boolean cell if another managed use takes its address.
                        int takenMember = MonitorMetadata.Identify(image, heaps, layout, records[next + 1], records[next] == BranchIl.MemberCall);
                        records[slot] = BranchIl.Nop;
                        records[next] = BranchIl.Monitor;
                        records[next + 1] = local + 1;
                        if (takenMember != MonitorMetadata.EnterTaken) records[next + 3] = MonitorWasm.FirstMember + takenMember;
                        hostUse[0] = hostUse[0] | WasmImports.Monitor;
                        continue;
                    }
                    int referenceLocation = LocationFromIdentity(objects, type);
                    bool characterSlot = type == Character && local >= parameterCount;
                    if (characterSlot && !CanOwnCharacterCell(frame, parameterCount, result, objects)) return -2;
                    // #401: a managed reference to a ushort/short local or parameter, or to a 16-bit
                    // enum such as CalendarData's CalendarId, shares one packed 16-bit cell with every
                    // ordinary access (a parameter cell starts as the argument). The callee's `ref`
                    // parameter has the same location type (ManagedReferenceSignatures.Packed16Location).
                    int packed16 = type == Character ? 0 : ManagedReferenceSignatures.Packed16Location(
                        ObjectLayouts.IsEnumKey(type) ? ObjectLayouts.SignatureStorage(objects, type) : type);
                    // `&local` converted to a native pointer (ldloca; conv.u) is a native frame slot's
                    // job (NativeFrameWasm), not a managed reference.
                    bool nativeAddress = next < records.Length && records[next] == BranchIl.ConvertInteger &&
                        (records[next + 1] == 0xe0 || records[next + 1] == 0xd3);
                    if (packed16 != 0 && !nativeAddress)
                    {
                        frameCells[local] = Chars;
                        records[slot] = BranchIl.LoadFrameLocation;
                        records[slot + 3] = packed16;
                        continue;
                    }
                    // #232 (G1b): a bool or byte parameter's address (System.Value.Create<bool>'s
                    // Unsafe.As<T, bool>(ref Unsafe.AsRef(in value))) shares one byte cell with every ordinary
                    // access, as the 16-bit parameters above do; the cell starts as the argument. A byte local's
                    // address does the same (Byte.CreateTruncating<T>'s `out byte result`), its cell starting at zero.
                    if (type == Unsigned8 && !nativeAddress)
                    {
                        frameCells[local] = Bytes;
                        records[slot] = BranchIl.LoadFrameLocation;
                        // Stage 824: a generic local closed over bool (SignatureTypes records it as Boolean) is a
                        // BooleanLocation too, as a bool parameter's is.
                        records[slot + 3] = (local < parameterCount
                            ? ManagedReferenceSignatures.IsBooleanParameter(image, layout, heaps, callerRow, local, context, objects, methodArguments)
                            : localElements[local - parameterCount] == SignatureReader.Boolean) ? BooleanLocation : WritableByteLocation;
                        continue;
                    }
                    if (type == I32 || type == I64 || type == Native || characterSlot || IsReferenceLocation(referenceLocation))
                    {
                        // Every alias and ordinary local access share this
                        // cell. Character cells keep their packed i16 storage.
                        int vector = type == Native ? NativeVector : type == I64 ? Longs : type == I32 ? booleanSlot ? Bytes : Ints :
                            characterSlot ? Chars : ObjectLayouts.RegisterArray(objects, ObjectReference);
                        if (vector < 0) return vector;
                        frameCells[local] = vector;
                        records[slot] = BranchIl.LoadFrameLocation;
                        records[slot + 3] = type == Native ? NativeIntLocation :
                            type == I32 ? booleanSlot ? BooleanLocation : Int32Location : type == I64 ? Int64Location :
                            characterSlot ? CharacterLocation : referenceLocation;
                        continue;
                    }
                    if (IsSpan(type))
                    {
                        int span = SpanOperands.Bind(bundle, image, layout, heaps, owner, context, methodArguments,
                            records, slot, type, objects, clauses, frame, hostUse);
                        if (span < 0) return span;
                        if (span != 0) continue;
                        // Lane C3b (#232): a local's address SpanOperands has no lowering for, such as `ldloca s` passed to an
                        // `out`/`ref` span parameter (SpanReader.TryRead(count, out entries)). The span local moves into an
                        // object-vector cell for its whole frame, like a class-typed local: every load and store uses the
                        // cell, and its address is a span location. The verifier then admits only consumers of exactly
                        // that location type: a span& parameter of the same span type, or ldobj/stobj/initobj of it.
                        // Only a true local: a span parameter's address keeps its earlier diagnosis. CoreLib's own span
                        // locals keep it too: its `string.TryGetSpan(.., out ReadOnlySpan<char>)` callers would then lend
                        // read-only character locations to SpanHelpers.IndexOfChar, which reinterprets its `ref char` as
                        // `ref short` and cannot take one, turning it into a trap for String.Split as well (decision 0231).
                        int spanLocation = SpanLocationType(type);
                        if (spanLocation != 0 && !nativeAddress && local >= parameterCount && !IsCoreLibImage(image, heaps, layout))
                        {
                            int vector = ObjectLayouts.RegisterArray(objects, ObjectReference);
                            if (vector < 0) return vector;
                            frameCells[local] = vector;
                            records[slot] = BranchIl.LoadFrameLocation;
                            records[slot + 3] = spanLocation;
                            continue;
                        }
                    }
                    if (records[slot + 1] >= parameterCount)
                    {
                        int stable = InlineObjectAddresses.Bind(bundle, image, layout, heaps, owner, context,
                            methodArguments, records, slot, frame, inlineLocations, objects, clauses);
                        if (stable < 0) return stable;
                        if (stable != 0) continue;
                    }
                    int lowered = ValueOperands.LowerFrame(bundle, image, layout, heaps,
                        owner, bases[owner + 1] - bases[owner], records, slot, frame, objects, clauses, context, methodArguments);
                    // #232 (Claude, swarm G1; Stage 862): an explicit-layout local whose address escapes (Guid(string)'s
                    // `ref GuidResult`) also lives in a frame cell. Decision 0238 gives it location receivers.
                    if (lowered == -2 && ObjectLayouts.IsValueType(objects, type))
                    {
                        int locationType = ValueLocation(type);
                        frameCells[local] = locationType;
                        records[slot] = BranchIl.LoadFrameLocation;
                        records[slot + 3] = locationType;
                    }
                    else if (lowered == -2 && (type == F32 || type == F64) && !nativeAddress)
                    {
                        // A float& or double& to the local (`out float`, `ref double`): every alias and
                        // ordinary access share one cell holding the exact IEEE value.
                        frameCells[local] = type == F32 ? Singles : Doubles;
                        records[slot] = BranchIl.LoadFrameLocation;
                        records[slot + 3] = type == F32 ? SingleLocation : DoubleLocation;
                    }
                    else if (lowered < 0) return ManagedObjectCopy(records, slot, location, lowered);
                    continue;
                }
                if (kind == BranchIl.ConstrainedInstance)
                {
                    if (PrimitiveHashCalls.Identify(bundle, image, layout, heaps, owner, context, methodArguments, objects, records, slot) == 8)
                    {
                        records[slot] = BranchIl.LoadManagedCell;
                        records[slot + 1] = Ints;
                        records[slot + 3] = Int32Location;
                        continue;
                    }
                    int dereferenced = ConstrainedReferenceCalls.LowerDereference(bundle, image, layout, heaps, owner,
                        context, objects, methodArguments, records, slot, bases[owner + 1] - bases[owner], clauses);
                    if (dereferenced < 0) return dereferenced;
                    if (dereferenced > 0) continue;
                    var overrideSymbol = new int[4];
                    int receiver = ConstrainedValueCalls.Resolve(bundle, image, layout, heaps, owner,
                        records[slot + 1], records[slot + 3], context, methodArguments, objects, overrideSymbol);
                    if (receiver == -2 && overrideSymbol[3] != 0 && ConstrainedValueCalls.LowerDefaultBody(bundle, image, layout, heaps,
                        records, slot, bases[owner + 1] - bases[owner]) > 0)
                        continue;
                    if (receiver < 0) return receiver;
                    int targetOwner = overrideSymbol[0], row = overrideSymbol[1], overrideContext = overrideSymbol[2];
                    int function = Lookup(owners, rows, contexts, bases, indices, functions, targetOwner, row, overrideContext);
                    if (function < 0)
                    {
                        byte[] implementation = bundle.Get(targetOwner);
                        var targetLayout = new int[4];
                        var targetHeaps = new int[8];
                        if (CompressedTables.FindWithHeaps(implementation, targetLayout, targetHeaps) < 0) return -1;
                        functions = Register(bundle, implementation, targetLayout, targetHeaps, targetOwner, row, overrideContext,
                            owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions,
                            allowVirtual: true, receiverOverride: IsValueLocation(receiver) ? LocatedValue(receiver) : receiver);
                        if (functions < 0) return functions;
                        function = functions - 1;
                    }
                    if (signatures[offsets[function] + 1] != receiver) return -2;
                    records[slot] = BranchIl.Call;
                    records[slot + 1] = function;
                    records[slot + 3] = 0;
                    continue;
                }
                if (kind == BranchIl.ConstrainedStatic)
                {
                    var symbol = new int[3];
                    int member = records[slot + 3];
                    int[] genericTypes = null;
                    if ((uint)member >> 24 == 0x2b)
                    {
                        // Decision 0156: a generic static virtual method, such as
                        // `constrained. TInteger call INumberBase<TInteger>::CreateTruncating<uint>`.
                        // The slot is the MethodSpec's target; its type arguments close over the caller.
                        var specCounts = new int[45];
                        if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], specCounts) < 0) return -1;
                        var spec = new int[MethodSpecifications.Width];
                        int specStatus = MethodSpecifications.Read(image, heaps, layout, specCounts, member & 0xffffff, spec);
                        if (specStatus < 0) return specStatus;
                        genericTypes = new int[spec[MethodSpecifications.Arity]];
                        specStatus = MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner,
                            context, objects, methodArguments, spec, genericTypes);
                        if (specStatus < 0) return specStatus;
                        int specTarget = spec[MethodSpecifications.Target];
                        member = ((specTarget & 1) == 0 ? 0x06000000 : 0x0a000000) | (specTarget >> 1);
                    }
                    int status = StaticInterfaceSlots.Resolve(bundle, image, layout, heaps, owner, records[slot + 1],
                        member, context, methodArguments, objects, symbol, genericTypes);
                    if (status < 0) return status;
                    int targetOwner = symbol[0], row = symbol[1], targetContext = symbol[2];
                    if (genericTypes != null)
                    {
                        byte[] genericImage = bundle.Get(targetOwner);
                        var genericLayout = new int[4];
                        var genericHeaps = new int[8];
                        if (CompressedTables.FindWithHeaps(genericImage, genericLayout, genericHeaps) < 0) return -1;
                        var deferred = new int[8];
                        var constructors = new int[genericTypes.Length];
                        int constraints = GenericParameters.Check(genericImage, genericHeaps, genericLayout, row,
                            genericTypes, objects, deferred, method: true, constructors: constructors);
                        if (constraints < 0) return constraints;
                        int constructed = GenericConstructorConstraints.Check(bundle, objects, genericTypes, constructors);
                        if (constructed < 0) return constructed;
                        if (constraints != 0)
                        {
                            constraints = BundleConstraints.Check(bundle, genericImage, genericLayout, genericHeaps,
                                targetOwner, objects, genericTypes, deferred, method: true, context: targetContext);
                            if (constraints < 0) return constraints;
                        }
                        int instance = instantiations.Find(owners, rows, contexts, functions, targetOwner, row, targetContext, genericTypes);
                        if (instance < 0)
                        {
                            functions = Register(bundle, genericImage, genericLayout, genericHeaps, targetOwner, row, targetContext,
                                owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions,
                                allowVirtual: true, methodArguments: genericTypes);
                            if (functions < 0) return functions;
                            instance = functions - 1;
                            // Reserve before decoding the body so self-recursion reuses the slot.
                            instantiations.Record(instance, owners.Length, genericTypes);
                        }
                        records[slot] = BranchIl.Call;
                        records[slot + 1] = instance;
                        records[slot + 3] = 0;
                        continue;
                    }
                    if (parameterCount == 0 && result == Native)
                    {
                        int pointer = StaticRvaPointers.Lower(bundle, image, layout, heaps, owner, context, methodArguments,
                            objects, records, clauses, slot, targetOwner, row, targetContext, addressedFields, globals, literals, literalSize);
                        if (pointer < 0) return pointer;
                        if (pointer > 0) continue;
                    }
                    int function = Lookup(owners, rows, contexts, bases, indices, functions, targetOwner, row, targetContext);
                    if (function < 0)
                    {
                        byte[] implementationImage = bundle.Get(targetOwner);
                        var targetLayout = new int[4];
                        var targetHeaps = new int[8];
                        if (CompressedTables.FindWithHeaps(implementationImage, targetLayout, targetHeaps) < 0) return -1;
                        // A static virtual default body (decision 0156) is itself flagged virtual; it
                        // is called directly here, with the closed interface as its context.
                        functions = Register(bundle, implementationImage, targetLayout, targetHeaps, targetOwner, row, targetContext,
                            owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions, allowVirtual: true);
                        if (functions < 0) return functions;
                        function = functions - 1;
                    }
                    records[slot] = BranchIl.Call;
                    records[slot + 1] = function;
                    records[slot + 3] = 0;
                    continue;
                }
                if (kind == BranchIl.MethodSpecCall)
                {
                    bool checkReceiver = (records[slot + 3] & BranchIl.MethodSpecCallvirt) != 0;
                    var counts = new int[45];
                    if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return -1;
                    var spec = new int[MethodSpecifications.Width];
                    int status = MethodSpecifications.Read(image, heaps, layout, counts, records[slot + 1], spec);
                    if (status < 0) return status;
                    if (!checkReceiver)
                    {
                        int createdSpan = FactorySpans.LocationSpanType(bundle, image, layout, heaps, counts, owner, context,
                            methodArguments, objects, records[slot + 1]);
                        if (createdSpan != 0)
                        {
                            // Lane D (#232, Stage 892): MemoryMarshal.CreateSpan<T>/CreateReadOnlySpan<T>(ref T, int) is exactly
                            // `new Span<T>(ref reference, length)`, so it lowers to that constructor's LocationAsSpan. Typing
                            // then admits a native address as the reference (a fixed buffer reached through a linear-memory
                            // receiver, CsWin32's __char_32.AsSpan), which becomes the Span<T>(void*, int) native view.
                            records[slot] = BranchIl.LocationAsSpan;
                            records[slot + 1] = createdSpan;
                            records[slot + 3] = 0;
                            hostUse[0] = hostUse[0] | WasmImports.NativeCharacterViews;
                            continue;
                        }
                        if (Vector128Operations.IsWordExtraction(image, layout, heaps, spec, methodArguments))
                        {
                            int previous = RuntimeTypeRelations.Previous(records, slot, clauses);
                            if (previous < 0 || records[previous] != BranchIl.Constant ||
                                (uint)records[previous + 1] >= 8 ||
                                !Vector128Layouts.ProvesWordStorage(bundle)) return -2;
                            records[slot] = BranchIl.Vector128WordCall;
                            records[slot + 1] = Vector128Operations.ExtractLane;
                            records[slot + 3] = records[previous + 1];
                            continue;
                        }
                        if (arrayEnumerator && spec[MethodSpecifications.Arity] == 1 &&
                            SzArrayEnumeration.IsArrayCast(image, layout, heaps, counts, spec[MethodSpecifications.Target]))
                        {
                            var cast = new int[1];
                            status = MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner,
                                context, objects, methodArguments, spec, cast);
                            if (status < 0) return status;
                            if (cast[0] != callerReceiver || slot < BranchIl.Width ||
                                records[slot - BranchIl.Width] != BranchIl.Load || records[slot - BranchIl.Width + 1] != 0 ||
                                ValueOperands.Entry(records, slot / BranchIl.Width, clauses)) return -2;
                            records[slot] = BranchIl.Nop;
                            continue;
                        }
                        if (spec[MethodSpecifications.Arity] == 1 &&
                            (SzArrayEnumeration.IsArrayCast(image, layout, heaps, counts, spec[MethodSpecifications.Target]) ||
                            SzArrayEnumeration.IsUnsafeAsReference(image, layout, heaps, counts, spec[MethodSpecifications.Target])))
                        {
                            // Decision 0218: Unsafe.As<T>(object) with a reference T (SharedArrayPool<T>.Rent reads T[]
                            // back from its Array-typed slot) re-types the reference without a CLI check.
                            var reinterpreted = new int[1];
                            status = MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner,
                                context, objects, methodArguments, spec, reinterpreted);
                            if (status < 0) return status;
                            int retyped = reinterpreted[0];
                            // A closed T[] over a primitive is its storage vector (as castclass T[] resolves it); a
                            // reinterpretation needs no CLI distinction, so every primitive vector qualifies.
                            if (GenericScalar.IsVector(retyped)) retyped = GenericScalar.Storage(retyped);
                            if (IsObjectReference(retyped) && !ObjectLayouts.IsValueType(objects, retyped) &&
                                !ObjectLayouts.IsEnumKey(retyped) && retyped != EventArgsReference && retyped != EventHandlerReference &&
                                !DelegateShapes.IsKey(retyped) && !RuntimeTypeMetadata.IsReference(retyped))
                            {
                                records[slot] = BranchIl.CastClass;
                                records[slot + 1] = retyped;
                                records[slot + 3] = ReferenceCastWasm.Reinterpret;
                                continue;
                            }
                        }
                        int addressIntrinsic = NativeAddressIntrinsics.Identify(image, layout, heaps, counts, spec);
                        if (addressIntrinsic != 0)
                        {
                            var element = new int[1];
                            status = MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner,
                                context, objects, methodArguments, spec, element);
                            if (status < 0) return status;
                            int reference = ManagedReferenceSignatures.ElementLocation(objects, element[0]);
                            if (addressIntrinsic == BranchIl.NullManagedLocation && reference == 0) return -2;
                            records[slot] = addressIntrinsic;
                            records[slot + 3] = reference;
                            continue;
                        }
                        if (spec[MethodSpecifications.Arity] == 2 &&
                            ExactManagedReads.IsPlatformAs(image, heaps, layout, counts, spec[MethodSpecifications.Target]))
                        {
                            var elements = new int[2];
                            status = MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner,
                                context, objects, methodArguments, spec, elements);
                            if (status < 0) return status;
                            int sourceLocation = ManagedReferenceSignatures.ElementLocation(objects, elements[0]);
                            int targetLocation = ManagedReferenceSignatures.ElementLocation(objects, elements[1]);
                            if (IsPacked16Location(sourceLocation) && IsPacked16Location(targetLocation))
                            {
                                records[slot] = BranchIl.ReinterpretManagedLocation;
                                records[slot + 1] = sourceLocation;
                                records[slot + 3] = targetLocation;
                                continue;
                            }
                            int alias = BooleanStorageAliases.Lower(bundle, owner, objects, elements[0], elements[1], records, slot, clauses);
                            if (alias < 0) return alias;
                            if (alias > 0) continue;
                        }
                        int comparison = spec[MethodSpecifications.Arity] == 1
                            ? SpanMetadata.ReadOnlySpanComparison(image, layout, heaps, counts, spec[MethodSpecifications.Target]) : 0;
                        if (comparison != 0)
                        {
                            var compared = new int[1];
                            status = MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner,
                                context, objects, methodArguments, spec, compared);
                            if (status < 0) return status;
                            if (compared[0] == GenericScalar.Key(3))
                            {
                                records[slot] = BranchIl.CompareCharacterSpans; // #273
                                records[slot + 1] = comparison - 1;
                                records[slot + 3] = 0;
                                continue;
                            }
                        }
                        if (spec[MethodSpecifications.Arity] == 1 &&
                            SpanMetadata.IsArrayTailAsSpan(image, layout, heaps, counts, spec[MethodSpecifications.Target]))
                        {
                            // #232: MemoryExtensions.AsSpan<T>(T[], int) for char, byte/bool and Int32 (ArrayTailSpan).
                            var tailElement = new int[1];
                            status = MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner,
                                context, objects, methodArguments, spec, tailElement);
                            if (status < 0) return status;
                            int tailSpan = tailElement[0] == GenericScalar.Key(3) ? WritableCharacterSpan :
                                tailElement[0] == GenericScalar.Key(5) || tailElement[0] == GenericScalar.Key(2) ? WritableByteSpan :
                                tailElement[0] == GenericScalar.Key(8) || tailElement[0] == GenericScalar.Key(9) ? WritableInt32Span : 0;
                            if (tailSpan != 0)
                            {
                                records[slot] = BranchIl.ArrayTailSpan;
                                records[slot + 1] = tailSpan;
                                records[slot + 3] = 0;
                                continue;
                            }
                        }
                        int integerWriter = spec[MethodSpecifications.Arity] == 1
                            ? IntegerSpanFormatting.Identify(image, layout, heaps, counts, spec) : 0;
                        if (integerWriter != 0)
                        {
                            var character = new int[1];
                            status = MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner,
                                context, objects, methodArguments, spec, character);
                            if (status < 0) return status;
                            // #232: the UTF-16 digit writers only; TChar = byte keeps its body.
                            if (character[0] == GenericScalar.Key(3))
                            {
                                bool padded = integerWriter >= IntegerSpanFormatting.PaddedDecimalWriter;
                                bool hex = !padded && integerWriter >= IntegerSpanFormatting.HexWriter;
                                records[slot] = hex ? BranchIl.FormatHexIntoSpan : BranchIl.FormatDecimalIntoSpan;
                                records[slot + 1] = integerWriter - (padded ? IntegerSpanFormatting.PaddedDecimalWriter :
                                    hex ? IntegerSpanFormatting.HexWriter : IntegerSpanFormatting.DecimalWriter);
                                records[slot + 3] = padded ? IntegerSpanFormatting.Padded : 0;
                                continue;
                            }
                        }
                        int searchArity = spec[MethodSpecifications.Arity] == 1
                            ? SpanMetadata.ReadOnlySearchArity(image, layout, heaps, counts, spec[MethodSpecifications.Target]) : 0;
                        if (searchArity != 0)
                        {
                            var element = new int[1];
                            status = MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner,
                                context, objects, methodArguments, spec, element);
                            if (status < 0) return status;
                            if (element[0] == GenericScalar.Key(3))
                            {
                                records[slot] = BranchIl.FindCharacterInSpan;
                                records[slot + 1] = searchArity & ~SpanMetadata.SearchModes;
                                records[slot + 3] = SpanMetadata.SearchMode(searchArity); // #273: CharacterSpanSearchWasm mode
                                continue;
                            }
                        }
                        if (ReadOnlySpanCasts.IsCharToInt16(image, layout, heaps, counts, spec))
                        {
                            records[slot] = BranchIl.SpanAsReadOnly;
                            records[slot + 3] = ReadOnlyInt16Span;
                            continue;
                        }
                        // CoreLib's Unsafe.As<char, byte>(ref c) feeding ReadUnaligned<uint> directly
                        // (Ordinal.EqualsIgnoreCase_Scalar's two-unit reads): the cast passes the character location
                        // through unchanged, and the read takes two units from it (#232 G1b).
                        if (UnsafeCalls.IsCharacterPairCast(image, layout, heaps, counts, spec, records, slot, clauses, methodArguments))
                        {
                            records[slot] = BranchIl.Nop;
                            records[slot + 1] = 0;
                            records[slot + 3] = 0;
                            continue;
                        }
                        int intrinsic = StaticByteIntrinsics.Identify(image, layout, heaps, counts, spec, methodArguments);
                        if (intrinsic == StaticByteIntrinsics.ReadUInt32)
                        {
                            records[slot] = BranchIl.ReadStaticUInt16;
                            records[slot + 3] = 4; // byte width
                            continue;
                        }
                        if (intrinsic == StaticByteIntrinsics.ReadInt16 || intrinsic == StaticByteIntrinsics.ReadUInt64 ||
                            intrinsic == StaticByteIntrinsics.ReadSingle || intrinsic == StaticByteIntrinsics.ReadDouble)
                        {
                            records[slot] = BranchIl.ReadStaticUInt16;
                            records[slot + 3] = intrinsic == StaticByteIntrinsics.ReadInt16 ? 6 : intrinsic == StaticByteIntrinsics.ReadUInt64 ? 8 :
                                intrinsic == StaticByteIntrinsics.ReadSingle ? 12 : 13; // Stage 840 widths
                            continue;
                        }
                        if (intrinsic == StaticByteIntrinsics.ReadNativeWord)
                        {
                            records[slot] = BranchIl.ReadStaticUInt16;
                            records[slot + 3] = 5; // 4 bytes, read as a native word
                            continue;
                        }
                        if (intrinsic == StaticByteIntrinsics.WriteUInt16 || intrinsic == StaticByteIntrinsics.WriteUInt32)
                        {
                            records[slot] = BranchIl.WriteUnalignedBytes;
                            records[slot + 3] = intrinsic == StaticByteIntrinsics.WriteUInt16 ? 2 : 4; // byte width
                            continue;
                        }
                        if (intrinsic == StaticByteIntrinsics.AddCharacterElements)
                        {
                            records[slot] = BranchIl.OffsetCharacterLocation;
                            records[slot + 3] = StaticByteIntrinsics.CharacterElementOffset;
                            continue;
                        }
                        if (intrinsic != 0)
                        {
                            if (intrinsic == BranchIl.OffsetCharacterLocation &&
                                !CharacterOffsetProof.IsAligned(records, slot, clauses, parameterCount)) return -2;
                            records[slot] = intrinsic;
                            continue;
                        }
                    }
                    int method = spec[MethodSpecifications.Target];
                    int row = method >> 1, targetOwner = owner, targetContext = 0;
                    byte[] targetImage = image;
                    int[] targetLayout = layout, targetHeaps = heaps;
                    if ((method & 1) != 0)
                    {
                        if (bundle.Length == 0 || (checkReceiver && !MemberHasThis(image, heaps, layout, row))) return -2;
                        if (callerType == 0) callerType = ObjectLayouts.Owner(image, heaps, layout, callerRow, false);
                        if (callerType < 0) return -1;
                        var symbol = new int[5];
                        status = AssemblyBundle.Resolve(bundle, image, layout, heaps, owner, row, checkReceiver ? 0x6f : 0x28, false, objects, symbol,
                            context, callerType, valueAddress: !checkReceiver, methodArity: spec[MethodSpecifications.Arity],
                            callerMethodArguments: methodArguments);
                        if (status < 0) return status;
                        targetOwner = symbol[0];
                        row = symbol[1];
                        targetContext = symbol[3];
                        targetImage = bundle.Get(targetOwner);
                        targetLayout = new int[4];
                        targetHeaps = new int[8];
                        if (CompressedTables.FindWithHeaps(targetImage, targetLayout, targetHeaps) < 0) return -1;
                    }
                    else
                    {
                        int targetType = ObjectLayouts.Owner(image, heaps, layout, row, false);
                        if (targetType < 0) return targetType;
                        if (context != 0 && targetType == ObjectLayouts.TypeDef(objects, context)) targetContext = context;
                    }
                    int methodFlags = MethodDefinitions.ReadColumn(targetImage, targetLayout, row, 2);
                    bool instance = (methodFlags & 0x10) == 0;
                    // Generic virtual slots still need their own dispatch plan.
                    if ((checkReceiver && !instance) || (methodFlags & 0x40) != 0) return -2;
                    var types = new int[spec[MethodSpecifications.Arity]];
                    status = MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner,
                        context, objects, methodArguments, spec, types);
                    if (status < 0) return status;
                    RuntimeAssemblyMetadata attributeQuery = null;
                    if (!instance && !checkReceiver && types.Length == 1)
                    {
                        if (reflection.AssemblyMetadata.IsQuery(targetImage, targetLayout, targetHeaps, targetOwner, row, objects, types[0]))
                            attributeQuery = reflection.AssemblyMetadata;
                        else if (reflection.NeutralResources.IsQuery(targetImage, targetLayout, targetHeaps, targetOwner, row, objects, types[0]))
                            attributeQuery = reflection.NeutralResources;
                    }
                    var deferred = new int[8];
                    var constructors = new int[types.Length];
                    int constraints = GenericParameters.Check(targetImage, targetHeaps, targetLayout, row,
                        types, objects, deferred, method: true, constructors: constructors);
                    if (constraints < 0) return constraints;
                    status = GenericConstructorConstraints.Check(bundle, objects, types, constructors);
                    if (status < 0) return status;
                    if (constraints != 0)
                    {
                        constraints = attributeQuery != null ? RuntimeAssemblyMetadata.CheckConstraint(targetImage, targetLayout,
                            targetHeaps, targetOwner, objects, types[0], deferred) :
                            BundleConstraints.Check(bundle, targetImage, targetLayout, targetHeaps,
                                targetOwner, objects, types, deferred, method: true, context: targetContext);
                        if (constraints < 0) return constraints;
                    }
                    else if (attributeQuery != null) return -2;

                    if (attributeQuery != null)
                    {
                        var query = new int[1];
                        functions = attributeQuery.Bind(bundle, targetImage, targetLayout, targetHeaps,
                            targetOwner, row, types[0], objects, globals, literals, literalSize, reflection,
                            owners, rows, contexts, bases, indices, arities, offsets, signatures, functions, query);
                        if (functions < 0) return functions;
                        records[slot] = BranchIl.Call;
                        records[slot + 1] = query[0];
                        records[slot + 3] = 0;
                        continue;
                    }

                    int implementationContext = targetContext;
                    if (instance && !checkReceiver)
                    {
                        int declaring = ObjectLayouts.Owner(targetImage, targetHeaps, targetLayout, row, false);
                        if (declaring < 1) return -1;
                        int value = targetContext != 0 ? targetContext : BundleLayouts.RegisterValue(bundle, targetImage,
                            targetLayout, targetHeaps, targetOwner, declaring, objects);
                        if (value < 0 && value != -2) return value;
                        if (ObjectLayouts.IsValueType(objects, value))
                            implementationContext = ~targetContext;
                    }
                    int function = instantiations.Find(owners, rows, contexts, functions, targetOwner, row, implementationContext, types);
                    if (function < 0)
                    {
                        functions = Register(bundle, targetImage, targetLayout, targetHeaps, targetOwner, row, implementationContext,
                            owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions, methodArguments: types);
                        if (functions < 0) return functions;
                        function = functions - 1;
                        if (instance)
                        {
                            int receiver = signatures[offsets[function] + 1];
                            if (implementationContext < 0 ? !IsValueLocation(receiver) :
                                !IsObjectReference(receiver) || ObjectLayouts.IsValueType(objects, receiver)) return -2;
                        }
                        // Reserve before decoding the body so self-recursion reuses the slot.
                        instantiations.Record(function, owners.Length, types);
                    }
                    records[slot] = BranchIl.Call;
                    records[slot + 1] = function;
                    // A nonvirtual callvirt still tests the receiver after argument evaluation.
                    records[slot + 3] = checkReceiver ? 1 : 0;
                    continue;
                }
                if (kind == BranchIl.LoadObject || kind == BranchIl.StoreObject || kind == BranchIl.InitializeValue)
                {
                    // Stage 145 (decision 0073): a blittable struct through a native address.
                    // initobj on a managed local was lowered by ValueOperands already.
                    uint token = unchecked((uint)records[slot + 1]);
                    uint table = token >> 24;
                    int row = (int)(token & 0xffffff);
                    if (table == 0x1b)
                    {
                        int locationType = ManagedReferenceSignatures.TypeSpecLocation(bundle, image, layout, heaps,
                            owner, row, context, objects, methodArguments);
                        if (locationType < 0) return locationType;
                        if (IsPacked16Location(locationType) && kind == BranchIl.InitializeValue)
                        {
                            // #232 (G1b, Stage 872): a closed 16-bit initobj (UInt32.TryConvertToTruncating<char>'s fallback
                            // `result = default`) stores zero through the packed 16-bit location, managed or native.
                            records[slot] = BranchIl.ClearManagedCell;
                            records[slot + 1] = Chars;
                            records[slot + 3] = locationType;
                            continue;
                        }
                        if (IsPacked16Location(locationType) && kind != BranchIl.InitializeValue)
                        {
                            // Closed packed 16-bit ldobj/stobj uses the nominal signedness.
                            bool load = kind == BranchIl.LoadObject;
                            records[slot] = load ? BranchIl.LoadIndirect : BranchIl.StoreIndirect;
                            records[slot + 1] = load ? locationType == Int16Location ? 0x48 : 0x49 : 0x53;
                            continue;
                        }
                        if (locationType == StaticByteLocation && kind == BranchIl.InitializeValue)
                        {
                            // #232 (G1b): a closed byte initobj (Int32.TryConvertToTruncating<byte>'s `result = default`)
                            // stores zero through a writable byte location, managed or native (StoreNarrowCell).
                            records[slot] = BranchIl.ClearManagedCell;
                            records[slot + 1] = Bytes;
                            records[slot + 3] = WritableByteLocation;
                            continue;
                        }
                        if (locationType == StaticByteLocation && kind != BranchIl.InitializeValue)
                        {
                            // Swarm G7 (#329): a closed byte ldobj/stobj (CoreLib's UTF-8 `*--p = TChar.CastFrom(..)`
                            // with TChar = byte) is ldind.u1/stind.i1, as the packed 16-bit case above. The verifier
                            // admits stind.i1 only through native and writable byte addresses, never a static
                            // RVA byte location.
                            bool load = kind == BranchIl.LoadObject;
                            records[slot] = load ? BranchIl.LoadIndirect : BranchIl.StoreIndirect;
                            records[slot + 1] = load ? 0x47 : 0x52;
                            continue;
                        }
                        if ((locationType == SingleLocation || locationType == DoubleLocation) && kind != BranchIl.InitializeValue)
                        {
                            // Stage 824: a closed Single/Double ldobj/stobj (System.Value.TryGetValue<double>'s
                            // `value = Unsafe.As<Union, T>(..)` into its `out T`) is ldind.r4/r8 or stind.r4/r8, which
                            // the verifier admits through these locations and which round a stored F as the CLI does.
                            bool load = kind == BranchIl.LoadObject;
                            bool single = locationType == SingleLocation;
                            records[slot] = load ? BranchIl.LoadIndirect : BranchIl.StoreIndirect;
                            records[slot + 1] = load ? single ? 0x4e : 0x4f : single ? 0x56 : 0x57;
                            continue;
                        }
                        if (locationType == Int32Location && kind != BranchIl.InitializeValue)
                        {
                            // #232 (swarm G1): a closed Int32/UInt32 ldobj/stobj is ldind.i4/stind.i4. Those test for a
                            // native view's null owner (a stackalloc'd Span<int>, as String.SplitInternal hands
                            // ValueListBuilder<int>.Append's generic `span[pos] = item`); the managed-cell form below
                            // would cast that owner to the Int32 vector and trap.
                            bool load = kind == BranchIl.LoadObject;
                            records[slot] = load ? BranchIl.LoadIndirect : BranchIl.StoreIndirect;
                            records[slot + 1] = load ? 0x4a : 0x54;
                            continue;
                        }
                        // Closed Int32 and UInt32 operations share the same
                        // managed cell, including the numeric zero of initobj.
                        bool int32Access = locationType == Int32Location;
                        bool int64Access = locationType == Int64Location;
                        // #232: a closed nint/nuint ldobj, stobj or initobj (Dictionary<TKey, IntPtr>.TryGetValue's
                        // `value = valRef` through FindValue's returned ref) uses the native-int cell, as ldind.i does.
                        bool nativeAccess = locationType == NativeIntLocation;
                        // Stage 824: a closed Single/Double initobj stores +0.0 in the float cell.
                        bool floatAccess = locationType == SingleLocation || locationType == DoubleLocation;
                        // Lane C3b (#232): a span& (SpanReader.TryRead's `value = default` and `value = CreateReadOnlySpan(..)`)
                        // reads and writes the span descriptor in its object-vector cell; initobj stores null, the empty span.
                        if (!IsValueLocation(locationType) && locationType != BooleanLocation && !IsSpanLocation(locationType) &&
                            !IsReferenceLocation(locationType) && !int32Access && !int64Access && !nativeAccess && !floatAccess) return -2;
                        int vector = IsValueLocation(locationType) ? 0 :
                            locationType == BooleanLocation ? Bytes : int32Access ? Ints : int64Access ? Longs :
                            nativeAccess ? NativeVector : locationType == SingleLocation ? Singles : locationType == DoubleLocation ? Doubles :
                            ObjectLayouts.RegisterArray(objects, ObjectReference);
                        if (vector < 0) return vector;
                        records[slot] = kind == BranchIl.LoadObject ? BranchIl.LoadManagedCell :
                            kind == BranchIl.StoreObject ? BranchIl.StoreManagedCell : BranchIl.ClearManagedCell;
                        records[slot + 1] = vector;
                        records[slot + 3] = locationType;
                        continue;
                    }
                    if (table != 1 && table != 2) return -2;
                    int coded = row << 2 | (table == 1 ? 1 : 0);
                    int type = BundleLayouts.RegisterType(bundle, image, layout, heaps, owner, coded, objects, true);
                    if (type < 0) return type;
                    if (!ObjectLayouts.IsValueType(objects, type)) return -2;
                    int plan = NativeAggregates.Plan(bundle, objects, type, nativePlans);
                    if (plan < 0 && plan != -2) return plan;
                    // The verifier selects a managed cell or native layout
                    // from the actual address, including for named types.
                    if (kind == BranchIl.InitializeValue) records[slot] = BranchIl.InitializeNative;
                    records[slot + 1] = type;
                    records[slot + 3] = plan + 1;
                    continue;
                }
                if (kind == BranchIl.FieldToken)
                    return -2;
                // `ref Unsafe.NullRef<T>()` returned from a method whose result is a managed location compiles to
                // `ldc.i4.0; conv.i; ret` (Utf16StringMarshaller.GetPinnableReference(null)). The CLR returns a null
                // reference; here the null location of the result's type (#232 G1b). Only the literal's own path
                // qualifies: no branch may enter the conversion with another value.
                if (kind == BranchIl.ConvertInteger && records[slot + 3] == BranchIl.ProvenNativeZero &&
                    SignatureTypes.IsManagedLocation(result))
                {
                    int after = records[slot + 2] * BranchIl.Width, before = RecordWalk.Predecessor(records, slot);
                    if (after < records.Length && records[after] == BranchIl.Return && before >= 0 &&
                        records[before] == BranchIl.Constant && records[before + 1] == 0 &&
                        !RecordWalk.BranchTargets(records)[slot / BranchIl.Width])
                    {
                        records[before] = BranchIl.Nop;
                        records[slot] = BranchIl.NullManagedLocation;
                        records[slot + 1] = 0;
                        records[slot + 3] = result;
                        continue;
                    }
                }
                if (kind == BranchIl.GetField || kind == BranchIl.SetField || kind == BranchIl.FieldAddress)
                {
                    if (kind == BranchIl.FieldAddress)
                    {
                        // #232: an enum field's address consumed only by its ToString reads the field by value.
                        int enumText = EnumFormatting.LowerField(bundle, image, layout, heaps, owner, context, methodArguments,
                            objects, records, clauses, slot, globals, literals, literalSize);
                        if (enumText < 0) return enumText;
                        if (enumText > 0) kind = BranchIl.GetField;
                    }
                    int field = records[slot + 1];
                    bool readOnlyAddress = false;
                    bool linked = records[slot + 3] != 0;
                    // #502 (G1b): CoreLib's own `ldflda String::_firstChar` that no string lowering claimed
                    // (String.GetRawStringData, GetPinnableReference). The CLR address is the string's first unit, and
                    // reads and writes through it act on the string itself: here a CharacterLocation over the
                    // string's Chars array at index 0, which aliases the string exactly. A null string throws
                    // NullReferenceException at the ldflda, as the CLR does (the checked operand).
                    // The CLR string also ends in a '\0' at index Length, which the Chars array lacks: reading that
                    // terminator through the location throws IndexOutOfRangeException instead of returning 0 (decision
                    // 0112's pins copy the terminator; reads through a managed location fail loudly, never with a value).
                    if (kind == BranchIl.FieldAddress && !linked &&
                        StringMetadata.IsFirstCodeUnitDefinition(image, heaps, layout, field))
                    {
                        records[slot] = BranchIl.TakeFreshCharacterLocation;
                        records[slot + 1] = BranchIl.CheckedStringCharacters;
                        records[slot + 3] = 0;
                        continue;
                    }
                    int nextSlot = records[slot + 2] * BranchIl.Width;
                    bool initializesField = kind == BranchIl.FieldAddress && nextSlot < records.Length &&
                        records[nextSlot] == BranchIl.InitializeValue && !ValueOperands.Entry(records, nextSlot / BranchIl.Width, clauses);
                    bool initializesConstructorField = initializesField && valueConstructor && slot >= BranchIl.Width &&
                        records[slot - BranchIl.Width] == BranchIl.LoadConstructorAddress &&
                        !ValueOperands.Entry(records, slot / BranchIl.Width, clauses);
                    if (!linked && kind == BranchIl.GetField && StringMetadata.IsFirstCodeUnitDefinition(image, heaps, layout, field))
                    {
                        records[slot] = BranchIl.StringFirstCodeUnit;
                        continue;
                    }
                    if (NativePointerFields.Bind(bundle, image, layout, heaps, owner, callerRow, parameterCount, records, slot, clauses)) continue;
                    if (linked)
                    {
                        if (bundle.Length == 0) return -2;
                        var linkedField = new int[4];
                        if (callerType == 0) callerType = ObjectLayouts.Owner(image, heaps, layout, callerRow, false);
                        if (callerType < 0) return -1;
                        // An init accessor of a value type is the other place C# writes an init-only field, through its
                        // own receiver (the CLR does not restrict initonly stores at run time; C# alone limits them).
                        bool constructorReceiver = initializesConstructorField || kind == BranchIl.SetField &&
                            (classConstructor || valueConstructor && records[slot + BranchIl.Width + 1] == 1 ||
                                valueReceiver && ReadOnlyReferenceReturns.IsInitAccessor(bundle, image, layout, heaps, owner, callerRow));
                        int status = AssemblyBundle.ResolveField(bundle, image, layout, heaps, owner,
                            field, kind == BranchIl.SetField || initializesField, false, objects, globals, linkedField, context, callerType,
                            methodArguments, constructorReceiver);
                        if (status < 0) return status;
                        records[slot + 1] = linkedField[0];
                        records[slot + 3] = linkedField[1];
                        field = linkedField[2];
                        readOnlyAddress = (linkedField[3] & 0x20) != 0;
                        // #380: a value type from another bundle assembly (WinForms' CsWin32 structs in
                        // System.Windows.Forms.Primitives) has the same decision 0071 native layout.
                        int linkedType = FieldAccess.Owner(linkedField[1]);
                        // A scoped native receiver's own fields are re-recorded below with its frame layout.
                        if (linkedType >= ObjectLayouts.FirstClass)
                        {
                            int nativeStatus = RecordNativeField(bundle, objects, nativePlans, records, slot,
                                ObjectLayouts.AssemblyOf(objects, linkedType), ObjectLayouts.TypeDef(objects, linkedType),
                                field, linkedType, linkedType == scopedReceiver);
                            if (nativeStatus < 0) return nativeStatus;
                        }
                        if (kind == BranchIl.GetField && scopedReceiver != 0 &&
                            FieldAccess.Owner(linkedField[1]) == scopedReceiver && FieldAccess.Storage(linkedField[1]) == Native)
                            RecordScopedNativeField(bundle, objects, records, slot, scopedReceiver, field);
                    }
                    else
                    {
                        int fieldOwner = ObjectLayouts.Owner(image, heaps, layout, field, true);
                        if (fieldOwner < 0) return -1;
                        int type = ObjectLayouts.Find(objects, owner, fieldOwner, new int[0]);
                        if (type == 0)
                            type = BundleLayouts.Register(bundle, image, layout, heaps, owner, fieldOwner, objects);
                        // Stage 143 (decision 0071): a struct reached only through S* has no class layout.
                        if (type == -2)
                            type = BundleLayouts.RegisterValue(bundle, image, layout, heaps, owner, fieldOwner, objects);
                        if (type < 0) return type;
                        int fieldIndex = ObjectLayouts.FieldOrdinal(objects, type, field);
                        // The field's own row names fieldOwner, so the IL is valid: a field the layout does
                        // not represent (FieldOrdinal -1, as for ProbabilisticMapState._slowContainsValuesPtr)
                        // or an unrepresented explicit member (-2) is unsupported, not malformed (#401).
                        if (fieldIndex < 0) return -2;
                        // ECMA-335 II.16.1.2: an init-only field is writable in an instance constructor of its own
                        // class too (#232: DrawingEventArgs clears `readonly HDC _hdc` with `ldflda; initobj`).
                        if (initializesField && !ValueOperands.IsWritableInteriorField(image, layout, heaps, field,
                            initializesConstructorField && frame[0] == type ||
                            !ObjectLayouts.IsValueType(objects, type) &&
                            IsOwnInstanceConstructor(image, layout, heaps, objects, owner, callerRow, type))) return -2;
                        records[slot + 1] = fieldIndex;
                        records[slot + 3] = FieldAccess.Encode(type, ObjectLayouts.FieldType(objects, type, field));
                        int nativeStatus = RecordNativeField(bundle, objects, nativePlans, records, slot, owner, fieldOwner,
                            field, type, type == scopedReceiver);
                        if (nativeStatus < 0) return nativeStatus;
                    }
                    int descriptor = records[slot + 3];
                    int declaring = FieldAccess.Owner(descriptor);
                    if (kind == BranchIl.GetField && ObjectLayouts.HasExplicitSlots(objects, declaring) &&
                        ObjectLayouts.IsInterface(objects, FieldAccess.Storage(descriptor)) &&
                        ObjectLayouts.LayoutFieldType(objects, declaring, records[slot + 1] / ObjectLayouts.ExplicitSlotWidth) == ObjectReference)
                        return -2; // A shared reference slot has no nominal interface heap to cast to.
                    int storage = FieldAccess.Storage(descriptor);
                    if (storage == RuntimeTypeMetadata.Type && kind == BranchIl.FieldAddress) return -2;
                    if (storage == RuntimeTypeMetadata.Type && kind == BranchIl.SetField &&
                        !RuntimeTypeFields.IsDeclaringConstructor(image, heaps, layout, owner, callerRow, objects, declaring)) return -2;
                    if (!ObjectLayouts.IsValueType(objects, declaring) && IsReferenceLocation(LocationFromIdentity(objects, storage)))
                    {
                        int assembly = ObjectLayouts.AssemblyOf(objects, declaring);
                        bool inCell = addressedFields.HasInstanceReference(assembly, field);
                        if (kind == BranchIl.FieldAddress)
                        {
                            if (linked ? readOnlyAddress : !ValueOperands.IsWritableInteriorField(image, layout, heaps, field, false))
                                return -2;
                            // The existing fusion also serves standalone event fixtures
                            // that do not supply the CoreLib method body.
                            if (!inCell && !linked && LinkExchange(bundle, image, heaps, layout, owner, objects, records, slot)) continue;
                            if (!inCell) addressedFields.AddInstanceReference(assembly, field);
                            inCell = true;
                        }
                        if (inCell)
                        {
                            int vector = ObjectLayouts.RegisterArray(objects, ObjectReference);
                            if (vector < 0) return vector;
                            ObjectLayouts.SetReferenceFieldVector(objects, declaring, field, vector);
                            records[slot + BranchIl.Width + 2] = vector;
                            records[slot] = kind == BranchIl.GetField ? BranchIl.GetReferenceField :
                                kind == BranchIl.SetField ? BranchIl.SetReferenceField : BranchIl.TakeReferenceFieldAddress;
                            continue;
                        }
                    }
                    // Stage 143 (decision 0071): a recorded native offset means an S* receiver may reach this field.
                    bool pointerField = records.Length > slot + 2 * BranchIl.Width + 3 && records[slot + 2 * BranchIl.Width + 2] != 0;
                    if (kind == BranchIl.SetField)
                    {
                        int local = records[slot + BranchIl.Width + 1] - 1;
                        if (ObjectLayouts.IsValueType(objects, FieldAccess.Owner(descriptor)))
                        {
                            if (local < 0)
                            {
                                // A constructor can also write through an ordinary pointer.
                                // StackDepths distinguishes that receiver from the managed this.
                                // An explicit-layout receiver is a managed location (StackDepths), whose slot
                                // ExplicitValueWasm.UpdateAtLocation rewrites (Stage 862).
                                if (valueConstructor && frame[0] == FieldAccess.Owner(descriptor))
                                    records[slot] = BranchIl.UpdateConstructorField;
                                continue;
                            }
                            int locationType = frame[local];
                            // A located explicit-layout value updates its slot at the location (Stage 862).
                            if (IsValueLocation(locationType)) locationType = LocatedValue(locationType);
                            if (locationType != FieldAccess.Owner(descriptor)) return -2;
                            records[slot] = BranchIl.UpdateValue;
                        }
                        else if (local >= 0) return -2;
                    }
                    if (kind == BranchIl.FieldAddress)
                    {
                        int next = records[slot + 2];
                        int fieldOwner = FieldAccess.Owner(descriptor), fieldStorage = FieldAccess.Storage(descriptor);
                        // Lane C3b (Stage 640): a value constructor lends one of its own struct fields to a direct call
                        // (CsWin32's BeginPaintScope: `HDC = BeginPaint(hwnd, out _paintStruct)`; ThreadBlockingInfo.Scope:
                        // `_info.Push(...)`). The receiver-in, value-out ABI (decision 0075) keeps `this` in the frame,
                        // so the call gets a cell holding the field's value, and the cell is written back into the
                        // constructor's value when the call returns. Nothing else can reach the field meanwhile: its
                        // address exists only in that cell. The call must not be in a protected region, where a
                        // handler in this constructor could observe the field after the callee wrote the cell and threw.
                        if (valueConstructor && !linked && slot >= BranchIl.Width &&
                            records[slot - BranchIl.Width] == BranchIl.LoadConstructorAddress &&
                            !ValueOperands.Entry(records, slot / BranchIl.Width, clauses) && fieldOwner == frame[0] &&
                            !ObjectLayouts.IsExplicitValue(objects, fieldOwner) && ObjectLayouts.IsValueType(objects, fieldStorage) &&
                            !ObjectLayouts.IsExplicitValue(objects, fieldStorage) && !ObjectLayouts.IsByRefLikeValue(objects, fieldStorage))
                        {
                            int lending = NativeFrameWasm.ConstructorFieldCall(image, layout, heaps, bases[owner + 1] - bases[owner],
                                records, slot, clauses);
                            int ordinal = lending < 0 ? -1 : ObjectLayouts.FieldOrdinal(objects, fieldOwner, field);
                            if (ordinal >= 0)
                            {
                                records[slot - BranchIl.Width] = BranchIl.Nop;
                                records[slot] = BranchIl.BorrowConstructorField;
                                records[slot + 1] = ordinal;
                                records[slot + 3] = fieldStorage;
                                records[slot + BranchIl.Width + 1] = lending / BranchIl.Width + 1;
                                continue;
                            }
                        }
                        // #326: ldflda F; call {Int32,UInt32,Int64,UInt64}::ToString() only reads F.
                        if (PrimitiveFormatting.FoldValueReceiver(image, heaps, layout, records, next * BranchIl.Width,
                            clauses, fieldStorage))
                        {
                            records[slot] = BranchIl.GetField;
                            continue;
                        }
                        // An explicit-layout value's methods take their receiver by value (decision 0049:
                        // they never write it). `ldflda F; <args>; call S::M` then passes F's current value,
                        // as `ldloca s; call S::M` already does (EventMetadata.Descriptor.Opcode).
                        if (ObjectLayouts.IsExplicitValue(objects, fieldStorage) &&
                            NativeFrameWasm.ReceiverCall(image, layout, heaps, bases[owner + 1] - bases[owner], records, slot, clauses))
                        {
                            records[slot] = BranchIl.GetField;
                            continue;
                        }
                        if (ObjectLayouts.IsValueType(objects, fieldOwner) &&
                            (fieldStorage == Character || fieldStorage == Unsigned16) &&
                            nextSlot < records.Length && records[nextSlot] == BranchIl.LoadIndirect &&
                            records[nextSlot + 1] == 0x49 && !ValueOperands.Entry(records, next, clauses))
                        {
                            // An immediate unsigned read uses the field at its
                            // actual receiver. The interior address never escapes.
                            records[slot] = BranchIl.GetField;
                            records[slot + 2] = records[nextSlot + 2];
                            records[nextSlot] = 0;
                            continue;
                        }
                        if (initializesField && ObjectLayouts.IsValueType(objects, fieldOwner) &&
                            !ObjectLayouts.IsExplicitValue(objects, fieldOwner) &&
                            (IsScalar(fieldStorage) || IsObjectReference(fieldStorage) ||
                                IsSpan(fieldStorage) && ObjectLayouts.IsByRefLikeValue(objects, fieldOwner)) &&
                            ValueOperands.CheckInitialization(bundle, image, layout, heaps, owner, objects, context,
                                methodArguments, records[nextSlot + 1], fieldStorage) == 0)
                        {
                            // Keep the parent address live. The child address is consumed
                            // immediately and has no independent lifetime.
                            records[slot] = BranchIl.ClearInteriorField;
                            records[slot + 2] = records[nextSlot + 2];
                            records[nextSlot] = 0;
                            continue;
                        }
                        if (valueConstructor && !linked && frame[0] == fieldOwner &&
                            NestedConstructorFields.Bind(image, layout, heaps, owner, objects, records, slot, clauses,
                                fieldOwner, fieldStorage, records[slot + 1]))
                            continue;
                        if (ObjectLayouts.IsByRefLikeValue(objects, FieldAccess.Owner(descriptor)) &&
                            FieldAccess.Storage(descriptor) == I32 && ValueOperands.LowerScopedIntField(records, slot, clauses))
                            continue;
                        if (ObjectLayouts.IsByRefLikeValue(objects, fieldOwner) && IsSpan(fieldStorage))
                        {
                            int span = SpanOperands.Bind(bundle, image, layout, heaps, owner, context, methodArguments,
                                records, slot, fieldStorage, objects, clauses, frame, hostUse, fieldCaller: callerRow);
                            if (span < 0) return span;
                            if (span != 0) continue;
                        }
                        if (ObjectLayouts.IsValueType(objects, fieldStorage) &&
                            next < records.Length / BranchIl.Width && records[next * BranchIl.Width] == BranchIl.GetField &&
                            !ValueOperands.Entry(records, next, clauses))
                        {
                            records[slot] = BranchIl.GetField;
                            continue;
                        }
                        bool valueOwner = ObjectLayouts.IsValueType(objects, fieldOwner);
                        bool classField = fieldStorage == I32 || fieldStorage == I64 || fieldStorage == Unsigned8 || fieldStorage == Native;
                        int classScalar = !valueOwner && classField && !ObjectLayouts.IsInterface(objects, fieldOwner)
                            ? fieldStorage : 0;
                        // Lane C3b (Stage 639): a ref struct's ordinary field (CsWin32's BeginPaintScope._paintStruct,
                        // SetBkModeScope._hdc) projects like any value field when the receiver is the managed cell, not a
                        // native-scoped receiver (scopedReceiver) and not a span field.
                        // Not when the address is converted to a native pointer (`ldflda F; conv.u`, a scoped native
                        // receiver's interior pointer, Stages 213 and 214): a projected location has no native address.
                        // Only `this` of the ref struct's own instance method (ldarg.0 where `this` is the value receiver): a ref struct
                        // reached through another byref, such as a static `Borrow(in Scope<T> owner)` that turns the field
                        // into a pointer, keeps its scoped-receiver diagnosis.
                        bool byRefLikeOwner = valueOwner && valueReceiver && !valueConstructor && ObjectLayouts.IsByRefLikeValue(objects, fieldOwner) &&
                            slot >= BranchIl.Width && records[slot - BranchIl.Width] == BranchIl.Load && records[slot - BranchIl.Width + 1] == 0 &&
                            !(nextSlot < records.Length && records[nextSlot] == BranchIl.ConvertInteger);
                        // Lane C3b (#232, System.Drawing.Color's GetHashCode and Name): `this.value.GetHashCode()` on a readonly
                        // struct's own init-only primitive field, as `ldarg.0; ldflda F; [one argument;] call Prim::M`. Every
                        // primitive is a readonly struct, so M cannot write through the address, and the init-only
                        // projection is only read.
                        bool primitiveReceiver = valueOwner && valueReceiver && !valueConstructor && !byRefLikeOwner &&
                            slot >= BranchIl.Width && records[slot - BranchIl.Width] == BranchIl.Load && records[slot - BranchIl.Width + 1] == 0 &&
                            PrimitiveInstanceConsumer(image, layout, heaps, records, slot, clauses);
                        // #232 (Claude, swarm G1; Stage 862): a scalar member of an explicit-layout value with slots also projects
                        // (Guid.TryParseExactD's `out result._a`, TryParseExactX's `ref result._b` and `ref result._d`, on its
                        // `ref GuidResult`). Its selector's ordinal is the member's slot projection, which the helpers read with
                        // LoadSlot and update with UpdateAtLocation. ValueFieldProjections.Bind admits the integer kinds only.
                        bool explicitProjection = valueOwner && ObjectLayouts.HasExplicitSlots(objects, fieldOwner) &&
                            !ObjectLayouts.IsByRefLikeValue(objects, fieldOwner) && IsScalar(fieldStorage);
                        if (classScalar != 0 || explicitProjection || valueOwner && !ObjectLayouts.IsExplicitValue(objects, fieldOwner) &&
                            (!byRefLikeOwner || scopedReceiver == 0 && !IsSpan(fieldStorage)))
                        {
                            // ECMA-335 II.16.1.2: an init-only field's address may be taken in
                            // an instance constructor of its own declaring type (SafeHandle's
                            // Volatile.Write(ref _fullyInitialized, true)).
                            bool ownConstructor = classScalar != 0 && !linked &&
                                IsOwnInstanceConstructor(image, layout, heaps, objects, owner, callerRow, fieldOwner);
                            // A readonly ref struct's fields are init-only, and C# takes their address outside the
                            // constructor for readonly calls and `in` arguments (SetBkModeScope._hdc.IsNull,
                            // EndPaint(HWND, in _paintStruct)). The projection is the field itself, not a copy, so any
                            // access through it behaves as the CLR's (which does not block such writes either).
                            int projected = ValueFieldProjections.Bind(bundle, objects, fieldOwner, field, classScalar,
                                ownConstructor || byRefLikeOwner || primitiveReceiver);
                            // A 16-bit field has no projection kind: for a primitive receiver, a fresh cell with its value.
                            if (projected == -2 && primitiveReceiver && BranchIl.FieldCellLocation(fieldStorage) != 0)
                            {
                                records[slot] = BranchIl.FieldValueCell;
                                continue;
                            }
                            if (projected != -2)
                            {
                                if (projected < 0) return projected;
                                records[slot] = BranchIl.TakeProjectedFieldAddress;
                                records[slot + 3] = FieldAccess.Encode(fieldOwner,
                                    IsValueLocation(projected) ? LocatedValue(projected) : projected);
                                continue;
                            }
                        }
                        if (pointerField && !ObjectLayouts.IsValueType(objects, fieldStorage))
                            continue; // &p->F of a primitive field: native address arithmetic
                        if (ManagedValueLocationWasm.UsesCell(objects, fieldOwner, fieldStorage))
                        {
                            int status = ValueOperands.LowerClassField(image, layout, heaps, bases[owner + 1] - bases[owner],
                                records, slot, FieldAccess.Storage(descriptor), clauses);
                            if (status < 0)
                            {
                                if (status != -2) return status;
                                bool readOnly = linked ? readOnlyAddress :
                                    !ValueOperands.IsWritableInteriorField(image, layout, heaps, field, !valueOwner &&
                                        IsOwnInstanceConstructor(image, layout, heaps, objects, owner, callerRow, fieldOwner));
                                if (readOnly && !ReadOnlyAggregateCalls.ReadsFinalArgument(bundle, image, layout, heaps, owner,
                                    bases[owner + 1] - bases[owner], records, slot, clauses, fieldStorage, objects)) return status;
                            }
                            records[slot] = BranchIl.TakeValueFieldAddress;
                        }
                        else if (linked || !LinkExchange(bundle, image, heaps, layout, owner, objects, records, slot)) return -2;
                    }
                    continue;
                }
                if (kind == BranchIl.SizeOf)
                {
                    int size = ManagedSizeOf.Read(bundle, image, layout, heaps, owner,
                        records[slot + 1], context, objects, methodArguments);
                    if (size < 0) return size;
                    records[slot] = BranchIl.Constant;
                    records[slot + 1] = size;
                    continue;
                }
                if (kind == BranchIl.LoadStaticField || kind == BranchIl.StoreStaticField || kind == BranchIl.StaticFieldAddress)
                {
                    var symbol = new int[7];
                    int field = records[slot + 1];
                    bool addressOf = kind == BranchIl.StaticFieldAddress;
                    bool write = kind == BranchIl.StoreStaticField || addressOf;
                    bool linked = records[slot + 3] != 0;
                    if (!write && NativeWordMembers.IsZeroField(image, layout, heaps, field, linked))
                    {
                        records[slot] = BranchIl.NativeConstant; // IntPtr.Zero / UIntPtr.Zero
                        records[slot + 1] = 0;
                        records[slot + 3] = 0;
                        continue;
                    }
                    if (!write && !linked && StaticByteIntrinsics.IsLittleEndian(image, layout, heaps, field))
                    {
                        records[slot] = BranchIl.Constant;
                        records[slot + 1] = 1; // Wasm native data is little-endian.
                        continue;
                    }
                    int platformField = !write && linked ? PlatformClock.StaticField(image, heaps, layout, field) : 0;
                    if (platformField == PlatformClock.Frequency)
                    {
                        int heapGlobal = StaticFields.Register(globals, NativeMemoryMembers.HeapOwner, 0, I32);
                        if (heapGlobal < 0) return heapGlobal;
                        records[slot] = BranchIl.ReadFrequency;
                        records[slot + 1] = 0;
                        records[slot + 3] = heapGlobal;
                        hostUse[0] = hostUse[0] | WasmImports.Memory;
                        continue;
                    }
                    if (platformField != 0)
                    {
                        // Stopwatch.IsHighResolution and BitConverter.IsLittleEndian are true on this target.
                        records[slot] = BranchIl.Constant;
                        records[slot + 1] = 1;
                        continue;
                    }
                    if (!write && linked && EventMetadata.Member(image, heaps, layout, field) == EventMetadata.Empty)
                    {
                        int eventGlobal = StaticFields.Register(globals, StaticFields.EventOwner, 0, EventArgsReference);
                        if (eventGlobal < 0) return eventGlobal;
                        records[slot] = BranchIl.LoadEventArgsEmpty;
                        records[slot + 1] = eventGlobal;
                        continue;
                    }

                    if (linked ? StringMetadata.Member(image, heaps, layout, field) == StringMetadata.Empty :
                        StringMetadata.IsEmptyDefinition(image, heaps, layout, field))
                    {
                        if (write) return -2;
                        int empty = StringLiterals.LowerEmpty(records, slot, globals);
                        if (empty < 0) return empty;
                        continue;
                    }

                    if (linked && bundle.Length == 0) return -2;
                    if (linked && callerType == 0) callerType = ObjectLayouts.Owner(image, heaps, layout, callerRow, false);
                    if (callerType < 0) return -1;
                    bool store = kind == BranchIl.StoreStaticField;
                    bool callerInitializer = store && MethodNames.IsInitializer(image, layout, heaps, callerRow);
                    int status = linked ? AssemblyBundle.ResolveField(bundle, image, layout, heaps, owner,
                        field, store, true, objects, globals, symbol, context, callerType, methodArguments, callerInitializer: callerInitializer) :
                        StaticFields.ResolveLocal(bundle, image, layout, heaps, owner, field, store, objects, globals, symbol, callerRow, context);
                    if (status < 0) return status;
                    int fieldContext = StaticFields.Context(globals, symbol[0]);
                    bool referenceCell = IsReferenceLocation(LocationFromIdentity(objects, symbol[1]));
                    bool readOnly = (symbol[6] & StaticFields.InitOnly) != 0;
                    // A mutable Nullable<T> static is addressed to call its own members (WinForms' Application.ColorMode:
                    // `ldsflda s_colorMode; call Nullable<SystemColorMode>::GetValueOrDefault`). It takes a value cell like a
                    // readonly aggregate: once addressed, every load and store of the field goes through the cell (a new
                    // cell re-emits the pass). Other mutable structs keep their native or unsupported paths, because a
                    // blittable static may be used through a pointer.
                    // #232 (lane G): a mutable struct that holds a managed reference takes the value cell too, such as WinForms'
                    // [ThreadStatic] ControlPaint.t_focusPenColor (a System.Drawing.Color, whose name is a string), addressed by
                    // `ldsflda; call Color::GetBrightness`. It has no native layout and no pointer can reach it, so the cell is its
                    // only storage. A thread-static is an ordinary static on this one-thread target (decision 0236).
                    bool valueCell = (readOnly || ObjectLayouts.IsNullableValueType(objects, symbol[1]) ||
                        ReferenceContainment.Check(objects, symbol[1]) == 1) && fieldContext == 0 &&
                        ObjectLayouts.IsValueType(objects, symbol[1]) && !ObjectLayouts.IsByRefLikeValue(objects, symbol[1]);
                    if (addressOf && readOnly && !valueCell && !(!linked &&
                        StaticFields.IsDeclaringInitializer(image, layout, heaps, field, callerRow))) return -2;
                    // A reference-cell demand is keyed by FieldDef across retries.
                    // Each reference-compatible closed layout still gets its own global.
                    // Scalar and native storage retain their existing generic boundary.
                    if (addressOf && fieldContext != 0 && !referenceCell) return -2;
                    if (symbol[3] != 0)
                    {
                        // Bound declaring owner, so an inherited field initializes only its base.
                        var initializer = new int[1];
                        functions = initializers.Ensure(bundle, symbol[2], symbol[4], symbol[3], owners, rows, contexts,
                            bases, indices, arities, offsets, signatures, objects, globals, functions, initializer, fieldContext);
                        if (functions < 0) return functions;
                        initializers.SetFieldInitializer(symbol[0], initializer[0]);
                    }
                    int staticOwner = StaticFields.Owner(globals, symbol[0]);
                    int staticRow = StaticFields.Row(globals, symbol[0]);
                    int address = fieldContext == 0 || referenceCell ? addressedFields.Find(staticOwner, staticRow) : -1;
                    if (address == AddressedFields.ValueCell || addressOf && valueCell)
                    {
                        if (address == -1) addressedFields.AddValueCell(staticOwner, staticRow);
                        StaticFields.UseValueCell(globals, symbol[0], symbol[1], records, slot,
                            addressOf ? StaticReferenceWasm.Address : store ? StaticReferenceWasm.Write : StaticReferenceWasm.Read);
                        continue;
                    }
                    if (address == AddressedFields.Int32Cell || addressOf && symbol[5] == 8)
                    {
                        if (address == -1) addressedFields.AddInt32Cell(staticOwner, staticRow);
                        StaticFields.UseInt32Cell(globals, symbol[0]);
                        records[slot] = BranchIl.StaticInt32;
                        records[slot + 1] = symbol[0];
                        records[slot + 3] = addressOf ? StaticInt32Wasm.Address : write ? StaticInt32Wasm.Write : StaticInt32Wasm.Read;
                        continue;
                    }
                    if (address == AddressedFields.Int64Cell || addressOf && symbol[5] == 0x0a)
                    {
                        // A static long whose address is taken (Interlocked.Increment(ref s_count)).
                        if (address == -1) addressedFields.AddInt64Cell(staticOwner, staticRow);
                        StaticFields.UseInt64Cell(globals, symbol[0]);
                        records[slot] = BranchIl.StaticInt32;
                        records[slot + 1] = symbol[0];
                        records[slot + 3] = StaticInt32Wasm.Wide +
                            (addressOf ? StaticInt32Wasm.Address : write ? StaticInt32Wasm.Write : StaticInt32Wasm.Read);
                        continue;
                    }
                    if (address == AddressedFields.ReferenceCell || addressOf && referenceCell)
                    {
                        if (address == -1) addressedFields.AddReferenceCell(staticOwner, staticRow);
                        status = StaticFields.UseReferenceCell(globals, symbol[0], symbol[1], objects, records, slot,
                            addressOf ? StaticReferenceWasm.Address : write ? StaticReferenceWasm.Write : StaticReferenceWasm.Read);
                        if (status < 0) return status;
                        continue;
                    }
                    if (addressOf || address >= 0)
                    {
                        bool pointerWord = symbol[1] == Native && symbol[5] == PointerStorage.Element;
                        if (pointerWord && addressOf && (linked || records[slot + BranchIl.Width + 3] != ScopedStaticPointerPins.BorrowedAddress ||
                            !StaticFields.IsDeclaringInitializer(image, layout, heaps, field, callerRow))) return -2;
                        int plan = pointerWord ? NativeStaticWasm.PointerWordPlan :
                            NativeAggregates.Plan(bundle, objects, symbol[1], nativePlans);
                        if (plan < 0) return plan;
                        if (address < 0)
                            address = addressedFields.Add(staticOwner, staticRow,
                                pointerWord ? NativeStaticWasm.PointerWordBytes : NativeAggregates.Size(nativePlans.Plans, plan));
                        if (address < 0) return address;
                        records[slot] = addressOf ? BranchIl.StaticFieldAddress : write ? BranchIl.StoreNativeStatic : BranchIl.LoadNativeStatic;
                        records[slot + BranchIl.Width + 1] = plan;
                        records[slot + BranchIl.Width + 2] = address;
                    }
                    records[slot + 1] = symbol[0];
                    records[slot + 3] = symbol[1];
                    continue;
                }
                if (kind == BranchIl.StringFromSpan)
                {
                    int empty = StringLiterals.Empty(globals);
                    if (empty < 0) return empty;
                    records[slot + 1] = empty;
                    continue;
                }
                // #232 (G1b): StructWordReads emits a plain local read of the argument.
                if (kind == BranchIl.LoadStructWord)
                {
                    if (frameCells[records[slot + 1]] != 0 || inlineLocations[records[slot + 1]] != 0) return -2;
                    continue;
                }
                if (kind == BranchIl.NativeCharacterSpan || kind == BranchIl.NativeByteSpan || kind == BranchIl.NativeInt32Span)
                {
                    hostUse[0] = hostUse[0] | WasmImports.NativeCharacterViews;
                    continue;
                }
                if (kind == BranchIl.LoadString)
                {
                    int status = StringLiterals.Lower(image, heaps, records, slot, literals, literalSize, globals);
                    if (status < 0) return status;
                    continue;
                }
                // ldftn of a MemberRef (negated row): resolve it through the bundle like a static or
                // non-virtual call, then link the delegate target exactly as for a MethodDef. A virtual
                // target needs ldvirtftn's dispatch and stays diagnosed.
                if (kind == BranchIl.LoadFunction && records[slot + 1] < 0)
                {
                    if (bundle.Length == 0) return -2;
                    var symbol = new int[7];
                    if (callerType == 0) callerType = ObjectLayouts.Owner(image, heaps, layout, callerRow, false);
                    if (callerType < 0) return -1;
                    int resolvedPointer = AssemblyBundle.Resolve(bundle, image, layout, heaps, owner, -records[slot + 1], 0x28,
                        false, objects, symbol, context, callerType, callerMethodArguments: methodArguments);
                    if (resolvedPointer < 0) return resolvedPointer;
                    if (symbol[0] < 0 || symbol[1] < 1) return -2; // not a compiled bundle method
                    byte[] pointerImage = bundle.Get(symbol[0]);
                    var pointerLayout = new int[4];
                    var pointerHeaps = new int[8];
                    if (CompressedTables.FindWithHeaps(pointerImage, pointerLayout, pointerHeaps) < 0) return -1;
                    // Resolve reports Virtual/Final only for virtual calls, so read the target's own flags.
                    int pointerFlags = MethodDefinitions.ReadColumn(pointerImage, pointerLayout, symbol[1], 2);
                    if ((pointerFlags & 0x40) != 0) return -2;
                    int pointerIndex = Lookup(owners, rows, contexts, bases, indices, functions, symbol[0], symbol[1], symbol[3]);
                    if (pointerIndex < 0)
                    {
                        functions = Register(bundle, pointerImage, pointerLayout, pointerHeaps, symbol[0], symbol[1], symbol[3],
                            owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions, allowVirtual: false);
                        if (functions < 0) return functions;
                        pointerIndex = functions - 1;
                    }
                    if (!IsSharedBundleSignature(signatures, offsets[pointerIndex], arities[pointerIndex])) return -2;
                    int pointerSignature = offsets[pointerIndex];
                    bool pointerReceiver = arities[pointerIndex] > 0 &&
                        StackType(signatures[pointerSignature + 1]) >= ObjectLayouts.FirstClass;
                    int linkedPointer = LinkFunctionPointer(bundle, image, heaps, layout, owner, records, slot, pointerIndex,
                        (pointerFlags & 0x10) == 0, pointerReceiver, pointerSignature, arities, signatures, thunks, context,
                        methodArguments, objects, pointers);
                    if (linkedPointer < 0) return linkedPointer;
                    continue;
                }
                // #256 ldvirtftn: `dup; ldvirtftn M; newobj D::.ctor`. The delegate's target is the
                // object ldvirtftn consumed (the dup), so the thunk can dispatch on the target. A final
                // or non-virtual M binds directly; otherwise the thunk calls M's dispatch site for M's
                // declaring class, whose arms VirtualDispatch.Expand fills with every allocated override,
                // exactly as for callvirt. Generic virtual methods stay diagnosed.
                if (kind == BranchIl.LoadVirtualFunction)
                {
                    int method = records[slot + 1];
                    if (method < 1 || method > bases[owner + 1] - bases[owner]) return -1;
                    int previous = -1;
                    for (int at = 0, guard = 0; at < slot && guard < records.Length; at = records[at + 2] * BranchIl.Width, guard++)
                    {
                        if (records[at + 2] * BranchIl.Width == slot) { previous = at; break; }
                        if (records[at + 2] * BranchIl.Width <= at) break;
                    }
                    if (previous < 0 || records[previous] != BranchIl.Dup) return -2;
                    int attributes = MethodDefinitions.ReadColumn(image, layout, method, 2);
                    if ((attributes & 0x10) != 0) return -2; // a static method is invalid ldvirtftn IL
                    int virtualIndex;
                    if ((attributes & 0x40) == 0 || (attributes & 0x20) != 0)
                    {
                        virtualIndex = Lookup(owners, rows, contexts, bases, indices, functions, owner, method, 0);
                        if (virtualIndex < 0)
                        {
                            functions = Register(bundle, image, layout, heaps, owner, method, 0, owners, rows, contexts, bases, indices,
                                arities, offsets, signatures, objects, functions, allowVirtual: true);
                            if (functions < 0) return functions;
                            virtualIndex = functions - 1;
                        }
                    }
                    else
                    {
                        int staged = StageVirtualCall(bundle, image, layout, heaps, owner, method,
                            objects, records, slot, virtualTypes, virtualUsed, typeCalls);
                        if (staged < 0) return staged;
                        int shape = records[slot + 1], arity = records[slot + 3];
                        records[slot] = BranchIl.LoadVirtualFunction;
                        int receiverClass = virtualTypes[shape + 1];
                        if (receiverClass < ObjectLayouts.FirstClass) return -2;
                        virtualIndex = dispatch.Add(functions, owner, method, receiverClass, receiverClass, owner, callerRow, slot / BranchIl.Width);
                        if (virtualIndex < 0) return virtualIndex;
                        if (virtualIndex == functions)
                        {
                            if (functions >= rows.Length) return -3;
                            int offset = NextSignature(offsets, arities, functions);
                            if (arity >= signatures.Length - offset) return -3;
                            arities[functions] = arity;
                            offsets[functions] = offset;
                            for (int i = 0; i <= arity; i++) signatures[offset + i] = virtualTypes[shape + i];
                            functions++;
                        }
                    }
                    int virtualSignature = offsets[virtualIndex];
                    bool virtualReceiver = arities[virtualIndex] > 0 &&
                        StackType(signatures[virtualSignature + 1]) >= ObjectLayouts.FirstClass;
                    int linkedVirtual = LinkFunctionPointer(bundle, image, heaps, layout, owner, records, slot, virtualIndex,
                        true, virtualReceiver, virtualSignature, arities, signatures, thunks, context, methodArguments, objects, pointers);
                    if (linkedVirtual < 0) return linkedVirtual;
                    // A delegate needs it; a bare ldvirtftn function pointer stays diagnosed.
                    if (records[slot] != BranchIl.LoadVirtualFunction) return -2;
                    continue;
                }
                // Validate direct MethodDef operands before framework recognizers inspect their rows.
                int target = records[slot + 1];
                if (kind == BranchIl.CoreVersionOutCall)
                {
                    int version = Lookup(owners, rows, contexts, bases, indices, functions, owner, target, CoreVersionByref.ContextKey);
                    if (version < 0)
                    {
                        version = functions;
                        functions = Register(bundle, image, layout, heaps, owner, target, CoreVersionByref.ContextKey,
                            owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions);
                        if (functions < 0) return functions;
                    }
                    records[slot] = BranchIl.Call;
                    records[slot + 1] = version;
                    continue;
                }
                if ((kind == BranchIl.Call || kind == BranchIl.NewObject || kind == BranchIl.LoadFunction) &&
                    (target < 1 || target > bases[owner + 1] - bases[owner])) return -1;
                if ((kind == BranchIl.NewObject && records[slot + 3] == 0 ||
                    kind == BranchIl.MemberCall && records[slot + 3] == 0x73) &&
                    CoreStringCreation.IsReadOnlySpanConstructor(image, layout, heaps, records[slot + 1], kind == BranchIl.MemberCall))
                {
                    int empty = StringLiterals.Empty(globals);
                    if (empty < 0) return empty;
                    records[slot] = BranchIl.StringFromSpan;
                    records[slot + 1] = empty;
                    records[slot + 3] = CharacterSpan;
                    continue;
                }
                // new string(char*, int, int): the CoreLib factory behind the runtime allocator (#206).
                // main's CoreStringPointer below handles the new string(char*) overload.
                if ((kind == BranchIl.NewObject && records[slot + 3] == 0 ||
                    kind == BranchIl.MemberCall && records[slot + 3] == 0x73) &&
                    CoreStringPointerConstructor.Matches(image, layout, heaps, target, kind == BranchIl.MemberCall))
                {
                    var identity = new int[2];
                    int found = RuntimeTypeTokens.FindCoreType(bundle, "String", identity);
                    if (found < 0) return found;
                    byte[] core = bundle.Get(identity[0]);
                    var coreLayout = new int[4];
                    var coreHeaps = new int[8];
                    if (CompressedTables.FindWithHeaps(core, coreLayout, coreHeaps) < 0) return -1;
                    int factory = CoreStringPointerConstructor.FindFactory(core, coreLayout, coreHeaps, identity[1]);
                    if (factory < 0) return factory;
                    int linked = Lookup(owners, rows, contexts, bases, indices, functions, identity[0], factory, 0);
                    if (linked < 0)
                    {
                        linked = functions;
                        functions = Register(bundle, core, coreLayout, coreHeaps, identity[0], factory, 0,
                            owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions);
                        if (functions < 0) return functions;
                    }
                    records[slot] = BranchIl.Call;
                    records[slot + 1] = linked;
                    records[slot + 3] = 0;
                    continue;
                }
                if ((kind == BranchIl.NewObject && records[slot + 3] == 0 ||
                    kind == BranchIl.MemberCall && records[slot + 3] == 0x73) &&
                    CoreStringPointer.IsConstructor(image, layout, heaps, target, kind == BranchIl.MemberCall))
                {
                    var identity = new int[2];
                    int status = RuntimeTypeTokens.FindCoreType(bundle, "String", identity);
                    if (status < 0) return status;
                    int core = identity[0];
                    byte[] coreImage = bundle.Get(core);
                    var coreLayout = new int[4];
                    var coreHeaps = new int[8];
                    if (CompressedTables.FindWithHeaps(coreImage, coreLayout, coreHeaps) < 0) return -1;
                    int helper = CoreStringPointer.FindHelper(coreImage, coreLayout, coreHeaps, identity[1]);
                    if (helper < 0) return helper;
                    int constructorIndex = Lookup(owners, rows, contexts, bases, indices, functions, core, helper, 0);
                    if (constructorIndex < 0)
                    {
                        constructorIndex = functions;
                        functions = Register(bundle, coreImage, coreLayout, coreHeaps, core, helper, 0,
                            owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions);
                        if (functions < 0) return functions;
                    }
                    records[slot] = BranchIl.Call;
                    records[slot + 1] = constructorIndex;
                    records[slot + 3] = 0;
                    continue;
                }
                if (kind == BranchIl.NewObject && records[slot + 3] == 0 ||
                    kind == BranchIl.MemberCall && records[slot + 3] == 0x73 && records[slot + BranchIl.Width + 1] == 0)
                {
                    int conversion = NativePointerMetadata.ConstructorOperation(image, heaps, layout, target, kind == BranchIl.MemberCall);
                    if (conversion != 0)
                    {
                        // A primitive native integer has scalar storage. The
                        // wide constructors still perform their original overflow check.
                        bool identity = conversion == NativePointerMetadata.IdentityConstructor;
                        bool plain = NativePointerMetadata.IsPlainConversion(conversion);
                        records[slot] = identity ? BranchIl.NativePointerConstructor :
                            plain ? BranchIl.ConvertInteger : BranchIl.CheckedConversion;
                        records[slot + 1] = conversion;
                        records[slot + 3] = identity || plain ? 0 : I64;
                        continue;
                    }
                }
                if ((kind == BranchIl.Call || kind == BranchIl.MemberCall) && records[slot + 3] ==
                    (kind == BranchIl.Call ? 0 : 0x28) && records[slot + BranchIl.Width + 1] == 0)
                {
                    int clear = ArrayClearMetadata.Arity(image, layout, heaps, records[slot + 1], kind == BranchIl.MemberCall);
                    if (clear != 0)
                    {
                        records[slot] = BranchIl.ArrayClear;
                        records[slot + 1] = clear;
                        records[slot + 3] = 0;
                        continue;
                    }
                    int arity = ArrayCopyMetadata.Arity(image, layout, heaps, records[slot + 1], kind == BranchIl.MemberCall);
                    if (arity != 0)
                    {
                        records[slot] = BranchIl.ArrayCopy;
                        records[slot + 1] = arity;
                        records[slot + 3] = arity == 5 && ArrayCopyMetadata.ChecksIndicesBeforeRanges(bundle) ? 1 : 0;
                        continue;
                    }
                    if (ArrayCopyMetadata.IsBlockCopy(image, layout, heaps, records[slot + 1], kind == BranchIl.MemberCall))
                    {
                        records[slot] = BranchIl.ArrayCopy;
                        records[slot + 1] = 5;
                        records[slot + 3] = ArrayCopyMetadata.BlockCopy;
                        continue;
                    }
                }
                if ((kind == BranchIl.Call || kind == BranchIl.MemberCall) && records[slot + 3] ==
                    (kind == BranchIl.Call ? 0 : 0x28) && records[slot + BranchIl.Width + 1] == 0)
                {
                    int monitor = MonitorMetadata.Identify(image, heaps, layout, records[slot + 1], kind == BranchIl.MemberCall);
                    if (monitor == MonitorMetadata.Enter || monitor == MonitorMetadata.Exit || MonitorWasm.IsLowered(monitor))
                    {
                        records[slot] = BranchIl.Monitor;
                        records[slot + 1] = monitor == MonitorMetadata.Exit ? -1 : 0;
                        if (MonitorWasm.IsLowered(monitor)) records[slot + 3] = MonitorWasm.FirstMember + monitor;
                        hostUse[0] = hostUse[0] | WasmImports.Monitor;
                        continue;
                    }
                    int arity = SpanMetadata.StringAsSpanArity(image, layout, heaps, records[slot + 1], kind == BranchIl.MemberCall);
                    if (arity != 0)
                    {
                        records[slot] = BranchIl.StringAsSpan;
                        records[slot + 1] = arity - 1;
                        continue;
                    }
                }
                if (kind == BranchIl.MemberCall)
                {
                    int member = records[slot + 1], opcode = records[slot + 3];
                    // Bind addressed receivers through the member metadata.
                    // Platform shortcuts do not consume a managed location.
                    int address = records[slot + BranchIl.Width + 1];
                    bool addressed = address != 0;
                    int laneCount = !addressed && opcode == 0x28 ? VectorLaneCount.Identify(bundle, image, layout, heaps,
                        owner, member, context, methodArguments, objects) : 0;
                    if (laneCount < 0) return laneCount;
                    if (laneCount != 0)
                    {
                        records[slot] = BranchIl.Constant;
                        records[slot + 1] = laneCount;
                        records[slot + 3] = 0;
                        continue;
                    }
                    if (!addressed && (opcode == 0x73 || opcode == 0x28))
                    {
                        int equality = opcode == 0x28 ? SpanMetadata.CharacterEquality(bundle, image, layout, heaps,
                            owner, member, context, methodArguments, objects) : 0;
                        if (equality != 0)
                        {
                            records[slot] = BranchIl.EqualCharacterSpans;
                            records[slot + 1] = equality < 0 ? 1 : 0;
                            records[slot + 3] = equality < 0 ? -equality : equality;
                            continue;
                        }
                        int span = SpanMetadata.ClassifySpanCall(bundle, image, layout, heaps,
                            owner, member, context, methodArguments, objects, opcode == 0x73);
                        if ((span == BranchIl.NativeCharacterSpan || span == BranchIl.NativeByteSpan ||
                            span == BranchIl.NativeInt32Span) && opcode == 0x73)
                        {
                            // Operand 1 marks a ReadOnlySpan<char>(void*, int) view (CoreLib's Kernel32.GetMessage).
                            bool readOnlyView = SpanMetadata.IsReadOnlyViewInstantiation(bundle, image, layout, heaps,
                                owner, member, context, methodArguments, objects);
                            records[slot] = span;
                            records[slot + 1] = readOnlyView ? 1 : 0;
                            records[slot + 3] = 0;
                            hostUse[0] = hostUse[0] | WasmImports.NativeCharacterViews;
                            continue;
                        }
                        if (span == BranchIl.LocationAsSpan && opcode == 0x73)
                        {
                            // #232: newobj Span<T>(ref T, int); the verifier checks the location against the span type.
                            int locationSpan = SpanMetadata.DeclaringSpanType(bundle, image, layout, heaps,
                                owner, member, context, methodArguments, objects);
                            var nativeView = new int[1];
                            int nativeSpan = NativeLocationSpans.Kind(records, clauses, frame, slot, locationSpan, nativeView);
                            if (nativeSpan != 0)
                            {
                                // An unmanaged pointer passed as the ref T: Span<T>(void*, int)'s native view.
                                records[slot] = nativeSpan;
                                records[slot + 1] = nativeView[0];
                                records[slot + 3] = 0;
                                hostUse[0] = hostUse[0] | WasmImports.NativeCharacterViews;
                                continue;
                            }
                            records[slot] = span;
                            records[slot + 1] = locationSpan;
                            records[slot + 3] = 0;
                            continue;
                        }
                        if (span == BranchIl.ValueArrayAsSpan || span == BranchIl.StackValueSpan ||
                            span == BranchIl.ValueArrayRangeSpan && opcode == 0x73)
                        {
                            // Decision 0211: Span<T> of a value type, over T[] or this frame's stackalloc.
                            // Decision 0213: ReadOnlySpan<string> over string[] (never a stackalloc).
                            int valueSpan = SpanMetadata.DeclaringSpanType(bundle, image, layout, heaps,
                                owner, member, context, methodArguments, objects);
                            if (span == BranchIl.StackValueSpan ? !SignatureTypes.IsValueSpan(valueSpan) :
                                !SignatureTypes.IsVectorSpan(valueSpan) &&
                                (span != BranchIl.ValueArrayRangeSpan || SignatureTypes.PrimitiveArrayVector(valueSpan) == 0)) return -2;
                            if (span == BranchIl.StackValueSpan && (opcode != 0x73 || !StackValueSpans.Prove(records, clauses, slot)))
                                return -2;
                            records[slot] = span;
                            records[slot + 1] = valueSpan;
                            records[slot + 3] = 0;
                            continue;
                        }
                        if ((span == BranchIl.WritableByteArraySpan || span == BranchIl.ReadOnlyByteArraySpan) && opcode == 0x73)
                        {
                            records[slot] = span;
                            records[slot + 1] = 2; // start and count following the owner array
                            records[slot + 3] = 0;
                            continue;
                        }
                        if (span == BranchIl.CharacterArrayAsSpan || span == BranchIl.ReadOnlyCharacterArraySpan ||
                            span == BranchIl.Int32ArrayAsSpan || span == BranchIl.WritableByteArrayAsSpan ||
                            (span == BranchIl.SpanAsReadOnly || span == BranchIl.ByteSpanAsReadOnly) && opcode == 0x28 ||
                            span == BranchIl.ByteArrayAsSpan)
                        {
                            records[slot] = span;
                            records[slot + 3] = 0;
                            continue;
                        }
                    }
                    // A static member would receive the address as a byref argument.
                    if (addressed && (opcode != 0x28 || bundle.Length == 0 || !MemberHasThis(image, heaps, layout, member)))
                        return -2;
                    if (opcode == 0x28 && !addressed && RuntimeTypeMetadata.IsGetTypeFromHandle(image, heaps, layout, member))
                    {
                        records[slot] = BranchIl.TypeFromHandle;
                        continue;
                    }
                    if (opcode == 0x28 && !addressed &&
                        RuntimeInitializerMetadata.IsRunClassConstructor(image, layout, heaps, member, false)) return -2;
                    int objectTypeMember = addressed ? 0 : RuntimeTypeMetadata.ObjectTypeMember(image, heaps, layout, member);
                    if (objectTypeMember == 1 && (opcode == 0x28 || opcode == 0x6f))
                    {
                        records[slot] = BranchIl.GetObjectType;
                        continue;
                    }
                    if (objectTypeMember >= 2 && opcode == 0x28)
                    {
                        records[slot] = BranchIl.EqualRuntimeDescriptors;
                        records[slot + 1] = RuntimeTypeMetadata.Type;
                        records[slot + 3] = objectTypeMember == 3 ? 1 : 0;
                        continue;
                    }
                    int marshalError = !addressed && opcode == 0x28
                        ? MarshalErrorMetadata.Identify(image, heaps, layout, member) : 0;
                    if (marshalError != 0)
                    {
                        records[slot] = BranchIl.Win32Error;
                        records[slot + 1] = marshalError;
                        hostUse[0] = hostUse[0] | WasmImports.Win32Errors;
                        continue;
                    }
                    int reflectionMember = !addressed && (opcode == 0x28 || opcode == 0x6f)
                        ? ReflectionMembers.Identify(image, heaps, layout, member, opcode == 0x28) : 0;
                    if (reflectionMember == ReflectionMembers.ExecutingAssembly)
                    {
                        int status = reflection.Bind(bundle, globals, literals, literalSize);
                        if (status < 0) return status;
                        // The executing method retains the assembly of its authored IL.
                        // Slot zero is reserved for symbolic types without an image.
                        records[slot] = BranchIl.LoadStaticField;
                        records[slot + 1] = reflection.Slots[(owner + 1) * RuntimeReflectionPlan.Width + RuntimeReflectionPlan.Assembly];
                        records[slot + 3] = RuntimeTypeMetadata.Assembly;
                        continue;
                    }
                    if (reflectionMember == ReflectionMembers.AssemblyGetType)
                    {
                        functions = reflection.AssemblyTypes.Lower(bundle, reflection, records, slot, clauses, globals,
                            literals, literalSize, arities, offsets, signatures, functions);
                        if (functions < 0) return functions;
                        continue;
                    }
                    if (reflectionMember == ReflectionMembers.ResourceStreamTyped)
                    {
                        // Swarm G4 (#232): CoreLib's own RuntimeAssembly.GetManifestResourceStream(Type, string), compiled for
                        // the descriptor receiver like the (string) overload below. Its managed body throws when both are
                        // null, prefixes type.Namespace and a '.', and calls that (string) overload on the same assembly.
                        int status = reflection.BindResource(bundle);
                        if (status < 0) return status;
                        status = reflection.Bind(bundle, globals, literals, literalSize);
                        if (status < 0) return status;
                        int targetOwner = reflection.ResourceOwner;
                        byte[] targetImage = bundle.Get(targetOwner);
                        var targetLayout = new int[4];
                        var targetHeaps = new int[8];
                        if (CompressedTables.FindWithHeaps(targetImage, targetLayout, targetHeaps) < 0) return -1;
                        int row = ResourceStreamOverloads.FindTyped(targetImage, targetHeaps, targetLayout, reflection.ResourceOpen);
                        if (row <= 0) return row < 0 ? row : -2;
                        int linked = Lookup(owners, rows, contexts, bases, indices, functions, targetOwner, row, 0);
                        if (linked < 0)
                        {
                            functions = Register(bundle, targetImage, targetLayout, targetHeaps, targetOwner, row, 0,
                                owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions,
                                allowVirtual: true, receiverOverride: RuntimeTypeMetadata.Assembly);
                            if (functions < 0) return functions;
                            linked = functions - 1;
                        }
                        if (signatures[offsets[linked] + 1] != RuntimeTypeMetadata.Assembly) return -2;
                        records[slot] = BranchIl.Call;
                        records[slot + 1] = linked;
                        records[slot + 3] = 1; // callvirt receiver null check
                        continue;
                    }
                    if (reflectionMember == ReflectionMembers.ResourceStream)
                    {
                        int status = reflection.BindResource(bundle);
                        if (status < 0) return status;
                        status = reflection.Bind(bundle, globals, literals, literalSize);
                        if (status < 0) return status;
                        int targetOwner = reflection.ResourceOwner;
                        int row = reflection.ResourceOpen;
                        int linked = Lookup(owners, rows, contexts, bases, indices, functions, targetOwner, row, 0);
                        if (linked < 0)
                        {
                            byte[] targetImage = bundle.Get(targetOwner);
                            var targetLayout = new int[4];
                            var targetHeaps = new int[8];
                            if (CompressedTables.FindWithHeaps(targetImage, targetLayout, targetHeaps) < 0) return -1;
                            functions = Register(bundle, targetImage, targetLayout, targetHeaps, targetOwner, row, 0,
                                owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions,
                                allowVirtual: true, receiverOverride: RuntimeTypeMetadata.Assembly);
                            if (functions < 0) return functions;
                            linked = functions - 1;
                        }
                        if (signatures[offsets[linked] + 1] != RuntimeTypeMetadata.Assembly) return -2;
                        records[slot] = BranchIl.Call;
                        records[slot + 1] = linked;
                        records[slot + 3] = 1; // callvirt receiver null check
                        continue;
                    }
                    if (reflectionMember != 0)
                    {
                        if (!ReflectionMembers.IsTypeText(reflectionMember))
                        {
                            int status = reflection.Bind(bundle, globals, literals, literalSize);
                            if (status < 0) return status;
                        }
                        records[slot] = BranchIl.ReadReflection;
                        records[slot + 1] = reflectionMember;
                        continue;
                    }
                    // Exact System.Math intrinsics, identified by platform assembly and signature (decision 0003).
                    // Decision 0104: `base.Finalize()` in a finalizer calls the platform System.Object.Finalize,
                    // whose body is empty: [receiver] -> [].
                    if (opcode == 0x28 && !addressed && GarbageCollectorMembers.IsObjectFinalize(image, heaps, layout, member))
                    {
                        records[slot] = BranchIl.Pop;
                        continue;
                    }
                    int collector = opcode == 0x28 && !addressed ? GarbageCollectorMembers.Identify(image, heaps, layout, member) : 0;
                    if (collector != 0)
                    {
                        // Collect and WaitForPendingFinalizers discover and run finalizers, which
                        // needs the module's finalizer tracking (root stacks and registration).
                        if (collector != GarbageCollectorMembers.KeepAlive && !tracksFinalizers) return Reemit;
                        records[slot] = BranchIl.GarbageCollectorCall;
                        records[slot + 1] = collector;
                        continue;
                    }
                    int nativeMemory = opcode == 0x28 && !addressed ? NativeMemoryMembers.Identify(image, heaps, layout, member) : 0;
                    if (nativeMemory != 0)
                    {
                        records[slot] = BranchIl.NativeMemoryCall;
                        records[slot + 1] = nativeMemory;
                        int heapGlobal = StaticFields.Register(globals, NativeMemoryMembers.HeapOwner, 0, I32);
                        if (heapGlobal < 0) return heapGlobal;
                        records[slot + 3] = heapGlobal;
                        hostUse[0] = hostUse[0] | WasmImports.Memory;
                        continue;
                    }
                    if (opcode == 0x28 && !addressed && ProcessExit.IsFailFast(image, heaps, layout, member))
                    {
                        int status = StaticFields.Register(globals, ProcessExit.StatusOwner, 0, I64);
                        if (status < 0) return status;
                        records[slot] = BranchIl.FailFast;
                        records[slot + 1] = status;
                        hostUse[0] = hostUse[0] | WasmImports.Console;
                        continue;
                    }
                    if (opcode == 0x28 && !addressed && ProcessExit.IsExit(image, heaps, layout, member))
                    {
                        int status = StaticFields.Register(globals, ProcessExit.StatusOwner, 0, I64);
                        if (status < 0) return status;
                        records[slot] = BranchIl.ExitProcess;
                        records[slot + 1] = status;
                        continue;
                    }
                    if (opcode == 0x28 && !addressed && PlatformClock.IsGetTimestamp(image, heaps, layout, member))
                    {
                        int heapGlobal = StaticFields.Register(globals, NativeMemoryMembers.HeapOwner, 0, I32);
                        if (heapGlobal < 0) return heapGlobal;
                        records[slot] = BranchIl.ReadTimestamp;
                        records[slot + 1] = 0;
                        records[slot + 3] = heapGlobal;
                        hostUse[0] = hostUse[0] | WasmImports.Memory;
                        continue;
                    }
                    // Decision 0105: T T[,]::Get(int32, int32) on a rank-2 Int32/Int64 array (MdArrays).
                    int rankTwo = (opcode == 0x28 || opcode == 0x73) && !addressed ? MdArrays.MemberVector(image, heaps, layout, member) : 0;
                    int rankMember = rankTwo != 0 ? MdArrays.Member(image, heaps, layout, member) : 0;
                    if (rankTwo != 0) bundle.MarkRankTwo(rankTwo); // decision 0218
                    // `Address(i, j)` read only by a primitive ToString() (#326 fold) is the same element read.
                    if (rankMember == 3 && PrimitiveFormatting.FoldValueReceiver(image, heaps, layout, records,
                        records[slot + 2] * BranchIl.Width, clauses, rankTwo == Longs ? I64 : I32)) rankMember = 2;
                    if (rankMember == 2 && opcode == 0x28 || rankMember == 1 && opcode == 0x73 || rankMember == 4 && opcode == 0x28)
                    {
                        records[slot] = rankMember == 2 ? BranchIl.GetRankTwo : rankMember == 1 ? BranchIl.NewRankTwo : BranchIl.SetRankTwo;
                        records[slot + 1] = rankTwo;
                        records[slot + 3] = 0;
                        continue;
                    }
                    int characterMember = opcode == 0x28 && !addressed ? CharacterMembers.Identify(image, heaps, layout, member) : 0;
                    if (characterMember != 0)
                    {
                        records[slot] = BranchIl.CharacterCall;
                        records[slot + 1] = characterMember;
                        continue;
                    }
                    int bitCount = opcode == 0x28 && !addressed ? BitOperationMembers.Identify(image, heaps, layout, member) : 0;
                    if (bitCount != 0)
                    {
                        records[slot] = BranchIl.BitCount;
                        records[slot + 1] = bitCount;
                        continue;
                    }
                    int wordMember = opcode == 0x28 && !addressed ? NativeWordMembers.Identify(image, heaps, layout, member) : 0;
                    if (wordMember == NativeWordMembers.BigMul)
                    {
                        records[slot] = BranchIl.MultiplyHighUInt64;
                        records[slot + 1] = 0;
                        continue;
                    }
                    if (wordMember != 0)
                    {
                        // IntPtr.Size is an int32; UIntPtr.MaxValue a native unsigned int (decision 0027).
                        records[slot] = wordMember == NativeWordMembers.PointerSize ? BranchIl.Constant : BranchIl.NativeConstant;
                        records[slot + 1] = wordMember == NativeWordMembers.PointerSize ? 4 : -1;
                        records[slot + 3] = 0;
                        continue;
                    }
                    int intrinsic = opcode == 0x28 && !addressed ? PlatformMembers.MathIntrinsic(image, heaps, layout, member) : 0;
                    if (intrinsic != 0)
                    {
                        records[slot] = BranchIl.MathCall;
                        records[slot + 1] = intrinsic;
                        continue;
                    }
                    int constructorType = Delegate;
                    int spanCallback = addressed ? 0 : CharacterSpanCallbackMetadata.Member(bundle, image, layout, heaps,
                        owner, member, context, methodArguments, objects);
                    if (spanCallback == CharacterSpanCallbackMetadata.Invoke && opcode == 0x6f)
                    {
                        records[slot] = BranchIl.InvokeDelegate;
                        records[slot + 1] = CharacterSpanCallback;
                        continue;
                    }
                    if (spanCallback == CharacterSpanCallbackMetadata.Construct && opcode == 0x73)
                        constructorType = CharacterSpanCallback;
                    // Stage 204 (decision 0091): System.Func`n / Action`n with a delegate key.
                    var generalKey = new int[1];
                    int generalMember = addressed ? 0 : GeneralDelegates.Member(bundle, image, layout, heaps,
                        owner, member, context, methodArguments, objects, generalKey);
                    if (generalMember == GeneralDelegates.Invoke && opcode == 0x6f)
                    {
                        functions = GeneralDelegates.RegisterInvokeHelper(objects, generalKey[0], owner, owners, rows, contexts,
                            arities, offsets, signatures, functions);
                        if (functions < 0) return functions;
                        records[slot] = BranchIl.Call;
                        records[slot + 1] = DelegateShapes.InvokeHelper(objects, generalKey[0]);
                        records[slot + 3] = 1; // callvirt null check: a null delegate raises NullReferenceException
                        continue;
                    }
                    if (generalMember == GeneralDelegates.Construct && opcode == 0x73)
                        constructorType = generalKey[0];
                    // Platform event members are bound by identity in every bundled assembly.
                    if (!addressed)
                    {
                        int eventMember = EventMetadata.Member(image, heaps, layout, member);
                        if (eventMember == EventMetadata.Construct && opcode == 0x73)
                        {
                            records[slot] = BranchIl.NewEventArgs;
                            continue;
                        }
                        if (eventMember == EventMetadata.InvokeHandler && opcode == 0x6f)
                        {
                            records[slot] = BranchIl.InvokeDelegate;
                            records[slot + 1] = EventHandlerReference;
                            continue;
                        }
                        if (eventMember == EventMetadata.ConstructHandler && opcode == 0x73)
                            constructorType = EventHandlerReference;
                        if ((eventMember == EventMetadata.DelegateEqual || eventMember == EventMetadata.DelegateNotEqual) && opcode == 0x28)
                        {
                            records[slot] = BranchIl.DelegateEquality;
                            records[slot + 1] = eventMember == EventMetadata.DelegateNotEqual ? 1 : 0;
                            records[slot + 3] = 0;
                            continue;
                        }
                        if ((eventMember == EventMetadata.CombineHandler || eventMember == EventMetadata.RemoveHandler) && opcode == 0x28)
                        {
                            records[slot] = eventMember == EventMetadata.CombineHandler ? BranchIl.CombineHandler : BranchIl.RemoveHandler;
                            continue;
                        }
                    }
                    int consoleMember = addressed ? 0 : ConsoleMetadata.Member(image, heaps, layout, member);
                    if (consoleMember == ConsoleMetadata.Unsupported) return -2;
                    if (consoleMember == ConsoleMetadata.ReadLine)
                    {
                        // A static call; the host supplies the line (decision 0079).
                        if (opcode != 0x28) return -2;
                        records[slot] = BranchIl.ConsoleReadLine;
                        hostUse[0] = hostUse[0] | WasmImports.ConsoleInput;
                        continue;
                    }
                    if (consoleMember != 0)
                    {
                        // Accessors are static calls. Writes must dispatch virtually:
                        // a non-virtual call would bypass the console's synchronized writer.
                        bool accessor = consoleMember == ConsoleMetadata.StandardOutput ||
                            consoleMember == ConsoleMetadata.StandardError;
                        if (opcode != (accessor ? 0x28 : 0x6f)) return -2;
                        records[slot] = accessor ? BranchIl.ConsoleWriter : BranchIl.ConsoleWrite;
                        records[slot + 1] = accessor ? ConsoleWasm.Stream(consoleMember) : consoleMember;
                        hostUse[0] = hostUse[0] | WasmImports.Console;
                        continue;
                    }
                    // call Object::.ctor runs the empty base constructor; newobj allocates a
                    // fresh plain object of the canonical root (decision 0057).
                    if ((opcode == 0x28 || opcode == 0x73) && !addressed &&
                        ObjectLayouts.IsObjectConstructor(image, heaps, layout, member))
                    {
                        records[slot] = opcode == 0x73 ? BranchIl.NewRootObject : BranchIl.BaseCtor;
                        continue;
                    }
                    int primitiveFormat = !addressed && opcode == 0x28 ? PrimitiveFormatting.Identify(image, heaps, layout, member) : 0;
                    if (primitiveFormat != 0)
                    {
                        records[slot] = BranchIl.FormatPrimitive;
                        records[slot + 1] = primitiveFormat;
                        continue;
                    }
                    if (!addressed && opcode == 0x28 && CoreStringJoin.IsConcatSpansReference(image, layout, heaps, member))
                    {
                        // #232: String.Concat(ReadOnlySpan<string?>) from any assembly, the separator-less join.
                        int empty = StringLiterals.Empty(globals);
                        if (empty < 0) return empty;
                        records[slot] = BranchIl.JoinStringSpans;
                        records[slot + 1] = empty;
                        records[slot + 3] = CoreStringJoin.NoSeparator;
                        continue;
                    }
                    int stringMember = addressed ? 0 : StringMetadata.Member(image, heaps, layout, member);
                    if ((stringMember == StringMetadata.OrdinalEquals || stringMember == StringMetadata.OrdinalUnequal) &&
                        opcode == 0x28)
                    {
                        // The operand selects op_Inequality, which negates the ordinal result.
                        records[slot] = BranchIl.StringEquals;
                        records[slot + 1] = stringMember == StringMetadata.OrdinalUnequal ? 1 : 0;
                        continue;
                    }
                    if (stringMember == StringMetadata.ConcatArray && opcode == 0x28)
                    {
                        int empty = StringLiterals.Empty(globals);
                        if (empty < 0) return empty;
                        int vector = ObjectLayouts.RegisterArray(objects, String);
                        if (vector < 0) return vector;
                        records[slot] = BranchIl.JoinStringArray;
                        records[slot + 1] = empty;
                        continue;
                    }
                    if ((stringMember == StringMetadata.ConcatThree || stringMember == StringMetadata.ConcatFour) && opcode == 0x28)
                    {
                        int empty = StringLiterals.Empty(globals);
                        if (empty < 0) return empty;
                        records[slot] = BranchIl.JoinManyStrings;
                        records[slot + 1] = empty;
                        records[slot + 3] = stringMember == StringMetadata.ConcatThree ? 3 : 4;
                        continue;
                    }
                    bool joinStrings = stringMember == StringMetadata.Concat && opcode == 0x28;
                    if (joinStrings || stringMember == StringMetadata.FromChars && opcode == 0x73)
                    {
                        int empty = StringLiterals.Empty(globals);
                        if (empty < 0) return empty;
                        records[slot] = joinStrings ? BranchIl.JoinStrings : BranchIl.StringFromChars;
                        records[slot + 1] = empty;
                        continue;
                    }
                    if ((stringMember == StringMetadata.Length || stringMember == StringMetadata.Character) &&
                        (opcode == 0x6f || opcode == 0x28))
                    {
                        records[slot] = stringMember == StringMetadata.Length
                            ? BranchIl.StringLength : BranchIl.StringCharacter;
                        continue;
                    }
                    int delegateMember = addressed ? 0 : DelegateMetadata.Member(image, heaps, layout, member);
                    if (delegateMember == DelegateMetadata.Invoke && opcode == 0x6f)
                    {
                        records[slot] = BranchIl.InvokeDelegate;
                        records[slot + 1] = Delegate;
                        continue;
                    }
                    if (delegateMember == 0 && stringMember == 0 && constructorType == Delegate && bundle.Length != 0)
                    {
                        var symbol = new int[8];
                        bool baseCall = opcode == 0x28 && callerReceiver >= ObjectLayouts.FirstClass &&
                            ObjectLayouts.IsConstructor(image, heaps, layout, callerRow);
                        if (callerType == 0) callerType = ObjectLayouts.Owner(image, heaps, layout, callerRow, false);
                        if (callerType < 0) return -1;
                        int resolved = AssemblyBundle.Resolve(bundle, image, layout, heaps, owner, member, opcode, baseCall, objects, symbol,
                            context, callerType, allowVirtual: !addressed, valueAddress: addressed, callerMethodArguments: methodArguments,
                            callerReceiver: addressed ? 0 : callerReceiver);
                        if (resolved < 0) return resolved;
                        int targetOwner = symbol[0], targetRow = symbol[1], targetContext = symbol[3];
                        if (opcode == 0x28 && finalizers != null && finalizers.IsSuppression(targetOwner, targetRow))
                        {
                            if (!tracksFinalizers) return Reemit;
                            records[slot] = BranchIl.SuppressFinalizer;
                            continue;
                        }
                        int primitiveReceiver = symbol[7];
                        if (primitiveReceiver != 0 && PrimitiveReceivers.IsNominalContext(objects, context, targetOwner, symbol[6]))
                            primitiveReceiver = 0;
                        // Lane C3b (Stage 692): `call` (never callvirt) to a value type's virtual method, such as
                        // Size.Equals(Size) implementing IEquatable<Size>: a direct call with the value receiver, as a
                        // constrained call to the same method already registers it.
                        int directValueReceiver = 0;
                        if (address < 0) targetContext = ~targetContext;
                        else if (opcode == 0x28 && !addressed && symbol[6] != 0 && primitiveReceiver == 0)
                        {
                            int receiver = targetContext != 0 ? targetContext : ObjectLayouts.Find(objects, targetOwner, symbol[6], new int[0]);
                            // #401: the declaring value type may not have a layout yet, for example a COM
                            // interface struct reached only through a pointer field of a generic class
                            // (WinForms' StandardDispatch<T>._typeInfo->AddRef()). Register it now so the
                            // call takes a location (or native) receiver instead of failing stack analysis.
                            if (receiver == 0)
                            {
                                receiver = RegisterDeclaringValue(bundle, objects, targetOwner, symbol[6]);
                                if (receiver < 0 && receiver != -2) return receiver;
                            }
                            if (receiver > 0 && UsesLocationReceiver(objects, receiver)) targetContext = ~targetContext;
                            if (receiver > 0 && (symbol[4] & 0x40) != 0 && ObjectLayouts.IsValueType(objects, receiver))
                                directValueReceiver = receiver;
                        }
                        int linked = Lookup(owners, rows, contexts, bases, indices, functions, targetOwner, targetRow, targetContext);
                        bool virtualMethod = (symbol[4] & 0x40) != 0;
                        // A final implementation in a closed class uses the closed method body.
                        // Keep callvirt's null check even when dispatch cannot select another body.
                        bool finalClosedMethod = targetContext > 0 && (symbol[4] & 0x20) != 0;
                        bool deferred = opcode == 0x6f && virtualMethod && !finalClosedMethod;
                        bool valueKindCandidate = !addressed && (opcode == 0x28 || opcode == 0x6f) &&
                            RuntimeTypeMetadata.IsValueKindCandidate(symbol[4]) ||
                            // Only an unlinked static call is examined, so linked static calls pay no metadata read.
                            opcode == 0x28 && linked < 0 && RuntimeTypeMetadata.IsTypeCodeCandidate(symbol[4]);
                        if (deferred || valueKindCandidate || linked < 0)
                        {
                            byte[] targetImage = bundle.Get(targetOwner);
                            var targetLayout = new int[4];
                            var targetHeaps = new int[8];
                            if (CompressedTables.FindWithHeaps(targetImage, targetLayout, targetHeaps) < 0) return -1;
                            int candidate = valueKindCandidate ?
                                RuntimeTypeMetadata.CoreTypeDescriptorOperation(targetImage, targetHeaps, targetLayout, targetRow) : 0;
                            if (deferred || candidate == RuntimeTypeMetadata.ValueKind || candidate == RuntimeTypeMetadata.InterfaceKind ||
                                candidate == RuntimeTypeMetadata.TypeCodeKind)
                            {
                                int staged = StageVirtualCall(bundle, targetImage, targetLayout, targetHeaps,
                                    targetOwner, targetRow, objects, records, slot, virtualTypes, virtualUsed, typeCalls, targetContext);
                                if (staged < 0) return staged;
                                continue;
                            }
                            if (linked < 0)
                            {
                                functions = Register(bundle, targetImage, targetLayout, targetHeaps, targetOwner, targetRow,
                                    targetContext, owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions,
                                    allowVirtual: virtualMethod, receiverOverride: primitiveReceiver != 0 ? primitiveReceiver : directValueReceiver);
                                if (functions < 0) return functions;
                                linked = functions - 1;
                            }
                        }
                        if (!IsSharedBundleSignature(signatures, offsets[linked], arities[linked]) ||
                            primitiveReceiver != 0 && signatures[offsets[linked] + 1] != primitiveReceiver) return -2;
                        if (address < 0)
                        {
                            if (!BindLocationCall(records, slot, linked, -address, arities, offsets, signatures)) return -2;
                            continue;
                        }
                        bool linkedValue = symbol[2] != 0 &&
                            ObjectLayouts.IsValueType(objects, signatures[offsets[linked] + 1]) &&
                            signatures[offsets[linked]] == signatures[offsets[linked] + 1] &&
                            IsLinkedConstructor(bundle, targetOwner, targetRow);
                        if (addressed || linkedValue)
                        {
                            bool linkedMethod = !linkedValue && addressed && opcode == 0x28 &&
                                IsLinkedValueMethod(bundle, targetOwner, targetRow, signatures, offsets[linked],
                                    arities[linked], objects);
                            int lowered = LinkValueConstruction(records, slot, opcode == 0x73, linked, linkedValue, linkedMethod,
                                readOnlyReceiver, arities, offsets, signatures, frame, clauses, handlerSlots);
                            if (lowered < 0) return lowered;
                            continue;
                        }
                        if (symbol[2] != 0)
                        {
                            int receiverType = signatures[offsets[linked] + 1];
                            if (signatures[offsets[linked]] != Void || receiverType < ObjectLayouts.FirstClass ||
                                (opcode == 0x73 ? ObjectLayouts.IsAbstract(objects, receiverType) :
                                    !ObjectLayouts.Inherits(objects, callerReceiver, receiverType) && callerReceiver != receiverType))
                                return -2;
                        }
                        records[slot] = opcode == 0x73 ? BranchIl.NewObject : BranchIl.Call;
                        records[slot + 1] = linked;
                        // Bit 0 is the callvirt null check. The upper bits carry the
                        // derived type required on the stack for protected access.
                        records[slot + 3] = (symbol[5] << 1) | (opcode == 0x6f ? 1 : 0);
                        continue;
                    }
                    int pointer = slot - 6 * BranchIl.Width;
                    if ((constructorType == Delegate && delegateMember != DelegateMetadata.Construct) || opcode != 0x73 || pointer < 0 ||
                        records[pointer] != BranchIl.LoadFunction && records[pointer] != BranchIl.LoadVirtualFunction ||
                        records[pointer + 2] != slot / BranchIl.Width)
                        return -2;
                    records[slot] = BranchIl.NewDelegate;
                    records[slot + 1] = constructorType;
                    records[slot + 3] = records[pointer + 3];
                    continue;
                }
                if (kind != BranchIl.Call && kind != BranchIl.NewObject && kind != BranchIl.LoadFunction &&
                    kind != BranchIl.LoadVirtualFunction)
                    continue;
                if (kind != BranchIl.LoadFunction)
                {
                    // Stage 204 (decision 0091): .ctor and Invoke of a delegate TypeDef in this image.
                    var definedKey = new int[1];
                    int defined = GeneralDelegates.DefinedMember(bundle, image, layout, heaps, owner, target, objects, definedKey);
                    if (defined < 0) return defined;
                    if (defined == GeneralDelegates.Invoke)
                    {
                        if (kind != BranchIl.Call || records[slot + 3] == 0 || records[slot + BranchIl.Width + 1] != 0)
                            return -2; // Invoke without callvirt or through an address: no lowering
                        functions = GeneralDelegates.RegisterInvokeHelper(objects, definedKey[0], owner, owners, rows, contexts,
                            arities, offsets, signatures, functions);
                        if (functions < 0) return functions;
                        records[slot + 1] = DelegateShapes.InvokeHelper(objects, definedKey[0]);
                        records[slot + 3] = 1; // callvirt null check: a null delegate raises NullReferenceException
                        continue;
                    }
                    if (defined == GeneralDelegates.Construct)
                    {
                        // ldftn (or ldvirtftn's absence: the pointer must be an ldftn) then newobj, as for
                        // the platform delegates; the ldftn linking checked the target's signature.
                        int pointer = slot - 6 * BranchIl.Width;
                        if (kind != BranchIl.NewObject || pointer < 0 ||
                            records[pointer] != BranchIl.LoadFunction && records[pointer] != BranchIl.LoadVirtualFunction ||
                            records[pointer + 2] != slot / BranchIl.Width)
                            return -2;
                        records[slot] = BranchIl.NewDelegate;
                        records[slot + 1] = definedKey[0];
                        records[slot + 3] = records[pointer + 3];
                        continue;
                    }
                }
                // Issue #304: ldstr "key"; call SR.GetResourceString(string) in CoreLib folds to the
                // neutral resource string, so SR properties compile without ResourceManager.
                // #232: Activator.CreateInstance<T>()'s callvirt RuntimeType::CreateInstanceOfT on typeof(T) (DefaultActivation).
                if (kind == BranchIl.Call && records[slot + 3] == 1 && DefaultActivation.IsCreateInstanceOfT(image, layout, heaps, target))
                {
                    int activated = DefaultActivation.Lower(bundle, objects, globals, records, slot, clauses, owners, rows, contexts,
                        bases, indices, arities, offsets, signatures, functions);
                    if (activated < 0) return activated;
                    functions = activated;
                    continue;
                }
                if (kind == BranchIl.Call && records[slot + 3] == 0)
                {
                    // Decision 0228: CoreLib's Activator.CreateInstance(Type, bool, bool) becomes the module's descriptor activation.
                    if (RuntimeDefaultActivation.IsCore(image, layout, heaps, target))
                    {
                        functions = BindDefaultActivation(bundle, owners, rows, contexts, bases, indices, arities, offsets,
                            signatures, objects, functions, reflection.DefaultActivations);
                        if (functions < 0) return functions;
                        records[slot + 1] = reflection.DefaultActivations.Function;
                        continue;
                    }
                    if (GenericActivationMetadata.IsCoreWrapper(image, layout, heaps, target))
                    {
                        int template = RuntimeGenericActivation.Template(records, slot, clauses);
                        if (template >= 0)
                        {
                            var activation = RuntimeGenericActivation.Bind(bundle, objects, globals, template, functions);
                            if (activation != null)
                            {
                                if (functions >= owners.Length) return -3;
                                int offset = NextSignature(offsets, arities, functions);
                                if (offset + 2 >= signatures.Length) return -3;
                                offsets[functions] = offset;
                                arities[functions] = 2;
                                signatures[offset] = ObjectReference;
                                signatures[offset + 1] = RuntimeTypeMetadata.Type;
                                signatures[offset + 2] = RuntimeTypeMetadata.Type;
                                reflection.AddActivation(activation);
                                records[slot + 1] = functions++;
                                continue;
                            }
                        }
                    }
                    int folded = ResourceStringFolding.FoldResourceCall(image, heaps, layout, records, slot, clauses, literals, literalSize);
                    if (folded < 0) return folded;
                    if (folded > 0) continue;
                    int comparison = RuntimeTypeMetadata.CoreTypeComparison(image, heaps, layout, target);
                    int previous = comparison != 0 ? RuntimeTypeRelations.Previous(records, slot, clauses) : -1;
                    if (previous >= 0 && records[previous] == BranchIl.TypeFromHandle)
                    {
                        // The right operand is a runtime type or null. The
                        // managed operator cannot dispatch a custom Equals.
                        records[slot] = BranchIl.EqualRuntimeDescriptors;
                        records[slot + 1] = RuntimeTypeMetadata.Type;
                        records[slot + 3] = comparison == 3 ? 1 : 0;
                        continue;
                    }
                    // Stage 181 (issue #256): CoreLib's own event accessors call Delegate.Combine/Remove
                    // by MethodDef and cast the result to EventHandler. Lower exactly that shape to the
                    // EventHandler composition records; any other Combine keeps its original body.
                    int composition = CoreLibDelegateDefinitions.CombineMember(image, heaps, layout, records[slot + 1]);
                    if (composition != 0)
                    {
                        int cast = records[slot + 2] * BranchIl.Width;
                        if (cast < records.Length && records[cast] == BranchIl.CastClass &&
                            !ValueOperands.Entry(records, cast / BranchIl.Width, clauses) &&
                            CoreLibDelegateDefinitions.IsEventHandlerTypeDef(image, heaps, layout, records[cast + 1]))
                        {
                            records[slot] = composition == EventMetadata.CombineHandler ? BranchIl.CombineHandler : BranchIl.RemoveHandler;
                            continue;
                        }
                    }
                }
                if (kind == BranchIl.Call)
                {
                    if (records[slot + 3] != 0 && reflection.ResourceOpen != 0 && owner == reflection.ResourceOwner &&
                        ResourceStreamOverloads.IsStringOverloadCall(image, heaps, layout, target) &&
                        ResourceStreamOverloads.FindTyped(image, heaps, layout, reflection.ResourceOpen) == callerRow)
                    {
                        // Swarm G4 (#232): RuntimeAssembly's (Type, string) overload calls the (string) overload on `this`
                        // through Assembly's virtual slot. RuntimeAssembly is sealed, so inside that body the callvirt runs
                        // exactly RuntimeAssembly's bound (string) override, as the user-facing lowering of it does.
                        int linked = Lookup(owners, rows, contexts, bases, indices, functions, owner, reflection.ResourceOpen, 0);
                        if (linked < 0)
                        {
                            functions = Register(bundle, image, layout, heaps, owner, reflection.ResourceOpen, 0,
                                owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions,
                                allowVirtual: true, receiverOverride: RuntimeTypeMetadata.Assembly);
                            if (functions < 0) return functions;
                            linked = functions - 1;
                        }
                        if (signatures[offsets[linked] + 1] != RuntimeTypeMetadata.Assembly) return -2;
                        records[slot + 1] = linked; // a linked Call; +3 keeps the callvirt null check
                        continue;
                    }
                    if (records[slot + 3] != 0 && ReflectionMembers.IsCoreAssemblyEqualityCall(image, heaps, layout, callerRow, target))
                    {
                        // Keep the operator's original reference and null branches. Only
                        // its Equals call on canonical descriptors needs runtime semantics.
                        records[slot] = BranchIl.EqualRuntimeDescriptors;
                        records[slot + 1] = RuntimeTypeMetadata.Assembly;
                        records[slot + 3] = 0;
                        continue;
                    }
                    if (arrayEnumerator && records[slot + 3] == 0 && SzArrayEnumeration.IsArrayLength(image, layout, heaps, target))
                    {
                        records[slot] = BranchIl.ArrayLength;
                        records[slot + 1] = I32; // Array.Length returns int, unlike ldlen.
                        continue;
                    }
                    if (records[slot + 3] == 0 && finalizers != null && finalizers.IsSuppression(owner, target))
                    {
                        if (!tracksFinalizers) return Reemit;
                        records[slot] = BranchIl.SuppressFinalizer;
                        continue;
                    }
                    int entryCall = records[slot + 3] == 0 ? ReflectionMembers.CoreEntryAssemblyMember(image, heaps, layout, target) : 0;
                    if (entryCall == ReflectionMembers.MonoEntryLeaf || entryCall == ReflectionMembers.CoreClrEntryInternal)
                    {
                        int token = PeLocator.ReadManagedEntryToken(bundle.Get(0));
                        if (token < 0 || (token & 0xffffff) > bases[1])
                        {
                            records[slot] = BranchIl.NullLiteral;
                            continue;
                        }
                        int status = reflection.Bind(bundle, globals, literals, literalSize);
                        if (status < 0) return status;
                        records[slot] = BranchIl.LoadStaticField;
                        records[slot + 1] = reflection.Slots[RuntimeReflectionPlan.Width + RuntimeReflectionPlan.Assembly];
                        records[slot + 3] = RuntimeTypeMetadata.Assembly;
                        continue;
                    }
                    if (records[slot + 3] == 0 && RuntimeTypeMetadata.IsCoreGetTypeFromHandle(image, heaps, layout, target))
                    {
                        records[slot] = BranchIl.TypeFromHandle;
                        continue;
                    }
                    if (records[slot + 3] == 0 &&
                        RuntimeInitializerMetadata.IsRunClassConstructor(image, layout, heaps, target, true)) return -2;
                    if (RuntimeTypeMetadata.IsCoreObjectGetType(image, heaps, layout, target))
                    {
                        records[slot] = BranchIl.GetObjectType;
                        continue;
                    }
                    if (records[slot + 3] != 0 && ReflectionMembers.IsCoreTypeAssemblyGetter(image, heaps, layout, target))
                    {
                        // CoreLib's virtual Type.Assembly uses the same descriptor
                        // as external callers that refer to this declaration.
                        int status = reflection.Bind(bundle, globals, literals, literalSize);
                        if (status < 0) return status;
                        records[slot] = BranchIl.ReadReflection;
                        records[slot + 1] = ReflectionMembers.TypeAssembly;
                        continue;
                    }
                    if (records[slot + 3] != 0 && ReflectionMembers.IsCoreAssemblyGetType(image, heaps, layout, target))
                    {
                        functions = reflection.AssemblyTypes.Lower(bundle, reflection, records, slot, clauses, globals,
                            literals, literalSize, arities, offsets, signatures, functions);
                        if (functions < 0) return functions;
                        continue;
                    }
                    int coreTypeText = records[slot + 3] != 0 ? ReflectionMembers.CoreTypeTextGetter(image, heaps, layout, target) : 0;
                    if (coreTypeText != 0)
                    {
                        records[slot] = BranchIl.ReadReflection;
                        records[slot + 1] = coreTypeText;
                        continue;
                    }
                    int accessor = StringMetadata.AccessorDefinition(image, heaps, layout, target);
                    if (accessor != 0)
                    {
                        // CoreLib's accessors read the desktop layout. Other
                        // String methods retain their managed IL and use the GC string ABI.
                        records[slot] = accessor == StringMetadata.Length ? BranchIl.StringLength : BranchIl.StringCharacter;
                        continue;
                    }
                }
                if ((kind == BranchIl.NewObject || kind == BranchIl.Call && records[slot + 3] == 0) &&
                    ObjectLayouts.IsCoreObjectConstructor(image, heaps, layout, target))
                {
                    records[slot] = kind == BranchIl.NewObject ? BranchIl.NewRootObject : BranchIl.BaseCtor;
                    continue;
                }
                int targetFlags = MethodDefinitions.ReadColumn(image, layout, target, 2);
                bool virtualMethodLocal = (targetFlags & 0x40) != 0;
                if (virtualMethodLocal && kind == BranchIl.LoadFunction) return -2;
                if (kind == BranchIl.Call && (virtualMethodLocal && records[slot + 3] != 0 ||
                    RuntimeTypeMetadata.IsValueKindCandidate(targetFlags) &&
                    (RuntimeTypeMetadata.CoreTypeDescriptorOperation(image, heaps, layout, target) == RuntimeTypeMetadata.ValueKind ||
                    RuntimeTypeMetadata.CoreTypeDescriptorOperation(image, heaps, layout, target) == RuntimeTypeMetadata.InterfaceKind)))
                {
                    int staged = StageVirtualCall(bundle, image, layout, heaps, owner, target,
                        objects, records, slot, virtualTypes, virtualUsed, typeCalls);
                    if (staged < 0) return staged;
                    continue;
                }
                int fieldReceiver = kind == BranchIl.Call ? records[slot + BranchIl.Width + 1] : 0;
                int key = fieldReceiver < 0 ? -1 : 0, localPrimitiveReceiver = 0, localValueReceiver = 0;
                bool valueTarget = false;
                if (kind == BranchIl.Call && fieldReceiver == 0 && records[slot + 3] == 0 &&
                    (MethodDefinitions.ReadColumn(image, layout, target, 2) & 0x10) == 0 &&
                    !ObjectLayouts.IsConstructor(image, heaps, layout, target))
                {
                    int declaring = ObjectLayouts.Owner(image, heaps, layout, target, false);
                    if (declaring < 1) return -1;
                    if (!PrimitiveReceivers.IsNominalContext(objects, context, owner, declaring))
                        localPrimitiveReceiver = PrimitiveReceivers.DirectReceiver(image, layout, heaps, declaring, target);
                    if (localPrimitiveReceiver == 0)
                    {
                        int receiver = ObjectLayouts.Find(objects, owner, declaring, new int[0]);
                        // A pointer can reach a value method before any managed
                        // use registers the struct. Leave reference receiver
                        // selection to MethodShape, including CoreLib's root.
                        if (receiver == 0 && !virtualMethodLocal)
                            receiver = BundleLayouts.RegisterValue(bundle, image, layout, heaps, owner, declaring, objects);
                        // An unrewritten IL receiver of a value method is a byref.
                        // Address scans that substituted a snapshot mark the call separately.
                        valueTarget = ObjectLayouts.IsValueType(objects, receiver);
                        if (UsesLocationReceiver(objects, receiver)) key = -1;
                        // Stage 692: a direct `call` to the value type's own virtual method takes the value receiver.
                        if (valueTarget && virtualMethodLocal) localValueReceiver = receiver;
                    }
                }
                // Stage 692: the same for a field or location receiver (`holder.Value.Equals(...)`).
                if (kind == BranchIl.Call && virtualMethodLocal && localValueReceiver == 0 && fieldReceiver != 0 && records[slot + 3] == 0 &&
                    (MethodDefinitions.ReadColumn(image, layout, target, 2) & 0x10) == 0)
                {
                    int declaring = ObjectLayouts.Owner(image, heaps, layout, target, false);
                    int receiver = declaring < 1 ? 0 : ObjectLayouts.Find(objects, owner, declaring, new int[0]);
                    if (receiver > 0 && ObjectLayouts.IsValueType(objects, receiver)) localValueReceiver = receiver;
                }
                // Stage 823: a body compiled for a box arm (VirtualDispatch.ExpandBoxes)
                // has the primitive's nominal struct as `this`, so its direct calls on
                // `this` (an addressed receiver) take the struct. Every other direct or
                // constrained caller of the same method takes the primitive's cell
                // (DirectReceiver), registered at context 0. Key the struct variant by
                // the nominal context, as ExpandBoxes keys the arm itself, so the two
                // receiver representations never share one function entry
                // (UIntPtr.Equals(object) calls Equals(nuint) on `this`, while
                // GenericEqualityComparer<nuint> calls it on the cell).
                if (kind == BranchIl.Call && fieldReceiver >= 0 && localPrimitiveReceiver == 0 && records[slot + 3] == 0 &&
                    (targetFlags & 0x10) == 0 && !ObjectLayouts.IsConstructor(image, heaps, layout, target))
                {
                    int declaring = ObjectLayouts.Owner(image, heaps, layout, target, false);
                    if (declaring > 0 && PrimitiveReceivers.IsNominalContext(objects, context, owner, declaring) &&
                        PrimitiveReceivers.DirectReceiver(image, layout, heaps, declaring, target) != 0)
                    {
                        key = context;
                        localValueReceiver = context;
                    }
                }
                // The clone shares the metadata identity and ABI. All ordinary
                // calls, exports and function pointers still use the original index.
                int[] targetIndices = kind == BranchIl.Call && key == 0 && context == 0 &&
                    methodArguments == null && fieldReceiver == 0 && localPrimitiveReceiver == 0 &&
                    !valueTarget && records[slot + 3] == 0 &&
                    FalseBooleanSpecializations.CanSpecialize(image, layout, heaps, callerRow, target, targetFlags, records, slot, clauses)
                    ? falseBooleans.Indices(indices.Length) : indices;
                int index = Lookup(owners, rows, contexts, bases, targetIndices, functions, owner, target, key);
                if (index < 0)
                {
                    functions = Register(bundle, image, layout, heaps, owner, target, key, owners, rows, contexts, bases, targetIndices,
                        arities, offsets, signatures, objects, functions, allowVirtual: virtualMethodLocal && kind == BranchIl.Call,
                        receiverOverride: localPrimitiveReceiver != 0 ? localPrimitiveReceiver : localValueReceiver);
                    if (functions < 0) return functions;
                    index = functions - 1;
                }
                if (kind == BranchIl.Call)
                    NativeByteArguments.Bind(signatures, offsets[index], arities[index], hostUse, frame, 512, records);
                if (fieldReceiver < 0)
                {
                    if (!BindLocationCall(records, slot, index, -fieldReceiver, arities, offsets, signatures)) return -2;
                    continue;
                }
                int signature = offsets[index];
                if (localPrimitiveReceiver != 0 && signatures[signature + 1] != localPrimitiveReceiver) return -2;
                bool hasReceiver = arities[index] > 0 && StackType(signatures[signature + 1]) >= ObjectLayouts.FirstClass;
                bool localValue = kind != BranchIl.LoadFunction &&
                    IsValueConstructor(image, layout, heaps, target, signatures, signature, arities[index], objects);
                bool addressedCall = kind == BranchIl.Call && records[slot + BranchIl.Width + 1] != 0;
                if (localValue || addressedCall)
                {
                    if (kind == BranchIl.Call && records[slot + 3] != 0) return -2; // callvirt on a constructor
                    bool localMethod = !localValue && addressedCall && records[slot + 3] == 0 &&
                        IsValueMethod(image, layout, heaps, target, signatures, signature, arities[index], objects);
                    int lowered = LinkValueConstruction(records, slot, kind == BranchIl.NewObject, index, localValue, localMethod,
                        readOnlyReceiver, arities, offsets, signatures, frame, clauses, handlerSlots);
                    if (lowered < 0) return lowered;
                    continue;
                }
                if (kind == BranchIl.LoadFunction)
                {
                    // Decision 0078: an ldftn that feeds no delegate constructor takes a
                    // static method's address as a table-2 slot. Instance pointers stay diagnosed.
                    // Only the delegate constructor shape counts: an ordinary constructor can take
                    // a function pointer straight from ldftn (Codex review of c6b68c7).
                    bool instance = (MethodDefinitions.ReadColumn(image, layout, target, 2) & 0x10) == 0;
                    int linkedTarget = LinkFunctionPointer(bundle, image, heaps, layout, owner, records, slot, index, instance,
                        hasReceiver, signature, arities, signatures, thunks, context, methodArguments, objects, pointers);
                    if (linkedTarget < 0) return linkedTarget;
                    continue;
                }
                if (kind == BranchIl.NewObject)
                {
                    if (!hasReceiver || signatures[signature] != Void ||
                        !ObjectLayouts.IsConstructor(image, heaps, layout, target) ||
                        ObjectLayouts.IsAbstract(objects, signatures[signature + 1]))
                        return -2;
                }
                else if (records[slot + 3] != 0)
                {
                    // The canonical String receiver has a GC representation
                    // even though it is below the nominal class type range.
                    if ((!hasReceiver && (arities[index] == 0 || signatures[signature + 1] != String)) ||
                        (MethodDefinitions.ReadColumn(image, layout, target, 2) & 0x10) != 0)
                        return -2;
                }
                records[slot + 1] = index;
            }
            for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
            {
                int kind = records[slot];
                if ((kind == BranchIl.Branch || kind == BranchIl.Conditional) &&
                    records[records[slot + 1] * BranchIl.Width] == BranchIl.NewDelegate)
                {
                    if (location.Length != 0) location[2] = slot / BranchIl.Width;
                    return -1;
                }
            }
            return functions;
        }

        private static int PrimitiveArrayAccess(int element, bool load)
        {
            // Reuse the normal array instructions after substituting !0 or !!0,
            // preserving the sign extension selected by the CLI element type.
            switch (ArrayTypeRefs.Storage(element))
            {
                case Bytes: return load ? element == 4 ? 0x90 : 0x91 : 0x9c;
                case Chars: return load ? element == 6 ? 0x92 : 0x93 : 0x9d;
                case Ints: return load ? 0x94 : 0x9e;
                case Longs: return load ? 0x96 : 0x9f;
                case NativeVector: return load ? 0x97 : 0x9b;
                case Singles: return load ? 0x98 : 0xa0;
                case Doubles: return load ? 0x99 : 0xa1;
                default: return 0;
            }
        }

        private static void RecordScopedNativeField(BundleImages bundle, int[] objects, int[] records, int slot,
            int type, int field)
        {
            if (records.Length <= slot + 2 * BranchIl.Width + 3) return;
            var native = new int[2];
            int owner = ObjectLayouts.AssemblyOf(objects, type);
            int definition = ObjectLayouts.TypeDef(objects, type);
            if (NativeValueLayouts.Field(bundle, owner, definition, field, native, scopedFrame: true) != 0) return;
            records[slot + 2 * BranchIl.Width + 2] = native[0] + 1;
            records[slot + 2 * BranchIl.Width + 3] = native[1];
        }

        // Stage 694: an instance property setter (SpecialName `set_…`, not static) declared by the caller's own type.
        private static bool IsOwnSetter(byte[] image, int[] layout, int[] heaps, int target, int callerRow)
        {
            int flags = MethodDefinitions.ReadColumn(image, layout, target, 2);
            if ((flags & 0x810) != 0x800) return false;
            if (ObjectLayouts.Owner(image, heaps, layout, target, false) != ObjectLayouts.Owner(image, heaps, layout, callerRow, false))
                return false;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, target, 3);
            uint at = (uint)heaps[2] + name;
            return name + 4 <= (uint)heaps[3] && image[at] == (byte)'s' && image[at + 1] == (byte)'e' &&
                image[at + 2] == (byte)'t' && image[at + 3] == (byte)'_';
        }

        // #232 (CsWin32's HandleRef<THandle>): a generic struct's constructor reaches its own setter through a MemberRef
        // on the self-instantiation, `call instance void HandleRef`1<!0>::set_Handle(!0)`, not a MethodDef. The parent
        // must be GENERICINST VALUETYPE <the caller's TypeDef> with exactly !0..!n-1, so the call binds to this
        // constructor's own instantiation, and the member an instance `set_` method.
        private static bool IsOwnGenericSetter(byte[] image, int[] layout, int[] heaps, int member, int callerRow)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0 ||
                (reference[AssemblyReferences.ParentType] & 3) != 2) return false;
            int limit = heaps[0] + heaps[1];
            var next = new int[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + reference[AssemblyReferences.GenericParent], limit, next);
            int at = next[0], end = at + size;
            if (size < 4 || end > limit || image[at] != 0x15 || image[at + 1] != 0x11) return false;
            int declaring = ObjectLayouts.Owner(image, heaps, layout, callerRow, false);
            if (declaring < 1 || ImageBytes.CompressedUnsigned(image, at + 2, end, next) != declaring << 2) return false;
            int arity = ImageBytes.CompressedUnsigned(image, next[0], end, next);
            for (int index = 0; index < arity; index++)
                if (next[0] >= end || image[next[0]] != 0x13 || ImageBytes.CompressedUnsigned(image, next[0] + 1, end, next) != index)
                    return false;
            if (arity < 1 || next[0] != end) return false;
            uint name = (uint)reference[4], text = (uint)heaps[2] + name;
            int signature = reference[5];
            if (name + 4 > (uint)heaps[3] || image[text] != (byte)'s' || image[text + 1] != (byte)'e' || image[text + 2] != (byte)'t' ||
                image[text + 3] != (byte)'_' || signature < 1 || signature >= heaps[1]) return false;
            size = ImageBytes.CompressedUnsigned(image, heaps[0] + signature, limit, next);
            return size > 0 && next[0] < limit && (image[next[0]] & 0x20) != 0; // HASTHIS
        }

        // #232 (Claude, swarm G1; decision 0238): explicit-layout values too. Their `this` stores rewrite the slot at the
        // location (ExplicitValueWasm.UpdateAtLocation) and their reads take the location's snapshot, so a callee observes a
        // write through another alias during the call, as the CLR's byref receiver does.
        private static bool UsesLocationReceiver(int[] objects, int receiver) => ObjectLayouts.IsValueType(objects, receiver);

        private static bool BindLocationCall(int[] records, int slot, int function, int storage,
            int[] arities, int[] offsets, int[] signatures)
        {
            int argumentCount = records[slot + 2 * BranchIl.Width + 1];
            if (argumentCount != arities[function] || signatures[offsets[function] + 1] != ValueLocation(storage)) return false;
            records[slot] = BranchIl.Call;
            records[slot + 1] = function;
            records[slot + 3] = 0;
            return true;
        }

        // Value-type constructors use the receiver-in, value-out ABI of
        // decision 0042. newobj supplies the zero default; call on a
        // location's address supplies that location's current value.
        private static int LinkValueConstruction(int[] records, int slot, bool newObject, int function, bool valueConstructor,
            bool valueMethod, bool readOnlyReceiver, int[] arities, int[] offsets, int[] signatures, int[] frame, int[] clauses,
            byte[] handlerSlots)
        {
            int local = records[slot + BranchIl.Width + 1] - 1;
            if (newObject)
            {
                // [arguments] -> newobj -> [S] on a fresh unaliased value.
                if (!valueConstructor || local >= 0) return -2;
                records[slot] = BranchIl.NewObject;
                records[slot + 1] = function;
                records[slot + 3] = 0;
                return 0;
            }
            if (local == ValueOperands.TemporaryValueReceiver - 1)
            {
                // [S value] -> call S::M -> [result]: M only reads its snapshot receiver (decision 0049; ValueOperands.FieldChainCall).
                if (!valueMethod || arities[function] != 1) return -2;
                records[slot] = BranchIl.Call;
                records[slot + 1] = function;
                records[slot + 3] = 0;
                return 0;
            }
            // Any other call through a value address (a byref receiver or a
            // virtual method) would need general managed byrefs.
            if (local < 0 || !valueConstructor && !valueMethod) return -2;
            int arguments = records[slot + 2 * BranchIl.Width + 1] - 1;
            if (arities[function] != arguments + 1 || frame[local] != signatures[offsets[function] + 1]) return -2;
            if (valueMethod)
            {
                // [&value, arguments] -> call S::M -> [result]. The callee only
                // reads its receiver (decision 0049), and the address does not
                // escape this frame, so passing the location's current aggregate
                // observes exactly what the CLR's byref would. The address scan
                // already replaced ldloca with a load of the local.
                records[slot] = BranchIl.Call;
                records[slot + 1] = function;
                records[slot + 3] = 0;
                return 0;
            }
            // A read-only method cannot construct its own receiver in place.
            if (readOnlyReceiver && local == 0) return -2;
            // The callee's writes reach the location only when it returns. If
            // the constructor throws inside a protected range, a handler in this
            // frame could observe the CLR's partly constructed location, which
            // this ABI cannot show. Decision 0108 admits the call when only
            // finally handlers that never name the local can run before the
            // exception leaves the frame (`using` of a struct inside try/finally).
            if (!ProtectedValueConstruction.Unobservable(handlerSlots, clauses, slot / BranchIl.Width, local)) return -2;
            records[slot] = BranchIl.ConstructValue;
            records[slot + 1] = function;
            records[slot + 3] = local;
            return 0;
        }

        // An instance .ctor on a value type, after MethodShape gave it the value result.
        private static bool IsValueConstructor(byte[] image, int[] layout, int[] heaps, int row, int[] signatures, int signature,
            int arity, int[] objects) =>
            arity > 0 && ObjectLayouts.IsValueType(objects, signatures[signature + 1]) &&
            signatures[signature] == signatures[signature + 1] &&
            (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0 &&
            ObjectLayouts.IsConstructor(image, heaps, layout, row);

        // The MemberRef signature declares HASTHIS (ECMA-335 II.23.2.1).
        private static bool MemberHasThis(byte[] image, int[] heaps, int[] layout, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0) return false;
            int index = reference[5];
            if (index < 1 || index >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + index, end, next);
            return size > 0 && size <= end - next[0] && (image[next[0]] & 0x20) != 0;
        }

        // A non-constructor instance method whose receiver is a value type.
        private static bool IsValueMethod(byte[] image, int[] layout, int[] heaps, int row, int[] signatures, int signature,
            int arity, int[] objects) =>
            arity > 0 && ObjectLayouts.IsValueType(objects, signatures[signature + 1]) &&
            (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0 &&
            !ObjectLayouts.IsConstructor(image, heaps, layout, row);

        private static bool IsLinkedValueMethod(BundleImages bundle, int owner, int row,
            int[] signatures, int signature, int arity, int[] objects)
        {
            byte[] targetImage = bundle.Get(owner);
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(targetImage, targetLayout, targetHeaps) < 0) return false;
            return IsValueMethod(targetImage, targetLayout, targetHeaps, row, signatures, signature, arity, objects);
        }

        private static bool IsLinkedConstructor(BundleImages bundle, int owner, int row)
        {
            byte[] targetImage = bundle.Get(owner);
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(targetImage, targetLayout, targetHeaps) < 0) return false;
            return ObjectLayouts.IsConstructor(targetImage, targetHeaps, targetLayout, row);
        }

        private static int StageVirtualCall(BundleImages bundle, byte[] image,
            int[] layout, int[] heaps, int owner, int row, int[] objects, int[] records, int slot,
            int[] types, int[] used, RuntimeTypeCalls typeCalls, int closed = 0)
        {
            int declaring = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (declaring < 1) return -1;
            int receiver = closed != 0 ? closed : ObjectLayouts.IsCoreObjectType(image, heaps, layout, declaring << 2) ? ObjectReference :
                PlatformTypeReferences.IsString(image, heaps, layout, declaring << 2) ? String :
                BundleLayouts.Register(bundle, image, layout, heaps, owner, declaring, objects);
            if (receiver < 0) return receiver;
            if (ObjectLayouts.IsValueType(objects, receiver)) return -2;
            int shape = used[0];
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            // #315: static Type.GetTypeCode(Type) is staged like a descriptor getter; its Type argument
            // takes the receiver's place, so its signature is read without an implicit this.
            bool staticMethod = (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) != 0;
            int arity = SignatureTypes.Read(bundle, image, heaps, blob, types, shape,
                staticMethod ? 0 : receiver, layout, objects, owner, closed);
            if (arity < 1) return arity < 0 ? arity : -1;
            // Descriptor getters take only the receiver; decision 0188's IsAssignableFrom also takes one Type argument.
            int operation = arity <= 2 ? RuntimeTypeMetadata.CoreTypeDescriptorOperation(image, heaps, layout, row) : 0;
            if (arity == 2 && operation != RuntimeTypeMetadata.AssignableFromKind &&
                operation != RuntimeTypeMetadata.SubclassOfKind) operation = 0;
            if (operation != RuntimeTypeMetadata.GenericDefinition && RuntimeTypeLocals.IsLinkedSystemType(bundle, objects, types[shape]))
                types[shape] = RuntimeTypeMetadata.Type;
            typeCalls.ApplyVirtualArguments(bundle, owner, row, types, shape, objects);
            if (!IsSharedBundleSignature(types, shape, arity)) return -2;
            used[0] = shape + arity + 1;
            records[slot] = BranchIl.VirtualCall;
            records[slot + 1] = shape;
            records[slot + 3] = arity;
            // The following four IL bytes are the token operand. Their
            // record kinds remain zero, so no control-flow edge enters them.
            records[slot + BranchIl.Width + 1] = owner;
            if (operation == RuntimeTypeMetadata.GenericKind)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeIsGeneric;
            if (operation == RuntimeTypeMetadata.GenericDefinition)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeGenericDefinition;
            if (operation == RuntimeTypeMetadata.EnumUnderlyingKind)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeEnumUnderlying;
            if (operation == RuntimeTypeMetadata.AssignableFromKind)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeAssignableFrom;
            if (operation == RuntimeTypeMetadata.SubclassOfKind)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeSubclassOf;
            if (operation == RuntimeTypeMetadata.EnumKind)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeIsEnum;
            if (operation == RuntimeTypeMetadata.GenericDefinitionKind)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeIsGenericDefinition;
            if (operation == RuntimeTypeMetadata.MemberTypeKind)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeMemberType;
            if (operation == RuntimeTypeMetadata.TypeCodeKind)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeCode;
            else if (staticMethod) return -2;
            if (operation == RuntimeTypeMetadata.ValueKind)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeIsValue;
            if (operation == RuntimeTypeMetadata.InterfaceKind)
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeIsInterface;
            if (operation == RuntimeTypeMetadata.GenericArguments)
            {
                int vector = RegisterArray(objects, RuntimeTypeMetadata.Type);
                if (vector < 0) return vector;
                records[slot + BranchIl.Width + 2] = BranchIl.RuntimeTypeGenericArguments;
                records[slot + 2 * BranchIl.Width + 1] = vector;
                records[slot + 2 * BranchIl.Width + 2] = types[shape];
            }
            if (MonoAssemblyNameMetadata.IdentifySlot(image, layout, heaps, row) == arity)
                records[slot + BranchIl.Width + 2] = MonoAssemblyNameMetadata.GetNameSlot;
            // Swarm G4 (#232): an instance virtual declared by CoreLib's System.Reflection.Assembly (left to Mono's own slot above).
            if (records[slot + BranchIl.Width + 2] == 0 && ResourceStreamOverloads.IsCoreAssemblyMember(image, heaps, layout, row))
                records[slot + BranchIl.Width + 2] = BranchIl.AssemblyDescriptorSlot;
            records[slot + BranchIl.Width + 3] = row;
            return 0;
        }

        private static int LinkVirtualCalls(BundleImages bundle, int[] records,
            int[] depths, int[] states, byte[] allocatedStates, int maximum, int[] types, int[] owners, int[] rows, int[] contexts, int[] bases,
            int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects, int functions, int[] location,
            VirtualDispatch dispatch, int callerOwner, int callerRow, MethodInstantiations instantiations,
            RuntimeReflectionPlan reflection)
        {
            for (int pc = 0; pc < depths.Length; pc++)
            {
                int slot = pc * BranchIl.Width;
                if (records[slot] != BranchIl.VirtualCall || depths[pc] == 0) continue;
                if (location.Length != 0) location[2] = pc;
                int shape = records[slot + 1], arity = records[slot + 3];
                int receiver = pc * maximum + depths[pc] - 1 - arity;
                int actual = states[receiver], declared = types[shape + 1];
                int bound = actual == NullValue ? declared : actual;
                int owner = records[slot + BranchIl.Width + 1], row = records[slot + BranchIl.Width + 3];
                int operation = records[slot + BranchIl.Width + 2];
                // A static GetTypeCode staged as a descriptor read has no virtual body to fall back to.
                if (operation == BranchIl.RuntimeTypeCode && actual != NullValue &&
                    !RuntimeTypeGenericKind.IsDescriptorReceiver(actual) && !ObjectLayouts.IsDescriptorReference(objects, actual))
                    return -2;
                // Decision 0188: IsAssignableFrom takes the descriptor table only when its argument is a Type value too.
                if ((operation == BranchIl.RuntimeTypeAssignableFrom || operation == BranchIl.RuntimeTypeSubclassOf) &&
                    !StackDepths.RelationArgument(objects, states[receiver + 1], operation)) operation = 0;
                if ((operation == BranchIl.RuntimeTypeIsGeneric || operation == BranchIl.RuntimeTypeGenericDefinition ||
                    operation == BranchIl.RuntimeTypeEnumUnderlying || operation == BranchIl.RuntimeTypeAssignableFrom ||
                    operation == BranchIl.RuntimeTypeSubclassOf ||
                    operation == BranchIl.RuntimeTypeGenericArguments || operation == BranchIl.RuntimeTypeIsEnum || operation == BranchIl.RuntimeTypeIsValue ||
                    operation == BranchIl.RuntimeTypeIsInterface ||
                    operation == BranchIl.RuntimeTypeIsGenericDefinition || operation == BranchIl.RuntimeTypeCode ||
                    operation == BranchIl.RuntimeTypeMemberType) &&
                    (RuntimeTypeGenericKind.IsDescriptorReceiver(actual) || TypeClassDescriptor(objects, actual, operation) ||
                        operation == BranchIl.RuntimeTypeCode && actual == NullValue))
                {
                    // Select the descriptor path only after dataflow has seen
                    // every predecessor. Nominal receivers keep virtual dispatch.
                    // Decision 0110: a Type-class receiver (for example a Type[] element) holds a descriptor
                    // while the program allocates no Type subclass; the first such read is located if one does.
                    if (ObjectLayouts.IsDescriptorReference(objects, actual) && reflection.TypeClassRead[0] < 0)
                        CompileLocation.Set(reflection.TypeClassRead, callerOwner, callerRow, pc);
                    if (operation == BranchIl.RuntimeTypeGenericDefinition)
                    {
                        functions = reflection.GenericDefinitions.BindFailure(bundle, owner, owners, rows, contexts,
                            bases, indices, arities, offsets, signatures, objects, functions);
                        if (functions < 0) return functions;
                        dispatch.AddAllocation(reflection.GenericDefinitions.ExceptionType);
                    }
                    if (operation == BranchIl.RuntimeTypeSubclassOf)
                    {
                        // Decision 0188: IsSubclassOf(null) runs CoreLib's own ArgumentNullException.Throw("type").
                        functions = reflection.TypeRelations.BindSubclassFailure(bundle, owner, owners, rows, contexts,
                            bases, indices, arities, offsets, signatures, objects, functions);
                        if (functions < 0) return functions;
                    }
                    if (operation == BranchIl.RuntimeTypeEnumUnderlying)
                    {
                        // Decision 0188: a non-enum descriptor runs CoreLib's own RuntimeType.ThrowMustBeEnum.
                        functions = reflection.EnumUnderlyingTypes.BindFailure(bundle, owner, owners, rows, contexts,
                            bases, indices, arities, offsets, signatures, objects, functions);
                        if (functions < 0) return functions;
                    }
                    if (operation == BranchIl.RuntimeTypeGenericArguments)
                    {
                        int vector = records[slot + 2 * BranchIl.Width + 1];
                        int result = reflection.GenericArguments.Bind(owner, vector);
                        if (result < 0) return result;
                        records[slot + 1] = vector;
                    }
                    records[slot] = operation;
                    continue;
                }
                if (actual == RuntimeTypeMetadata.Type && declared == ObjectReference && arity == 1 && types[shape] == String)
                {
                    byte[] source = bundle.Get(owner);
                    var layout = new int[4];
                    var heaps = new int[8];
                    if (CompressedTables.FindWithHeaps(source, layout, heaps) < 0) return -1;
                    if (RuntimeTypeMetadata.IsCoreObjectToString(source, heaps, layout, row))
                    {
                        records[slot] = BranchIl.RuntimeTypeDisplayName;
                        continue;
                    }
                }
                bool allocated = allocatedStates[receiver] != 0;
                int function;
                if (operation == MonoAssemblyNameMetadata.GetNameSlot && actual == RuntimeTypeMetadata.Assembly)
                {
                    // Select only after stack provenance identifies the canonical
                    // runtime receiver. Authored Assembly subclasses keep their slots.
                    byte[] source = bundle.Get(owner);
                    var layout = new int[4];
                    var heaps = new int[8];
                    if (CompressedTables.FindWithHeaps(source, layout, heaps) < 0) return -1;
                    int body = MonoAssemblyNameMetadata.ResolveRuntimeBody(source, layout, heaps, row, arity);
                    // Swarm G4 (#232): CoreCLR's CoreLib has no Mono runtime body, so GetName on the descriptor runs
                    // RuntimeAssembly's own override, as any CoreLib Assembly virtual does (BindAssemblyDescriptorBody).
                    if (body == -2 && ResourceStreamOverloads.IsCoreAssemblyMember(source, heaps, layout, row))
                        function = BindAssemblyDescriptorBody(bundle, owner, row, owners, rows, contexts, bases, indices, arities,
                            offsets, signatures, objects, functions);
                    else if (body < 0) return body;
                    else function = -1;
                    int[] runtimeIndices = reflection.MonoAssemblyNameIndices(indices.Length);
                    if (body >= 0) function = Lookup(owners, rows, contexts, bases, runtimeIndices, functions, owner, body, 0);
                    if (function < 0 && body == -2) return function;
                    if (function < 0)
                    {
                        int status = Register(bundle, source, layout, heaps, owner, body, 0,
                            owners, rows, contexts, bases, runtimeIndices, arities, offsets, signatures, objects, functions,
                            allowVirtual: true, receiverOverride: RuntimeTypeMetadata.Assembly);
                        if (status < 0) return status;
                        function = functions;
                    }
                    if (arities[function] != arity || signatures[offsets[function]] != types[shape] ||
                        signatures[offsets[function] + 1] != RuntimeTypeMetadata.Assembly) return -2;
                }
                else if (operation == BranchIl.AssemblyDescriptorSlot && actual == RuntimeTypeMetadata.Assembly)
                {
                    // Swarm G4 (#232, ManifestBasedResourceGroveler on the ResourceManager path: GetManifestResourceStream(string)
                    // on its RuntimeAssembly `satellite`, and GetName() on the mediator's main assembly): a CoreLib Assembly
                    // virtual on the canonical Assembly descriptor. The descriptor is the sealed RuntimeAssembly, so the call
                    // runs exactly RuntimeAssembly's override (its bound GetManifestResourceStream(string) is the decision 0059
                    // resource lookup, Stage 783), or Assembly's own body when RuntimeAssembly does not override it. An authored
                    // Assembly subclass is not the descriptor and keeps ordinary dispatch.
                    // RuntimeAssembly's GetManifestResourceStream(string) compiles as the bound resource lookup (decision 0059).
                    int resource = reflection.BindResource(bundle);
                    if (resource < 0 && resource != -2) return resource;
                    function = BindAssemblyDescriptorBody(bundle, owner, row, owners, rows, contexts, bases, indices, arities,
                        offsets, signatures, objects, functions);
                    if (function < 0) return function;
                    if (arities[function] != arity || signatures[offsets[function]] != types[shape] ||
                        signatures[offsets[function] + 1] != RuntimeTypeMetadata.Assembly) return -2;
                }
                else if (operation == BranchIl.RuntimeTypeIsValue || operation == BranchIl.RuntimeTypeIsInterface)
                {
                    // A nominal receiver still executes the original wrapper.
                    // Its protected virtual call selects a user-defined override.
                    function = Lookup(owners, rows, contexts, bases, indices, functions, owner, row, 0);
                    if (function < 0)
                    {
                        byte[] source = bundle.Get(owner);
                        var layout = new int[4];
                        var heaps = new int[8];
                        if (CompressedTables.FindWithHeaps(source, layout, heaps) < 0) return -1;
                        int status = Register(bundle, source, layout, heaps, owner, row, 0,
                            owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions);
                        if (status < 0) return status;
                        function = functions;
                    }
                    if (!VirtualSignaturesMatch(arities, offsets, signatures, function, types, shape, arity, actual, objects))
                        return -2;
                }
                else if (allocated || bound == String || ObjectLayouts.IsSealed(objects, bound))
                {
                    function = BindVirtualBody(bundle, objects, actual, allocated, declared, owner, row,
                        owners, rows, contexts, bases, indices, arities, offsets, signatures, functions, instantiations);
                    if (function < 0) return function;
                    int signatureStatus = dispatch.BindShape(bundle, objects, types, shape, arity, signatures, offsets,
                        owners, rows, contexts, function);
                    if (signatureStatus < 0) return signatureStatus;
                    if (!VirtualSignaturesMatch(arities, offsets, signatures, function, types, shape, arity, actual, objects)) return -2;
                }
                else if (SzArrayEnumeration.IsExactArrayType(objects, bound) &&
                    SzArrayEnumeration.IsArrayInterface(objects, bound, declared))
                {
                    // Swarm G4 (#232): an interface call on a receiver statically an exact SZ array (int[] or string[] as
                    // IList<T>, Array.AsReadOnly's ReadOnlyCollection over it) runs SZArrayHelper's member for that array.
                    function = BindVirtualBody(bundle, objects, bound, true, declared, owner, row,
                        owners, rows, contexts, bases, indices, arities, offsets, signatures, functions, instantiations);
                    if (function < 0) return function;
                    int signatureStatus = dispatch.BindShape(bundle, objects, types, shape, arity, signatures, offsets,
                        owners, rows, contexts, function);
                    if (signatureStatus < 0) return signatureStatus;
                    if (!VirtualSignaturesMatch(arities, offsets, signatures, function, types, shape, arity, bound, objects)) return -2;
                }
                else if (declared == ObjectReference && IsArrayReceiver(objects, bound) &&
                    IsRootObjectSlot(bundle, owner, row))
                {
                    // Lane A (Stage 797, #232 rows #1141/#1153: SharedArrayPool<T>.Rent/Return log buffer.GetHashCode()).
                    // No array type overrides Object's ToString, Equals or GetHashCode, so the call on an array
                    // receiver is exactly Object's own body, whatever the vector.
                    function = BindVirtualBody(bundle, objects, ObjectReference, true, ObjectReference, owner, row,
                        owners, rows, contexts, bases, indices, arities, offsets, signatures, functions, instantiations);
                    if (function < 0) return function;
                    int signatureStatus = dispatch.BindShape(bundle, objects, types, shape, arity, signatures, offsets,
                        owners, rows, contexts, function);
                    if (signatureStatus < 0) return signatureStatus;
                }
                else
                {
                    if (ObjectLayouts.IsValueType(objects, bound) ||
                        !Assignable(bound, declared, objects)) return -2;
                    int rootSlot = RootObjectSlots.None;
                    // #232 (startup rows 459, 862, 1024: EqualityComparer<Type> over WinForms' Dictionary<Type, ...> keys):
                    // `constrained. !0 callvirt Object.GetHashCode/Equals` on a Type descriptor (decision 0110). RuntimeType's
                    // overrides are exactly Object's bodies (reference equality, the identity hash), which the root-slot
                    // dispatcher's descriptor arm runs (decision 0163, VirtualDispatch.Write). So the receiver is dispatched
                    // as an Object; ToString keeps the descriptor's own path, and any other slot stays the diagnostic below. A Type-class layout that holds descriptors (MayHoldDescriptor) is
                    // widened the same way for these slots: the root dispatcher also keeps the overrides of any allocated
                    // Type subclass (TypeDelegator), so either kind of receiver runs its own body.
                    if (declared == ObjectReference && bound != ObjectReference &&
                        (bound == RuntimeTypeMetadata.Type || ObjectLayouts.MayHoldDescriptor(objects, bound)))
                    {
                        byte[] slotImage = bundle.Get(owner);
                        var slotLayout = new int[4];
                        var slotHeaps = new int[8];
                        if (CompressedTables.FindWithHeaps(slotImage, slotLayout, slotHeaps) < 0) return -1;
                        int slotKind = RootObjectSlots.Identify(slotImage, slotHeaps, slotLayout, row);
                        // ToString on a descriptor keeps its own display-text path (decision 0053).
                        if (slotKind == RootObjectSlots.Equals || slotKind == RootObjectSlots.GetHashCode) bound = ObjectReference;
                    }
                    if (bound < ObjectLayouts.FirstClass)
                    {
                        // Decision 0163: an Object-typed receiver dispatches CoreLib's ToString, Equals
                        // or GetHashCode slot. Any other root slot stays a located diagnostic.
                        if (bound != ObjectReference || declared != ObjectReference) return -2;
                        byte[] source = bundle.Get(owner);
                        var layout = new int[4];
                        var heaps = new int[8];
                        if (CompressedTables.FindWithHeaps(source, layout, heaps) < 0) return -1;
                        rootSlot = RootObjectSlots.Identify(source, heaps, layout, row);
                        if (rootSlot == RootObjectSlots.None) return -2;
                    }
                    function = dispatch.Add(functions, owner, row, bound, declared, callerOwner, callerRow, pc, rootSlot);
                    if (function < 0) return function;
                    if (function == functions)
                    {
                        if (functions >= rows.Length) return -3;
                        int offset = NextSignature(offsets, arities, functions);
                        if (arity >= signatures.Length - offset) return -3;
                        arities[function] = arity;
                        offsets[function] = offset;
                        for (int i = 0; i <= arity; i++) signatures[offset + i] = types[shape + i];
                        signatures[offset + 1] = bound;
                    }
                }

                if (function == functions) functions++;
                records[slot] = BranchIl.Call;
                records[slot + 1] = function;
                records[slot + 3] = 1; // Preserve the callvirt null check.
            }
            return functions;
        }

        // Whether a Type-class value (not a proven descriptor) takes a descriptor predicate. Decision 0110:
        // such a value holds a descriptor only once descriptors are widened (MayHoldDescriptor). Before that,
        // it is always a real Type subclass instance, so its virtual call dispatches to the override, as a
        // TypeDelegator overriding IsEnum or IsValueTypeImpl does (Stages 280, 287; regressed by #471). The
        // static GetTypeCode has no virtual body, so any Type-class argument takes its descriptor table.
        internal static bool TypeClassDescriptor(int[] objects, int actual, int operation) =>
            operation == BranchIl.RuntimeTypeCode ? ObjectLayouts.IsDescriptorReference(objects, actual) :
                ObjectLayouts.MayHoldDescriptor(objects, actual);

        internal static int BindVirtualBody(BundleImages bundle, int[] objects, int actual, bool allocated,
            int declared, int owner, int row, int[] owners, int[] rows, int[] contexts, int[] bases,
            int[] indices, int[] arities, int[] offsets, int[] signatures, int functions, MethodInstantiations instantiations = null)
        {
            // The runtime supplies the generic collection interfaces on an SZ array through SZArrayHelper's bodies;
            // a member SZArrayHelper does not supply stays -2.
            if (SzArrayEnumeration.IsArrayInterface(objects, actual, declared))
                return SzArrayEnumeration.Bind(bundle, objects, actual, declared, owner, row,
                    owners, rows, contexts, bases, indices, arities, offsets, signatures, functions, instantiations);
            var symbol = new int[3];
            int status = VirtualSlots.SelectVirtualBody(bundle, objects, actual, allocated, declared, owner, row, symbol);
            if (status < 0) return status;
            owner = symbol[0];
            row = symbol[1];
            int context = symbol[2];
            int function = Lookup(owners, rows, contexts, bases, indices, functions, owner, row, context);
            if (function >= 0) return function;
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x400) != 0) return -2;
            status = Register(bundle, image, layout, heaps, owner, row, context, owners, rows, contexts, bases,
                indices, arities, offsets, signatures, objects, functions, allowVirtual: true);
            return status < 0 ? status : functions;
        }

        internal static bool VirtualSignaturesMatch(int[] arities, int[] offsets, int[] signatures, int function,
            int[] types, int shape, int arity, int actual, int[] objects)
        {
            // The original body may narrow the receiver. Every other part of
            // the declared slot signature must match.
            int bound = offsets[function];
            if (arities[function] != arity || signatures[bound] != types[shape] ||
                !Assignable(actual, signatures[bound + 1], objects)) return false;
            for (int arg = 2; arg <= arity; arg++)
                if (signatures[bound + arg] != types[shape + arg]) return false;
            return true;
        }

        private static int ExchangeLeaf(int[] objects, int type)
        {
            while (type >= ObjectLayouts.FirstClass)
            {
                int element = ObjectLayouts.ArrayElement(objects, type);
                if (element == 0) break;
                type = element;
            }
            return type;
        }

        // Decision 0195: castclass/isinst T[] for a sealed reference class T (string included). Array
        // covariance (ECMA-335 I.8.7.1) admits U[] only for U assignable to T, and a sealed class has no
        // subclass, so T[] itself is the only non-null match. Every T[] in the module is the one registered
        // T[] vector, so an exact heap test is the CLR's answer. Delegates, interfaces, value types and
        // nested arrays have other representations or covariance rules and stay diagnosed.
        // Any CLI array value: a primitive vector (SignatureTypes.IsArray) or a registered vector layout.
        // The CLI element of an enum's underlying storage (I32: int, I64: long, the narrow cells: sbyte, byte, short, ushort),
        // or 0. Signedness of int/uint and long/ulong does not change an element load or store.
        private static int EnumElement(int storage) =>
            storage == I32 ? 8 : storage == I64 ? 0x0a :
            storage == NarrowStorage.Signed8 ? 4 : storage == NarrowStorage.Unsigned8 ? 5 :
            storage == NarrowStorage.Signed16 ? 6 : storage == NarrowStorage.Unsigned16 ? 7 : 0;

        // The function that runs CoreLib Assembly virtual (owner, row) on the Assembly descriptor: RuntimeAssembly's override
        // (same name and signature), or the declaring body itself when it is not abstract, with the descriptor as `this`.
        private static int BindAssemblyDescriptorBody(BundleImages bundle, int owner, int row, int[] owners, int[] rows,
            int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects, int functions)
        {
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            var identity = new int[2];
            int found = RuntimeTypeTokens.FindCoreType(bundle, "RuntimeAssembly", identity, "System.Reflection");
            if (found < 0) return found == -6 ? -2 : found;
            if (identity[0] != owner) return -2;
            var range = new int[2];
            int status = VirtualSlotMetadata.ReadMethodRange(image, heaps, layout, identity[1], range);
            if (status < 0) return status;
            int name = MethodDefinitions.ReadColumn(image, layout, row, 3);
            int signature = MethodDefinitions.ReadColumn(image, layout, row, 4);
            int selected = 0;
            for (int candidate = range[0]; candidate < range[1]; candidate++)
            {
                if ((MethodDefinitions.ReadColumn(image, layout, candidate, 2) & 0x50) != 0x40) continue; // instance virtual
                if (!AssemblyReferences.SameString(image, heaps, name, image, heaps, MethodDefinitions.ReadColumn(image, layout, candidate, 3)))
                    continue;
                int match = BundleSignatures.Match(bundle, image, layout, heaps, owner, signature, image, layout, heaps, owner,
                    MethodDefinitions.ReadColumn(image, layout, candidate, 4), false, objects);
                if (match < 0) return match;
                if (match == 0) continue;
                if (selected != 0) return -5;
                selected = candidate;
            }
            if (selected == 0)
            {
                if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x400) != 0) return -2; // abstract, not overridden
                selected = row;
            }
            int function = Lookup(owners, rows, contexts, bases, indices, functions, owner, selected, 0);
            if (function >= 0) return function;
            status = Register(bundle, image, layout, heaps, owner, selected, 0, owners, rows, contexts, bases, indices,
                arities, offsets, signatures, objects, functions, allowVirtual: true, receiverOverride: RuntimeTypeMetadata.Assembly);
            return status < 0 ? status : functions;
        }

        private static bool IsArrayReceiver(int[] objects, int type) =>
            SignatureTypes.IsArray(type) ||
            type >= ObjectLayouts.FirstClass && type - ObjectLayouts.FirstClass < objects[0] && ObjectLayouts.ArrayElement(objects, type) != 0;

        // Whether (owner, row) is CoreLib's Object.ToString, Equals or GetHashCode slot.
        private static bool IsRootObjectSlot(BundleImages bundle, int owner, int row)
        {
            byte[] source = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            return CompressedTables.FindWithHeaps(source, layout, heaps) >= 0 &&
                RootObjectSlots.Identify(source, heaps, layout, row) != RootObjectSlots.None;
        }

        // A vector of a reference element that a covariant array could view (ReferenceCastWasm.CovariantVector).
        private static bool IsUnsealedReferenceVector(int[] objects, int type)
        {
            if (type < ObjectLayouts.FirstClass || type - ObjectLayouts.FirstClass >= objects[0] ||
                ObjectLayouts.ArrayElement(objects, type) == 0 || IsSealedReferenceVector(objects, type)) return false;
            int element = ObjectLayouts.ArrayElementKey(objects, type);
            return element != 0 && IsObjectReference(element) && !ObjectLayouts.IsValueType(objects, element) &&
                !ObjectLayouts.IsEnumKey(element);
        }

        private static bool IsSealedReferenceVector(int[] objects, int type)
        {
            int element = ObjectLayouts.ArrayElementKey(objects, type);
            if (element == String) return true;
            return element >= ObjectLayouts.FirstClass && element - ObjectLayouts.FirstClass < objects[0] &&
                ObjectLayouts.IsSealed(objects, element) && !ObjectLayouts.IsInterface(objects, element) &&
                !ObjectLayouts.IsValueType(objects, element) && !ObjectLayouts.IsEnumKey(element) &&
                ObjectLayouts.ArrayElement(objects, element) == 0 && !DelegateShapes.IsKey(element) &&
                element != ObjectLayouts.EventHandlerReference && element != ObjectLayouts.DelegateReference;
        }

        // A managed address consumed by ldobj or stobj (for example `this = new S(...)`, #271)
        // is diagnosed at that instruction, which is where it was rejected before Stage 145
        // decoded them. initobj keeps its diagnostic at the address load.
        private static int ManagedObjectCopy(int[] records, int slot, int[] location, int status)
        {
            int next = records[slot + 2] * BranchIl.Width;
            for (int step = 0; step < 16 && next < records.Length; step++)
            {
                int kind = records[next];
                if (kind == BranchIl.LoadObject || kind == BranchIl.StoreObject)
                {
                    if (location.Length != 0) location[2] = next / BranchIl.Width;
                    return status;
                }
                if (kind == BranchIl.Return || kind == BranchIl.Branch || kind == BranchIl.Conditional) break;
                next = records[next + 2] * BranchIl.Width;
            }
            return status;
        }

        // Decides whether an adjacent newobj builds a delegate from this ldftn (decision 0078).
        // The signature alone is not enough: an ordinary constructor may also take (object, nint)
        // (Codex review of ee7556a). A delegate is identified by its declaring type. Only
        // delegates have runtime-implemented methods (ECMA-335 II.14.6); an ordinary
        // (object, nint) constructor has an IL body. The declaring type is:
        // - a platform delegate MemberRef, as the delegate path itself recognizes them;
        // - a local MethodDef, whose own implementation flags say Runtime;
        // - a MemberRef to a TypeRef in another bundle assembly, resolved there and checked
        //   for any runtime-implemented method. A generic (TypeSpec) parent with the delegate
        //   shape keeps the delegate path and its existing diagnostic.
        private static bool FeedsDelegateConstructor(BundleImages bundle, byte[] image, int[] heaps, int[] layout,
            int owner, int[] records, int following)
        {
            if (following >= records.Length) return false;
            int kind = records[following], row = records[following + 1];
            if (kind == BranchIl.NewObject)
                return (MethodDefinitions.ReadColumn(image, layout, row, 1) & 3) == 3; // CodeTypeMask: Runtime
            if (kind != BranchIl.MemberCall || records[following + 3] != 0x73) return false;
            if (DelegateMetadata.Member(image, heaps, layout, row) == DelegateMetadata.Construct ||
                EventMetadata.Member(image, heaps, layout, row) == EventMetadata.ConstructHandler)
                return true;
            var member = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, row, member, allowClosedParent: true) < 0 ||
                !HasDelegateConstructorShape(image, heaps, member[5]))
                return false;
            int parent = AssemblyReferences.MemberParent(image, heaps, layout, row);
            if (parent < 0 || (parent & 7) != 1 || bundle.Length == 0) return true;
            var identity = new int[2];
            if (AssemblyBundle.ClassIdentity(bundle, image, layout, heaps, owner, (parent >> 3) << 2 | 1, identity) < 0 ||
                identity[1] <= 0)
                return true; // unresolved: keep the delegate path's diagnostic
            byte[] target = bundle.Get(identity[0]);
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps) < 0) return true;
            var range = new int[2];
            if (ObjectLayouts.MethodRange(target, targetHeaps, targetLayout, identity[1], range) < 0) return true;
            for (int method = range[0]; method < range[1]; method++)
                if ((MethodDefinitions.ReadColumn(target, targetLayout, method, 1) & 3) == 3) return true;
            return false;
        }

        // `instance void .ctor(object, native int)` (ECMA-335 II.14.6.1).
        private static bool HasDelegateConstructorShape(byte[] image, int[] heaps, int blob)
        {
            if (blob <= 0 || blob >= heaps[1]) return false;
            var next = new int[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, heaps[0] + heaps[1], next);
            int at = next[0];
            return size == 5 && image[at] == 0x20 && image[at + 1] == 2 && image[at + 2] == 1 &&
                image[at + 3] == 0x1c && image[at + 4] == 0x18;
        }

        // Stage 143 (decision 0071): the same field through an S* address in memory 0. For a field of
        // value type `type` (TypeDef `fieldOwner` of bundle assembly `assembly`, Field row `field`),
        // records the native offset + 1 and load opcode in the record's third slot. Returns a status.
        private static int RecordNativeField(BundleImages bundle, int[] objects, NativeAggregatePlans nativePlans,
            int[] records, int slot, int assembly, int fieldOwner, int field, int type, bool scopedFrame)
        {
            if (!ObjectLayouts.IsValueType(objects, type) || records.Length <= slot + 2 * BranchIl.Width + 3) return 0;
            var native = new int[2];
            if (NativeValueLayouts.Field(bundle, assembly, fieldOwner, field, native, scopedFrame: scopedFrame) != 0) return 0;
            records[slot + 2 * BranchIl.Width + 2] = native[0] + 1;
            records[slot + 2 * BranchIl.Width + 3] = native[1];
            // #356: a nested struct field has no load opcode (0). Record its native
            // aggregate plan as -plan so p->F reads and writes the whole struct.
            // Without a plan, 0 stays and a native access is a located -2. An ldflda
            // gets the plan too: `ldflda F; ldfld G` is folded to `ldfld F; ldfld G` below,
            // and the native ldflda path reads only the offset.
            int nestedType = ObjectLayouts.FieldType(objects, type, field);
            if (native[1] == 0 && ObjectLayouts.IsValueType(objects, nestedType))
            {
                int nestedPlan = NativeAggregates.Plan(bundle, objects, nestedType, nativePlans);
                if (nestedPlan < 0 && nestedPlan != -2) return nestedPlan;
                if (nestedPlan > 0) records[slot + 2 * BranchIl.Width + 3] = -nestedPlan;
            }
            return 0;
        }
    }
}
