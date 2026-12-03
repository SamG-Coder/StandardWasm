using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Stage 204 (issue #256, decision 0091): delegate types beyond the fixed Func<int>, EventHandler and
    // SpanAction<char, IntPtr> shapes. A closed System.Func`1..`5, System.Action`1..`4, Predicate`1,
    // Comparison`1 or EventHandler`1 instantiation
    // whose arguments have Wasm storage gets a DelegateShapes key. Its value is the shared heap-3
    // closure (eqref target, funcref method), whose method is a thunk of type
    // (eqref target, p1..pn) -> r (appended after the fixed types; WasmBinary).
    //
    //   newobj D::.ctor(object, native int)   NewDelegate (instance or open static target)
    //   callvirt D::Invoke(p1..pn)            Call to the key's invoke helper, which does
    //                                         struct.get target; args; struct.get method;
    //                                         ref.cast (ref thunk); call_ref
    //
    // Func<int> keeps its existing Delegate storage (decision 0088). Casts that would need to tell two
    // delegate types apart at run time stay diagnosed: the shared closure has no type identity.
    internal static class GeneralDelegates
    {
        internal const int Construct = 1, Invoke = 2;

        // The key for a GENERICINST of `coded` with these arguments (generic argument storages), 0 when it
        // is not a supported platform delegate, or a negative status.
        internal static int Storage(byte[] image, int[] layout, int[] heaps, int coded, int[] arguments, int count, int[] objects)
        {
            int kind = 0;
            if (count == 1 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Func`1") ||
                count == 2 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Func`2") ||
                count == 3 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Func`3") ||
                count == 4 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Func`4") ||
                count == 5 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Func`5"))
                kind = DelegateShapes.PlatformFunc;
            else if (count == 1 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Action`1") ||
                count == 2 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Action`2") ||
                count == 3 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Action`3") ||
                count == 4 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Action`4"))
                kind = DelegateShapes.PlatformAction;
            else if (count == 1 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Predicate`1"))
                kind = DelegateShapes.PlatformPredicate;
            else if (count == 1 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "Comparison`1"))
                kind = DelegateShapes.PlatformComparison;
            else if (count == 1 && SpanMetadata.IsPlatformType(image, layout, heaps, coded, "System", "EventHandler`1"))
                kind = DelegateShapes.PlatformEventHandler;
            if (kind == 0) return 0;
            var parameters = new int[count];
            for (int i = 0; i < count; i++)
            {
                parameters[i] = CliStorage(objects, arguments[i], eventArguments: true);
                if (parameters[i] == 0) return 0; // no Wasm storage: keep the generic-instance reading
            }
            // Swarm G4 (#329): the fixed-shape single-argument delegates. The Invoke shape follows from
            // the kind; the identity is still the kind and the nominal argument, so Predicate<string>
            // and Func<string, bool> stay distinct types with one thunk shape.
            if (kind == DelegateShapes.PlatformPredicate)
                return DelegateShapes.Register(objects, kind, -1, count, I32, parameters, 1, arguments, count);
            if (kind == DelegateShapes.PlatformComparison)
                return DelegateShapes.Register(objects, kind, -1, count, I32, new[] { parameters[0], parameters[0] }, 2,
                    arguments, count);
            if (kind == DelegateShapes.PlatformEventHandler)
                return DelegateShapes.Register(objects, kind, -1, count, Void,
                    new[] { ObjectLayouts.ObjectReference, parameters[0] }, 2, arguments, count);
            int parameterCount = kind == DelegateShapes.PlatformFunc ? count - 1 : count;
            int result = kind == DelegateShapes.PlatformFunc ? parameters[count - 1] : Void;
            // Func<int> keeps the scalar Delegate closure of decision 0088: exactly System.Int32 (a raw
            // I32 argument carries no nominal element and stays there too). Func<uint> is general.
            if (kind == DelegateShapes.PlatformFunc && count == 1 &&
                (arguments[0] == GenericScalar.Key(8) || arguments[0] == I32)) return 0;
            return DelegateShapes.Register(objects, kind, -1, count, result, parameters, parameterCount, arguments, count);
        }

        internal const int DefinedDelegate = 3;

        // The key for a non-generic delegate TypeDef (row in `image`, bundle assembly `assembly`): a class
        // extending the platform System.MulticastDelegate whose Invoke has Wasm storage for every
        // parameter and the result. 0 when it is not such a delegate, or a negative status.
        internal static int DefinedStorage(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int assembly,
            int row, int[] objects)
        {
            var shape = new int[5];
            if (ObjectLayouts.ReadShape(image, heaps, layout, row, shape) != 0 || shape[3] == 0 ||
                !SpanMetadata.IsPlatformType(image, layout, heaps, shape[3], "System", "MulticastDelegate"))
                return 0;
            var range = new int[2];
            if (ObjectLayouts.MethodRange(image, heaps, layout, row, range) < 0) return 0;
            int invoke = 0;
            for (int method = range[0]; method < range[1]; method++)
                if (MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, method, 3), "Invoke"))
                    invoke = method;
            if (invoke == 0) return 0;
            // A parameter of the delegate's own type would re-enter this registration; the layout
            // depth bound turns any such cycle into a diagnostic.
            if (bundle.LayoutDepth > 32) return -2;
            bundle.LayoutDepth++;
            var types = new int[64];
            int arity = SignatureTypes.Read(bundle, image, heaps, MethodDefinitions.ReadColumn(image, layout, invoke, 4),
                types, 0, ObjectLayouts.ObjectReference, layout, objects, assembly, 0);
            bundle.LayoutDepth--;
            // A missing dependency (-4) or an unsupported type (-2) in Invoke leaves the delegate an
            // ordinary class layout, as before Stage 204: constructing or invoking it stays -2 at the
            // use site. Native AOT likewise fails only when the delegate's code is needed, so merely
            // reaching the type (a field of a framework class) must not stop the compile.
            if (arity < 1) return arity < 0 && arity != -2 && arity != -4 ? arity : 0;
            int count = arity - 1;
            var parameters = new int[count];
            for (int i = 0; i < count; i++)
            {
                parameters[i] = CliStorage(objects, types[2 + i]);
                if (parameters[i] == 0) return 0;
            }
            int result = types[0] == Void ? Void : CliStorage(objects, types[0]);
            if (types[0] != Void && result == 0) return 0;
            return DelegateShapes.Register(objects, DefinedDelegate, assembly, row, result, parameters, count, parameters, 0);
        }

        // Construct or Invoke for a MethodDef of a delegate TypeDef with a key (DefinedStorage); key[0]
        // receives it. Only the runtime-provided members qualify: the CLI gives a delegate's .ctor and
        // Invoke no IL (ImplFlags CodeTypeMask Runtime), so they never compile as ordinary methods.
        // BeginInvoke and EndInvoke stay ordinary unresolved calls and are diagnosed.
        internal static int DefinedMember(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int method, int[] objects, int[] key)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, method, 1) & 3) != 3) return 0;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, method, 3);
            bool construct = MatchesAscii(image, heaps, name, ".ctor");
            if (!construct && !MatchesAscii(image, heaps, name, "Invoke")) return 0;
            int declaring = ObjectLayouts.Owner(image, heaps, layout, method, false);
            if (declaring < 1) return 0;
            int type = DefinedStorage(bundle, image, layout, heaps, owner, declaring, objects);
            if (type <= 0) return type;
            key[0] = type;
            return construct ? Construct : Invoke;
        }

        // A generic argument's signature storage when a delegate parameter or result can carry it.
        // eventArguments admits the platform EventArgs reference, only for a platform generic argument
        // (Action<object, EventArgs>). A delegate TypeDef never takes it: CoreLib's own EventHandler is
        // that shape and keeps its fixed EventHandlerReference representation (decision 0088).
        private static int CliStorage(int[] objects, int argument, bool eventArguments = false)
        {
            // A generic Boolean argument is stored as one unsigned byte, but a method signature reads
            // Boolean as I32 (SignatureTypes.Read), and a delegate's thunk must match its target's
            // signature exactly. So Func<..., bool> keys use I32 for Boolean, as Invoke's CLI
            // stack value is int32 either way (#329: LowLevelLock's Func<object, bool>).
            if (argument == GenericScalar.Key(2)) return I32;
            int storage = ObjectLayouts.IsEnumKey(argument) || argument >= 0x200 && argument < 0x260
                ? ObjectLayouts.SignatureStorage(objects, argument) : argument;
            if (storage == I32 || IsNarrow(storage) || storage == I64 || storage == F32 || storage == F64 || storage == Native ||
                storage == String || storage == ObjectLayouts.ObjectReference || DelegateShapes.IsKey(storage) ||
                // Swarm G4 (#329): the platform EventArgs reference (ButtonBase's Action<object, EventArgs>).
                eventArguments && storage == ObjectLayouts.EventArgsReference ||
                storage == Delegate ||
                // #329: reflection descriptors (Type, Module, Assembly) are object references, so the
                // thunk transport erases them like any class (DllImportResolver's Assembly parameter).
                RuntimeTypeMetadata.IsReference(storage))
                return storage;
            // The key retains class, interface and value identity. The
            // thunk uses the same representation as the ordinary call ABI.
            if (storage >= ObjectLayouts.FirstClass && storage < ObjectLayouts.FirstClass + ObjectLayouts.MaxClasses)
                return storage;
            return 0;
        }

        // Construct or Invoke for a MemberRef on a supported delegate instantiation; key[0] receives its key.
        internal static int Member(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int row, int context, int[] methodArguments, int[] objects, int[] key)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference, allowClosedParent: true) < 0)
                return 0;
            uint name = (uint)reference[4];
            bool construct = MatchesAscii(image, heaps, name, ".ctor");
            if (!construct && !MatchesAscii(image, heaps, name, "Invoke")) return 0;
            int parent = reference[AssemblyReferences.GenericParent];
            int type = parent > 0
                ? ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps,
                    owner, parent, objects, context, methodArguments)
                : ReferencedDefinition(bundle, image, layout, heaps, owner, row, objects);
            if (type < 0 || !DelegateShapes.IsKey(type)) return 0;
            if (parent <= 0)
            {
                // A delegate TypeDef in another assembly: the key came from its Invoke MethodDef, so
                // only the .ctor's (object, native int) shape needs checking here.
                if (!construct) { key[0] = type; return Invoke; }
            }
            int blob = reference[5];
            if (blob <= 0 || blob >= heaps[1]) return 0;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int start = next[0];
            if (size < 3 || size > limit - start || image[start] != 0x20) return 0;
            if (construct)
            {
                // instance void .ctor(object, native int)
                if (size != 5 || image[start + 1] != 2 || image[start + 2] != 1 || image[start + 3] != 0x1c ||
                    image[start + 4] != 0x18) return 0;
                key[0] = type;
                return Construct;
            }
            // Swarm G4 (#329): Predicate`1, Comparison`1 and EventHandler`1 have fixed Invoke shapes.
            int family = DelegateShapes.Family(objects, type);
            if (family == DelegateShapes.PlatformPredicate)
                return MatchesBytes(image, start, size, PredicateInvoke) ? Found(key, type) : 0;
            if (family == DelegateShapes.PlatformComparison)
                return MatchesBytes(image, start, size, ComparisonInvoke) ? Found(key, type) : 0;
            if (family == DelegateShapes.PlatformEventHandler)
                return MatchesBytes(image, start, size, EventHandlerInvoke) ? Found(key, type) : 0;
            // instance !n Invoke(!0 .. !n-1) or instance void Invoke(!0 .. !n-1): the parameters are the
            // generic parameters in order, so the shape is the instantiation's own.
            int count = DelegateShapes.InvokeParameterCount(objects, type);
            bool hasResult = DelegateShapes.InvokeResult(objects, type) != Void;
            if (image[start + 1] != count) return 0;
            int at = start + 2;
            if (hasResult)
            {
                if (at + 1 >= start + size || image[at] != 0x13 || image[at + 1] != count) return 0;
                at += 2;
            }
            else if (image[at++] != 1) return 0;
            for (int i = 0; i < count; i++)
            {
                if (at + 1 >= start + size || image[at] != 0x13 || image[at + 1] != i) return 0;
                at += 2;
            }
            if (at != start + size) return 0;
            key[0] = type;
            return Invoke;
        }

        // MemberRef signatures of the fixed-shape Invoke members (ECMA-335 II.23.2.1, generic parameter !0):
        // instance bool Invoke(!0), instance int32 Invoke(!0, !0), instance void Invoke(object, !0).
        private static readonly byte[] PredicateInvoke = { 0x20, 1, 0x02, 0x13, 0 };
        private static readonly byte[] ComparisonInvoke = { 0x20, 2, 0x08, 0x13, 0, 0x13, 0 };
        private static readonly byte[] EventHandlerInvoke = { 0x20, 2, 0x01, 0x1c, 0x13, 0 };

        private static bool MatchesBytes(byte[] image, int start, int size, byte[] expected)
        {
            if (size != expected.Length || start + size > image.Length) return false;
            for (int i = 0; i < size; i++)
                if (image[start + i] != expected[i]) return false;
            return true;
        }

        private static int Found(int[] key, int type)
        {
            key[0] = type;
            return Invoke;
        }

        // The delegate key of a MemberRef's TypeRef parent when that resolves to a delegate TypeDef in
        // another bundle assembly, else 0.
        private static int ReferencedDefinition(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int row, int[] objects)
        {
            int parent = AssemblyReferences.MemberParent(image, heaps, layout, row);
            if (parent < 0 || (parent & 7) != 1 || bundle.Length == 0) return 0; // MemberRefParent TypeRef
            var identity = new int[2];
            if (AssemblyBundle.ClassIdentity(bundle, image, layout, heaps, owner, (parent >> 3) << 2 | 1, identity) < 0 ||
                identity[1] <= 0 || identity[0] == owner)
                return 0;
            byte[] target = bundle.Get(identity[0]);
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps) < 0) return 0;
            return DefinedStorage(bundle, target, targetLayout, targetHeaps, identity[0], identity[1], objects);
        }

        // Whether target (signature at `shape`, `arity` operands) can be the method of a delegate with
        // this key: an instance target takes the receiver first, an open static target does not, and
        // every parameter and the result bind to the Invoke signature.
        //
        // Swarm G4 (#329): binding follows ECMA-335 II.14.6.1 and C#'s method group conversion. A
        // parameter or the result binds when it is the same type, or when both are reference types and
        // a reference conversion exists: each Invoke parameter to the target's parameter
        // (contravariance) and the target's result to Invoke's (covariance). DiagnosticSource binds
        // Object.ReferenceEquals to Func<Instrument, Instrument, bool>. Value types still need the
        // identical type. The thunk casts each argument to the target's own parameter type
        // (WasmBinary), and a target's reference result is a subtype of the erased thunk result.
        internal static bool MatchesTarget(int[] objects, int key, int[] signatures, int shape, int arity, bool instance)
        {
            int count = DelegateShapes.InvokeParameterCount(objects, key);
            if (count < 0 || arity != count + (instance ? 1 : 0)) return false;
            if (!Binds(objects, signatures[shape], DelegateShapes.InvokeResult(objects, key))) return false;
            int first = shape + 1 + (instance ? 1 : 0);
            for (int i = 0; i < count; i++)
                if (!Binds(objects, DelegateShapes.InvokeParameter(objects, key, i), signatures[first + i])) return false;
            return true;
        }

        // A value of type `from` passes where `to` is declared without a representation change.
        private static bool Binds(int[] objects, int from, int to)
        {
            if (from == to) return true;
            if (!IsReference(from) || !IsReference(to) ||
                ObjectLayouts.IsValueType(objects, from) || ObjectLayouts.IsValueType(objects, to)) return false;
            return SignatureTypes.Assignable(from, to, objects);
        }

        // The key's invoke helper, registering it as a synthetic function (rows 0) on first use. The
        // body is written after discovery (WriteInvokeHelper). Returns the updated function count.
        internal static int RegisterInvokeHelper(int[] objects, int key, int owner, int[] owners, int[] rows, int[] contexts,
            int[] arities, int[] offsets, int[] signatures, int functions)
        {
            if (DelegateShapes.InvokeHelper(objects, key) >= 0) return functions;
            if (functions >= owners.Length) return -3;
            int count = DelegateShapes.InvokeParameterCount(objects, key);
            int offset = MethodCompiler.NextSignature(offsets, arities, functions);
            if (count + 1 >= signatures.Length - offset) return -3;
            signatures[offset] = DelegateShapes.InvokeResult(objects, key);
            signatures[offset + 1] = key; // the closure receiver
            for (int i = 0; i < count; i++) signatures[offset + 2 + i] = DelegateShapes.InvokeParameter(objects, key, i);
            owners[functions] = owner;
            rows[functions] = 0; // synthetic, never compiled from IL
            contexts[functions] = 0;
            arities[functions] = count + 1;
            offsets[functions] = offset;
            DelegateShapes.SetInvokeHelper(objects, key, functions);
            return functions + 1;
        }

        // The thunk table keeps, in its second half, each thunk's delegate key: positive for an instance
        // target, negative for an open static target, 0 for the fixed shapes (Func<int>, EventHandler,
        // SpanAction<char, IntPtr>), whose thunk type and static-ness come from the target's arity.
        internal static int ThunkKey(int[] thunks, int thunk) => thunks[thunks.Length / 2 + thunk];

        internal static void SetThunkKey(int[] thunks, int thunk, int key, bool open) =>
            thunks[thunks.Length / 2 + thunk] = open ? -key : key;

        // The thunk transport erases managed reference positions. The target
        // adapter and Invoke helper recover ordinary ABI types at their own boundaries.
        private static int ThunkStorage(int[] objects, int type) =>
            IsReference(type) && !ObjectLayouts.IsValueType(objects, type) ? ObjectLayouts.ObjectReference : type;

        internal static int ThunkCastBytes(int[] objects, int type)
        {
            int physical = ObjectLayouts.Representation(objects, type);
            return ThunkStorage(objects, type) == physical ? 0 : 2 + WasmBinary.HeapTypeSize(WasmBinary.HeapType(physical));
        }

        internal static int WriteThunkCast(byte[] output, int cursor, int[] objects, int type)
        {
            int physical = ObjectLayouts.Representation(objects, type);
            if (ThunkStorage(objects, type) == physical) return cursor;
            output[cursor++] = 0xfb;
            output[cursor++] = 0x17; // ref.cast null
            return WasmBinary.Signed(output, cursor, WasmBinary.HeapType(physical));
        }

        // The appended function types, one per delegate entry in ordinal order:
        // (eqref target, p1..pn) -> r.
        internal static int ThunkTypeBytes(int[] objects)
        {
            var scratch = new byte[16];
            int size = 0;
            for (int ordinal = 0; ordinal < DelegateShapes.EntryCount(objects); ordinal++)
            {
                int key = DelegateShapes.KeyAt(ordinal);
                int count = DelegateShapes.InvokeParameterCount(objects, key), result = DelegateShapes.InvokeResult(objects, key);
                size += 1 + WasmBinary.UnsignedSize(count + 1) + 1 + 1;
                for (int i = 0; i < count; i++)
                    size += WasmBinary.ValueType(scratch, 0, ThunkStorage(objects, DelegateShapes.InvokeParameter(objects, key, i)));
                size += result == Void ? 0 : WasmBinary.ValueType(scratch, 0, ThunkStorage(objects, result));
            }
            return size;
        }

        internal static int WriteThunkTypes(byte[] output, int cursor, int[] objects)
        {
            for (int ordinal = 0; ordinal < DelegateShapes.EntryCount(objects); ordinal++)
            {
                int key = DelegateShapes.KeyAt(ordinal);
                int count = DelegateShapes.InvokeParameterCount(objects, key), result = DelegateShapes.InvokeResult(objects, key);
                output[cursor++] = 0x60;
                cursor = WasmBinary.Unsigned(output, cursor, count + 1);
                output[cursor++] = 0x6d; // eqref target
                for (int i = 0; i < count; i++)
                    cursor = WasmBinary.ValueType(output, cursor, ThunkStorage(objects, DelegateShapes.InvokeParameter(objects, key, i)));
                if (result == Void) output[cursor++] = 0;
                else
                {
                    output[cursor++] = 1;
                    cursor = WasmBinary.ValueType(output, cursor, ThunkStorage(objects, result));
                }
            }
            return cursor;
        }

        // (closure, p1..pn) -> r. The caller's callvirt null check already ran, so the closure is
        // non-null: read the target and method, cast the method to the key's thunk type and call it.
        // The thunk type index is a fixup chain per key (typeFixups[key - KeyBase]), resolved by
        // WasmBinary once the appended types have indices.
        // Stage 221 (decision 0092): the helper (list, p1..pn) -> r calls every entry in order and
        // returns the last result, as the CLR does for a multicast delegate. An exception from one
        // entry propagates and skips the rest. The caller's callvirt null check already ran, and a
        // list is never empty (removing every entry yields null).
        //
        //   len = array.len list; i = 0
        //   loop: if i >= len break
        //         entry = list[i]; [r =] call_ref (ref.cast thunk entry.method) (entry.target, p1..pn)
        //         i++
        //   [r]
        internal static int WriteInvokeHelper(byte[] code, int used, int[] objects, int key, int[] typeFixups)
        {
            int count = DelegateShapes.InvokeParameterCount(objects, key);
            int result = DelegateShapes.InvokeResult(objects, key);
            if (code.Length - used < 96 + 2 * count + ThunkCastBytes(objects, result)) return -3;
            int index = 1 + count, length = 2 + count, entry = 3 + count, last = 4 + count;
            code[used++] = (byte)(result == Void ? 2 : 3); // local groups
            code[used++] = 2; code[used++] = 0x7f; // index, length
            code[used++] = 1; code[used++] = 0x63; code[used++] = WasmBinary.EventEntryHeap; // entry
            if (result != Void)
            {
                code[used++] = 1;
                used = WasmBinary.ValueType(code, used, ThunkStorage(objects, result));
            }
            used = BranchWasm.Local(code, used, 0x20, 0);
            code[used++] = 0xfb; code[used++] = 15; // array.len
            used = BranchWasm.Local(code, used, 0x21, length);
            code[used++] = 0x02; code[used++] = 0x40; // block
            code[used++] = 0x03; code[used++] = 0x40; // loop
            used = BranchWasm.Local(code, used, 0x20, index);
            used = BranchWasm.Local(code, used, 0x20, length);
            code[used++] = 0x4f; // i32.ge_u
            code[used++] = 0x0d; code[used++] = 1; // br_if block
            used = BranchWasm.Local(code, used, 0x20, 0);
            used = BranchWasm.Local(code, used, 0x20, index);
            code[used++] = 0xfb; code[used++] = 0x0b; code[used++] = WasmBinary.EventHandlerHeap; // array.get
            used = BranchWasm.Local(code, used, 0x21, entry);
            used = BranchWasm.Local(code, used, 0x20, entry);
            code[used++] = 0xfb; code[used++] = 0x02; code[used++] = WasmBinary.EventEntryHeap; code[used++] = EventWasm.EntryTarget;
            for (int i = 0; i < count; i++) used = BranchWasm.Local(code, used, 0x20, 1 + i);
            used = BranchWasm.Local(code, used, 0x20, entry);
            code[used++] = 0xfb; code[used++] = 0x02; code[used++] = WasmBinary.EventEntryHeap; code[used++] = EventWasm.EntryMethod;
            code[used++] = 0xfb; code[used++] = 0x16; // ref.cast (ref thunk)
            used = WasmIndexFixups.WriteAt(code, used, 0, typeFixups, key - DelegateShapes.KeyBase);
            code[used++] = 0x14; // call_ref thunk
            used = WasmIndexFixups.WriteAt(code, used, 0, typeFixups, key - DelegateShapes.KeyBase);
            if (result != Void) used = BranchWasm.Local(code, used, 0x21, last);
            used = BranchWasm.Local(code, used, 0x20, index);
            used = BranchWasm.Const(code, used, 1);
            code[used++] = 0x6a;
            used = BranchWasm.Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0; // br loop
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            if (result != Void)
            {
                used = BranchWasm.Local(code, used, 0x20, last);
                used = WriteThunkCast(code, used, objects, result);
            }
            code[used++] = 0x0b;
            return used;
        }
    }
}
