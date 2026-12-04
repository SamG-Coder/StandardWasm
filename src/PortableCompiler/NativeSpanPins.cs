using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // `fixed (char* p = span)` where the Span<char> local only ever holds memory that is already
    // native, as CoreLib's Interop.Kernel32.GetMessage does with a stackalloc buffer:
    //
    //     localloc; ...; newobj Span<char>(void*, int); stloc S      (every store of S)
    //     ldloca S; call Span<char>::GetPinnableReference(); stloc P  (P: pinned char&)
    //     ldloc P; conv.u ...                                        (the pointer reads)
    //     ldc.i4.0; conv.u; stloc P                                  (the unpin)
    //
    // A Span<char>(void*, int) is a native view (NativeCharacterSpan: a null owner and a linear-memory
    // byte address). Its pinnable reference is that address; GetPinnableReference returns a null
    // reference for an empty span, so the pointer is 0 then. A default span (`initobj`, or
    // `stackalloc char[0]`) is empty too. Every `ldloca S` must reach a non-constructor instance call,
    // `initobj`, or the native constructor, so no array can be assigned to S in place. Nothing moves and nothing is copied: P
    // becomes a native-int local and the pin needs no tracking. Other uses of S keep their existing
    // span lowering. Any other store of S, another use of P, or a span of another kind leaves the
    // method unchanged (the existing located diagnostic).
    //
    // #232 (System.Drawing FontFamily.GetName(Span<char>, ushort), JIT #2250): S may also be a Span<char>
    // parameter, pinned through `ldarga.s S`. Its incoming value is the caller's, so nothing proves it native:
    // the pointer record then checks the owner at run time (CheckedOwner). A native or empty view pins as
    // above; a nonempty managed view (an array's Chars) has no linear-memory address the native code could
    // write through, so it traps rather than passing a copy whose writes the CLR would have kept.
    internal static class NativeSpanPins
    {
        // NativeSpanPointer's operand: the span is a parameter, so a managed owner is checked at run time.
        internal const int CheckedOwner = 1;

        // Lane C2 (#329): NativeSpanPointer for MemoryMarshal.GetReference: a native view's address even when empty, and
        // any managed view traps. System.Private.Windows.Core's BufferScope<char>.GetPinnableReference() is exactly
        //   ldarg.0; ldfld _span; call MemoryMarshal.GetReference<!0>(Span<!0>); ret
        // and PInvokeCore.GetWindowText pins it (`fixed (char* b = buffer)`) for GetWindowTextW to write the text into.
        // The buffer starts as a stackalloc span (a native view, pinned at its own address, so the native writes land
        // where the CLR's do). A rented array (a title longer than the stack buffer) has no linear-memory address, so
        // that pin traps rather than lending a copy whose writes would be lost.
        internal const int CheckedReference = 2;

        internal static void Lower(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] records, int[] pinned, int[] frame, int parameters, int locals,
            int[] clauses)
        {
            for (int i = 0; i < locals; i++)
            {
                if (pinned[i] != PinnedLocals.Character) continue;
                int pin = parameters + i;
                for (int address = 0; address < records.Length; address += Width)
                {
                    if (records[address] != FrameAddress || frame[records[address + 1]] != WritableCharacterSpan) continue;
                    int call = Next(records, address, clauses);
                    if (call < 0 || records[call] != MemberCall || records[call + 3] != 0x28 ||
                        !IsPinnableReference(bundle, image, layout, heaps, owner, context, methodArguments, objects, records[call + 1]))
                        continue;
                    int store = Next(records, call, clauses);
                    if (store < 0 || records[store] != Store || records[store + 1] != pin) continue;
                    int span = records[address + 1];
                    bool parameter = span < parameters;
                    var counted = new int[2];
                    int stores = NativeStores(bundle, image, layout, heaps, owner, context, methodArguments, objects, records, span,
                        clauses, frame, counted, 1);
                    if (stores < 0 || counted[0] == 0 && !parameter || !PointerUsesOnly(records, pin, store, clauses))
                        continue;
                    // Lane C3b (#232): a local span with an unproven store is left to PinnedArrays' copy-pin with write-back
                    // when that pin's proof holds: it pins a native view in place and copies an array's back, where this
                    // run-time check would trap on the array. Otherwise (GetUserDefaultUICulture) the check stays.
                    if (!parameter && counted[1] != 0 && PinnedArrays.CopyPinProves(bundle, image, layout, heaps, owner, records,
                        frame, pin, clauses, objects, methodArguments)) continue;
                    records[address] = Load;
                    records[call] = NativeSpanPointer;
                    // #232 (swarm G1, CultureInfo.GetUserDefaultUICulture @0x4B): a store not proven native (a copy of a span
                    // local that is a stackalloc view or an array's) checks the owner at run time, as for a parameter.
                    records[call + 1] = parameter || counted[1] != 0 ? CheckedOwner : 0;
                    records[call + 3] = 0;
                    frame[pin] = Native;
                    pinned[i] = 0;
                    break;
                }
            }
        }

        // `ldloca S; call S::GetPinnableReference(); stloc P` where S's type has the BufferScope shape above. The address
        // becomes `ldloc S`, the call a bound read of its Span<char> field, and the call's first operand-byte record the
        // NativeSpanPointer (CheckedReference); P becomes a native-int local.
        internal static int LowerScopedBuffers(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int caller,
            int context, int[] methodArguments, int[] objects, int[] records, int[] pinned, int[] frame, int parameters, int locals,
            int[] clauses, MissingAssemblyStubs stubs, int[] globals)
        {
            int callerType = 0;
            for (int i = 0; i < locals; i++)
            {
                if (pinned[i] != PinnedLocals.Character) continue;
                int pin = parameters + i;
                for (int address = 0; address < records.Length; address += Width)
                {
                    if (records[address] != FrameAddress) continue;
                    int scope = records[address + 1], type = frame[scope];
                    if (!ObjectLayouts.IsValueType(objects, type)) continue;
                    int call = Next(records, address, clauses);
                    if (call < 0 || call + Width >= records.Length || records[call + Width] != 0 ||
                        !(records[call] == MemberCall && records[call + 3] == 0x28 || records[call] == Call && records[call + 3] == 0))
                        continue;
                    int store = Next(records, call, clauses);
                    if (store < 0 || records[store] != Store || records[store + 1] != pin) continue;
                    if (callerType == 0) callerType = ObjectLayouts.Owner(image, heaps, layout, caller, false);
                    if (callerType < 1) return 0;
                    int field = ScopedSpanField(bundle, image, layout, heaps, owner, callerType, context, methodArguments, objects,
                        records[call], records[call + 1], type);
                    if (field <= 0 || ObjectLayouts.FieldType(objects, type, field) != WritableCharacterSpan) continue;
                    int ordinal = ObjectLayouts.FieldOrdinal(objects, type, field);
                    if (ordinal < 0 || !PointerUsesOnly(records, pin, store, clauses)) continue;
                    // In a trapping build the array-backed case is a located trap naming this pin (decisions 0180, 0221):
                    // operand 3 holds its ordinal and the "\0trapMethod" global. A strict build traps without a name.
                    int check = 0;
                    if (stubs != null)
                    {
                        int trapOrdinal = stubs.AddCheckTrap(bundle, owner, caller, call / Width,
                            "the fixed pin of a BufferScope<char> that grew into an array has no linear-memory address for native code " +
                            "to write through; it traps when the buffer is array-backed");
                        if (trapOrdinal > 0)
                        {
                            int trapGlobal = StaticFields.Register(globals, MissingAssemblyStubs.TrapOwner, 0, I32);
                            if (trapGlobal < 0) return trapGlobal;
                            if (trapOrdinal > 0xffff || trapGlobal > 0x7fff) return -2;
                            check = trapOrdinal | trapGlobal << 16;
                        }
                    }
                    int after = records[call + 2];
                    records[address] = Load;
                    records[call] = BoundScopedFieldLoad;
                    records[call + 1] = ordinal;
                    records[call + 2] = call / Width + 1;
                    records[call + 3] = FieldAccess.Encode(type, WritableCharacterSpan);
                    records[call + Width] = NativeSpanPointer;
                    records[call + Width + 1] = CheckedReference;
                    records[call + Width + 2] = after;
                    records[call + Width + 3] = check;
                    frame[pin] = Native;
                    pinned[i] = 0;
                    break;
                }
            }
            return 0;
        }

        // The FieldDef row of the span field read by the call's target when the target is an instance method of `type`'s own
        // definition whose whole body is `ldarg.0; ldfld F; call MemoryMarshal.GetReference<!0>(Span<!0>); ret`, or 0.
        private static int ScopedSpanField(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int callerType,
            int context, int[] methodArguments, int[] objects, int kind, int token, int type)
        {
            int targetOwner = owner, row = token;
            if (kind == MemberCall)
            {
                var symbol = new int[7];
                if (AssemblyBundle.Resolve(bundle, image, layout, heaps, owner, token, 0x28, false, objects, symbol, context, callerType,
                    callerMethodArguments: methodArguments) < 0) return 0;
                targetOwner = symbol[0];
                row = symbol[1];
            }
            if (targetOwner != ObjectLayouts.AssemblyOf(objects, type)) return 0;
            byte[] target = bundle.Get(targetOwner);
            if (target == null) return 0;
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            int methods = CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps);
            int definition = ObjectLayouts.TypeDef(objects, type);
            if (methods < 0 || row < 1 || row > methods || (MethodDefinitions.ReadColumn(target, targetLayout, row, 2) & 0x10) != 0 ||
                ObjectLayouts.Owner(target, targetHeaps, targetLayout, row, false) != definition ||
                !MatchesAscii(target, targetHeaps, (uint)MethodDefinitions.ReadColumn(target, targetLayout, row, 3), "GetPinnableReference"))
                return 0;
            var body = new int[6];
            uint rva = unchecked((uint)MethodDefinitions.ReadColumn(target, targetLayout, row, 0));
            if (rva == 0 || MethodBodies.Read(target, rva, body) != 0 || body[1] != 12 || body[5] != 0) return 0;
            uint at = (uint)body[0];
            if (target[at] != 0x02 || target[at + 1] != 0x7b || target[at + 6] != 0x28 || target[at + 11] != 0x2a ||
                target[at + 10] != 0x2b) return 0;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(target, targetHeaps[4], targetHeaps[5], counts) < 0 ||
                !IsGetReference(target, targetLayout, targetHeaps, counts, (int)(U32(target, at + 7) & 0xffffff))) return 0;
            // The field: a FieldDef of the definition, or a MemberRef on its own instantiation, found by name.
            uint fieldToken = U32(target, at + 2);
            var shape = new int[6];
            if (ObjectLayouts.ReadShape(target, targetHeaps, targetLayout, definition, shape, true) < 0) return 0;
            int direct = (int)(fieldToken & 0xffffff);
            if (fieldToken >> 24 == 4) return direct >= shape[1] && direct < shape[1] + shape[2] ? direct : 0;
            if (fieldToken >> 24 != 0x0a) return 0;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(target, targetHeaps, targetLayout, direct, reference, allowClosedParent: true) < 0) return 0;
            var record = new int[3];
            for (int field = shape[1]; field < shape[1] + shape[2]; field++)
            {
                AssemblyReferences.ReadField(target, targetLayout, shape[0], field, record);
                if ((record[0] & 0x10) == 0 &&
                    AssemblyReferences.SameString(target, targetHeaps, record[1], target, targetHeaps, reference[4]))
                    return field;
            }
            return 0;
        }

        // MemoryMarshal.GetReference<T>(Span<T>) instantiated at the declaring type's !0.
        private static bool IsGetReference(byte[] image, int[] layout, int[] heaps, int[] counts, int spec)
        {
            var reading = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, spec, reading) < 0 || reading[MethodSpecifications.Arity] != 1)
                return false;
            int at = reading[MethodSpecifications.Arguments];
            if (reading[MethodSpecifications.End] != at + 2 || image[at] != 0x13 || image[at + 1] != 0) return false;
            int target = reading[MethodSpecifications.Target];
            if ((target & 1) == 0) return false;
            var member = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, target >> 1, member) < 0 ||
                !MatchesAscii(image, heaps, (uint)member[4], "GetReference") ||
                !MatchesAscii(image, heaps, (uint)member[2], "MemoryMarshal") ||
                !MatchesAscii(image, heaps, (uint)member[3], "System.Runtime.InteropServices")) return false;
            // Blob 07 10 01 10 1e 00 15 ...: generic, one type parameter, `ref !!0` returned from one Span<!!0>.
            int blob = member[5];
            return blob > 0 && blob + 5 < heaps[1] && image[heaps[0] + blob + 1] == 0x10 && image[heaps[0] + blob + 2] == 1 &&
                image[heaps[0] + blob + 3] == 1 && image[heaps[0] + blob + 4] == 0x10 && image[heaps[0] + blob + 5] == 0x1e;
        }

        // Every store of the span local comes straight from `newobj Span<char>(void*, int)`, and every
        // address of it either initializes it to default, constructs a native view in place, or is
        // the receiver of an ordinary instance call (Length, Slice, the indexer, the pin itself).
        // The number of such stores, or -1 when any store or address has another shape.
        // counted[0]: stores proven native (the native constructor, or a copy of a span local that has one); counted[1]:
        // other stores (#232 swarm G1: a copy of a span local, as GetUserDefaultUICulture's `stackalloc or new char[]`
        // temporary). A pin with an unproven store checks the owner at run time; one with no native store at all keeps
        // its diagnostic. `follow` bounds the copies followed.
        private static int NativeStores(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] objects, int[] records, int span, int[] clauses, int[] frame,
            int[] counted, int follow)
        {
            int stores = 0, previous = -1;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if ((records[slot] == FrameAddress || records[slot] == LoadFrameLocation) && records[slot + 1] == span)
                {
                    int consumer = AddressConsumer(records, slot, clauses);
                    if (consumer < 0) return -1;
                    // initobj: the default (empty) span, which pins to null as a native view does.
                    if (records[consumer] == InitializeValue) { stores++; counted[0]++; }
                    else if (records[consumer] == MemberCall && records[consumer + 3] == 0x28 &&
                        IsConstructor(image, heaps, layout, records[consumer + 1]))
                    {
                        if (SpanMetadata.ClassifySpanCall(bundle, image, layout, heaps, owner, records[consumer + 1],
                            context, methodArguments, objects, constructor: true) != NativeCharacterSpan) return -1;
                        stores++;
                        counted[0]++;
                    }
                    // A non-constructor instance call on the address (a Span<char> method, or GetUserDefaultUICulture's
                    // `constrained. callvirt Object::ToString`) can't replace the span's owner; only a constructor or
                    // initobj stores through it.
                    else if (records[consumer] != MemberCall && records[consumer] != ConstrainedInstance) return -1;
                }
                if (records[slot] == Store && records[slot + 1] == span)
                {
                    bool native = previous >= 0 && Next(records, previous, clauses) == slot && records[previous] == MemberCall &&
                        records[previous + 3] == 0x73 &&
                        SpanMetadata.ClassifySpanCall(bundle, image, layout, heaps, owner, records[previous + 1],
                            context, methodArguments, objects, constructor: true) == NativeCharacterSpan;
                    if (native) counted[0]++;
                    else
                    {
                        // `ldloc T; stloc S`: S takes whatever T holds. Any other store of a Span<char> value (an array's
                        // view) is unproven: the pin then checks the owner at run time, and needs a proven native store.
                        int source = previous >= 0 && Next(records, previous, clauses) == slot && records[previous] == Load
                            ? records[previous + 1] : -1;
                        if (source >= 0 && source != span && follow != 0 && frame[source] == WritableCharacterSpan)
                        {
                            var copied = new int[2];
                            if (NativeStores(bundle, image, layout, heaps, owner, context, methodArguments, objects, records,
                                source, clauses, frame, copied, follow - 1) < 0) return -1;
                            if (copied[0] != 0) counted[0]++;
                        }
                        counted[1]++;
                    }
                    stores++;
                }
                if (records[slot] != 0) previous = slot;
            }
            return stores;
        }

        // The record that consumes the address pushed at `address`: the first record after a straight
        // run of argument pushes (loads, constants, conversions, arithmetic) that leaves only the address
        // and those arguments on the stack. -1 when the run has any other shape.
        private static int AddressConsumer(int[] records, int address, int[] clauses)
        {
            int at = Next(records, address, clauses), depth = 1;
            while (at >= 0)
            {
                int kind = records[at];
                if (kind == InitializeValue) return depth == 1 ? at : -1;
                if (kind == MemberCall || kind == ConstrainedInstance) return at;
                if (kind == Load || kind == Constant || kind == WideConstant) depth++;
                else if (kind == Binary) { if (depth < 3) return -1; depth--; }
                else if (kind != ConvertInteger && kind != Unary && kind != Nop) return -1;
                at = Next(records, at, clauses);
            }
            return -1;
        }

        private static bool IsConstructor(byte[] image, int[] heaps, int[] layout, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) >= 0 &&
                MatchesAscii(image, heaps, (uint)reference[4], ".ctor");
        }

        // P is read only as `ldloc P; conv.u` and stored only by the pin and by `ldc.i4.0; conv.u; stloc P`.
        private static bool PointerUsesOnly(int[] records, int pin, int store, int[] clauses)
        {
            int previous = -1, earlier = -1, reads = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if (kind == 0) continue;
                bool namesLocal = kind == Load || kind == Store || kind == FrameAddress || kind == LoadFrameLocation;
                if (namesLocal && records[slot + 1] == pin && slot != store)
                {
                    if (kind == FrameAddress || kind == LoadFrameLocation) return false;
                    if (kind == Load)
                    {
                        int convert = Next(records, slot, clauses);
                        if (convert < 0 || records[convert] != ConvertInteger || records[convert + 1] != 0xe0) return false;
                        reads++;
                    }
                    else if (kind == Store)
                    {
                        if (previous < 0 || earlier < 0 || records[previous] != ConvertInteger || records[previous + 1] != 0xe0 ||
                            records[earlier] != Constant || records[earlier + 1] != 0 ||
                            Next(records, earlier, clauses) != previous || Next(records, previous, clauses) != slot)
                            return false;
                    }
                    else return false;
                }
                earlier = previous;
                previous = slot;
            }
            return reads != 0;
        }

        // Span<char>::GetPinnableReference(): instance !0& ().
        private static bool IsPinnableReference(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] objects, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0) return false;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0 || !MatchesAscii(image, heaps, (uint)reference[4], "GetPinnableReference")) return false;
            int type = ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps, owner, parent, objects,
                context, methodArguments);
            int blob = reference[5];
            // Blob 05 20 00 10 13 00: length 5, HASTHIS, no parameters, BYREF VAR 0.
            return type == WritableCharacterSpan && blob > 0 && blob <= heaps[1] - 6 &&
                U32(image, (uint)(heaps[0] + blob)) == 0x10002005 && U16(image, (uint)(heaps[0] + blob + 4)) == 0x0013;
        }

        private static int Next(int[] records, int slot, int[] clauses)
        {
            if (slot < 0 || slot >= records.Length) return -1;
            int next = records[slot + 2] * Width;
            return next < records.Length && !ValueOperands.Entry(records, next / Width, clauses) ? next : -1;
        }
    }
}
