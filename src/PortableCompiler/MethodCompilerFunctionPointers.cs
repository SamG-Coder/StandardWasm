using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // MethodCompiler, function pointers: calli, ldftn, pointer carriers, unmanaged callback entries
    // (decision 0098), delegate pointers (decision 0130) and vtable dispatchers (decision 0148).
    internal static partial class MethodCompiler
    {
        // Managed calli uses the type carrier. Native call sites preserve their
        // loaded tokens and dispatch through the selected typed host route.
        private static int LinkCallIndirect(BundleImages bundle, byte[] image, int[] heaps, int[] layout, int count,
            int owner, int context, int[] records, int[] owners, int[] rows, int[] contexts, int[] arities,
            int[] offsets, int[] signatures, int[] objects, int functions, FunctionPointerPlan pointers, int[] location,
            NativeImportTable natives, int nativeBase)
        {
            for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
            {
                if (records[slot] != BranchIl.CallIndirect) continue;
                if (location.Length != 0) location[2] = slot / BranchIl.Width;
                int blob = StandaloneSignatures.BlobIndex(image, heaps, layout, count, 0x11000000 | records[slot + 1]);
                if (blob < 0) return -1;
                var nativeArity = new int[1];
                int nativeResult = NativeIndirectImports.ReadResult(bundle, image, heaps, layout, blob, owner, objects, nativeArity);
                // Decision 0148: any other unmanaged calli over ABI words splits on the pointer at run time:
                // a table-2 slot ([UnmanagedCallersOnly] target) or a host token. The platform dynamic-export
                // contract keeps its own route.
                int convention = UnmanagedIndirectCalls.Convention(image, heaps, blob);
                if (convention != 0 && nativeResult != NativeIndirectImports.DynamicUInt32)
                {
                    var wordTypes = new int[256];
                    int wordArity = SignatureTypes.Read(bundle, image, heaps, blob, wordTypes, 0, 0, layout, objects, owner, context,
                        unmanagedConvention: convention);
                    if (wordArity >= 0 && UnmanagedIndirectCalls.IsWordShape(objects, wordTypes, wordArity))
                    {
                        int wordChain = RegisterPointerCarrier(pointers, wordTypes, wordArity, owner, context, owners, rows, contexts,
                            arities, offsets, signatures, functions);
                        if (wordChain < 0) return wordChain;
                        if (pointers.Carriers[wordChain] == functions) functions++;
                        records[slot] = BranchIl.CallUnmanagedIndirect;
                        records[slot + 1] = pointers.Carriers[wordChain];
                        records[slot + 3] = wordChain;
                        records[slot + BranchIl.Width + 1] = nativeBase +
                            UnmanagedIndirectCalls.RegisterImport(natives, convention, wordArity, wordTypes[0] != Void);
                        continue;
                    }
                }
                if (nativeResult < 0) return nativeResult;
                if (nativeResult == NativeIndirectImports.DynamicUInt32)
                {
                    records[slot] = BranchIl.CallDynamicNative;
                    records[slot + 1] = nativeBase + NativeIndirectImports.RegisterDynamic(natives);
                    continue;
                }
                if (nativeResult != 0)
                {
                    bool cookieLookup = nativeArity[0] == 4;
                    records[slot] = cookieLookup ? BranchIl.CallComCookieLookup : BranchIl.CallNativeIndirect;
                    records[slot + 1] = nativeBase + (cookieLookup ? NativeIndirectImports.RegisterCookieLookup(natives) :
                        NativeIndirectImports.Register(natives));
                    records[slot + 3] = nativeResult;
                    continue;
                }
                var types = new int[256];
                int arity = SignatureTypes.Read(bundle, image, heaps, blob, types, 0, 0, layout, objects, owner, context);
                if (arity < 0) return arity;
                int chain = RegisterPointerCarrier(pointers, types, arity, owner, context, owners, rows, contexts,
                    arities, offsets, signatures, functions);
                if (chain < 0) return chain;
                if (pointers.Carriers[chain] == functions) functions++;
                records[slot + 1] = pointers.Carriers[chain];
                records[slot + 3] = chain;
            }
            if (location.Length != 0) location[2] = -1;
            return functions;
        }

        private static int RegisterPointerCarrier(FunctionPointerPlan pointers, int[] types, int arity, int owner,
            int context, int[] owners, int[] rows, int[] contexts, int[] arities, int[] offsets, int[] signatures, int functions)
        {
            int chain = pointers.FindCarrier(arities, offsets, signatures, types, 0, arity);
            if (chain >= 0) return chain;
            if (functions >= owners.Length) return -3;
            int offset = NextSignature(offsets, arities, functions);
            if (arity >= signatures.Length - offset) return -3;
            for (int i = 0; i <= arity; i++) signatures[offset + i] = types[i];
            owners[functions] = owner;
            rows[functions] = 0; // synthetic carrier, never compiled from IL
            contexts[functions] = context;
            arities[functions] = arity;
            offsets[functions] = offset;
            return pointers.AddCarrier(functions);
        }

        // Decision 0098: the host-callable entry for one unmanaged callback signature,
        // created once per carrier. emission holds [functions, code length] and is advanced.
        private static int RegisterUnmanagedCallback(UnmanagedCallbackPlan callbacks, FunctionPointerPlan pointers,
            int[] objects, int[] callback, int parameters, int owner, int context, int[] owners, int[] rows, int[] contexts,
            int[] arities, int[] offsets, int[] signatures, int[] bodyOffsets, int[] sizes, byte[] moduleCode, int[] emission)
        {
            int functions = emission[0];
            int carrier = RegisterPointerCarrier(pointers, callback, parameters, owner, context, owners, rows, contexts,
                arities, offsets, signatures, functions);
            if (carrier < 0) return carrier;
            if (pointers.Carriers[carrier] == functions) functions++;
            int existing = callbacks.Find(carrier);
            if (existing >= 0)
            {
                emission[0] = functions;
                return existing;
            }
            if (functions >= owners.Length) return -3;
            int arity = parameters + 1;
            int offset = NextSignature(offsets, arities, functions);
            if (arity >= signatures.Length - offset) return -3;
            var entrySignature = new int[arity + 1];
            UnmanagedCallbackWasm.EntrySignature(objects, callback, parameters, entrySignature);
            for (int i = 0; i <= arity; i++) signatures[offset + i] = entrySignature[i];
            owners[functions] = owner;
            rows[functions] = 0; // synthetic entry, never compiled from IL
            contexts[functions] = context;
            arities[functions] = arity;
            offsets[functions] = offset;
            int length = emission[1];
            if (moduleCode.Length - length < UnmanagedCallbackWasm.EntryCapacity) return -3;
            bodyOffsets[functions] = length;
            length = UnmanagedCallbackWasm.WriteEntry(moduleCode, length, objects, callback, parameters, pointers, carrier);
            sizes[functions] = length - bodyOffsets[functions];
            int index = callbacks.Add(carrier, functions, pointers.Slot(functions));
            emission[0] = functions + 1;
            emission[1] = length;
            return index;
        }

        // Decision 0130: for delegate key `key`, the invoke helper, the host-callable entry (with a
        // table-2 slot) and retain_K, created once per key. emission holds [functions, code length]
        // and is advanced. Returns retain_K's function index.
        private static int RegisterDelegatePointer(DelegatePointerPlan plan, FunctionPointerPlan pointers,
            NativeImportTable natives, int nativeBase, int hostImports, int[] objects, int key, int owner, int[] owners,
            int[] rows, int[] contexts, int[] arities, int[] offsets, int[] signatures, int[] bodyOffsets, int[] sizes,
            byte[] moduleCode, int[] emission)
        {
            int existing = plan.Find(key);
            if (existing >= 0) return existing;
            int functions = GeneralDelegates.RegisterInvokeHelper(objects, key, owner, owners, rows, contexts, arities,
                offsets, signatures, emission[0]);
            if (functions < 0) return functions;
            int invoke = DelegateShapes.InvokeHelper(objects, key);
            int count = DelegateShapes.InvokeParameterCount(objects, key);
            if (functions + 2 > owners.Length) return -3;
            int length = emission[1];
            if (moduleCode.Length - length < DelegatePointers.EntryCapacity(objects, key) + DelegatePointers.RetainCapacity)
                return -3;

            int entry = functions, arity = count + 1;
            int offset = NextSignature(offsets, arities, entry);
            if (arity + 3 >= signatures.Length - offset) return -3;
            var entrySignature = new int[arity + 1];
            DelegatePointers.EntrySignature(objects, key, entrySignature);
            for (int i = 0; i <= arity; i++) signatures[offset + i] = entrySignature[i];
            owners[entry] = owner;
            rows[entry] = 0; // synthetic entry, never compiled from IL
            contexts[entry] = 0;
            arities[entry] = arity;
            offsets[entry] = offset;
            bodyOffsets[entry] = length;
            length = DelegatePointers.WriteEntry(moduleCode, length, objects, key, hostImports + invoke);
            sizes[entry] = length - bodyOffsets[entry];
            int slot = pointers.Slot(entry);

            int retain = entry + 1;
            offset = NextSignature(offsets, arities, retain);
            signatures[offset] = Native;
            signatures[offset + 1] = key;
            owners[retain] = owner;
            rows[retain] = 0;
            contexts[retain] = 0;
            arities[retain] = 1;
            offsets[retain] = offset;
            bodyOffsets[retain] = length;
            int import = DelegatePointers.RegisterImport(natives, objects, key);
            length = DelegatePointers.WriteRetain(moduleCode, length, slot, nativeBase + import);
            sizes[retain] = length - bodyOffsets[retain];
            plan.Add(key, retain);
            emission[0] = retain + 1;
            emission[1] = length;
            return retain;
        }

        // Decision 0130: binds CoreLib's ArgumentNullException(string), writes the "d" literal and the
        // pre-linked body of GetFunctionPointerForDelegate<K>. Returns the updated function count.
        private static int LinkDelegatePointer(BundleImages bundle, int current, int retain, int[] records,
            int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets,
            int[] signatures, int[] objects, int functions, byte[] literals, int[] literalSize)
        {
            var found = new int[2];
            if (InitializerFailures.FindCoreLib(bundle, found) < 0) return -1;
            if (found[0] < 0) return -2;
            byte[] coreLib = bundle.Get(found[0]);
            var coreLayout = new int[4];
            var coreHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(coreLib, coreLayout, coreHeaps) < 0) return -1;
            int type = ObjectLayouts.FindTypeDefinition(coreLib, coreHeaps, coreLayout, "System", "ArgumentNullException");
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
            int start = literalSize[0];
            if (literals.Length - start < 2) return -3;
            literals[start] = (byte)'d'; // UTF-16LE "d", the CLR's parameter name
            literals[start + 1] = 0;
            literalSize[0] = start + 2;
            DelegatePointers.Records(records, current, retain, start, constructor);
            return functions;
        }

        // #401: the layout of value type TypeDef `definition` in bundle assembly `assembly`, registered on
        // demand. A struct reached only through S* has no class layout, so it gets a value layout (as
        // decision 0071 does for field access). Returns the layout key or a status.
        private static int RegisterDeclaringValue(BundleImages bundle, int[] objects, int assembly, int definition)
        {
            byte[] image = bundle.Get(assembly);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            int type = BundleLayouts.Register(bundle, image, layout, heaps, assembly, definition, objects);
            if (type == -2) type = BundleLayouts.RegisterValue(bundle, image, layout, heaps, assembly, definition, objects);
            return type;
        }

        // Decision 0148: for each word ABI among table-2 targets, a synthetic dispatcher (VtableDispatchers)
        // with one candidate per distinct target signature. Registers the candidates' carriers (their
        // bodies are written by the carrier loop that follows). emission holds [functions, code length].
        private static int RegisterVtableDispatchers(FunctionPointerPlan pointers, int[] objects, int[] owners, int[] rows,
            int[] contexts, int[] arities, int[] offsets, int[] signatures, int[] bodyOffsets, int[] sizes, byte[] moduleCode,
            int[] emission)
        {
            int functions = emission[0], length = emission[1], targets = pointers.TargetCount;
            var keys = new int[targets];
            for (int i = 0; i < targets; i++)
                keys[i] = VtableDispatchers.Key(objects, arities, offsets, signatures, pointers.Targets[i]);
            for (int i = 0; i < targets; i++)
            {
                int key = keys[i];
                if (key == 0) continue;
                bool first = true;
                for (int j = 0; j < i; j++) if (keys[j] == key) first = false;
                if (!first) continue;
                // Distinct signatures of this ABI, each with its carrier chain.
                var candidates = new int[targets];
                var chains = new int[targets];
                int count = 0;
                for (int j = i; j < targets; j++)
                {
                    if (keys[j] != key) continue;
                    int f = pointers.Targets[j], arity = arities[f];
                    var types = new int[arity + 1];
                    for (int t = 0; t <= arity; t++) types[t] = signatures[offsets[f] + t];
                    int chain = RegisterPointerCarrier(pointers, types, arity, owners[f], 0, owners, rows, contexts,
                        arities, offsets, signatures, functions);
                    if (chain < 0) return chain;
                    if (pointers.Carriers[chain] == functions) functions++;
                    bool seen = false;
                    for (int c = 0; c < count; c++) if (chains[c] == chain) seen = true;
                    if (seen) continue;
                    candidates[count] = f;
                    chains[count++] = chain;
                }
                int dispatcherArity = VtableDispatchers.Arity(key) + 1;
                if (functions >= owners.Length) return -3;
                int offset = NextSignature(offsets, arities, functions);
                if (dispatcherArity >= signatures.Length - offset) return -3;
                signatures[offset] = VtableDispatchers.Returns(key) ? I32 : Void;
                for (int p = 1; p <= dispatcherArity; p++) signatures[offset + p] = I32;
                owners[functions] = owners[candidates[0]];
                rows[functions] = 0; // synthetic dispatcher
                contexts[functions] = 0;
                arities[functions] = dispatcherArity;
                offsets[functions] = offset;
                if (moduleCode.Length - length < VtableDispatchers.Capacity(count, dispatcherArity)) return -3;
                bodyOffsets[functions] = length;
                length = VtableDispatchers.Write(moduleCode, length, objects, key, candidates, chains, count, arities, offsets,
                    signatures, pointers);
                sizes[functions] = length - bodyOffsets[functions];
                pointers.AddDispatcher(functions, key);
                functions++;
            }
            emission[0] = functions;
            emission[1] = length;
            return 0;
        }

        internal static int NextSignature(int[] offsets, int[] arities, int functions) =>
            functions == 0 ? 0 : offsets[functions - 1] + arities[functions - 1] + 1;

        // An ldftn that feeds a delegate constructor binds its target's thunk; one that feeds nothing
        // takes a static method's table-2 slot (decision 0078). Shared by MethodDef and MemberRef ldftn.
        // `instance` and `hasReceiver` describe the resolved target function `index`.
        private static int LinkFunctionPointer(BundleImages bundle, byte[] image, int[] heaps, int[] layout, int owner,
            int[] records, int slot, int index, bool instance, bool hasReceiver, int signature, int[] arities,
            int[] signatures, int[] thunks, int context, int[] methodArguments, int[] objects, FunctionPointerPlan pointers)
        {
            int following = records[slot + 2] * BranchIl.Width;
            if (!FeedsDelegateConstructor(bundle, image, heaps, layout, owner, records, following))
            {
                if (instance) return -2;
                records[slot] = BranchIl.FunctionAddress;
                records[slot + 1] = pointers.Slot(index);
                return 0;
            }
            int next = records[slot + 2] * BranchIl.Width;
            var generalKey = new int[1];
            // Stage 204: newobj of a delegate TypeDef's runtime .ctor (a MethodDef record).
            bool defined = next < records.Length && records[next] == BranchIl.NewObject &&
                GeneralDelegates.DefinedMember(bundle, image, layout, heaps, owner, records[next + 1], objects,
                    generalKey) == GeneralDelegates.Construct;
            if (!defined && (next >= records.Length || records[next] != BranchIl.MemberCall || records[next + 3] != 0x73))
                return -2;
            bool spanCallback = !defined && CharacterSpanCallbackMetadata.Member(bundle, image, layout, heaps, owner,
                records[next + 1], context, methodArguments, objects) == CharacterSpanCallbackMetadata.Construct;
            bool general = defined || !spanCallback && GeneralDelegates.Member(bundle, image, layout, heaps, owner,
                records[next + 1], context, methodArguments, objects, generalKey) == GeneralDelegates.Construct;
            if (general)
            {
                if (instance && !hasReceiver ||
                    !GeneralDelegates.MatchesTarget(objects, generalKey[0], signatures, signature, arities[index], instance))
                    return -2;
            }
            else if (spanCallback)
            {
                if (instance && !hasReceiver ||
                    !CharacterSpanCallbackMetadata.MatchesTarget(signatures, signature, arities[index], instance))
                    return -2;
            }
            else if (EventMetadata.Member(image, heaps, layout, records[next + 1]) == EventMetadata.ConstructHandler)
            {
                int first = signature + (instance ? 2 : 1);
                if (instance && !hasReceiver || arities[index] != (instance ? 3 : 2) ||
                    signatures[signature] != Void || signatures[first] != ObjectReference ||
                    signatures[first + 1] != EventArgsReference)
                    return -2;
            }
            else if (instance && !hasReceiver || arities[index] != (instance ? 1 : 0) || signatures[signature] != I32)
                return -2;
            int thunk = 0;
            // Stage 226: one thunk per (target, general delegate key), so a varied reference
            // argument gets the casts of the delegate type it is bound through.
            int thunkKey = general ? (instance ? generalKey[0] : -generalKey[0]) : 0;
            while (thunk < thunks[0] && (thunks[thunk + 1] != index || GeneralDelegates.ThunkKey(thunks, thunk) != thunkKey))
                thunk++;
            if (thunk == thunks[0])
            {
                if (thunk + 1 >= thunks.Length / 2) return -3;
                thunks[thunk + 1] = index;
                thunks[0] = thunk + 1;
                GeneralDelegates.SetThunkKey(thunks, thunk, general ? generalKey[0] : 0, !instance);
            }
            records[slot + 1] = thunk;
            records[slot + 3] = instance ? signatures[signature + 1] : NullValue;
            return 0;
        }
    }
}
