using PeLibrary;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class ValueOperands
    {
        private const int CallConsumesAddress = -3;

        internal static int LowerFrame(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int methodCount, int[] records, int slot, int[] frame, int[] objects, int[] clauses,
            int context, int[] methodArguments)
        {
            int local = records[slot + 1], type = frame[local];
            bool value = type == RuntimeTypeMetadata.Handle || type == Vector128Word ||
                SignatureTypes.IsSpan(type) || ObjectLayouts.IsValueType(objects, type);
            if (!value && !SignatureTypes.IsObjectReference(type)) return -2;
            int next = records[slot + 2] * Width;
            if (next >= records.Length || Entry(records, next / Width, clauses)) return -2;
            int kind = records[next];
            if (kind == InitializeValue)
                return Clear(bundle, image, layout, heaps, owner, records, slot, next, type, objects, context, methodArguments);
            if (!value || type == RuntimeTypeMetadata.Handle || type == Vector128Word || SignatureTypes.IsSpan(type)) return -2;
            if (kind == GetField)
            {
                records[slot] = Load;
                return 0;
            }
            bool locationAvailable = !ObjectLayouts.IsExplicitValue(objects, type);
            return LowerAddressUse(image, layout, heaps, methodCount, records, slot, local, clauses, locationAvailable: locationAvailable);
        }

        internal static int BindReceiverInitialization(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int[] records, int address, int receiver, int[] objects, int[] clauses,
            int context, int[] methodArguments)
        {
            int next = records[address + 2] * Width;
            if (next >= records.Length || records[next] != InitializeValue || Entry(records, next / Width, clauses))
                return 0;
            int status = CheckInitialization(bundle, image, layout, heaps, owner, objects, context, methodArguments,
                records[next + 1], SignatureTypes.LocatedValue(receiver));
            if (status < 0) return status;
            // The caller and any other aliases keep the same cell. Only its
            // current snapshot changes to the CLI default value.
            records[next] = ClearManagedCell;
            records[next + 1] = 0;
            records[next + 3] = receiver;
            return 0;
        }

        // In a value-type instance constructor, ldarg.0 pushes the managed
        // address of the value under construction. The Wasm receiver
        // parameter holds that value's current immutable aggregate, and the
        // constructor returns it (decision 0042). Every use must be one of
        // the address forms below, so the address never escapes the frame.
        // In any other value-type instance method the receiver is read-only
        // (decision 0049). Its address may only feed ldfld or a call on the
        // same address, so initobj, stfld and a chained constructor stay
        // diagnosed and the callee never writes the caller's location.
        internal static int LowerReceiver(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int methodCount, int[] records, int slot, int[] frame, int[] objects, int[] clauses, bool readOnly, int context, int[] methodArguments)
        {
            int next = records[slot + 2] * Width;
            if (next >= records.Length || Entry(records, next / Width, clauses)) return -2;
            int kind = records[next];
            if (kind == GetField) return 0;
            // #232 (swarm G1): `ldarg.0; Unsafe.AsRef(in this)` (a Nop) read at once by an OverlayValue over the receiver's
            // own type (GuidResult.ToGuid) only reads the receiver's current value, as ldfld does.
            int overlay = next;
            while (overlay < records.Length && records[overlay] == Nop && !Entry(records, overlay / Width, clauses))
                overlay = records[overlay + 2] * Width;
            if (overlay < records.Length && records[overlay] == OverlayValue && records[overlay + 3] == frame[0] &&
                !Entry(records, overlay / Width, clauses)) return 0;
            if (kind == LoadIndirect && readOnly)
            {
                int receiver = frame[0];
                if (ObjectLayouts.AssemblyOf(objects, receiver) != owner) return -2;
                int element = ArrayTypeRefs.PrimitiveElement(image, heaps, layout, ObjectLayouts.TypeDef(objects, receiver) << 2);
                if (element < 0) return element;
                int storage = PrimitiveBoxing.Storage(element);
                if (!PrimitiveLoadMatches(storage, records[next + 1]) ||
                    !PrimitiveBoxing.HasPayloadField(objects, receiver, storage)) return -2;
                // CoreLib can dereference primitive this directly (ldind).
                // Read the snapshot's verified payload field without a native address.
                records[next] = BoundScopedFieldLoad;
                records[next + 1] = 0;
                records[next + 3] = FieldAccess.Encode(receiver, storage);
                return 0;
            }
            if (kind == FieldAddress && readOnly && FieldChainCall(image, layout, heaps, records, next, clauses)) return 0;
            if (kind == InitializeValue)
                return readOnly ? -2 :
                    Clear(bundle, image, layout, heaps, owner, records, slot, next, frame[0], objects, context, methodArguments);
            return LowerAddressUse(image, layout, heaps, methodCount, records, slot, 0, clauses, readOnly);
        }

        // The call's receiver marker (its spare operand record) for a value already on the stack: the call takes the
        // snapshot-receiver body (key 0) with no local to reload.
        internal const int TemporaryValueReceiver = int.MaxValue;

        // #232 (G1b): `ldarg.0; ldflda A; [ldflda B ...]; call M()` on a snapshot receiver (decision 0049), as
        // System.Value.TryGetValue calls `_union.PackedColor.Extract()`. The receiver is the method's own read-only
        // copy, so its nested fields can be read as values: each ldflda becomes ldfld, and M, a non-virtual instance
        // method of the last field's value type with no other arguments, takes that value as its own snapshot
        // receiver. A callee that writes `this` is diagnosed when its body is compiled, as for any snapshot receiver.
        // With objects (a location receiver): only a chain that has no field projection, through an explicit-layout owner
        // or two or more fields deep (decision 0137); a single sequential field keeps its location-receiver call.
        // There the copy is the location's value at the call. It differs from the CLR's byref only if the callee itself
        // overwrites the outer storage while it runs, which a call that only reads its receiver's fields does not.
        internal static bool FieldChainCall(byte[] image, int[] layout, int[] heaps, int[] records, int first, int[] clauses,
            int owner = 0, int[] objects = null)
        {
            int at = first;
            bool explicitOwner = false;
            int depth = 0;
            while (at < records.Length && records[at] == FieldAddress)
            {
                if (Entry(records, at / Width, clauses)) return false;
                if (objects != null)
                {
                    if (records[at + 3] != 0) return false; // a MemberRef field: resolved only by the link step
                    int type = ObjectLayouts.Find(objects, owner, ObjectLayouts.Owner(image, heaps, layout, records[at + 1], true), new int[0]);
                    explicitOwner |= type > 0 && ObjectLayouts.IsExplicitValue(objects, type);
                }
                at = records[at + 2] * Width;
                depth++;
            }
            if (objects != null && !explicitOwner && depth < 2) return false;
            if (at >= records.Length || Entry(records, at / Width, clauses) || records[at] != Call || records[at + 3] != 0 ||
                records[at + Width + 1] != 0) return false;
            int method = records[at + 1];
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 || method < 1 || method > counts[6]) return false;
            int flags = MethodDefinitions.ReadColumn(image, layout, method, 2);
            if ((flags & 0x10) != 0 || (flags & 0x40) != 0 || ObjectLayouts.IsConstructor(image, heaps, layout, method)) return false;
            var shape = new int[2];
            if (!NativeInputPins.CallShape(image, heaps, layout, counts, records, at, shape) || shape[0] != 1) return false;
            for (int field = first; field != at; field = records[field + 2] * Width) records[field] = GetField;
            records[at + Width + 1] = TemporaryValueReceiver;
            records[at + 2 * Width + 1] = 1; // the receiver alone
            return true;
        }

        internal static bool PrimitiveLoadMatches(int storage, int opcode)
        {
            if (storage == I32) return opcode == 0x4a || opcode == 0x4b;
            if (storage == I64) return opcode == 0x4c;
            if (storage == Native) return opcode == 0x4d;
            if (storage == F32) return opcode == 0x4e;
            if (storage == F64) return opcode == 0x4f;
            if (storage == Signed8) return opcode == 0x46;
            if (storage == Unsigned8) return opcode == 0x47;
            if (storage == Signed16) return opcode == 0x48;
            return (storage == Unsigned16 || storage == Character) && opcode == 0x49;
        }

        // Keep the owning value location on the stack for an immediate read
        // or an arithmetic read-modify-write of a scoped Int32 field.
        internal static bool LowerScopedIntField(int[] records, int address, int[] clauses)
        {
            int load = records[address + 2] * Width;
            if (load >= records.Length || Entry(records, load / Width, clauses)) return false;
            bool modifies = records[load] == Dup;
            if (modifies) load = records[load + 2] * Width;
            if (load >= records.Length || Entry(records, load / Width, clauses) ||
                records[load] != LoadIndirect || records[load + 1] != 0x4a) return false;
            int store = -1;
            if (modifies)
            {
                int depth = 1;
                for (int at = records[load + 2] * Width; at < records.Length; at = records[at + 2] * Width)
                {
                    if (Entry(records, at / Width, clauses)) return false;
                    int kind = records[at];
                    if (kind == StoreIndirect && records[at + 1] == 0x54 && depth == 1)
                    {
                        store = at;
                        break;
                    }
                    if (kind == Load || kind == Constant) depth++;
                    else if ((kind == Binary || kind == CheckedInteger) && depth >= 2) depth--;
                    else return false;
                }
                if (store < 0) return false;
            }
            BindScopedField(records, load, address, BoundScopedFieldLoad);
            if (store >= 0) BindScopedField(records, store, address, BoundScopedFieldStore);
            records[address] = Nop;
            return true;
        }

        private static void BindScopedField(int[] records, int at, int address, int kind)
        {
            records[at] = kind;
            records[at + 1] = records[address + 1];
            records[at + 3] = records[address + 3];
        }

        internal static int LowerClassField(byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] records, int slot, int storage, int[] clauses) =>
            LowerAddressUse(image, layout, heaps, methodCount, records, slot, 0, clauses, fieldReceiver: storage);

        internal static bool IsWritableInteriorField(byte[] image, int[] layout, int[] heaps, int row, bool constructorReceiver)
        {
            int table = AssemblyReferences.FieldTable(image, heaps, layout);
            if (table < 0) return false;
            var definition = new int[3];
            AssemblyReferences.ReadField(image, layout, table, row, definition);
            return (definition[0] & 0x20) == 0 || constructorReceiver;
        }

        // A frame address followed by initobj of the same type clears the location.
        private static int Clear(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int[] records, int slot, int next, int type, int[] objects, int context, int[] methodArguments)
        {
            int status = CheckInitialization(bundle, image, layout, heaps, owner, objects,
                context, methodArguments, records[next + 1], type);
            if (status < 0) return status;
            // The operand stays the original frame index.
            records[slot] = ClearValue;
            records[slot + 2] = records[next + 2];
            records[next] = 0;
            return 0;
        }

        internal static int CheckInitialization(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int[] objects, int context, int[] methodArguments, int operand, int type)
        {
            uint token = unchecked((uint)operand);
            uint table = token >> 24;
            int row = (int)(token & 0xffffff);
            int initialized;
            if (table == 0x1b)
            {
                int identity = ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps,
                    owner, row, context, objects, methodArguments);
                if (identity < 0) return identity;
                initialized = ObjectLayouts.SignatureStorage(objects, identity);
            }
            else
            {
                if (table != 1 && table != 2) return -2;
                int coded = row << 2 | (table == 1 ? 1 : 0);
                initialized = RuntimeTypeMetadata.Storage(image, heaps, layout, coded, true);
                if (initialized == 0)
                {
                    if (SignatureTypes.IsObjectReference(type) && !ObjectLayouts.IsValueType(objects, type))
                        initialized = PlatformTypeReferences.IsString(image, heaps, layout, coded) ? SignatureTypes.String :
                            BundleLayouts.RegisterReference(bundle, image, layout, heaps, owner, coded, objects);
                    else
                        initialized = BundleLayouts.RegisterType(bundle, image, layout, heaps, owner, coded, objects, true);
                }
            }
            return initialized == type ? 0 : -2;
        }

        // A writable address can survive only a straight-line calculation
        // that ends in stfld or in a call on that address. Track the
        // temporary stack separately so the sequence cannot consume values
        // below the original address or pass it anywhere else.
        // #232: `ldloca s; ... call S::M` on a struct local that lives in a native frame slot (its address also escapes as a
        // pointer, as WinForms' TextExtensions.MeasureText passes &rect to DrawTextEx and then reads rect.Size). Decision
        // 0049 compiles a value-type instance method with a read-only receiver, so passing the slot's current value is
        // exact; the Load of a native struct cell reads it from linear memory. A constructor (Stage 871) is ConstructValue,
        // which writes the constructed value back to the slot's bytes.
        internal static int LowerNativeReceiver(byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] records, int slot, int local, int[] clauses) =>
            LowerAddressUse(image, layout, heaps, methodCount, records, slot, local, clauses, nativeReceiver: true);

        // #232 (G1b, Stage 871): `ldloca s; <arguments>; call S::.ctor` on a native-frame struct local, as
        // TextExtensions.MeasureText builds `rect = new RECT(proposedSize)` before passing &rect to DrawTextEx. The scan runs
        // on a copy and is kept only when the pending call it binds is a constructor (ConstructValue writes the slot back);
        // any other consumer, such as a field store, keeps the native slot's own handling or diagnosis.
        internal static bool LowerNativeConstructor(byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] records, int slot, int local, int[] clauses)
        {
            var copy = (int[])records.Clone();
            if (LowerAddressUse(image, layout, heaps, methodCount, copy, slot, local, clauses, nativeReceiver: true) != 0) return false;
            for (int call = slot + Width; call + 2 * Width < copy.Length; call += Width)
            {
                if (copy[call + Width + 1] != local + 1 || records[call + Width + 1] == local + 1) continue;
                // The marker also names a field store's local (an stfld through a diamond): only a call qualifies.
                if (copy[call] != Call && !(copy[call] == MemberCall && copy[call + 3] == 0x28) ||
                    !IsConstructorCall(image, layout, heaps, copy[call], copy[call + 1])) return false;
                for (int i = 0; i < copy.Length; i++) records[i] = copy[i];
                return true;
            }
            return false;
        }

        private static int LowerAddressUse(byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] records, int slot, int local, int[] clauses, bool readOnly = false, int fieldReceiver = 0, bool locationAvailable = false,
            bool nativeReceiver = false)
        {
            int next = records[slot + 2] * Width;
            int depth = 0;
            // The active `c ? x : y` diamond, if any: [jump at the end of the first arm, second arm, join, depth
            // before either arm].
            int jump = -1, second = -1, join = -1, armBase = 0;
            // The continuation of an accepted `x ?? throw` guard (NullGuard), the one branch target it may enter.
            int guarded = -1;
            while (next < records.Length)
            {
                if (next != second && next != join && next != guarded && Entry(records, next / Width, clauses)) return -2;
                if (next == join)
                {
                    // The second arm falls through into the join with the same single value as the first.
                    if (depth != armBase + 1) return -2;
                    jump = second = join = -1;
                }
                int kind = records[next];
                if (next == jump)
                {
                    // The first arm ends: it left exactly one value, and the second arm starts from the same depth.
                    if (depth != armBase + 1) return -2;
                    depth = armBase;
                    next = second;
                    continue;
                }
                // Lane C2 (#329): `c ? x : y` as one argument of the pending call (DeviceContextHdcScope's
                // `: this(context, apply ? All : None, save)`). Lane C3b: the condition may also be a two-operand
                // compare branch, and each arm may be any argument code this scan accepts (LayoutUtils.Stretch's
                // `new Size((dock & H) == H ? a.Width : b.Width, …)`), provided it leaves exactly one value. The
                // pending call must follow the join, and arms may not nest.
                if (kind == Conditional)
                {
                    int needed = records[next + 3] == 0 || records[next + 3] == 0x45 ? 1 : 2;
                    if (jump >= 0 || depth < needed) return -2;
                    int diamond = Diamond(records, next, clauses);
                    if (diamond < 0) return -2;
                    depth -= needed;
                    armBase = depth;
                    jump = diamond;
                    second = records[next + 1] * Width;
                    join = records[diamond + 1] * Width;
                    next = records[next + 2] * Width;
                    continue;
                }
                // #232: `x ?? throw new E(...)` on a temporary argument (Guid(byte[] b) : this(new ReadOnlySpan<byte>(b ?? throw
                // new ArgumentNullException(...)))). The throwing arm never reaches the pending call and leaves nothing.
                if (kind == Dup && depth > 0 && jump < 0)
                {
                    int continuation = NullGuard(image, layout, heaps, methodCount, records, next, clauses);
                    if (continuation >= 0)
                    {
                        guarded = continuation;
                        next = continuation;
                        continue;
                    }
                }
                if (kind == SetField && depth == 1)
                {
                    if (jump >= 0) return -2;
                    if (readOnly || fieldReceiver != 0) return -2;
                    // [&value, field] -> stfld -> []. UpdateValue replaces the local's aggregate.
                    records[slot] = Nop;
                    records[next + Width + 1] = local + 1;
                    return 0;
                }
                bool construction = kind == NewObject || kind == MemberCall && records[next + 3] == 0x73;
                // Lane C3b (Stage 693): a callvirt on a temporary receiver computing an argument, as in WinForms'
                // `new Point(x + a.Width / 2, …)` written in place (Form.OnVisibleChanged, LayoutUtils.Stretch). Like a
                // temporary instance call, it consumes only operands above the pending address and cannot name it.
                bool temporaryVirtual = kind == Call && records[next + 3] == 1 || kind == MemberCall && records[next + 3] == 0x6f;
                if (temporaryVirtual)
                {
                    int afterVirtual = TemporaryCallDepth(image, layout, heaps, methodCount,
                        kind, records[next + 1], depth, false, temporaryReceiver: true);
                    if (afterVirtual < 0) return -2;
                    depth = afterVirtual;
                    next = records[next + 2] * Width;
                    continue;
                }
                // #232 (G1b, Stage 875): a static abstract member through `constrained. T call` computing an argument
                // (Number.FormatFloat's `new NumberBuffer(kind, digits, TNumber.NumberBufferLength)` in place). A static
                // call receives only the operands above the pending address, which it cannot name.
                if (kind == ConstrainedStatic)
                {
                    int member = records[next + 3];
                    int table = (int)((uint)member >> 24);
                    int afterStatic = table == 6 || table == 0x0a ? TemporaryCallDepth(image, layout, heaps, methodCount,
                        table == 6 ? Call : MemberCall, member & 0xffffff, depth, false) : -1;
                    if (afterStatic < 0) return -2;
                    depth = afterStatic;
                    next = records[next + 2] * Width;
                    continue;
                }
                if (construction || kind == Call && records[next + 3] == 0 || kind == MemberCall && records[next + 3] == 0x28)
                {
                    int after = TemporaryCallDepth(image, layout, heaps, methodCount,
                        kind, records[next + 1], depth, construction, temporaryReceiver: !construction);
                    if (after >= 0)
                    {
                        // The call or construction consumes only temporary operands.
                        // The managed address stays pending on the stack.
                        depth = after;
                        next = records[next + 2] * Width;
                        continue;
                    }

                    // A static call that consumes the address uses a real managed location.
                    if (after == CallConsumesAddress || construction) return -2;
                    // The pending call itself must follow any diamond's join.
                    if (jump >= 0) return -2;
                    // An ordinary instance method can mutate or pass on this address.
                    // Use the frame's shared location rather than its current snapshot.
                    if (locationAvailable && !IsConstructorCall(image, layout, heaps, kind, records[next + 1])) return -2;
                    // #232 (G1b, Stage 871): a constructor on a native-frame struct local (`rect = new RECT(size)` in place, with
                    // &rect escaping elsewhere) is ConstructValue, which reads the slot's bytes and writes the result back.
                    // [&value, arguments] -> call -> []. The link step accepts only
                    // a value-type instance constructor (ConstructValue) or a
                    // read-only instance method (decision 0049) with exactly
                    // these arguments. The receiver is pushed as the
                    // current value, and the call's spare operand records keep
                    // the location and the argument count.
                    if (records[slot] == FrameAddress) records[slot] = Load;
                    records[next + Width + 1] = fieldReceiver == 0 ? local + 1 : -fieldReceiver;
                    records[next + 2 * Width + 1] = depth + 1;
                    return 0;
                }
                if (kind == Load || kind == LoadStaticField || kind == Constant || kind == WideConstant || kind == SingleConstant ||
                    kind == DoubleConstant || kind == NullLiteral || kind == LoadString || kind == SizeOf) depth++;
                else if (kind == Binary || kind == CheckedInteger)
                {
                    if (depth < 2) return -2;
                    depth--;
                }
                else if (kind == FieldAddress && depth > 0)
                {
                    // A nested field address replaces its temporary owner above
                    // the pending destination: an immediate field read, or an
                    // operand of a later temporary call (Interlocked.Add(ref
                    // this._state, n) in an argument). It addresses that owner,
                    // never the pending location, and the scan below fails if
                    // anything other than a call or field read consumes it.
                    int read = records[next + 2] * Width;
                    if (read >= records.Length || Entry(records, read / Width, clauses)) return -2;
                }
                else if (kind == ObjectElementAddress)
                {
                    // Lane C3b: an array element's address over two temporaries (the array and the index), for a
                    // later temporary call or field read (`strips[i].MinSize` in TableLayoutPanel.OnPaintBackground's
                    // `new Rectangle(…)`). It addresses a heap element, never the pending frame slot, and its null and
                    // index checks run in argument order as on the CLR.
                    if (depth < 2) return -2;
                    depth--;
                }
                else if (kind == FrameAddress)
                {
                    // Another frame slot's address is a temporary operand that
                    // only a temporary call can consume (size.Height in
                    // new Point(1, h - size.Height)). The pending location's
                    // own address would let the argument code observe or write
                    // it before the call takes its snapshot, so it stays diagnosed.
                    if (records[next + 1] == local && fieldReceiver == 0)
                    {
                        // #232 (G1b, Stage 807): `ldloca L; call L.Getter()` reading the pending location in its own
                        // in-place construction (ButtonBaseAdapter's `size = new Size(size.Width + 1, size.Height + 1)`).
                        // The CLR evaluates the argument before the constructor writes L, so the getter reads L's
                        // current value: a snapshot call (decision 0049), whose body is diagnosed if it writes `this`.
                        int getter = records[next + 2] * Width;
                        if (getter >= records.Length || Entry(records, getter / Width, clauses) ||
                            !SnapshotGetter(image, layout, heaps, methodCount, records, getter)) return -2;
                        records[next] = Load;
                        records[getter + Width + 1] = local + 1;
                        records[getter + 2 * Width + 1] = 1;
                        depth++;
                        next = records[getter + 2] * Width;
                        continue;
                    }
                    // Lane C2 (#329): `ldloca t; initobj T` zero-initializes another slot for a `default`
                    // argument (`new CreateDcScope(default)` in ContainerControl.GetFontAutoScaleDimensions);
                    // it consumes its own address and leaves the stack as it was.
                    int following = records[next + 2] * Width;
                    if (following < records.Length && records[following] == InitializeValue &&
                        !Entry(records, following / Width, clauses))
                    {
                        next = records[following + 2] * Width;
                        continue;
                    }
                    depth++;
                }
                // A field read of an operand above the address (for example
                // this.X = this.Y) observes the location's current contents.
                else if (kind != Nop && (depth == 0 || kind != Unary && kind != Narrow && kind != GetField &&
                    kind != ConvertInteger && kind != ConvertFloat && kind != CheckedConversion)) return -2;
                next = records[next + 2] * Width;
            }
            return -2;
        }

        // A plain call to a non-virtual, non-constructor instance method (or a MemberRef `call`) with no arguments besides `this`
        // that returns a value, whose spare operand records are free.
        private static bool SnapshotGetter(byte[] image, int[] layout, int[] heaps, int methodCount, int[] records, int call)
        {
            bool member = records[call] == MemberCall && records[call + 3] == 0x28;
            if (!member && (records[call] != Call || records[call + 3] != 0) || records[call + Width + 1] != 0) return false;
            if (!member)
            {
                int row = records[call + 1];
                if (row < 1 || row > methodCount) return false;
                int flags = MethodDefinitions.ReadColumn(image, layout, row, 2);
                if ((flags & 0x10) != 0 || (flags & 0x40) != 0 || ObjectLayouts.IsConstructor(image, heaps, layout, row)) return false;
            }
            // A MemberRef's target (another assembly's getter, as System.Drawing.Size's) is resolved and checked by the link
            // step, which accepts only a value-type instance method of the snapshot's type for this marker.
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return false;
            var shape = new int[2];
            return NativeInputPins.CallShape(image, heaps, layout, counts, records, call, shape) && shape[0] == 1 && shape[1] == 1;
        }

        // `dup; brtrue T; pop; <temporaries>; throw; T:` (`x ?? throw new E(...)`): returns T's record slot, or -1. The
        // value tested stays on the stack at T as before the dup. The throwing arm runs straight-line, starts with the
        // pop, builds its exception only from constants, strings and temporary calls or constructions, and ends in a
        // throw (ThrowNull, or ThrowFrameworkArgument without a bundled CoreLib), so it cannot reach the pending
        // location. Only the brtrue reaches T, and T is no exception-region boundary.
        private static int NullGuard(byte[] image, int[] layout, int[] heaps, int methodCount, int[] records, int dup,
            int[] clauses)
        {
            int test = records[dup + 2] * Width;
            if (test >= records.Length || records[test] != Conditional || records[test + 3] != 0 ||
                Entry(records, test / Width, clauses)) return -1;
            int continuation = records[test + 1] * Width, arm = records[test + 2] * Width;
            if (continuation <= arm || continuation >= records.Length || records[arm] != Pop ||
                BranchesTo(records, continuation / Width) != 1) return -1;
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
            {
                int tryStart = clauses[clause + 1], handler = clauses[clause + 3], target = continuation / Width;
                if (target == tryStart || target == tryStart + clauses[clause + 2] ||
                    target == handler || target == handler + clauses[clause + 4]) return -1;
            }
            int depth = 0;
            for (int at = records[arm + 2] * Width; at < continuation; at = records[at + 2] * Width)
            {
                if (Entry(records, at / Width, clauses)) return -1;
                int kind = records[at];
                if (kind == ThrowNull || kind == ThrowFrameworkArgument)
                    return records[at + 2] * Width == continuation ? continuation : -1;
                if (kind == LoadString || kind == Constant || kind == NullLiteral) depth++;
                else if (kind == NewObject || kind == MemberCall && records[at + 3] == 0x73 ||
                    kind == Call && records[at + 3] == 0 || kind == MemberCall && records[at + 3] == 0x28)
                {
                    bool construction = kind != Call && (kind == NewObject || records[at + 3] == 0x73);
                    depth = TemporaryCallDepth(image, layout, heaps, methodCount, kind, records[at + 1], depth, construction,
                        temporaryReceiver: false);
                    if (depth < 0) return -1;
                }
                else if (kind != Nop) return -1;
            }
            return -1;
        }

        // `b<cond> T; X…; br M; T: Y…; M:` with straight-line arms: returns the first arm's closing `br` record slot,
        // or -1. Only these two branches reach T and M, and neither is an exception-region boundary. The caller scans
        // both arms with its own rules, so anything else in them (another branch included) still fails there.
        internal static int Diamond(int[] records, int conditional, int[] clauses)
        {
            int first = records[conditional + 2] * Width, second = records[conditional + 1] * Width;
            if (second <= first || second >= records.Length) return -1;
            int jump = first;
            while (jump < second && records[jump] != Branch)
            {
                int kind = records[jump];
                if (kind == Conditional || kind == Switch || kind == Leave || kind == Return) return -1;
                jump = records[jump + 2] * Width;
            }
            if (jump >= second || records[jump + 2] * Width != second) return -1;
            int join = records[jump + 1] * Width;
            if (join <= second || join >= records.Length) return -1;
            if (BranchesTo(records, second / Width) != 1 || BranchesTo(records, join / Width) != 1) return -1;
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
            {
                int tryStart = clauses[clause + 1], handler = clauses[clause + 3];
                for (int i = 0; i < 2; i++)
                {
                    int target = (i == 0 ? second : join) / Width;
                    if (target == tryStart || target == tryStart + clauses[clause + 2] ||
                        target == handler || target == handler + clauses[clause + 4]) return -1;
                }
            }
            return jump;
        }

        private static int BranchesTo(int[] records, int target)
        {
            int count = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if ((kind == Branch || kind == Conditional || kind == Leave) && records[slot + 1] == target) count++;
                if (kind == Switch) return -1;
            }
            return count;
        }

        private static bool IsConstructorCall(byte[] image, int[] layout, int[] heaps, int kind, int row)
        {
            if (kind == Call) return ObjectLayouts.IsConstructor(image, heaps, layout, row);
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, row, reference, allowClosedParent: true) >= 0 &&
                ImageBytes.MatchesAscii(image, heaps, (uint)reference[4], ".ctor");
        }

        // Read only the stack effect. Normal call binding still validates the
        // signature, the target and the types of every argument and result.
        // With temporaryReceiver, an instance call whose receiver and arguments
        // all lie above the pending address is a temporary call too. One that
        // would reach the pending address keeps returning -1, so the caller's
        // receiver path binds it as before.
        internal static int TemporaryCallDepth(byte[] image, int[] layout, int[] heaps, int methodCount,
            int kind, int row, int depth, bool construction, bool temporaryReceiver = false)
        {
            int blob;
            if (kind == Call || kind == NewObject)
            {
                if (row < 1 || row > methodCount) return -1;
                bool isStatic = (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) != 0;
                if (construction ? isStatic : !isStatic && !temporaryReceiver) return -1;
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            else
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference, allowClosedParent: true) < 0)
                    return -1;
                blob = reference[5];
            }

            if (blob < 1 || blob >= heaps[1]) return -1;
            int limit = heaps[0] + heaps[1];
            var cursor = new int[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, limit, cursor);
            int start = cursor[0];
            // Default calling convention. A constructor has a receiver in its signature,
            // but newobj supplies it and consumes only the explicit arguments.
            bool instance = temporaryReceiver && !construction && image[start] == 0x20;
            if (size < 3 || size > limit - start || image[start] != (construction ? 0x20 : 0) && !instance) return -1;
            int end = start + size;
            int parameters = ImageBytes.CompressedUnsigned(image, start + 1, end, cursor);
            if (parameters < 0 || cursor[0] >= end) return -1;
            if (instance)
            {
                if (parameters + 1 > depth) return -1;
                parameters++;
            }
            if (parameters > depth) return CallConsumesAddress;
            int result = image[cursor[0]];
            if (result == 0x1f || result == 0x20) return -1; // Return custom modifiers.
            if (construction && result != 1) return -1;
            return depth - parameters + (construction || result != 1 ? 1 : 0);
        }

        internal static bool Entry(int[] records, int target, int[] clauses)
        {
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
            {
                int tryStart = clauses[clause + 1], handler = clauses[clause + 3];
                if (target == tryStart || target == tryStart + clauses[clause + 2] ||
                    target == handler || target == handler + clauses[clause + 4]) return true;
            }
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if ((kind == Branch || kind == Conditional || kind == Leave) && records[slot + 1] == target) return true;
                if (kind == Switch)
                    for (int i = 0; i < records[slot + 3]; i++)
                        if (SwitchTarget(records, records[slot + 1], i) == target) return true;
            }
            return false;
        }
    }
}
