using PeLibrary;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Address-taken words and blittable locals have one slot for the whole frame.
    // The CLI local and every unmanaged pointer to it must observe the same bytes.
    internal static class NativeFrameWasm
    {
        internal const int Capacity = StackAllocationWasm.Capacity + 32;

        // Positive Native marks a four-byte word slot and I64 an eight-byte one (#342). F32 and F64
        // (swarm G1, #329) mark four- and eight-byte IEEE slots, as `GdipGetFontHeight(font, g, &height)`
        // needs for a float local; a NaN payload round-trips because f32/f64 load and store are bit-exact. A narrow
        // storage code (NarrowStorage, 256..260) marks a one- or two-byte slot for a bool, char,
        // (s)byte or (u)short local (#401). A negative value is the negated blittable layout plan
        // index. Managed cells use vector IDs (below 256), so no marker collides with them.
        internal static bool IsCell(int storage) => IsWord(storage) || storage < 0;

        // A scalar slot read or written as one memory word.
        internal static bool IsWord(int storage) => storage == Native || storage == I64 || storage == F32 || storage == F64 ||
            IsNarrow(storage);

        internal static int WordSize(int storage) => storage == I64 || storage == F64 ? 8 :
            storage == Signed8 || storage == Unsigned8 ? 1 : IsNarrow(storage) ? 2 : 4;

        // ldind for the slot: narrow slots extend as the CLI does when it loads the local.
        private static int LoadOpcode(int cell) => cell == I64 ? 0x4c : cell == F32 ? 0x4e : cell == F64 ? 0x4f : cell == Signed8 ? 0x46 : cell == Unsigned8 ? 0x47 :
            cell == Signed16 ? 0x48 : cell == Unsigned16 || cell == Character ? 0x49 : 0x4d;

        // stind for the slot: a narrow store keeps only the low bytes, as stloc truncates.
        private static int StoreOpcode(int cell) => cell == I64 ? 0x55 : cell == F32 ? 0x56 : cell == F64 ? 0x57 : cell == Signed8 || cell == Unsigned8 ? 0x52 :
            IsNarrow(cell) ? 0x53 : 0xdf;

        internal static int BindAddresses(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] objects, NativeAggregatePlans plans,
            int[] records, int[] clauses, int[] frame, int parameters, byte[] localElements, int[] cells, int[] location,
            int[] scopedCalls, TransientPointerScope transient = null)
        {
            for (int at = 0; at < records.Length; at += BranchIl.Width)
            {
                if (records[at] != BranchIl.FrameAddress) continue;
                bool scopedCall = ScopedCall(records, at, scopedCalls);
                int local = records[at + 1], type = frame[local];
                // #232 (G1b, Stage 873): a struct local holding a char fixed buffer (CsWin32's LOGFONTW.lfFaceName :
                // __char_32, System.Drawing's LOGFONT._lfFaceName) lives in a native slot whenever its address is taken,
                // even when no pointer escapes. Its spans (`MemoryMarshal.CreateSpan(ref Value[0], 32)`) then view the
                // slot's bytes (decision 0237), where a managed struct's per-element fields cannot back a span.
                // Locals only: a parameter's slot is filled at entry from flat layouts alone, and LOGFONTW is not flat.
                bool characterBuffer = local >= parameters && ObjectLayouts.IsValueType(objects, type) &&
                    HoldsCharacterBuffer(objects, type, 0);
                if (!scopedCall && !characterBuffer && !ConvertsToPointer(records, at, clauses)) continue;
                if (cells[local] != 0) continue;
                int element = local >= parameters ? localElements[local - parameters] : 0;
                // Decision 0165 (#448): an enum local has its underlying integer's frame type. Declared as a value type
                // (0x11), an I32 one is an int32/uint32 enum, never a Boolean, so `&imageType` passed to
                // GDI+'s GdipGetImageType gets the same four-byte cell as an int.
                if (type == I32 && element == 0x11) element = 8;
                // Native and explicit int32/uint32 use the same four-byte cell.
                // An I32 evaluation value alone could also come from a Boolean.
                // #317: an I32 parameter is int32, uint32 or bool (narrow types keep their own
                // frame types). A bool parameter holds 0 or 1, so its four-byte word has the
                // CLR's byte in its low byte and zeros above, and a byte write keeps that true.
                if (type == Native || type == I32 && (local < parameters || element == 8 || element == 9)) cells[local] = Native;
                // #342: int64/uint64 (an I64 value is never a Boolean) use an eight-byte word.
                else if (type == I64) cells[local] = I64;
                // Swarm G1 (#329): a float or double local or parameter is a four- or eight-byte IEEE slot.
                // InitializeSlots copies a parameter's value in, as it does for integer words.
                else if (type == F32 || type == F64) cells[local] = type;
                // #401: a char, (s)byte or (u)short local or parameter has a narrow frame type, the
                // slot's exact width and signedness (InitializeSlots copies a parameter in). A bool
                // local has an I32 frame type; its declared element gives the one-byte width.
                else if (IsNarrow(type)) cells[local] = type;
                else if (type == I32 && local >= parameters && NarrowStorage.FromElement(element) != 0)
                    cells[local] = NarrowStorage.FromElement(element);
                else if (ObjectLayouts.IsValueType(objects, type))
                {
                    int next = records[at + 2] * BranchIl.Width;
                    bool scopedFrame = scopedCall || records[next] == BranchIl.NativeFieldPointer;
                    int plan = NativeAggregates.Plan(bundle, objects, type, plans, scopedFrame: scopedFrame);
                    // A char-buffer struct with no native layout (one that also holds references) stays managed.
                    bool optional = characterBuffer && !scopedCall && !ConvertsToPointer(records, at, clauses);
                    if (optional && (plan < 0 || NativeAggregates.Size(plans.Plans, plan) <= 0)) continue;
                    if (plan < 0) return At(location, at, plan);
                    if (NativeAggregates.Size(plans.Plans, plan) <= 0) return At(location, at, -2);
                    // #317: a struct parameter's cell is filled from the argument at entry
                    // (InitializeSlots), which copies flat layouts only.
                    if (local < parameters && !NativeAggregates.IsFlat(plans.Plans, plan)) return At(location, at, -2);
                    cells[local] = -plan;
                }
                // #317: any other `&param` (a reference) has no native cell yet.
                else if (local < parameters && !scopedCall) return At(location, at, -2);
            }
            for (int at = 0; at < records.Length; at += BranchIl.Width)
            {
                if (records[at] != BranchIl.FrameAddress || !IsCell(cells[records[at + 1]])) continue;
                // Immediate initialization and field reads name the local
                // without exposing a managed carrier. The ordinary lowerer
                // still verifies the operand and folds the address.
                bool scopedCall = ScopedCall(records, at, scopedCalls);
                if (!scopedCall && !ConvertsToPointer(records, at, clauses))
                {
                    int next = records[at + 2] * BranchIl.Width;
                    // Lane C3b (Stage 694): `ldloca p; initobj T*` (or of a native int) clears a pointer local whose
                    // address also goes to native code (System.Drawing's Region: `GpRegion* region = default;` then
                    // GdipCreateRegionRect(&rect, &region)). It is exactly `p = 0` on the slot's native word.
                    if (cells[records[at + 1]] == Native && next < records.Length && records[next] == BranchIl.InitializeValue &&
                        !ValueOperands.Entry(records, next / BranchIl.Width, clauses))
                    {
                        // ldc.i4.0; conv.u (in the record slot under ldloca's operand byte); stloc p.
                        int slot = records[at + 1], convert = at + BranchIl.Width;
                        if (convert >= next || records[convert] != 0) return At(location, at, -2);
                        records[at] = BranchIl.Constant;
                        records[at + 1] = 0;
                        records[at + 2] = convert / BranchIl.Width;
                        records[at + 3] = 0;
                        records[convert] = BranchIl.ConvertInteger;
                        records[convert + 1] = 0xe0;
                        records[convert + 2] = next / BranchIl.Width;
                        records[convert + 3] = 0;
                        records[next] = BranchIl.Store;
                        records[next + 1] = slot;
                        records[next + 3] = 0;
                        continue;
                    }
                    if (cells[records[at + 1]] < 0 && next < records.Length &&
                        (records[next] == BranchIl.InitializeValue || records[next] == BranchIl.GetField) &&
                        !ValueOperands.Entry(records, next / BranchIl.Width, clauses)) continue;
                    // #343: `s.F = value` before &s escapes. The address feeds one stfld of a
                    // field of this assembly; it becomes the slot's native address, and the
                    // stfld writes the slot's bytes through decision 0071's p->F path.
                    if (cells[records[at + 1]] < 0 && StoresField(image, layout, heaps, methodCount, records, at, clauses))
                    {
                        records[at] = BranchIl.LoadFrameLocation;
                        records[at + 3] = Native;
                        continue;
                    }
                    // #232 (G1b, Stage 871): an in-place constructor with arguments (`rect = new RECT(size)`), before
                    // decision 0158's borrow, which would lend the receiver to the constructor as an argument.
                    if (cells[records[at + 1]] < 0 &&
                        ValueOperands.LowerNativeConstructor(image, layout, heaps, methodCount, records, at, records[at + 1], clauses))
                        continue;
                    // #232 (G1b, Stage 873): a char-buffer struct's members return spans into it (`AsSpan()`, `FaceName`), so
                    // decision 0158's borrowed copy below would hand out a span over the copy; the slot's own address is
                    // exact (decision 0237).
                    if (cells[records[at + 1]] < 0 && HoldsCharacterBuffer(objects, frame[records[at + 1]], 0))
                    {
                        records[at] = BranchIl.LoadFrameLocation;
                        records[at + 3] = Native;
                        continue;
                    }
                    // Decision 0158: `ref s` passed to one call while &s also escapes elsewhere.
                    if (cells[records[at + 1]] < 0 && at + BranchIl.Width < records.Length)
                    {
                        int call = BorrowingCall(image, layout, heaps, methodCount, records, at, clauses);
                        if (call >= 0 && BorrowIsExact(image, layout, heaps, methodCount, records, clauses, at, call, records[at + 1],
                            ScopedNativeReceivers.ReadsOnly(scopedCalls, call, records[at + 1]),
                            ScopedNativeReceivers.PureGetter(scopedCalls, call, records[at + 1]) ||
                                TransientFramePointers.NativeForwarder(transient, image, layout, heaps, methodCount, records[call], records[call + 1]),
                            TransientFramePointers.All(transient, image, layout, heaps, methodCount, records, clauses, records[at + 1], call)))
                        {
                            records[at] = BranchIl.BorrowNativeValue;
                            records[at + 3] = frame[records[at + 1]];
                            records[at + BranchIl.Width + 1] = call / BranchIl.Width + 1;
                            continue;
                        }
                    }
                    // Lane D (#232, Stage 892): any other `ldloca s` of a native struct cell (s's address also escapes) is the
                    // slot's native address, because s lives there for the whole frame: CsWin32's `logFont.FaceName = name`
                    // before CreateFontIndirect(&logFont) in WinForms' FontCache.Data.FromFont. Typing then decides each
                    // consumer: a value method's receiver takes NativeReceiverCalls' linear-memory body, which reads and
                    // writes the same bytes as on the CLR; a consumer with no native form is diagnosed there.
                    if (cells[records[at + 1]] < 0)
                    {
                        records[at] = BranchIl.LoadFrameLocation;
                        records[at + 3] = Native;
                        continue;
                    }
                    // #232: a read-only instance member called on the native struct local (rect.Size after DrawTextEx(&rect)):
                    // the receiver is the slot's current value, loaded from linear memory (ValueOperands.LowerNativeReceiver).
                    // Only an address consumed at once by the call (a getter or other argument-free member): any other
                    // consumer (a field store through a diamond, as Stage 379 checks) keeps its diagnosis.
                    int receiverCall = records[at + 2] * BranchIl.Width;
                    if (cells[records[at + 1]] < 0 && receiverCall < records.Length &&
                        (records[receiverCall] == BranchIl.Call || records[receiverCall] == BranchIl.MemberCall) &&
                        !ValueOperands.Entry(records, receiverCall / BranchIl.Width, clauses) &&
                        ValueOperands.LowerNativeReceiver(image, layout, heaps, methodCount, records, at, records[at + 1], clauses) == 0)
                        continue;
                    return At(location, at, -2);
                }
                int conversion = records[at + 2] * BranchIl.Width;
                // A general conv.u may not expose the entire scoped frame value.
                if (!scopedCall && records[conversion] != BranchIl.NativeFieldPointer &&
                    ObjectLayouts.IsByRefLikeValue(objects, frame[records[at + 1]])) return At(location, at, -2);
                records[at] = BranchIl.LoadFrameLocation;
                records[at + 3] = Native;
                if (records[conversion] == BranchIl.ConvertInteger) records[conversion] = BranchIl.Nop;
            }
            return 0;
        }

        // Decision 0158: the pc of the BorrowNativeValue (ldloca) whose consuming call is at `pc`; -1 when none.
        internal static int BorrowConsumedAt(int[] records, int pc)
        {
            for (int at = 0; at + BranchIl.Width < records.Length; at += BranchIl.Width)
                if (records[at] == BranchIl.BorrowNativeValue && records[at + BranchIl.Width + 1] - 1 == pc)
                    return at / BranchIl.Width;
            return -1;
        }

        internal static bool ScopedCall(int[] records, int at, int[] calls)
        {
            int next = records[at + 2];
            return calls != null && next < calls.Length && calls[next] == records[at + 1] + 1;
        }

        // True when the address at `at` is consumed by an stfld of a field defined in this
        // assembly (a native offset exists), after a straight-line computation that only
        // pushes, converts and combines temporaries above it. Nothing else can observe
        // or retain the address, and control cannot enter between the two.
        internal static bool StoresField(byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] records, int at, int[] clauses)
        {
            int next = records[at + 2] * BranchIl.Width, depth = 0;
            while (next < records.Length && !ValueOperands.Entry(records, next / BranchIl.Width, clauses))
            {
                int kind = records[next];
                // Lane C2 (#329, Stage 535): `s.Inner.F = value` first takes the nested field's address;
                // through the slot's native address that is decision 0071's p->Inner path (Stage 377).
                if (kind == BranchIl.FieldAddress && depth == 0)
                {
                    next = records[next + 2] * BranchIl.Width;
                    continue;
                }
                // A FieldDef (0) or, #380, a MemberRef (1) field of another bundle assembly such as
                // WinForms' CsWin32 structs; linking records the native offset of either.
                if (kind == BranchIl.SetField) return depth == 1 && (records[next + 3] == 0 || records[next + 3] == 1);
                // A static call such as IntPtr.op_Explicit(int) that consumes only temporaries.
                if (kind == BranchIl.Call && records[next + 3] == 0 || kind == BranchIl.MemberCall && records[next + 3] == 0x28)
                {
                    int after = ValueOperands.TemporaryCallDepth(image, layout, heaps, methodCount,
                        kind, records[next + 1], depth, false);
                    if (after < 1) return false;
                    depth = after;
                    next = records[next + 2] * BranchIl.Width;
                    continue;
                }
                if (kind == BranchIl.Load || kind == BranchIl.Constant || kind == BranchIl.WideConstant ||
                    kind == BranchIl.SingleConstant || kind == BranchIl.DoubleConstant || kind == BranchIl.NullLiteral ||
                    kind == BranchIl.LoadString || kind == BranchIl.SizeOf ||
                    // #380: a static field value. Its type initializer cannot reach this frame slot.
                    kind == BranchIl.LoadStaticField || kind == BranchIl.LoadNativeStatic)
                    depth++;
                else if (kind == BranchIl.Binary)
                {
                    if (depth < 2) return false;
                    depth--;
                }
                else if (kind != BranchIl.Nop && (depth == 0 || kind != BranchIl.Unary && kind != BranchIl.Narrow &&
                    kind != BranchIl.ConvertInteger && kind != BranchIl.ConvertFloat && kind != BranchIl.GetField))
                    return false;
                next = records[next + 2] * BranchIl.Width;
            }
            return false;
        }

        // Decision 0158: the call that consumes the address at `at` as an argument, reached after a
        // straight run of argument pushes (loads, constants, other frame addresses, field reads,
        // conversions); -1 otherwise.
        private static int BorrowingCall(byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] records, int at, int[] clauses, bool temporaryCalls = false)
        {
            int next = records[at + 2] * BranchIl.Width, depth = 1;
            // #232 (CsWin32's HandleRef<THandle>(IHandle<THandle>? handle): `Handle = handle?.Handle ?? default`): with
            // temporaryCalls, one argument may be a two-arm diamond (ValueOperands.Diamond) whose arms each leave one
            // value above the address. jump, second and join are its first arm's closing `br`, its second arm and
            // its join, the only branch targets the scan may enter; armBase is the depth both arms start from.
            int jump = -1, second = -1, join = -1, armBase = 0;
            while (next < records.Length)
            {
                if (next != second && next != join && ValueOperands.Entry(records, next / BranchIl.Width, clauses)) return -1;
                if (next == join)
                {
                    if (depth != armBase + 1) return -1;
                    jump = second = join = -1;
                }
                int kind = records[next];
                if (next == jump)
                {
                    if (depth != armBase + 1) return -1;
                    depth = armBase;
                    next = second;
                    continue;
                }
                if (kind == BranchIl.Conditional && temporaryCalls)
                {
                    // The condition's operands lie above the address; brtrue/brfalse take one, a compare branch two.
                    int needed = records[next + 3] == 0 || records[next + 3] == 0x45 ? 1 : 2;
                    if (jump >= 0 || depth < needed + 1) return -1;
                    int diamond = ValueOperands.Diamond(records, next, clauses);
                    if (diamond < 0) return -1;
                    depth -= needed;
                    armBase = depth;
                    jump = diamond;
                    second = records[next + 1] * BranchIl.Width;
                    join = records[diamond + 1] * BranchIl.Width;
                    next = records[next + 2] * BranchIl.Width;
                    continue;
                }
                if (kind == BranchIl.Call || kind == BranchIl.MemberCall && records[next + 3] != 0x73)
                {
                    int arguments = ArgumentCount(image, layout, heaps, methodCount, kind, records[next + 1]);
                    if (arguments >= depth) return join >= 0 ? -1 : next;
                    if (!temporaryCalls) return -1;
                    // Lane C3b (CsWin32's RegionScope(Rectangle)): a call whose receiver and arguments all lie above
                    // the lent address (`rectangle.X` on `ldarga 1`) pushes at most one value and cannot reach it:
                    // the scan stops at any other use of the constructor's `this`, and decision 0075 keeps every
                    // other address of it inside the frame.
                    int above = ValueOperands.TemporaryCallDepth(image, layout, heaps, methodCount, kind, records[next + 1],
                        depth - 1, false, temporaryReceiver: true);
                    if (above < 0) return -1;
                    depth = above + 1;
                    next = records[next + 2] * BranchIl.Width;
                    continue;
                }
                if (kind == BranchIl.NewObject || kind == BranchIl.MemberCall && records[next + 3] == 0x73)
                {
                    // Stage 694: a construction over temporary operands (`new HRGN(v)` as an argument) pushes one value
                    // and cannot reach the pending address.
                    int above = ValueOperands.TemporaryCallDepth(image, layout, heaps, methodCount, kind, records[next + 1],
                        depth - 1, true);
                    if (above < 0) return -1;
                    depth = above + 1;
                    next = records[next + 2] * BranchIl.Width;
                    continue;
                }
                if (kind == BranchIl.FrameAddress)
                {
                    // Stage 694: `ldloca t; initobj T` zero-initializes another slot for a `default` argument
                    // (`Region = default` in CsWin32's RegionScope constructor); it leaves the stack as it was.
                    int following = records[next + 2] * BranchIl.Width;
                    if (following < records.Length && records[following] == BranchIl.InitializeValue &&
                        !ValueOperands.Entry(records, following / BranchIl.Width, clauses))
                    {
                        next = records[following + 2] * BranchIl.Width;
                        continue;
                    }
                }
                // Lane C2 (#329): sizeof is a constant push, as a length argument (`(nuint)sizeof(MSG)`).
                if (kind == BranchIl.Load || kind == BranchIl.Constant || kind == BranchIl.WideConstant ||
                    kind == BranchIl.FrameAddress || kind == BranchIl.SizeOf) depth++;
                // Stage 694: arithmetic on two temporaries above the address (`left * 100 + right` as an argument).
                else if (kind == BranchIl.Binary || kind == BranchIl.CheckedInteger)
                {
                    if (depth < 3) return -1;
                    depth--;
                }
                else if (kind != BranchIl.ConvertInteger && kind != BranchIl.Nop && kind != BranchIl.GetField) return -1;
                next = records[next + 2] * BranchIl.Width;
            }
            return -1;
        }

        // Stage 640: the direct call that consumes the constructor field address at `at` (BorrowingCall's straight-line
        // shape), or -1 when there is none or it lies in a protected region or handler.
        internal static int ConstructorFieldCall(byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] records, int at, int[] clauses)
        {
            int call = BorrowingCall(image, layout, heaps, methodCount, records, at, clauses, temporaryCalls: true);
            if (call < 0) return -1;
            int callPc = call / BranchIl.Width;
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
                if (ExceptionClauses.InHandler(clauses, clause, callPc) || ExceptionClauses.InProtectedRange(clauses, clause, callPc))
                    return -1;
            return call;
        }

        // True when the address at `at` is the receiver of an instance call reached after a straight
        // run of argument pushes (the call's explicit arguments).
        internal static bool ReceiverCall(byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] records, int at, int[] clauses)
        {
            int call = BorrowingCall(image, layout, heaps, methodCount, records, at, clauses);
            if (call < 0) return false;
            int arguments = ArgumentCount(image, layout, heaps, methodCount, records[call], records[call + 1]);
            int pushes = 0;
            for (int next = records[at + 2] * BranchIl.Width; next < call; next = records[next + 2] * BranchIl.Width)
            {
                int kind = records[next];
                if (kind == BranchIl.Load || kind == BranchIl.Constant || kind == BranchIl.WideConstant ||
                    kind == BranchIl.FrameAddress) pushes++;
            }
            return arguments == pushes + 1 && HasReceiver(image, layout, heaps, methodCount, records[call], records[call + 1]);
        }

        private static bool HasReceiver(byte[] image, int[] layout, int[] heaps, int methodCount, int kind, int row)
        {
            int blob;
            if (kind == BranchIl.Call)
            {
                if (row < 1 || row > methodCount) return false;
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            else
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference, allowClosedParent: true) < 0) return false;
                blob = reference[5];
            }
            if (blob < 1 || blob >= heaps[1]) return false;
            var cursor = new int[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, heaps[0] + heaps[1], cursor);
            return size > 0 && (image[cursor[0]] & 0x20) != 0;
        }

        // Explicit parameters plus the receiver of a MethodDef (Call) or MemberRef call; -1 when unreadable.
        internal static int ArgumentCount(byte[] image, int[] layout, int[] heaps, int methodCount, int kind, int row)
        {
            int blob;
            if (kind == BranchIl.Call)
            {
                if (row < 1 || row > methodCount) return -1;
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            else
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference, allowClosedParent: true) < 0) return -1;
                blob = reference[5];
            }
            if (blob < 1 || blob >= heaps[1]) return -1;
            int limit = heaps[0] + heaps[1];
            var cursor = new int[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, limit, cursor);
            int start = cursor[0];
            if (size < 2 || size > limit - start) return -1;
            int flags = image[start], end = start + size, at = start + 1;
            if ((flags & 0x10) != 0)
            {
                if (ImageBytes.CompressedUnsigned(image, at, end, cursor) < 0) return -1;
                at = cursor[0];
            }
            int parameters = ImageBytes.CompressedUnsigned(image, at, end, cursor);
            return parameters < 0 ? -1 : parameters + ((flags & 0x20) != 0 ? 1 : 0);
        }

        // Decision 0158: lending a copy is exact when nothing but the callee can touch the slot during
        // the call, and a throw out of the callee cannot expose the callee's partial writes:
        // - no pointer to the slot is derived before the call, and no branch returns from after the
        //   call to it or before it (so no earlier pointer can be live);
        // - the call is in no handler, and every clause protecting it either never resumes this frame
        //   with the local in use: all records naming the local lie in that try range, the handler
        //   never names it, and nothing re-enters the try from after it.
        // readsOnly: the callee provably never writes the lent value (ScopedNativeReceivers.ReadsOnly), so
        // a throw from it leaves no partial write and the exception-region rule below does not apply.
        private static bool BorrowIsExact(byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] records, int[] clauses, int at, int call, int local, bool readsOnly, bool pureGetter = false,
            bool transientPointers = false)
        {
            int callPc = call / BranchIl.Width;
            // Decision 0215: when every pointer to the slot is transient, none is live when the borrow
            // begins, so loops and earlier derivations are exact; only the exception-region rules remain.
            for (int slot = 0; !transientPointers && slot < records.Length; slot += BranchIl.Width)
            {
                int kind = records[slot];
                // A loop back to the call could run a later pointer site first. A pure field getter runs no code
                // that could write the slot, so where the pointers were taken does not matter for it.
                if (kind == BranchIl.Switch && slot > call && !pureGetter) return false;
                if ((kind == BranchIl.Branch || kind == BranchIl.Conditional || kind == BranchIl.Leave) &&
                    slot > call && records[slot + 1] <= callPc && !pureGetter) return false;
                // An earlier native address of the slot could be written through, unless the callee runs no code
                // that could reach it (a pure field getter, Stage 637).
                if (kind == BranchIl.FrameAddress && records[slot + 1] == local && slot < call && !pureGetter &&
                    ConvertsToPointer(records, slot, clauses)) return false;
                // An earlier site this pass already bound to the slot's address: a pointer, unless it
                // only feeds one field store (#343).
                if (kind == BranchIl.LoadFrameLocation && records[slot + 3] == Native && records[slot + 1] == local &&
                    slot < call && !pureGetter && !StoresField(image, layout, heaps, methodCount, records, slot, clauses)) return false;
            }
            if (readsOnly) return true;
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
            {
                if (ExceptionClauses.InHandler(clauses, clause, callPc)) return false;
                if (!ExceptionClauses.InProtectedRange(clauses, clause, callPc)) continue;
                int tryStart = clauses[clause + ExceptionClauses.TryStart];
                int tryEnd = tryStart + clauses[clause + ExceptionClauses.TryLength];
                for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
                {
                    int kind = records[slot], pc = slot / BranchIl.Width;
                    bool names = (kind == BranchIl.Load || kind == BranchIl.Store || kind == BranchIl.FrameAddress ||
                        kind == BranchIl.LoadFrameLocation || kind == BranchIl.BorrowNativeValue) && records[slot + 1] == local;
                    if (names && (pc < tryStart || pc >= tryEnd)) return false;
                    if ((kind == BranchIl.Branch || kind == BranchIl.Conditional || kind == BranchIl.Leave) &&
                        (pc < tryStart || pc >= tryEnd) && records[slot + 1] >= tryStart && records[slot + 1] < tryEnd) return false;
                }
            }
            return true;
        }

        // Whether value type `type` is, or holds through nested value fields, an inline array (a C# fixed buffer) of char.
        private static bool HoldsCharacterBuffer(int[] objects, int type, int depth)
        {
            if (depth > 8) return false;
            if (ObjectLayouts.IsInlineArray(objects, type))
                return ObjectLayouts.FieldCount(objects, type) > 0 && ObjectLayouts.FieldTypeAt(objects, type, 0) == Character;
            for (int i = 0; i < ObjectLayouts.FieldCount(objects, type); i++)
            {
                int field = ObjectLayouts.FieldTypeAt(objects, type, i);
                if (field >= ObjectLayouts.FirstClass && ObjectLayouts.IsValueType(objects, field) &&
                    HoldsCharacterBuffer(objects, field, depth + 1)) return true;
            }
            return false;
        }

        internal static bool ConvertsToPointer(int[] records, int at, int[] clauses)
        {
            int next = records[at + 2] * BranchIl.Width;
            return next < records.Length && !ValueOperands.Entry(records, next / BranchIl.Width, clauses) &&
                (records[next] == BranchIl.NativeFieldPointer || records[next] == BranchIl.ConvertInteger &&
                (records[next + 1] == 0xe0 || records[next + 1] == 0xd3));
        }

        private static int At(int[] location, int record, int status)
        {
            if (location.Length != 0) location[2] = record / BranchIl.Width;
            return status;
        }

        // A blittable frame slot contains no managed references. Its Wasm cell stores
        // a memory address, so it must never be published on the eqref root table.
        internal static void ExcludeNativeRoots(byte[] frameRoots, int[] cells)
        {
            for (int slot = 0; slot < cells.Length; slot++)
                if (IsCell(cells[slot]))
                    for (int at = slot; at < frameRoots.Length; at += cells.Length) frameRoots[at] = 0;
        }

        internal static int InitializeSlots(byte[] code, int used, int sp, int baseGlobal, int limit, int scratch,
            int parameters, int[] cells, int[] addresses, int[] plans, int[] objects, int[] frame)
        {
            bool initialized = false;
            for (int slot = 0; slot < cells.Length; slot++)
            {
                if (!IsCell(cells[slot])) continue;
                int address = addresses[slot];
                int size = IsWord(cells[slot]) ? WordSize(cells[slot]) : NativeAggregates.Size(plans, -cells[slot]);
                used = Local(code, Const(code, used, size), 0x21, address);
                // Allocate keeps the size in this local until it writes the result.
                used = StackAllocationWasm.Allocate(code, used, sp, baseGlobal, limit, address, address, scratch);
                if (slot < parameters && IsWord(cells[slot])) used = StoreWord(code, used, address, slot, cells[slot], cells[slot]);
                else if (slot < parameters)
                {
                    // #317: copy a flat struct argument into its cell. A null representation is
                    // the default value; the parameter itself is only read through the cell now.
                    used = ValueFieldsWasm.Materialize(code, used, frame[slot], slot);
                    used = Local(code, used, 0x21, slot);
                    used = NativeAggregates.Store(code, used, plans, objects, -cells[slot], address, 0, slot, 0, 0, null, 0);
                }
                initialized = true;
            }
            return initialized ? Local(code, Const(code, used, 0), 0x21, scratch) : used;
        }

        // ldind.i for a four-byte word, ldind.i8 for an eight-byte one, ldind.r4/r8 for a float slot.
        internal static int LoadWord(byte[] code, int used, int address, int cell) =>
            LinearMemoryWasm.Load(code, Local(code, used, 0x20, address), LoadOpcode(cell));

        internal static int StoreAggregate(byte[] code, int used, int[] plans, int[] objects, int plan, int address,
            int spilled, int source, int type, int spills, int maximum, SpillLayout spillFlags, int depth)
        {
            if (source == NullValue) return NativeAggregates.Clear(code, used, plans, plan, address);
            used = ValueFieldsWasm.Materialize(code, used, type, spilled);
            used = Local(code, used, 0x21, spilled);
            return NativeAggregates.Store(code, used, plans, objects, plan, address, 0, spilled, spills, maximum, spillFlags, depth);
        }

        // stind.i for a four-byte word, stind.i8 for an eight-byte one, stind.r4/r8 for a float slot.
        internal static int StoreWord(byte[] code, int used, int address, int source, int sourceType, int cell)
        {
            used = Local(code, used, 0x20, address);
            used = LoadOperand(code, used, source, sourceType, cell == I64 ? I64 : Native);
            // The CLI's F type stores into either float width; the ordinary local path keeps exact widths,
            // so these conversions only guard a mixed source.
            if (cell == F32 && sourceType == F64) code[used++] = 0xb6; // f32.demote_f64
            else if (cell == F64 && sourceType == F32) code[used++] = 0xbb; // f64.promote_f32
            return LinearMemoryWasm.Store(code, used, StoreOpcode(cell));
        }
    }
}
