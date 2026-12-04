using static PortableCompiler.BranchIl;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static partial class BranchWasm
    {
        private const int LastScalarBank = PeLibrary.ConsoleStorage.Writer;
        private const int LocationSpill = 1, SpanSpill = 2, VectorSpill = 4, VectorPairSpill = 8, WideSpill = 16, WideArraySpill = 32, Vector128WordSpill = 64;
        internal static int Emit(int[] records, int[] depths, int[] states, int[] frameShape, int[] frame,
            int[] signatures, int[] offsets, int[] arities, byte[] code, int[] remainderFixup, int[] catchRegion,
            byte[] outgoingNulls, int[] outgoingReferences, int[] objects, int[] fieldInitializers, RuntimeReflectionPlan reflection,
            int[] inlineLocations, int[] nativePlans, int[] filters, int[] frameCells,
            FunctionPointerPlan pointers, int rootCount, byte[] frameRoots, FinalizerSlots finalizers, int[] failure,
            PrimitiveArrayWasm primitiveArrays, ValueFieldProjections projections, byte[] literals, CollectionReach reach = null,
            bool denseSpills = true, bool[] spillMiss = null)
        {
            // Spill banks only for the class types this body names (SpillLayout). A spill of a class the
            // dense map lacks sets spillMiss[0]: the body is not usable, and the caller's next pass emits
            // this function with one bank per class (always complete). It is not re-emitted here, because
            // a body's emission also records shared fixups.
            if (!denseSpills)
                return EmitBody(records, depths, states, frameShape, frame, signatures, offsets, arities, code, remainderFixup, catchRegion,
                    outgoingNulls, outgoingReferences, objects, fieldInitializers, reflection, inlineLocations, nativePlans, filters, frameCells,
                    pointers, rootCount, frameRoots, finalizers, failure, primitiveArrays, projections, literals, reach, new SpillLayout());
            var dense = new SpillLayout();
            dense.ClassBanks = new int[0];
            int used = EmitBody(records, depths, states, frameShape, frame, signatures, offsets, arities, code, remainderFixup, catchRegion,
                outgoingNulls, outgoingReferences, objects, fieldInitializers, reflection, inlineLocations, nativePlans, filters, frameCells,
                pointers, rootCount, frameRoots, finalizers, failure, primitiveArrays, projections, literals, reach, dense);
            if (dense.Missed && spillMiss != null) spillMiss[0] = true;
            return used;
        }

        private static int EmitBody(int[] records, int[] depths, int[] states, int[] frameShape, int[] frame,
            int[] signatures, int[] offsets, int[] arities, byte[] code, int[] remainderFixup, int[] catchRegion,
            byte[] outgoingNulls, int[] outgoingReferences, int[] objects, int[] fieldInitializers, RuntimeReflectionPlan reflection,
            int[] inlineLocations, int[] nativePlans, int[] filters, int[] frameCells,
            FunctionPointerPlan pointers, int rootCount, byte[] frameRoots, FinalizerSlots finalizers, int[] failure,
            PrimitiveArrayWasm primitiveArrays, ValueFieldProjections projections, byte[] literals, CollectionReach reach,
            SpillLayout spillFlags)
        {
            int arguments = frameShape[0], locals = frameShape[1], maximum = frameShape[2];
            int result = frameShape[3];
            int classes = frameShape[4];
            bool stringScratch = (frameShape[5] & 1) != 0;
            bool scopedPinScratch = (frameShape[5] & 2) != 0;
            // Decision 0186: a call with several pinned scalar arguments needs one lend per argument.
            int scalarPins = scopedPinScratch ? ScopedScalarPinWasm.MaxPins(records) : 0;
            int scopedPinWidth = scopedPinScratch ? 8 + ScopedScalarPinWasm.ExtraLocalsPerPin * (scalarPins > 1 ? scalarPins - 1 : 0) : 0;
            // Stage 814: each struct pin joined to a CallPinnedValueNative lends with its own address, saved stack pointer
            // and scratch locals, after the scalar lends' locals.
            int joinedValueLocals = scopedPinWidth;
            if (scopedPinScratch) scopedPinWidth += JoinedValueLocals * MaxJoinedValues(records);
            bool enumScratch = (frameShape[5] & 4) != 0;
            int scopedValuePin = -1;
            if ((frameShape[5] & ScopedValuePins.FrameFlag) != 0)
                for (int at = 0; at < records.Length; at += Width)
                    if (records[at] == PinScopedValue) { scopedValuePin = at; break; }
            bool eventScratch = frameShape[6] != 0;
            int exceptionLocals = frameShape[8], continuations = frameShape[9];
            int hostImports = frameShape[10];
            bool valueConstructor = frameShape[11] != 0;
            // Stage 129 (decision 0057): a precise-type member calls its type
            // initializer on entry. An initializer body runs behind its guard.
            int prologue = frameShape[12] - 1, guard = frameShape[13] - 1, epoch = frameShape[14] - 1;
            int activeInitializers = frameShape[15] - 1;
            // Stage 137 (decision 0065): a frame that uses localloc owns a slice of the shadow stack.
            int stackPointer = frameShape[16] - 1, stackBase = frameShape[17] - 1, stackLimit = frameShape[18] - 1;
            int resourceFunction = frameShape[19] - 1;
            int staticRegion = frameShape[21] - 1, staticPages = frameShape[22];
            // Stage 149 (decision 0077): a pinning frame also saves the live-pin count.
            int pins = frameShape[24] - 1;
            bool tracksRoots = frameRoots != null;
            // Decision 0158: a call consuming a borrowed native-frame value writes it back.
            bool borrows = false, lends = false;
            bool classElements = ClassElementLocations.Present(records, objects);
            for (int at = 0; at < records.Length; at += Width)
            {
                if (records[at] == BorrowNativeValue || records[at] == BorrowConstructorField || records[at] == BorrowConstructorThis) borrows = true;
                if (records[at] == LendValueBegin || records[at] == LendScalarBegin) lends = true;
            }
            // Decision 0106: a frame may skip root publishing while the module still tracks
            // finalizers; the managed cell layout follows the module, not the frame.
            bool rootLayout = finalizers != null;
            bool hasNull = outgoingNulls.Length != 0;
            int flags = 0;
            // Only verified stack types need banks. Unused view types must not
            // reduce the local budget of methods with many ordinary classes.
            // A tuple sort keeps two $wide elements in scratch even when no $wide value is on the stack.
            for (int at = 0; at < records.Length; at += Width)
                if (records[at] == WideOp && records[at + 1] == WideTuples.SortRange) flags |= WideSpill;
            for (int i = 0; i < states.Length && flags != 127; i++)
            {
                if (WideTuples.IsWide(states[i])) flags |= WideSpill;
                if (states[i] == WideTuples.TupleArray) flags |= WideArraySpill;
                if (IsManagedLocation(states[i])) flags |= LocationSpill;
                if (IsSpan(states[i])) flags |= SpanSpill;
                if (SimdVectors.IsVector(states[i])) flags |= VectorSpill;
                if (SimdVectors.IsPair(states[i])) flags |= VectorPairSpill;
                if (states[i] == Vector128Word) flags |= Vector128WordSpill;
            }
            spillFlags.Flags = flags;
            int classBase = LastScalarBank + ExtraSpillBanks(flags);
            if (spillFlags.ClassBanks != null)
            {
                // Dense class banks, in first-seen order of the verified states (Emit's dense layout).
                spillFlags.ClassBanks = new int[classes];
                spillFlags.BankClasses = new int[classes];
                // The verified states, the transferred references, the frame's own types and every callee's
                // return and parameter types (a call spills its result as the callee's exact return type, which
                // a join may have widened in the states). Any other class is a miss (see Emit).
                // `frame` is a shared buffer; this body's own entries are its arguments and locals.
                for (int i = 0; i < states.Length; i++) AddClassBank(spillFlags, states[i], flags, classBase, classes);
                for (int i = 0; i < outgoingReferences.Length; i++) AddClassBank(spillFlags, outgoingReferences[i], flags, classBase, classes);
                for (int i = 0; i < arguments + locals && i < frame.Length; i++) AddClassBank(spillFlags, frame[i], flags, classBase, classes);
                for (int at = 0; at < records.Length; at += Width)
                {
                    // Field records name their owner and storage in operand 3 (value temporaries use the
                    // owner); a non-field record's operand only adds a bank it does not need.
                    AddClassBank(spillFlags, FieldAccess.Owner(records[at + 3]), flags, classBase, classes);
                    AddClassBank(spillFlags, FieldAccess.Storage(records[at + 3]), flags, classBase, classes);
                    int kind = records[at], target = records[at + 1];
                    if (kind != Call && kind != NewObject && kind != VirtualCall && kind != ConstructValue) continue;
                    if (target < 0 || target >= offsets.Length || target >= arities.Length) continue;
                    for (int i = 0; i <= arities[target] + 1 && offsets[target] + i < signatures.Length; i++)
                        AddClassBank(spillFlags, StackType(signatures[offsets[target] + i]), flags, classBase, classes);
                }
            }
            int spillKinds = classBase + (spillFlags.ClassBanks != null ? spillFlags.ClassCount : classes);
            // One value temporary per class the body names (the same dense map), or per class.
            int temporaryCount = spillFlags.ClassBanks != null ? spillFlags.ClassCount : classes;
            // V8 counts parameters together with function locals. Reject
            // before emitting a body that Node and Edge cannot instantiate.
            const int MaxLocals = 50000;
            if (arguments > MaxLocals || locals > MaxLocals || exceptionLocals > MaxLocals ||
                continuations > MaxLocals) return -2;
            int cellCount = 0;
            for (int i = 0; i < frameCells.Length; i++)
            {
                if (frameCells[i] == 0) continue;
                cellCount++;
            }
            int spills = arguments + locals + (hasNull ? 1 : 0);
            int fixedLocals = spills + temporaryCount + (stringScratch ? 5 : 0) + (enumScratch ? 2 : 0) +
                (eventScratch ? 6 : 0) + scopedPinWidth + (resourceFunction >= 0 ? 7 : 0) + 1 + 2 * exceptionLocals + continuations +
                (stackPointer >= 0 ? 1 : 0) + (pins >= 0 ? 1 : 0) + (staticRegion >= 0 ? 1 : 0) + cellCount + (tracksRoots ? 1 : 0) + (failure != null ? 1 : 0);
            if (fixedLocals > MaxLocals || maximum > (MaxLocals - fixedLocals) / spillKinds) return -2;
            int temporaries = spills + spillKinds * maximum;
            int scratch = temporaries + temporaryCount;
            int enumLocals = scratch + (stringScratch ? 5 : 0);
            int eventLocals = enumLocals + (enumScratch ? 2 : 0);
            int scopedPinLocals = eventLocals + (eventScratch ? 6 : 0);
            // Decision 0105: proved alias-free pins, their per-site block locals (declared last) and
            // the heap scratch they share.
            int pinSites = PinnedArraysWasm.CountPins(records);
            var pinScratch = new int[NativeHeapWasm.ScratchCount];
            for (int i = 0; i < 5; i++) pinScratch[i] = eventLocals + i;
            pinScratch[5] = scratch + 3;
            int resourceLocals = scopedPinLocals + scopedPinWidth;
            int pcLocal = resourceLocals + (resourceFunction >= 0 ? 7 : 0);
            int continuationBase = pcLocal + 1 + exceptionLocals;
            // Thrown managed objects (decision 0054) mirror the exnref locals: a scratch
            // eqref followed by one saved object per clause.
            int objectBase = continuationBase + continuations;
            int used = WasmBinary.Unsigned(code, 0, locals + temporaryCount + (hasNull ? 1 : 0) + (maximum == 0 ? 1 : 1 + spillKinds) +
                (stringScratch ? 2 : 0) + (enumScratch ? 1 : 0) + (eventScratch ? 2 : 0) + (scopedPinScratch ? 2 : 0) + (resourceFunction >= 0 ? 3 : 0) + (exceptionLocals != 0 ? 1 : 0) +
                (continuations != 0 ? 1 : 0) + (exceptionLocals != 0 ? 1 : 0) + (stackPointer >= 0 ? 1 : 0) +
                (staticRegion >= 0 ? 1 : 0) + cellCount + (tracksRoots ? 1 : 0) + (failure != null ? 1 : 0) +
                (pinSites != 0 ? 1 : 0));
            // The saved shadow-stack pointer follows every other local.
            int stackFrame = objectBase + exceptionLocals, pinFrame = stackFrame + 1;
            int staticAddress = stackFrame + (stackPointer >= 0 ? 1 : 0) + (pins >= 0 ? 1 : 0);
            int rootFrame = staticAddress + (staticRegion >= 0 ? 1 : 0) + cellCount;
            if (failure != null) failure[TypeInitializerWasm.FailureInner] = rootFrame + (tracksRoots ? 1 : 0);
            int[] arrayPins = PinnedArrays.Pins(records, frame, rootFrame + (tracksRoots ? 1 : 0) + (failure != null ? 1 : 0));
            // Keep declared locals in CLI order, then allocate one bank per spill type.
            for (int i = arguments; i < arguments + locals; i++)
            {
                code[used++] = 1;
                int type = inlineLocations[i] == 0 ? frame[i] : inlineLocations[i];
                used = WasmBinary.ValueType(code, used, Representation(objects, type));
            }
            if (hasNull)
            {
                // A default-initialized bottom reference supplies any concrete
                // managed heap type and never needs to be written.
                code[used++] = 1;
                code[used++] = StackSpillWasm.NullRef;
            }
            if (maximum != 0)
            {
                for (int kind = I32; kind <= spillKinds; kind++)
                {
                    used = WasmBinary.Unsigned(code, used, maximum);
                    int type = kind == NativeZero ? NativeVector : kind;
                    if (kind > classBase)
                        type = spillFlags.ClassBanks != null ? spillFlags.BankClasses[kind - classBase - 1] : FirstClass + kind - classBase - 1;
                    else if (kind > LastScalarBank)
                        type = ExtraBankType(kind - LastScalarBank - 1, flags);
                    used = WasmBinary.ValueType(code, used, Representation(objects, type));
                }
            }
            for (int i = 0; i < temporaryCount; i++)
            {
                code[used++] = 1;
                used = WasmBinary.ValueType(code, used, Representation(objects,
                    spillFlags.ClassBanks != null ? spillFlags.BankClasses[i] : FirstClass + i));
            }
            if (stringScratch)
            {
                code[used++] = 3;
                used = WasmBinary.ValueType(code, used, Chars);
                code[used++] = 2;
                code[used++] = 0x7f;
            }
            if (enumScratch)
            {
                code[used++] = 2;
                code[used++] = 0x7e; // invariant magnitude and digit workspace
            }
            if (eventScratch)
            {
                code[used++] = 5; // loop counters and copy lengths
                code[used++] = 0x7f;
                code[used++] = 1; // unpublished output array
                used = WasmBinary.ValueType(code, used, EventHandlerReference);
            }
            if (scopedPinScratch)
            {
                code[used++] = 1;
                used = WasmBinary.ValueType(code, used, Chars);
                // array offset, extent, native address, and copy/stack scratch (plus extra lends)
                used = WasmBinary.Unsigned(code, used, scopedPinWidth - 1);
                code[used++] = 0x7f;
            }
            if (resourceFunction >= 0)
            {
                code[used++] = 1;
                used = WasmBinary.ValueType(code, used, Chars);
                code[used++] = 5; // owner, length, address, copy index, status
                code[used++] = 0x7f;
                code[used++] = 1;
                code[used++] = 0x7e; // packed result
            }
            code[used++] = 1;
            code[used++] = 0x7f;
            if (exceptionLocals != 0)
            {
                used = WasmBinary.Unsigned(code, used, exceptionLocals);
                code[used++] = ExceptionDispatchWasm.ExceptionReference;
            }
            if (continuations != 0)
            {
                used = WasmBinary.Unsigned(code, used, continuations);
                code[used++] = 0x7f; // normal cleanup destinations
            }
            if (exceptionLocals != 0)
            {
                used = WasmBinary.Unsigned(code, used, exceptionLocals);
                code[used++] = ExceptionDispatchWasm.ObjectReference;
            }
            if (stackPointer >= 0)
            {
                code[used++] = (byte)(pins >= 0 ? 2 : 1); // saved $sp, then the saved pin count
                code[used++] = 0x7f;
            }
            if (staticRegion >= 0)
            {
                code[used++] = 1;
                code[used++] = 0x7f;
            }
            if (cellCount != 0)
            {
                for (int i = 0; i < frameCells.Length; i++)
                {
                    if (frameCells[i] == 0) continue;
                    code[used++] = 1;
                    used = WasmBinary.ValueType(code, used, NativeFrameWasm.IsCell(frameCells[i]) ? Native : frameCells[i]);
                }
            }
            if (tracksRoots)
            {
                code[used++] = 1;
                code[used++] = 0x7f;
            }
            if (failure != null)
            {
                code[used++] = 1;
                code[used++] = 0x6d; // eqref: the escaped managed object
            }
            if (arrayPins != null)
            {
                used = WasmBinary.Unsigned(code, used, arrayPins.Length / 4);
                code[used++] = 0x7f; // one live heap block per pin site (decision 0105)
            }
            int[] cellLocals = null;
            if (cellCount != 0)
            {
                cellLocals = new int[frameCells.Length];
                int cell = staticAddress + (staticRegion >= 0 ? 1 : 0);
                for (int i = 0; i < frameCells.Length; i++)
                {
                    if (frameCells[i] == 0) continue;
                    // Every load, store and address of this slot uses the same backing storage.
                    int vector = frameCells[i];
                    if (NativeFrameWasm.IsCell(vector))
                    {
                        cellLocals[i] = cell++;
                        continue;
                    }
                    if (i < arguments) used = Local(code, used, 0x20, i);
                    else if (vector == Longs) used = WideConst(code, used, 0, 0);
                    else if (vector == Bytes || vector == Chars || vector == Ints || vector == NativeVector) used = Const(code, used, 0);
                    else if (vector == Singles)
                    {
                        code[used++] = 0x43; // f32.const +0
                        code[used++] = 0; code[used++] = 0; code[used++] = 0; code[used++] = 0;
                    }
                    else if (vector == Doubles)
                    {
                        code[used++] = 0x44; // f64.const +0
                        for (int zero = 0; zero < 8; zero++) code[used++] = 0;
                    }
                    else
                    {
                        code[used++] = 0xd0; // ref.null eq
                        code[used++] = 0x6d;
                    }
                    if (IsValueLocation(vector)) used = ManagedValueLocationWasm.CreateCell(code, used, rootLayout);
                    else
                    {
                        used = Gc(code, used, 8, vector); // array.new_fixed
                        code[used++] = 1;
                    }
                    used = Local(code, used, 0x21, cell);
                    cellLocals[i] = cell++;
                }
            }
            if (tracksRoots)
            {
                used = RootStackWasm.SaveBase(code, used, rootCount, rootFrame);
            }
            // Raw Wasm callers supply i32. Enforce the CLI argument width before
            // the first instruction, including on entry from a managed call.
            for (int i = 0; i < arguments; i++)
            {
                if (!IsNarrow(frame[i])) continue;
                used = Local(code, used, 0x20, i);
                used = NormalizeSlot(code, used, frame[i]);
                used = Local(code, used, 0x21, i);
            }
            for (int local = arguments; local < inlineLocations.Length; local++)
                if (inlineLocations[local] != 0)
                    used = InlineObjectStorageWasm.Allocate(code, used, inlineLocations[local], local, FieldCount(objects, frame[local]));
            // Decision 0105: CLI locals are zero-initialized; a vector local starts as the zero vector.
            used = SimdVectors.InitializeLocals(code, used, frame, arguments, locals, inlineLocations);
            if (prologue >= 0 && !tracksRoots)
                used = TypeInitializerWasm.CallInitializer(code, used, hostImports + prologue);
            if (guard >= 0) used = TypeInitializerWasm.Begin(code, used, guard, epoch, activeInitializers, pcLocal,
                tracksRoots ? rootCount : -1, failure);
            if (stackPointer >= 0)
            {
                used = StackAllocationWasm.Begin(code, used, stackPointer, stackFrame);
                if (pins >= 0) used = PinRegistryWasm.Begin(code, used, pins, pinFrame);
            }
            if (tracksRoots || stackPointer >= 0 || arrayPins != null)
            {
                // A single cleanup region owns the frame's roots, pins and native allocations.
                code[used++] = 0x02; code[used++] = ExceptionDispatchWasm.ExceptionReference; // block (result exnref)
                code[used++] = 0x1f; code[used++] = 0x40; code[used++] = 1;                  // try_table
                code[used++] = 0x03; code[used++] = 0;                                         // catch_all_ref 0
            }
            if (stackPointer >= 0 && cellCount != 0)
                used = NativeFrameWasm.InitializeSlots(code, used, stackPointer, stackBase, stackLimit, pcLocal, arguments, frameCells, cellLocals, nativePlans, objects, frame);
            if (prologue >= 0 && tracksRoots)
                used = RootStackWasm.CallInitializerWithRoots(code, used, rootCount, rootFrame, frameRoots,
                    arguments, cellLocals, hostImports + prologue);
            code[used++] = 0x03;
            code[used++] = 0x40;
            if (catchRegion.Length != 0) used = ExceptionDispatchWasm.Begin(code, used);
            // The dispatch loop tests one state per `if`, in pc order. A large body groups
            // consecutive states into blocks headed by `br_if (pc >= next group's first pc)`,
            // so re-entering the loop skips a whole group with one comparison instead of
            // testing each of its states (#316). A branch to the loop leaves one more block.
            // Decision 0106: the loop re-enters with one br_table over pc. Each basic-block leader owns
            // a block; its code follows the block's end, and the states after it fall through in pc
            // order. Leader 0 is innermost, so br_table label i reaches leader i's code; any other pc
            // takes the outermost default block, which ends in the trailing unreachable as before.
            bool[] leaders = Leaders(records, depths, catchRegion, filters != null, 0, continuations != 0);
            int leaderCount = 0;
            var leaderIndex = new int[depths.Length];
            for (int pc = 0; pc < depths.Length; pc++)
                leaderIndex[pc] = depths[pc] != 0 && leaders[pc] ? leaderCount++ : -1;
            // Labels between a state's block and the loop besides the leader blocks: catch dispatch
            // adds try_table and one block per tag (ExceptionDispatchWasm.Depth counted the old `if`).
            int exceptionLabels = catchRegion.Length == 0 ? 0 : ExceptionDispatchWasm.Depth - 1;
            for (int i = 0; i <= leaderCount; i++) { code[used++] = 0x02; code[used++] = 0x40; } // default + leaders
            used = Local(code, used, 0x20, pcLocal);
            code[used++] = 0x0e; // br_table (pc is in range for every emitted state)
            used = WasmBinary.Unsigned(code, used, depths.Length);
            for (int pc = 0; pc < depths.Length; pc++)
                used = WasmBinary.Unsigned(code, used, leaderIndex[pc] >= 0 ? leaderIndex[pc] : leaderCount);
            used = WasmBinary.Unsigned(code, used, leaderCount);
            int segment = -1;
            int copiedStore = -1; // the stobj state already performed by a fused ldobj copy
            for (int pc = 0; pc < depths.Length; pc++)
            {
                if (depths[pc] == 0) continue;
                if (leaderIndex[pc] >= 0)
                {
                    code[used++] = 0x0b; // end the leader's block: its code follows
                    segment = leaderIndex[pc];
                }
                // From inside this state's block: the remaining leader blocks, the default block, the
                // exception labels and then the loop.
                int loopDepth = 1 + (leaderCount - 1 - segment) + 1 + exceptionLabels;
                int slot = pc * BranchIl.Width;
                int kind = records[slot], operand = records[slot + 1], next = records[slot + 2];
                // FieldValueCell emits as ldfld, then wraps the value in a fresh cell (below).
                bool fieldCell = kind == FieldValueCell;
                if (fieldCell) kind = GetField;
                int depth = depths[pc] - 1;
                int state = pc * maximum;
                int top = depth - 1;
                bool fallsThrough = false;
                bool fieldStore = kind == SetField || kind == UpdateConstructorField;
                code[used++] = 0x02; // the state's own label, as the former `if`
                code[used++] = 0x40;

                int tracked = 0;
                // Decision 0106: a direct call to a function that cannot reach a collection publishes nothing.
                bool collectingCall = reach == null || (kind != Call && kind != NewObject && kind != ConstructValue) || reach.MayCollect(operand);
                bool publishesRoots = tracksRoots && collectingCall && (kind == Call || kind == NewObject || kind == ConstructValue ||
                    kind == ResourceLookup || kind == InvokeDelegate || kind == DynamicInvokeDelegate || kind == AssemblyAttributesCall ||
                    kind == CallNativeIndirect || kind == CallComCookieLookup ||
                    kind == CallDynamicNative || kind == CallPinnedCharacterNative || kind == CallPinnedScalarNative || kind == CallPinnedValueNative ||
                    kind == CallUnmanagedIndirect ||
                    // #273: the overlap check may call ThrowHelper, which allocates the exception.
                    kind == AsciiChangeCase && (operand & AsciiCaseConversions.InPlace) == 0 ||
                    // Decision 0104: Collect marks from the root stack; finalizers can allocate and collect.
                    kind == GarbageCollectorCall && operand != GarbageCollectorMembers.KeepAlive ||
                    TypeInitializerWasm.HasFieldTrigger(kind, operand, fieldInitializers));
                if (publishesRoots)
                {
                    int first = kind == Call || kind == NewObject || kind == ConstructValue
                        ? depth - arities[operand] + (kind == NewObject ? 1 : 0)
                        : kind == InvokeDelegate ? depth - (operand == Delegate ? 1 : 3) : kind == DynamicInvokeDelegate ? depth - 2 : kind == AssemblyAttributesCall ? depth - 3 : depth;
                    int frameStart = pc * (arguments + locals);
                    for (int local = 0; local < arguments + locals; local++) tracked += frameRoots[frameStart + local];
                    if (exceptionLocals > 1) tracked += RootStackWasm.CountExceptionRoots(catchRegion, pc);
                    for (int index = 0; index < first; index++)
                        if (RootStackWasm.IsTraced(states[state + index])) tracked++;
                    if (kind == NewObject && !IsValueType(objects, signatures[offsets[operand] + 1])) tracked++;
                    if (tracked != 0)
                    {
                        used = RootStackWasm.Enter(code, used, rootCount, rootFrame, tracked);
                        int root = 0;
                        for (int local = 0; local < arguments + locals; local++)
                        {
                            if (frameRoots[frameStart + local] == 0) continue;
                            // An addressed local is updated through its stable cell, not the original Wasm local.
                            int backing = frameCells[local] == 0 ? local : cellLocals[local];
                            used = RootStackWasm.Store(code, used, rootFrame, root++, backing);
                        }
                        // The callee owns consumed arguments. This frame holds the surviving prefix.
                        for (int index = 0; index < first; index++)
                        {
                            int type = states[state + index];
                            if (RootStackWasm.IsTraced(type))
                                used = RootStackWasm.Store(code, used, rootFrame, root++, Spill(spills, maximum, spillFlags, type, index));
                        }
                        // Hidden payload locals follow the visible frame and stack roots.
                        if (exceptionLocals > 1)
                            used = RootStackWasm.PublishExceptionRoots(code, used, catchRegion, pc, rootFrame, root, objectBase);
                    }
                }

                if (kind == Load || kind == Constant || kind == WideConstant || (kind == Dup && states[state + top] != NullValue) ||
                    kind == SingleConstant || kind == DoubleConstant)
                {
                    int pushed = I32;
                    if (kind == Load)
                    {
                        pushed = StackType(frame[operand]);
                        if (NativeFrameWasm.IsWord(frameCells[operand]))
                            used = NativeFrameWasm.LoadWord(code, used, cellLocals[operand], frameCells[operand]);
                        else if (frameCells[operand] < 0)
                            used = NativeAggregates.Load(code, used, nativePlans, -frameCells[operand], cellLocals[operand], 0);
                        else if (IsValueLocation(frameCells[operand]))
                            used = ManagedValueLocationWasm.ReadLocation(code, used, cellLocals[operand], pushed);
                        else if (frameCells[operand] != 0)
                        {
                            used = ManagedLocationWasm.LoadCell(code, used, cellLocals[operand], frameCells[operand], Representation(objects, pushed));
                            // #401: a packed 16-bit cell reads unsigned; a short (or short enum) local
                            // sign-extends, as ldloc/ldarg of int16 does.
                            if (frameCells[operand] == Chars && ManagedReferenceSignatures.Packed16Location(
                                PeLibrary.ObjectLayouts.IsEnumKey(frame[operand]) ? PeLibrary.ObjectLayouts.SignatureStorage(objects, frame[operand]) :
                                frame[operand]) == Int16Location) code[used++] = 0xc1; // i32.extend16_s
                        }
                        else used = inlineLocations[operand] == 0 ? Local(code, used, 0x20, operand) :
                            InlineObjectStorageWasm.Snapshot(code, used, pushed, inlineLocations[operand], operand, FieldCount(objects, pushed));
                    }
                    else if (kind == Dup)
                    {
                        pushed = states[state + top];
                        used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, pushed, top));
                    }
                    else if (kind == WideConstant)
                    {
                        pushed = I64;
                        used = WideConst(code, used, operand, records[slot + 3]);
                    }
                    else if (kind == SingleConstant || kind == DoubleConstant)
                    {
                        pushed = kind == SingleConstant ? F32 : F64;
                        used = FloatWasm.Literal(code, used, pushed, operand, records[slot + 3]);
                    }
                    else used = Const(code, used, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, pushed, depth));
                }
                else if (kind == LoadTypeToken)
                {
                    code[used++] = 0x23; // global.get canonical runtime type descriptor
                    used = WasmBinary.Unsigned(code, used, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, PeLibrary.RuntimeTypeMetadata.Handle, depth));
                }
                else if (kind == GetObjectType)
                {
                    int type = states[state + top];
                    reflection.ObjectTypes.Include(objects, type);
                    int receiver = Spill(spills, maximum, spillFlags, type, top);
                    used = GuardNull(code, used, receiver);
                    used = Local(code, used, 0x20, receiver);
                    code[used++] = 0x10; // call the type lookup after all layouts are linked
                    used = WasmIndexFixups.Write(code, used, frameShape[7], reflection.ObjectTypes.Fixups);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, PeLibrary.RuntimeTypeMetadata.Type, top));
                }
                else if (kind == RuntimeTypeDisplayName || kind == ReadReflection && PeLibrary.ReflectionMembers.IsTypeText(operand))
                {
                    // A Type-class receiver shares the descriptor's eqref representation (decision 0110).
                    int receiver = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = GuardNull(code, used, receiver);
                    used = Local(code, used, 0x20, receiver);
                    code[used++] = 0x10;
                    int form = kind == RuntimeTypeDisplayName ? RuntimeTypeNames.Display :
                        operand == PeLibrary.ReflectionMembers.TypeName ? RuntimeTypeNames.Simple :
                        operand == PeLibrary.ReflectionMembers.TypeFullName ? RuntimeTypeNames.FullName : RuntimeTypeNames.Namespace;
                    int[] fixups = reflection.TypeTextFixups(form);
                    used = WasmIndexFixups.Write(code, used, frameShape[7], fixups);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, String, top));
                }
                else if (kind == RuntimeTypeCode && states[state + top] == NullValue)
                {
                    // A literal null argument: Type.GetTypeCode(null) is TypeCode.Empty.
                    used = Local(code, Const(code, used, 0), 0x21, Spill(spills, maximum, spillFlags, I32, top));
                }
                else if (kind == RuntimeTypeAssignableFrom || kind == RuntimeTypeSubclassOf)
                {
                    // Decision 0188: [receiver descriptor, argument] -> Boolean through the linker's relation table.
                    int argumentState = states[state + top];
                    int receiver = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    used = GuardNull(code, used, receiver);
                    used = Local(code, used, 0x20, receiver);
                    if (argumentState == NullValue)
                    {
                        code[used++] = 0xd0; // ref.null eq
                        code[used++] = 0x6d;
                    }
                    else used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, argumentState, top));
                    code[used++] = 0x10;
                    used = WasmIndexFixups.Write(code, used, frameShape[7], kind == RuntimeTypeAssignableFrom ?
                        reflection.TypeRelations.AssignableFromFixups : reflection.TypeRelations.SubclassOfFixups);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top - 1));
                }
                else if (kind == RuntimeTypeIsGeneric || kind == RuntimeTypeGenericDefinition || kind == RuntimeTypeEnumUnderlying ||
                    kind == RuntimeTypeGenericArguments || kind == RuntimeTypeIsEnum || kind == RuntimeTypeIsValue || kind == RuntimeTypeIsInterface ||
                    kind == RuntimeTypeIsGenericDefinition || kind == RuntimeTypeCode || kind == RuntimeTypeMemberType)
                {
                    int receiver = Spill(spills, maximum, spillFlags, states[state + top], top);
                    // Type.GetTypeCode(null) is TypeCode.Empty; the generated table returns 0 for null.
                    if (kind != RuntimeTypeCode) used = GuardNull(code, used, receiver);
                    used = Local(code, used, 0x20, receiver);
                    code[used++] = 0x10;
                    bool predicate = kind == RuntimeTypeIsGeneric || kind == RuntimeTypeIsEnum || kind == RuntimeTypeIsValue || kind == RuntimeTypeIsInterface ||
                        kind == RuntimeTypeIsGenericDefinition || kind == RuntimeTypeCode || kind == RuntimeTypeMemberType;
                    int[] fixups = predicate ? reflection.TypePredicateFixups(kind) :
                        kind == RuntimeTypeGenericDefinition ? reflection.GenericDefinitions.Fixups :
                        kind == RuntimeTypeEnumUnderlying ? reflection.EnumUnderlyingTypes.Fixups : reflection.GenericArguments.Fixups;
                    used = WasmIndexFixups.Write(code, used, frameShape[7], fixups);
                    int resultType = predicate ? I32 :
                        kind == RuntimeTypeGenericDefinition || kind == RuntimeTypeEnumUnderlying ? PeLibrary.RuntimeTypeMetadata.Type : operand;
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, resultType, top));
                }
                else if (kind == EnumHasFlag)
                {
                    int flag = Spill(spills, maximum, spillFlags, operand, top);
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, operand, top - 1));
                    used = Local(code, used, 0x20, flag);
                    code[used++] = operand == I64 ? (byte)0x83 : (byte)0x71; // and
                    used = Local(code, used, 0x20, flag);
                    code[used++] = operand == I64 ? (byte)0x51 : (byte)0x46; // eq
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top - 1));
                }
                else if (kind == JoinManyStrings)
                {
                    // Concat(a, b, c[, d]) == Concat(Concat(Concat(a, b), c), d) for both content and
                    // identity: each step returns the other operand when one side is null or empty, so a
                    // single non-empty argument is returned as-is and only two or more allocate.
                    int at = top - records[slot + 3] + 1;
                    int accumulator = Spill(spills, maximum, spillFlags, states[state + at], at);
                    for (int i = 1; i < records[slot + 3]; i++)
                    {
                        used = StringWasm.Copy(code, used, accumulator,
                            Spill(spills, maximum, spillFlags, states[state + at + i], at + i), scratch, true, operand);
                        accumulator = Spill(spills, maximum, spillFlags, String, at);
                        used = Local(code, used, 0x21, accumulator);
                    }
                }
                else if (kind == ByteMove)
                {
                    // Swarm G4 (#232): a native address operand becomes the null-owner byte location, kept in the shared
                    // location bank at its own depth (its I32 value sits in another bank).
                    var moved = new int[2];
                    for (int side = 0; side < 2; side++)
                    {
                        int depthOf = top - 2 + side, type = states[state + depthOf];
                        int spilled = Spill(spills, maximum, spillFlags, type, depthOf);
                        if (type == WritableByteLocation || type == StaticByteLocation) { moved[side] = spilled; continue; }
                        moved[side] = Spill(spills, maximum, spillFlags, WritableByteLocation, depthOf);
                        used = NativeCharacterViewWasm.NativeByteLocation(code, used, spilled);
                        used = Local(code, used, 0x21, moved[side]);
                    }
                    used = ByteMoveWasm.Emit(code, used, moved[0], moved[1], Spill(spills, maximum, spillFlags, states[state + top], top),
                        scratch + 3, scratch + 4);
                }
                else if (kind == CharacterMove)
                    used = CharacterMoveWasm.Emit(code, used, Spill(spills, maximum, spillFlags, states[state + top - 2], top - 2),
                        Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1),
                        Spill(spills, maximum, spillFlags, states[state + top], top),
                        Spill(spills, maximum, spillFlags, CharacterLocation, top), scratch + 3, scratch + 4);
                else if (kind == SpanToArray)
                {
                    // #232: [view] -> [a fresh array of view.Length elements copied from it]. Each element is read the way
                    // span[i] reads it, so a native (stackalloc) owner and a managed one both work; a default view gives
                    // an empty array, as the CLR's ToArray of an empty span does.
                    int type = records[slot + 3], vector = ToArrayVector(type);
                    int view = Spill(spills, maximum, spillFlags, type, top);
                    int copy = Spill(spills, maximum, spillFlags, vector, top);
                    int index = scratch + 3, element = scratch + 4;
                    used = SpanWasm.Length(code, used, view);
                    used = Gc(code, used, 7, vector); // array.new_default
                    used = Local(code, used, 0x21, copy);
                    used = Local(code, Const(code, used, 0), 0x21, index);
                    code[used++] = 0x02; code[used++] = 0x40; // block
                    code[used++] = 0x03; code[used++] = 0x40; // loop
                    used = Local(code, used, 0x20, index);
                    used = SpanWasm.Length(code, used, view);
                    code[used++] = 0x4f; // i32.ge_u
                    code[used++] = 0x0d; code[used++] = 1; // br_if out
                    used = Local(code, used, 0x20, copy);
                    used = Local(code, used, 0x20, index);
                    used = Local(code, Local(code, used, 0x20, index), 0x21, element); // the read consumes its index local
                    used = frameShape[25] != 0 ? NativeCharacterViewWasm.Read(code, used, view, element, ElementShift(type))
                        : SpanWasm.Read(code, used, vector, view, element);
                    used = Gc(code, used, 0x0e, vector); // array.set
                    used = Local(code, used, 0x20, index);
                    used = Const(code, used, 1);
                    code[used++] = 0x6a;
                    used = Local(code, used, 0x21, index);
                    code[used++] = 0x0c; code[used++] = 0; // continue
                    code[used++] = 0x0b; // loop
                    code[used++] = 0x0b; // block
                }
                else if (kind == SpanReference)
                {
                    // #232: MemoryMarshal.GetReference. A default (null) view gives a null reference, as the CLR's
                    // null `_reference` of a default span.
                    int type = records[slot + 3], location = operand == BooleanLocation ? BooleanLocation : ReferenceLocationType(type);
                    int view = Spill(spills, maximum, spillFlags, type, top);
                    used = Local(code, used, 0x20, view);
                    code[used++] = 0xd1; // ref.is_null
                    code[used++] = 0x04;
                    used = WasmBinary.ValueType(code, used, location);
                    code[used++] = 0xd0; // ref.null
                    used = WasmBinary.Signed(code, used, WasmBinary.HeapType(location));
                    code[used++] = 0x05;
                    if (type == ReadOnlyInt64Span)
                    {
                        // Int64 spans have no native views: the owner is the Longs array (static data or long[]).
                        used = SpanWasm.LoadField(code, used, view, 0);
                        code[used++] = 0xfb;
                        code[used++] = 0x16; // ref.cast nonnull
                        used = WasmBinary.Signed(code, used, WasmBinary.HeapType(Longs));
                        used = SpanWasm.LoadField(code, used, view, 1);
                        used = Gc(code, used, 0, Int64Location); // struct.new location
                    }
                    else used = NativeCharacterViewWasm.FirstLocation(code, used, view, ElementShift(type));
                    code[used++] = 0x0b;
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, location, top));
                }
                else if (kind == JoinStringSpans)
                {
                    int vector = PeLibrary.ObjectLayouts.FindArray(objects, String);
                    bool concat = records[slot + 3] == CoreStringJoin.NoSeparator;
                    int separator = concat ? -1 : Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    used = StringSpanJoinWasm.Emit(code, used, vector, Spill(spills, maximum, spillFlags, states[state + top], top),
                        separator, operand, scratch, scratch + 1, scratch + 3, scratch + 4, enumLocals, enumLocals + 1, frameShape[25] != 0);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, String, concat ? top : top - 1));
                }
                else if (kind == JoinStringArray)
                {
                    int vector = PeLibrary.ObjectLayouts.FindArray(objects, String);
                    used = StringArrayJoinWasm.Emit(code, used, vector, Spill(spills, maximum, spillFlags, states[state + top], top),
                        operand, scratch, scratch + 1, scratch + 3, scratch + 4, enumLocals, enumLocals + 1);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, String, top));
                }
                else if (kind == FormatPrimitive)
                {
                    // [location] -> [String]: read the receiver through its managed location as
                    // ldind.i4/ldind.i8 would, widen to the i64 magnitude workspace, then format.
                    int type = states[state + top];
                    int address = Spill(spills, maximum, spillFlags, type, top);
                    bool wide = operand >= 10;
                    // A folded receiver (ldloca/ldflda then ToString) is already the value.
                    if (records[slot + 3] == PrimitiveFormatting.ValueReceiver) used = Local(code, used, 0x20, address);
                    else used = ValueFieldProjectionWasm.Read(code, used, frameShape[7], address,
                        wide ? Longs : operand == 5 ? Bytes : Ints, type, projections);
                    // Small and 32-bit stack values are already sign- or zero-extended to i32.
                    if (!wide) code[used++] = (operand & 1) == 0 ? (byte)0xac : (byte)0xad; // i64.extend_i32_s/u
                    used = Local(code, used, 0x21, enumLocals);
                    used = EnumFormattingWasm.FormatDecimal(code, used, (operand & 1) == 0, scratch, scratch + 3, scratch + 4,
                        enumLocals, enumLocals + 1);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, String, top));
                }
                else if (kind == FormatEnum)
                {
                    int element = records[slot + 3];
                    used = EnumFormattingWasm.Emit(code, used, literals, operand, element,
                        Spill(spills, maximum, spillFlags, EnumFormatting.StackStorage(element), top),
                        Spill(spills, maximum, spillFlags, String, top), scratch, scratch + 3, scratch + 4,
                        enumLocals, enumLocals + 1);
                }
                else if (kind == EqualRuntimeDescriptors)
                {
                    int receiver = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    if (operand == PeLibrary.RuntimeTypeMetadata.Assembly) used = GuardNull(code, used, receiver);
                    used = Local(code, used, 0x20, receiver);
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, states[state + top], top));
                    code[used++] = 0xd3; // ref.eq on canonical descriptors
                    if (records[slot + 3] != 0) code[used++] = 0x45; // i32.eqz for inequality
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top - 1));
                }
                // TypeFromHandle and TypeToHandle change the CLI category and keep the descriptor in its shared spill.
                else if (kind == ReadReflection)
                {
                    int source = states[state + top];
                    int target = operand == PeLibrary.ReflectionMembers.ModuleName ? String : ObjectReference;
                    int receiver = Spill(spills, maximum, spillFlags, source, top);
                    used = GuardNull(code, used, receiver);
                    used = RuntimeReflectionWasm.Read(code, used, frameShape[7], operand, receiver,
                        Spill(spills, maximum, spillFlags, target, top), pcLocal, reflection);
                }
                else if (kind == ResourceLookup)
                {
                    used = RuntimeReflectionWasm.ModuleSlot(code, used, frameShape[7], 0, reflection);
                    used = Const(code, used, 1);
                    code[used++] = 0x6b; // descriptor slot to zero-based bundle owner
                    used = Local(code, used, 0x21, resourceLocals + 1);
                    used = ResourceWasm.LookupNative(code, used, resourceLocals + 1, 1,
                        resourceLocals, resourceLocals + 2, resourceFunction,
                        records[slot + 3], resourceLocals + 5, resourceLocals + 6);
                    used = Local(code, used, 0x21, operand);
                    used = ResourceWasm.ThrowForFailure(code, used, resourceLocals + 5);
                }
                else if (kind == LoadStaticByteSpan)
                {
                    used = SpanWasm.FromStaticData(code, used, operand, records[slot + 3], records[slot + Width + 1], Bytes, ReadOnlyByteSpan);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, ReadOnlyByteSpan, depth));
                }
                else if (kind == LoadStaticPrimitiveSpan)
                {
                    int count = records[slot + Width + 1], vector = records[slot + Width + 2], span = records[slot + 3];
                    used = SpanWasm.FromStaticData(code, used, operand, count, count, vector, span);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, span, depth));
                }
                else if (kind == TakeStaticByteLocation || kind == TakeCharacterSpanLocation || kind == TakeReadOnlyCharacterLocation)
                {
                    int viewType = kind == TakeCharacterSpanLocation ? WritableCharacterSpan :
                        kind == TakeReadOnlyCharacterLocation ? records[slot + 3] == String ? String : CharacterSpan :
                        states[state + top] == WritableByteSpan ? WritableByteSpan : ReadOnlyByteSpan;
                    int locationType = kind == TakeCharacterSpanLocation ? CharacterLocation :
                        kind == TakeReadOnlyCharacterLocation ? ReadOnlyCharacterLocation : StaticByteLocation;
                    int view = Spill(spills, maximum, spillFlags, viewType, top);
                    used = viewType == String ? StringWasm.BorrowCharacters(code, used, view) :
                        SpanWasm.TakeLocation(code, used, view, locationType);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, locationType, top));
                }
                else if (kind == NativeSpanPointer)
                {
                    // [native Span<char>] -> [byte address, or 0 for an empty span as GetPinnableReference
                    // returns a null reference]. NativeSpanPins proved the owner is linear memory, or (CheckedOwner) checks it.
                    // A default span is a null descriptor, which is empty as well.
                    int view = Spill(spills, maximum, spillFlags, WritableCharacterSpan, top);
                    used = Local(code, used, 0x20, view);
                    code[used++] = 0xd1; // ref.is_null
                    code[used++] = 0x04; code[used++] = 0x7f; // if (result i32)
                    used = Const(code, used, 0);
                    code[used++] = 0x05;
                    if (operand == NativeSpanPins.CheckedReference)
                    {
                        // MemoryMarshal.GetReference (BufferScope<char>.GetPinnableReference): a native view's own address,
                        // even when empty; any managed view (an array's Chars) traps, as CheckedOwner does.
                        used = SpanWasm.LoadField(code, used, view, 0);
                        code[used++] = 0xd1; // ref.is_null
                        code[used++] = 0x45; // i32.eqz: a managed owner
                        code[used++] = 0x04; code[used++] = 0x40;
                        int check = records[slot + 3];
                        if (check != 0)
                        {
                            // A trapping build names the pin's located trap (decision 0221) before trapping.
                            used = Const(code, used, check & 0xffff);
                            code[used++] = 0x24; // global.set "\0trapMethod"
                            used = WasmBinary.Unsigned(code, used, (int)((uint)check >> 16));
                        }
                        code[used++] = 0x00; // unreachable
                        code[used++] = 0x0b;
                        used = SpanWasm.LoadField(code, used, view, 1);
                        code[used++] = 0x0b;
                    }
                    else
                    {
                        used = SpanWasm.LoadField(code, used, view, 2);
                        code[used++] = 0x04; code[used++] = 0x7f; // if (result i32): nonempty
                        if (operand == NativeSpanPins.CheckedOwner)
                        {
                            // A span parameter's owner is the caller's: a nonempty managed view (an array's Chars)
                            // has no linear-memory address for the native code to write through, so it traps.
                            used = SpanWasm.LoadField(code, used, view, 0);
                            code[used++] = 0xd1; // ref.is_null
                            code[used++] = 0x45; // i32.eqz: a managed owner
                            code[used++] = 0x04; code[used++] = 0x40;
                            code[used++] = 0x00; // unreachable
                            code[used++] = 0x0b;
                        }
                        used = SpanWasm.LoadField(code, used, view, 1);
                        code[used++] = 0x05;
                        used = Const(code, used, 0);
                        code[used++] = 0x0b;
                        code[used++] = 0x0b;
                    }
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, top));
                }
                else if (kind == TakeFreshCharacterLocation)
                {
                    // [fresh String] -> [CharacterLocation (Chars, 0)]. The string came from
                    // FastAllocateString in this method, so it is not null. Any other string (#502,
                    // CheckedStringCharacters) is null-checked first, as ldflda _firstChar does.
                    int stringSlot = Spill(spills, maximum, spillFlags, String, top);
                    if (operand == CheckedStringCharacters) used = GuardNull(code, used, stringSlot);
                    used = StringWasm.FreshCharacters(code, used, stringSlot);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, CharacterLocation, top));
                }
                else if (kind == MoveCharacters)
                    used = StringWasm.MoveCharacters(code, used, Spill(spills, maximum, spillFlags, CharacterLocation, top - 2),
                        Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1),
                        Spill(spills, maximum, spillFlags, states[state + top], top));
                else if (kind == Vector128WordCall)
                {
                    bool broadcast = operand == Vector128Operations.Broadcast;
                    int argument = broadcast ? top : top - 1;
                    int input = broadcast ? I32 : Vector128Word;
                    int output = broadcast ? Vector128Word : I32;
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, input, argument));
                    used = Vector128Wasm.Instruction(code, used, broadcast ? 0x10 : 0x19); // splat / extract_lane_u
                    if (!broadcast) code[used++] = (byte)records[slot + 3];
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, output, argument));
                }
                else if (kind == OffsetStaticByteLocation || kind == OffsetCharacterLocation)
                {
                    bool characters = kind == OffsetCharacterLocation;
                    int locationType = states[state + top - 1];
                    int target = Spill(spills, maximum, spillFlags, locationType, top - 1);
                    int offset = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = !characters ? ManagedLocationWasm.OffsetStaticByte(code, used, target, offset,
                        locationType == WritableByteLocation ? WritableByteLocation : StaticByteLocation) :
                        records[slot + 3] == StaticByteIntrinsics.CharacterElementOffset ||
                        records[slot + 3] == StaticByteIntrinsics.CharacterElementBack
                            ? ManagedLocationWasm.OffsetCharacterElements(code, used, target, offset,
                                records[slot + 3] == StaticByteIntrinsics.CharacterElementBack)
                            : ManagedLocationWasm.OffsetCharacter(code, used, target, offset);
                    used = Local(code, used, 0x21, target);
                }
                else if (kind == StringByteView)
                {
                    int view = Spill(spills, maximum, spillFlags, String, top);
                    used = StringWasm.ByteView(code, used, view, scopedPinLocals, scopedPinLocals + 2, scopedPinLocals + 4,
                        Spill(spills, maximum, spillFlags, Bytes, top));
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StaticByteLocation, top));
                }
                else if (kind == ReadStaticUInt16 && (records[slot + 3] == 6 || records[slot + 3] == 12))
                {
                    // Lane A (Stage 840): two bytes sign-extended (short), or four bytes reinterpreted as float.
                    int location = Spill(spills, maximum, spillFlags, StaticByteLocation, top);
                    bool single = records[slot + 3] == 12;
                    if (single) used = ReadFourBytes(code, used, location, frameShape[25] != 0);
                    else if (frameShape[25] != 0)
                    {
                        used = NativeCharacterViewWasm.OpenByteLocation(code, used, location, I32);
                        used = LinearMemoryWasm.Load(code, used, 0x49); // i32.load16_u, any alignment
                        code[used++] = 0x05;
                        used = ManagedLocationWasm.ReadStaticUInt16(code, used, location);
                        code[used++] = 0x0b;
                    }
                    else used = ManagedLocationWasm.ReadStaticUInt16(code, used, location);
                    code[used++] = single ? (byte)0xbe : (byte)0xc1; // f32.reinterpret_i32 or i32.extend16_s
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, single ? F32 : I32, top));
                }
                else if (kind == ReadStaticUInt16 && (records[slot + 3] == 8 || records[slot + 3] == 13))
                {
                    // Lane A (Stage 840): eight little-endian bytes, as long or reinterpreted as double.
                    int location = Spill(spills, maximum, spillFlags, StaticByteLocation, top);
                    if (frameShape[25] != 0)
                    {
                        used = NativeCharacterViewWasm.OpenByteLocation(code, used, location, I64);
                        used = LinearMemoryWasm.Load(code, used, 0x4c); // ldind.i8: i64.load, any alignment
                        code[used++] = 0x05;
                        used = ManagedLocationWasm.ReadStaticUInt64(code, used, location);
                        code[used++] = 0x0b;
                    }
                    else used = ManagedLocationWasm.ReadStaticUInt64(code, used, location);
                    bool real = records[slot + 3] == 13;
                    if (real) code[used++] = 0xbf; // f64.reinterpret_i64
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, real ? F64 : I64, top));
                }
                else if (kind == ReadStaticUInt16 && records[slot + 3] == 5)
                {
                    used = ReadFourBytes(code, used, Spill(spills, maximum, spillFlags, StaticByteLocation, top), frameShape[25] != 0);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, top));
                }
                else if (kind == ReadStaticUInt16 && records[slot + 3] == 4)
                {
                    int pairType = states[state + top];
                    used = pairType == CharacterLocation || pairType == ReadOnlyCharacterLocation
                        ? NativeCharacterViewWasm.ReadPair(code, used, Spill(spills, maximum, spillFlags, pairType, top))
                        : ReadFourBytes(code, used, Spill(spills, maximum, spillFlags, StaticByteLocation, top), frameShape[25] != 0);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top));
                }
                else if (kind == ReadStaticUInt16)
                {
                    int bytes = Spill(spills, maximum, spillFlags, StaticByteLocation, top);
                    if (frameShape[25] != 0)
                    {
                        // A native byte view's location (null owner) reads two bytes from linear memory.
                        used = NativeCharacterViewWasm.OpenByteLocation(code, used, bytes, I32);
                        used = LinearMemoryWasm.Load(code, used, 0x49); // i32.load16_u, any alignment
                        code[used++] = 0x05; // else
                        used = ManagedLocationWasm.ReadStaticUInt16(code, used, bytes);
                        code[used++] = 0x0b;
                    }
                    else used = ManagedLocationWasm.ReadStaticUInt16(code, used, bytes);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top));
                }
                else if (kind == LoadNativeMessage)
                {
                    used = StringWasm.AllocateLiteral(code, used, operand, records[slot + 3]);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, String, depth));
                }
                else if (kind == LoadString)
                {
                    int global = records[slot + BranchIl.Width + 1];
                    used = StringWasm.LoadLiteral(code, used, global, operand, records[slot + 3]);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, String, depth));
                }
                else if (kind == NewRootObject)
                {
                    // A fresh, identity-bearing plain object. It has no fields and no
                    // virtual members; Object member calls on it stay diagnosed.
                    code[used++] = 0xfb;
                    code[used++] = 1; // struct.new_default
                    used = WasmBinary.Unsigned(code, used, WasmBinary.RootObjectHeap);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, ObjectReference, depth));
                }
                else if (kind == LoadEventArgsEmpty || kind == NewEventArgs)
                {
                    if (kind == LoadEventArgsEmpty)
                    {
                        code[used++] = 0x23; // global.get EventArgs.Empty
                        used = WasmBinary.Unsigned(code, used, operand);
                    }
                    else used = Gc(code, used, 1, EventArgsReference); // struct.new_default
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, EventArgsReference, depth));
                }
                else if (kind == StringEquals)
                {
                    int left = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    int right = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = StringWasm.OrdinalEquals(code, used, left, right, spills + top - 1, scratch);
                    if (operand == 1)
                    {
                        // [left, right] -> [!equal] for String.op_Inequality.
                        used = Local(code, used, 0x20, spills + top - 1);
                        code[used++] = 0x45; // i32.eqz
                        used = Local(code, used, 0x21, spills + top - 1);
                    }
                }
                else if (kind == JoinStrings || kind == StringFromChars)
                {
                    bool join = kind == JoinStrings;
                    int at = top - (join ? 1 : 0);
                    used = StringWasm.Copy(code, used, Spill(spills, maximum, spillFlags, states[state + at], at),
                        Spill(spills, maximum, spillFlags, states[state + top], top), scratch, join, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, String, at));
                }
                else if (kind == StringFirstCodeUnit)
                {
                    int reference = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = GuardNull(code, used, reference);
                    used = StringWasm.FirstCodeUnit(code, used, reference);
                    used = Local(code, used, 0x21, spills + top);
                }
                else if (kind == StringFromSpan)
                {
                    int span = Spill(spills, maximum, spillFlags, records[slot + 3], top);
                    used = StringWasm.CopySpan(code, used, span, operand, scratch, frameShape[25] != 0);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, String, top));
                }
                else if (kind == AllocateString)
                {
                    used = StringWasm.AllocateForConstruction(code, used, Spill(spills, maximum, spillFlags, states[state + top], top));
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, String, top));
                }
                else if (kind == NativeUtf16Length)
                    used = Utf16MemoryWasm.Length(code, used, Spill(spills, maximum, spillFlags, Native, top),
                        scratch + 3, Spill(spills, maximum, spillFlags, I32, top));
                else if (kind == ScalarBitCast)
                {
                    int target = records[slot + 3];
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, operand, top));
                    code[used++] = (byte)CoreScalarBitCast.Opcode(operand, target);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, target, top));
                }
                else if (kind == CopyNativeConstructionString)
                    used = Utf16MemoryWasm.CopyIntoConstruction(code, used, Spill(spills, maximum, spillFlags, String, top - 2),
                        Spill(spills, maximum, spillFlags, Native, top - 1), Spill(spills, maximum, spillFlags, Native, top),
                        scratch, scratch + 3);
                else if (kind == CopyConstructionString)
                    used = StringWasm.CopyForConstruction(code, used, Spill(spills, maximum, spillFlags, String, top - 2),
                        Spill(spills, maximum, spillFlags, I32, top - 1), Spill(spills, maximum, spillFlags, String, top), scratch);
                else if (kind == StringConstructionSpan)
                {
                    used = StringWasm.OpenConstructionSpan(code, used, Spill(spills, maximum, spillFlags, String, top - 1), spills + top);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, WritableCharacterSpan, top - 1));
                }
                else if (kind == TryCopyCharacterSpan)
                {
                    used = CharacterSpanCopyWasm.Copy(code, used,
                        Spill(spills, maximum, spillFlags, records[slot + 3], top - 1),
                        Spill(spills, maximum, spillFlags, WritableCharacterSpan, top),
                        scratch + 3, scratch + 4, frameShape[25] != 0, 1, tryCopy: true);
                    // The Boolean result replaces the two views on the evaluation stack.
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top - 1));
                }
                else if (kind == FormatDecimalIntoSpan || kind == FormatHexIntoSpan)
                {
                    // #232 (IntegerSpanFormatting): [value(, hexBase, digits), destination, charsWritten] -> [Boolean].
                    // The text goes to the value's depth's String and span slots, then a TryCopyTo into the destination;
                    // charsWritten is the text's length on success and 0 otherwise. Every slot used here is free at its
                    // depth: the value and the hex inputs are in the I32/I64 banks, the destination in the span bank and
                    // charsWritten in the location bank; the hex length and index use the I32 slots of those last two.
                    bool hex = kind == FormatHexIntoSpan, wideValue = operand == IntegerSpanFormatting.Wide;
                    bool padded = !hex && records[slot + 3] == IntegerSpanFormatting.Padded;
                    int first = top - (hex ? 4 : padded ? 3 : 2);
                    int formatValue = Spill(spills, maximum, spillFlags, wideValue ? I64 : I32, first);
                    int formatDestination = Spill(spills, maximum, spillFlags, WritableCharacterSpan, top - 1);
                    int formatWritten = Spill(spills, maximum, spillFlags, Int32Location, top);
                    int formatText = Spill(spills, maximum, spillFlags, String, first);
                    used = Local(code, used, 0x20, formatValue);
                    if (!wideValue) code[used++] = 0xad; // i64.extend_i32_u: the writers format the value as unsigned
                    used = Local(code, used, 0x21, enumLocals);
                    if (hex)
                        used = IntegerSpanFormatting.HexText(code, used, enumLocals,
                            Spill(spills, maximum, spillFlags, states[state + top - 3], top - 3), Spill(spills, maximum, spillFlags, states[state + top - 2], top - 2),
                            Spill(spills, maximum, spillFlags, I32, top), Spill(spills, maximum, spillFlags, I32, top - 1),
                            scratch + 3, scratch);
                    else
                        used = EnumFormattingWasm.FormatDecimal(code, used, false, scratch, scratch + 3, scratch + 4,
                            enumLocals, enumLocals + 1);
                    used = Local(code, used, 0x21, formatText);
                    // #232 (G1b): "D<digits>": at least `digits` characters, zero-padded on the left (the digits are in
                    // the I32 bank at top - 2; scratch and scratch + 3 are free after the text is built).
                    if (padded)
                        used = IntegerSpanFormatting.PadLeft(code, used, formatText, Spill(spills, maximum, spillFlags, I32, top - 2),
                            scratch, scratch + 3);
                    used = IntegerSpanFormatting.CopyText(code, used, formatText, Spill(spills, maximum, spillFlags, CharacterSpan, first),
                        formatDestination, formatWritten, Spill(spills, maximum, spillFlags, I32, first),
                        Spill(spills, maximum, spillFlags, I32, top), scratch, frameShape[25] != 0, frameShape[7], projections);
                }
                else if (kind == CopyCharacterSpan)
                {
                    bool ints = records[slot + 3] == WritableInt32Span; // #273: Int32 span copies
                    used = CharacterSpanCopyWasm.Copy(code, used,
                        Spill(spills, maximum, spillFlags, records[slot + 3], top - 1),
                        Spill(spills, maximum, spillFlags, ints ? WritableInt32Span : WritableCharacterSpan, top),
                        scratch + 3, scratch + 4, frameShape[25] != 0, ints ? 2 : 1);
                }
                else if (kind == AsciiChangeCase)
                {
                    // #273: the String scratch bank supplies two i32 locals; both views share the CharacterSpan bank.
                    bool inPlace = (operand & AsciiCaseConversions.InPlace) != 0;
                    int first = top - (inPlace ? 1 : 2);
                    int helper = records[slot + Width + 1];
                    if (!inPlace && helper == 0) return -2; // linking binds the overlap failure helper first
                    used = AsciiSpanCaseWasm.Convert(code, used,
                        inPlace ? -1 : Spill(spills, maximum, spillFlags, CharacterSpan, first),
                        Spill(spills, maximum, spillFlags, WritableCharacterSpan, top - 1),
                        Spill(spills, maximum, spillFlags, Int32Location, top),
                        Spill(spills, maximum, spillFlags, I32, first),
                        scratch + 3, scratch + 4, frameShape[25] != 0, operand,
                        hostImports + helper - 1, records[slot + Width + 2], frameShape[7], projections);
                }
                else if (kind == CompareCharacterSpans)
                {
                    // #273: both views share the CharacterSpan spill bank.
                    used = CharacterSpanCompareWasm.Compare(code, used,
                        Spill(spills, maximum, spillFlags, CharacterSpan, top - 1),
                        Spill(spills, maximum, spillFlags, CharacterSpan, top),
                        Spill(spills, maximum, spillFlags, I32, top - 1),
                        scratch + 3, scratch + 4, frameShape[25] != 0, operand,
                        Spill(spills, maximum, spillFlags, I32, top)); // IndexOfAny's inner index (the right view's depth)
                }
                else if (kind == FindCharacterInSpan)
                {
                    int view = top - operand + 1;
                    used = CharacterSpanSearchWasm.Find(code, used,
                        Spill(spills, maximum, spillFlags, CharacterSpan, view),
                        Spill(spills, maximum, spillFlags, I32, view + 1),
                        operand >= 3 ? Spill(spills, maximum, spillFlags, I32, view + 2) : -1,
                        Spill(spills, maximum, spillFlags, I32, view),
                        scratch + 3, scratch + 4, frameShape[25] != 0, records[slot + 3],
                        operand == 4 ? Spill(spills, maximum, spillFlags, I32, top) : -1);
                }
                else if (kind == StringRange)
                {
                    int source = Spill(spills, maximum, spillFlags, String, top - 2);
                    int start = Spill(spills, maximum, spillFlags, I32, top - 1);
                    int length = Spill(spills, maximum, spillFlags, I32, top);
                    used = GuardNull(code, used, source);
                    used = StringWasm.CopyRange(code, used, source, start, length, scratch);
                    used = Local(code, used, 0x21, source);
                }
                else if (kind == StringLength || kind == StringCharacter || kind == StringContainsCodeUnit)
                {
                    int at = top - (kind == StringLength ? 0 : 1);
                    int reference = Spill(spills, maximum, spillFlags, states[state + at], at);
                    used = GuardNull(code, used, reference);
                    if (kind == StringContainsCodeUnit)
                        used = StringWasm.ContainsCodeUnit(code, used, reference, spills + top, spills + at, scratch);
                    else
                    {
                        if (kind == StringCharacter)
                            used = GuardArrayIndex(code, used, reference, spills + top, true);
                        used = Local(code, used, 0x20, reference);
                        used = StringWasm.Unwrap(code, used);
                        if (kind == StringCharacter)
                        {
                            used = Local(code, used, 0x20, spills + top);
                            code[used++] = 0xfb;
                            code[used++] = 0x0d;
                            code[used++] = 4;
                        }
                        else
                        {
                            code[used++] = 0xfb;
                            code[used++] = 0x0f;
                        }
                        used = Local(code, used, 0x21, spills + at);
                    }
                }
                else if (kind == StringChars || kind == WrapStringChars)
                {
                    // Decision 0111: the same fresh character array, unwrapped or rewrapped.
                    bool unwrap = kind == StringChars;
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, unwrap ? String : Chars, top));
                    used = unwrap ? StringWasm.Unwrap(code, used) : StringWasm.Wrap(code, used);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, unwrap ? Chars : String, top));
                }
                else if (kind == NativePresent)
                {
                    // Stage 156 (decision 0083): present(entry) -> i32, both indices absolute.
                    used = Const(code, used, records[slot + 3]);
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, depth));
                }
                else if (kind == NativeHelper)
                {
                    code[used++] = 0x10; // () -> () host helper, absolute index
                    used = WasmBinary.Unsigned(code, used, operand);
                }
                else if (kind == CallNative)
                {
                    // The thunk's own arguments, in order, to the typed import. Narrow integer
                    // results are normalized to their CLI width, as a returned managed value is.
                    int arity = arities[operand], shape = offsets[operand];
                    int first = depth - arity;
                    for (int i = 0; i < arity; i++)
                    {
                        int source = states[state + first + i], target = signatures[shape + 1 + i];
                        int spill = Spill(spills, maximum, spillFlags, source, first + i);
                        int wordView = IsNativeWordValue(objects, target) ? NativeValueWords.Find(nativePlans, target) : -1;
                        if (wordView >= 0)
                        {
                            // Decision 0164: a copied struct crosses as the words of its native bytes.
                            used = NativeValueWords.Emit(code, used, nativePlans, objects, wordView, spill, spills,
                                maximum, spillFlags, first + i);
                        }
                        else if (IsNativeWordValue(objects, target))
                        {
                            // Decision 0107: a one-word wrapper crosses as its field. A null
                            // representation is the default value, whose field is zero.
                            used = ValueFieldsWasm.Materialize(code, used, target, spill);
                            used = Gc(code, used, 2, target); // struct.get
                            code[used++] = 0;
                        }
                        else used = LoadOperand(code, used, spill, source, target);
                    }
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, records[slot + 3]);
                    int returned = signatures[shape];
                    if (returned != Void)
                    {
                        if (IsNativeWordValue(objects, returned)) used = Gc(code, used, 0, returned); // struct.new
                        used = NormalizeSlot(code, used, returned);
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(returned), first));
                    }
                }
                else if (kind == ConsoleReadLine)
                {
                    // The String scratch bank supplies the Char[] and two i32 locals.
                    used = ConsoleInputWasm.ReadLine(code, used, frameShape[26] - 1, scratch, scratch + 3, scratch + 4,
                        Spill(spills, maximum, spillFlags, String, depth));
                }
                else if (kind == ConsoleWriter)
                {
                    used = Const(code, used, operand); // host stream number
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, PeLibrary.ConsoleStorage.Writer, depth));
                }
                else if (kind == ConsoleWrite)
                {
                    bool text = operand != PeLibrary.ConsoleMetadata.WriteEmptyLine && operand != PeLibrary.ConsoleMetadata.Flush;
                    int writer = text ? top - 1 : top;
                    // The String scratch bank supplies a Char[] and two i32 locals.
                    used = ConsoleWasm.Write(code, used, operand,
                        Spill(spills, maximum, spillFlags, PeLibrary.ConsoleStorage.Writer, writer),
                        text ? Spill(spills, maximum, spillFlags, states[state + top], top) : 0,
                        scratch, scratch + 3, scratch + 4);
                }
                else if (kind == LoadVirtualFunction)
                {
                    // ldvirtftn on a null object raises NullReferenceException, as on the CLR. The
                    // thunk (linked to the method's dispatcher) selects the override at invocation.
                    used = GuardNull(code, used, Spill(spills, maximum, spillFlags, states[state + top], top));
                    used = Const(code, used, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, MethodPointer, top));
                }
                else if (kind == LoadFunction)
                {
                    used = Const(code, used, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, MethodPointer, depth));
                }
                else if (kind == NewDelegate)
                {
                    int receiver = records[slot + 3];
                    int closureType = operand;
                    // The target's own stack type may be a subclass of the receiver (StackDepths).
                    int target = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    // A static callback carries a null target. An instance callback
                    // uses the receiver validated by the delegate construction rule.
                    if (receiver != NullValue) used = GuardNull(code, used, target, ExceptionTagsWasm.ArgumentTag);
                    used = Local(code, used, 0x20, target);
                    if (receiver != NullValue) code[used++] = 0xd4; // ref.as_non_null
                    int pointer = Spill(spills, maximum, spillFlags, MethodPointer, top);
                    int destination = Spill(spills, maximum, spillFlags, closureType, top - 1);
                    used = Local(code, used, 0x20, pointer);
                    code[used++] = 0x25; // table.get from the generated thunk table
                    code[used++] = 0;
                    if (closureType == EventHandlerReference)
                    {
                        used = CastThunk(code, used, WasmBinary.EventThunkType);
                        used = EventWasm.NewList(code, used, pointer, destination, 0);
                    }
                    else if (PeLibrary.DelegateShapes.IsKey(closureType))
                    {
                        code[used++] = 0xd4; // ref.as_non_null: the entry holds (ref func)
                        used = EventWasm.NewList(code, used, pointer, destination, DelegateCastWasm.Nominal(closureType));
                    }
                    else used = Gc(code, used, 0, closureType); // struct.new scalar closure
                    used = Local(code, used, 0x21, destination);
                }
                else if (kind == AssemblyAttributeDefined)
                {
                    int assemblyValue = Spill(spills, maximum, spillFlags, states[state + top - 2], top - 2);
                    int typeValue = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    used = GuardNull(code, used, assemblyValue);
                    used = Local(code, used, 0x20, assemblyValue);
                    used = Local(code, used, 0x20, typeValue);
                    code[used++] = 0x10;
                    used = WasmIndexFixups.Write(code, used, frameShape[7], reflection.Attributes.DefinedFixups);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top - 2));
                }
                else if (kind == AssemblyAttributesCall)
                {
                    // Decision 0229: callvirt's null check, then the module's attribute function (assembly, type) -> Attribute[].
                    int assemblyValue = Spill(spills, maximum, spillFlags, states[state + top - 2], top - 2);
                    int typeValue = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    used = GuardNull(code, used, assemblyValue);
                    used = Local(code, used, 0x20, assemblyValue);
                    used = Local(code, used, 0x20, typeValue);
                    code[used++] = 0x10;
                    used = WasmIndexFixups.Write(code, used, frameShape[7], reflection.Attributes.Fixups);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, operand, top - 2));
                }
                else if (kind == DynamicInvokeDelegate)
                {
                    // Decision 0227: callvirt's null check, then the module's helper (list, args, check) -> object.
                    int list = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    int argumentArray = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = GuardNull(code, used, list);
                    used = LoadOperand(code, used, list, states[state + top - 1], DelegateReference);
                    used = LoadOperand(code, used, argumentArray, states[state + top], operand);
                    used = Const(code, used, records[slot + 3]);
                    code[used++] = 0x10;
                    used = WasmIndexFixups.Write(code, used, frameShape[7], reflection.DynamicInvokes.Fixups);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, ObjectReference, top - 1));
                }
                else if (kind == DelegateEquality)
                {
                    int left = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    int right = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = EventWasm.ListsEqual(code, used, left, right, eventLocals);
                    if (operand != 0) code[used++] = 0x45; // i32.eqz: op_Inequality
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top - 1));
                }
                else if (kind == CombineHandler || kind == RemoveHandler)
                {
                    int left = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    int right = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = kind == CombineHandler ? EventWasm.CombineLists(code, used, left, right, eventLocals) :
                        EventWasm.RemoveLast(code, used, left, right, eventLocals);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, EventHandlerReference, top - 1));
                }
                else if (kind == InvokeDelegate && operand == CharacterSpanCallback)
                {
                    used = InvokeCharacterSpanCallback(code, used,
                        Spill(spills, maximum, spillFlags, CharacterSpanCallback, top - 2),
                        Spill(spills, maximum, spillFlags, WritableCharacterSpan, top - 1),
                        Spill(spills, maximum, spillFlags, Native, top));
                }
                else if (kind == InvokeDelegate && operand == EventHandlerReference)
                {
                    int callback = Spill(spills, maximum, spillFlags, states[state + top - 2], top - 2);
                    used = GuardNull(code, used, callback);
                    used = EventWasm.Invoke(code, used, callback,
                        Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1),
                        Spill(spills, maximum, spillFlags, states[state + top], top), eventLocals);
                }
                else if (kind == InvokeDelegate)
                {
                    int closure = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = GuardNull(code, used, closure);
                    used = Local(code, used, 0x20, closure);
                    used = Gc(code, used, 2, Delegate); // struct.get receiver
                    code[used++] = 0;
                    used = Local(code, used, 0x20, closure);
                    used = Gc(code, used, 2, Delegate); // struct.get callable reference
                    code[used++] = 1;
                    used = CastThunk(code, used, WasmBinary.ScalarThunkType);
                    code[used++] = 0x14; // call_ref
                    code[used++] = WasmBinary.ScalarThunkType;
                    used = Local(code, used, 0x21, spills + top);
                }
                else if (kind == Store || kind == StoreObject && top >= 1 && states[state + top - 1] == ConstructorAddress)
                {
                    // Decision 0194: stobj S through a value constructor's own receiver address
                    // (the verifier's ConstructorAddress) stores the value into the receiver, local 0.
                    // The address operand is decision 0042's unused i32 placeholder.
                    int target = kind == Store ? operand : 0;
                    // A store to a pinned array local ends its pin: copy the block back first.
                    if (kind == Store && arrayPins != null && records[slot + 3] == PinnedLocals.Array)
                        for (int site = 0; site < arrayPins.Length / 4; site++)
                            if (arrayPins[site * 4] == operand)
                                used = PinnedArraysWasm.Unpin(code, used, arrayPins, site, pinScratch, false);
                    int source = states[state + top];
                    int spilled = Spill(spills, maximum, spillFlags, source, top);
                    int type = frame[target], backing = inlineLocations[target];
                    if (NativeFrameWasm.IsWord(frameCells[target]))
                        used = NativeFrameWasm.StoreWord(code, used, cellLocals[target], spilled, source, frameCells[target]);
                    else if (frameCells[target] < 0)
                        used = NativeFrameWasm.StoreAggregate(code, used, nativePlans, objects, -frameCells[target],
                            cellLocals[target], spilled, source, type, spills, maximum, spillFlags, top);
                    else if (IsValueLocation(frameCells[target]))
                    {
                        used = Local(code, used, 0x20, cellLocals[target]);
                        used = LoadOperand(code, used, spilled, source, type);
                        used = ManagedValueLocationWasm.WriteSnapshot(code, used);
                    }
                    else if (frameCells[target] != 0)
                        used = InlineObjectStorageWasm.Set(code, used, frameCells[target], cellLocals[target], 0, spilled);
                    else if (backing != 0)
                        used = InlineObjectStorageWasm.Store(code, used, type, backing, target, spilled, FieldCount(objects, type));
                    else
                    {
                        used = LoadOperand(code, used, spilled, source, type);
                        used = NormalizeSlot(code, used, type);
                        used = Local(code, used, 0x21, target);
                    }
                }
                else if (kind == WidenReference)
                {
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, states[state + top], top));
                    int target = records[slot + 3];
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, target == 0 ? ObjectReference : target, top));
                }
                else if (kind == BoxAggregate || kind == BoxAggregateToInterface || kind == UnboxAggregate ||
                    kind == UnboxAggregateAddress || kind == TestAggregateBox)
                {
                    int box = AggregateBoxing.FindLayout(objects), descriptor = records[slot + 3];
                    int source = Spill(spills, maximum, spillFlags, states[state + top], top);
                    bool address = kind == UnboxAggregateAddress;
                    int resultType = address ? ValueLocation(operand) : kind == UnboxAggregate ? operand :
                        kind == BoxAggregateToInterface ? FieldAccess.Storage(operand) : ObjectReference;
                    int target = Spill(spills, maximum, spillFlags, resultType, top);
                    if (kind == BoxAggregate || kind == BoxAggregateToInterface)
                        used = AggregateBoxing.Box(code, used, source, target, box, descriptor, rootLayout);
                    else
                    {
                        used = kind == UnboxAggregate || address ? AggregateBoxing.Unbox(code, used, source, operand, box, descriptor, address) :
                            AggregateBoxing.Test(code, used, source, box, descriptor);
                        used = Local(code, used, 0x21, target);
                    }
                }
                else if (kind == CompareExchangeElement)
                {
                    int type = records[slot + 3];
                    int reference = Spill(spills, maximum, spillFlags, states[state + top - 3], top - 3);
                    int index = Spill(spills, maximum, spillFlags, states[state + top - 2], top - 2);
                    int value = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    int comparand = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = ElementCompareExchange.Emit(code, used, operand, type, reference, index, value, states[state + top - 1],
                        comparand, Spill(spills, maximum, spillFlags, type, top - 3));
                }
                else if (kind == UnboxNullableValue)
                {
                    int local = Spill(spills, maximum, spillFlags, states[state + top], top);
                    int nullable = records[slot + 3];
                    used = NullableBoxing.Unbox(code, used, local, operand, nullable, PrimitiveBoxing.FindLayout(objects));
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, nullable, top));
                }
                else if (kind == BoxValue || kind == UnboxValue || kind == TestBox)
                {
                    int local = Spill(spills, maximum, spillFlags, states[state + top], top);
                    int type = records[slot + 3];
                    if (kind == BoxValue)
                    {
                        int boxStatus = reflection.ObjectTypes.IncludeBox(operand);
                        if (boxStatus < 0) return boxStatus;
                        used = PrimitiveBoxing.Box(code, used, local, operand, type);
                    }
                    else if (kind == UnboxValue) used = PrimitiveBoxing.Unbox(code, used, local, operand, type);
                    else used = PrimitiveBoxing.Test(code, used, local, operand, type);
                    int resultType = kind == UnboxValue ? StackType(PrimitiveBoxing.Storage(operand)) : ObjectReference;
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, resultType, top));
                }
                else if (kind == CastHandler)
                {
                    int source = states[state + top];
                    if (source != operand && source != NullValue)
                        used = DelegateCastWasm.Emit(code, used, Spill(spills, maximum, spillFlags, source, top),
                            Spill(spills, maximum, spillFlags, operand, top), DelegateCastWasm.Nominal(operand),
                            records[slot + 3] == 0);
                }
                else if (kind == CastClass || kind == TestClass)
                {
                    int type = operand, shape = records[slot + 3], source = states[state + top];
                    int sourceLocal = Spill(spills, maximum, spillFlags, source, top);
                    int targetLocal = Spill(spills, maximum, spillFlags, type, top);
                    if (shape == ReferenceCastWasm.ProvenInterface)
                    {
                        used = LoadOperand(code, used, sourceLocal, source, type);
                        used = Local(code, used, 0x21, targetLocal);
                    }
                    else if (shape == ReferenceCastWasm.Reinterpret)
                    {
                        used = Local(code, used, 0x20, sourceLocal);
                        if (Representation(objects, type) != ObjectReference)
                        {
                            code[used++] = 0xfb; code[used++] = 23; // ref.cast (ref null T)
                            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(type));
                        }
                        used = Local(code, used, 0x21, targetLocal);
                    }
                    else if (type == PeLibrary.RuntimeTypeMetadata.Assembly)
                        used = RuntimeReflectionWasm.TestAssembly(code, used, frameShape[7], sourceLocal, targetLocal, reflection);
                    else if (type == PeLibrary.RuntimeTypeMetadata.Type)
                        used = RuntimeTypeWasm.Cast(code, used, frameShape[7], sourceLocal, targetLocal,
                            source == PeLibrary.RuntimeTypeMetadata.Type || source == NullValue, kind == CastClass, reflection);
                    else if (shape == ReferenceCastWasm.EventArgsTest)
                        used = ReferenceCastWasm.EmitEventArgs(code, used, sourceLocal, targetLocal,
                            EventArgsClass(objects), kind == CastClass);
                    else if (shape == ReferenceCastWasm.CheckedInterface)
                        used = ReferenceCastWasm.EmitInterface(code, used, sourceLocal, targetLocal, type,
                            kind == CastClass, frameShape[7], reflection.InterfaceTests);
                    else if (shape == ReferenceCastWasm.CovariantVector)
                        used = ReferenceCastWasm.EmitCovariantVector(code, used, sourceLocal, targetLocal, type, kind == CastClass);
                    else
                        used = ReferenceCastWasm.Emit(code, used, sourceLocal, targetLocal, type, kind == CastClass);
                }
                else if (kind == Unary || kind == Narrow || kind == ConvertInteger || kind == ConvertFloat)
                {
                    int source = states[state + top];
                    int target = kind == Unary ? (source == NativeZero ? Native : source) : kind == ConvertFloat ? FloatWasm.Target(operand) :
                        kind == ConvertInteger ? records[slot + 3] == ProvenNativeZero ? NativeZero : IntegerConversionType(operand) : I32;
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, source, top));
                    if (kind == Unary && IsFloat(source))
                        code[used++] = source == F32 ? (byte)0x8c : (byte)0x9a;
                    else if (kind == ConvertFloat || IsFloat(source))
                    {
                        // The .NET 10 oracle narrows floating values through a
                        // signed saturating i32 conversion before masking.
                        used = FloatWasm.Convert(code, used, kind == Narrow ? 0x69 : operand, source, target);
                    }
                    else if ((source == I64) != (target == I64))
                        code[used++] = source == I64 ? (byte)0xa7 : operand == 0x6a ? (byte)0xac : (byte)0xad;
                    if (kind == Narrow)
                    {
                        if (operand == 0x67 || operand == 0x68)
                            code[used++] = operand == 0x67 ? (byte)0xc0 : (byte)0xc1; // i32.extend8_s / extend16_s
                        else
                        {
                            used = Const(code, used, operand == 0xd2 ? 255 : 65535);
                            code[used++] = 0x71; // i32.and
                        }
                    }
                    else if (kind == Unary && !IsFloat(source))
                    {
                        used = source == I64 ? WideConst(code, used, -1, -1) : Const(code, used, -1);
                        code[used++] = NumericOpcode(operand, source);
                    }
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, target, top));
                }
                else if (kind == Binary)
                {
                    int type = states[state + top - 1];
                    int rightType = states[state + top];
                    int width = IsFloat(type) ? FloatWidth(type, rightType) : type;
                    int resultType = IsComparison(operand) ? I32 : width;
                    int left = Spill(spills, maximum, spillFlags, type, top - 1);
                    int right = Spill(spills, maximum, spillFlags, states[state + top], top);
                    if (type == NullPointer || rightType == NullPointer)
                    {
                        // Admitted pointer operands can only denote null.
                        // The validator accepted equality or a null test.
                        used = Const(code, used, operand == 0x46 ? 1 : 0);
                    }
                    else if (operand == 0x6f && IsFloat(width))
                    {
                        // Any exact remainder of two f32 operands also fits in
                        // f32. Reuse the f64 helper and demote at the IL result.
                        used = NumericLocal(code, used, left, type, F64);
                        used = NumericLocal(code, used, right, rightType, F64);
                        used = FloatRemainderWasm.Call(code, used, frameShape[7], remainderFixup);
                        if (width == F32) code[used++] = 0xb6;
                    }
                    else
                    {
                        if (IsIntegerDivision(operand, type))
                        {
                            used = NumericLocal(code, used, right, rightType, width);
                            code[used++] = type == I64 ? (byte)0x50 : (byte)0x45; // eqz
                            used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.DivideTag);
                        }
                        if (IsSignedIntegerDivision(operand, type))
                            used = ExceptionTagsWasm.ThrowIf(code, IsMinAndMinusOne(code, used, type, left, right));
                        used = NumericLocal(code, used, left, type, width);
                        used = NumericLocal(code, used, right, rightType, width);
                        if (type == I64 && IsShift(operand)) code[used++] = 0xad;
                        if (IsFloat(width)) used = FloatWasm.Binary(code, used, operand, width);
                        else if (type == NullValue || IsReference(type))
                        {
                            code[used++] = 0xd3; // ref.eq
                            if (operand == 0x4b) code[used++] = 0x45; // cgt.un against null is not-equal
                        }
                        else code[used++] = NumericOpcode(operand, type);
                    }
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, resultType, top - 1));
                }
                else if (kind == CheckedConversion)
                {
                    int source = states[state + top];
                    int target = CheckedConversionWasm.Result(operand);
                    used = CheckedConversionWasm.Emit(code, used, operand, source,
                        Spill(spills, maximum, spillFlags, source, top), Spill(spills, maximum, spillFlags, target, top));
                }
                else if (kind == CheckedInteger)
                {
                    int type = states[state + top], leftType = states[state + top - 1];
                    bool native = IsNativeInteger(type) || IsNativeInteger(leftType);
                    int left = Spill(spills, maximum, spillFlags, leftType, top - 1);
                    int right = Spill(spills, maximum, spillFlags, type, top);
                    used = CheckedIntegerWasm.Emit(code, used, operand, native ? I32 : type, left, right);
                    used = Local(code, used, 0x21, native ? Spill(spills, maximum, spillFlags, Native, top - 1) : left);
                }
                else if (kind == SuppressFinalizer)
                {
                    int source = states[state + top];
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, source, top));
                    code[used++] = 0x10;
                    used = WasmIndexFixups.Write(code, used, frameShape[7], finalizers.SuppressionFixups);
                }
                else if (kind == Call || kind == NewObject)
                {
                    int arity = arities[operand], shape = offsets[operand];
                    int receiver = kind == NewObject ? 1 : 0;
                    int first = depth - arity + receiver;
                    int temp = 0;
                    bool valueObject = kind == NewObject && IsValueType(objects, signatures[shape + 1]);
                    if (valueObject)
                    {
                        // CLI newobj on a value type constructs a fresh zeroed
                        // instance. Null is the default aggregate, and the
                        // constructor returns the constructed value: [args] -> [S].
                        code[used++] = 0xd0; // ref.null
                        used = WasmBinary.Signed(code, used, WasmBinary.HeapType(signatures[shape + 1]));
                    }
                    else if (kind == NewObject)
                    {
                        int type = StackType(signatures[shape + 1]);
                        temp = Temporary(temporaries, type, spillFlags);
                        used = Gc(code, used, 1, type); // struct.new_default
                        used = Local(code, used, 0x22, temp);
                        // The new object's root slot exists only when this call entered a root frame.
                        // Decision 0106 skips that frame for a constructor that cannot collect, and
                        // then nothing can observe the object before the constructor returns it.
                        if (tracked != 0) used = RootStackWasm.Store(code, used, rootFrame, tracked - 1, temp);
                        if (finalizers != null && finalizers.Registers(type))
                        {
                            // Allocation registers this receiver even if its constructor later throws.
                            used = Local(code, used, 0x20, temp);
                            code[used++] = 0x10;
                            used = WasmIndexFixups.Write(code, used, frameShape[7], finalizers.RegistrationFixups);
                        }
                    }
                    if (kind == Call && (records[slot + 3] & 1) != 0)
                    {
                        // The receiver and arguments have already been evaluated.
                        // Keep callvirt's managed null check before calling the known body.
                        int target = Spill(spills, maximum, spillFlags, states[state + first], first);
                        used = GuardNull(code, used, target);
                    }
                    for (int i = receiver; i < arity; i++)
                    {
                        int argument = first + i - receiver;
                        int source = states[state + argument];
                        // #232 (G1b): a native address as a writable `ref byte` is the null-owner location (NativeByteArguments).
                        int parameterType = signatures[shape + 1 + i];
                        if (IsNativeInteger(source) && (parameterType == WritableByteLocation || parameterType == Int32Location))
                            used = NativeCharacterViewWasm.NativeByteLocation(code, used, Spill(spills, maximum, spillFlags, source, argument),
                                parameterType);
                        else
                            used = LoadOperand(code, used, Spill(spills, maximum, spillFlags, source, argument), source, signatures[shape + 1 + i]);
                    }
                    int returned = signatures[shape];
                    // Preserve the current frame whenever it can handle an exception.
                    // With the same result type, the callee already normalizes its return value.
                    // An initializer must observe its callee's failure, so it never tail-calls.
                    // Decision 0106: pins copied back or released at ret also keep the frame (a tail call
                    // would skip that cleanup). A value constructor's Wasm result is its receiver, not its IL
                    // void, so a trailing void call there (WinForms' SuspendLayoutScope..ctor ending in
                    // `_control?.SuspendLayout()`) is an ordinary call: return_call would not validate.
                    if (kind == Call && tracked == 0 && catchRegion.Length == 0 && guard < 0 && stackPointer < 0 && first == 0 && returned == result &&
                        !valueConstructor &&
                        arrayPins == null && scopedValuePin < 0 && pins < 0 && !borrows &&
                        next < depths.Length && records[next * Width] == Return)
                    {
                        code[used++] = 0x12; // return_call
                        used = WasmBinary.Unsigned(code, used, hostImports + operand);
                        code[used++] = 0x0b; // end the dispatch block
                        continue;
                    }
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, hostImports + operand);
                    // Decision 0158: publish each borrowed cell back to its native frame slot before the
                    // result (still on the Wasm stack) is stored and before any managed IL resumes.
                    // Decision 0186 managed-lend amendment: publish the lent copy once the managed callee returns.
                    if (lends && kind == Call)
                        for (int at = 0; at < records.Length; at += Width)
                        {
                            if (records[at] == LendScalarBegin && ManagedValueLends.PublishingCall(records, at) == slot)
                            {
                                int scalarLent = records[at + 1], scalarCell = frame[scalarLent];
                                var lend = new int[ScopedScalarPinWasm.ExtraLocalsPerPin];
                                ScopedScalarPinWasm.PinLocals(scopedPinLocals, 0, lend);
                                used = ScopedScalarPinWasm.Finish(code, used, scalarLent, scalarCell,
                                    Spill(spills, maximum, spillFlags, CellValue(scalarCell), depths[at / Width] - 1), lend[0], lend[1], lend[2],
                                    scopedPinLocals + 4,
                                    lend[3], stackPointer, stackLimit, frameShape[7], projections);
                                continue;
                            }
                            if (records[at] != LendValueBegin || ManagedValueLends.PublishingCall(records, at) != slot) continue;
                            int lent = records[at + 1];
                            used = ScopedValuePinWasm.Publish(code, used, nativePlans, records[at + 3], LocatedValue(frame[lent]), lent,
                                scopedPinLocals + 3, scopedPinLocals + 6, stackPointer, stackLimit, projections, frameShape[7]);
                        }
                    if (borrows && kind == Call)
                        for (int at = 0; at < records.Length; at += Width)
                        {
                            if (records[at] == BorrowConstructorThis && records[at + 1] - 1 == pc)
                            {
                                // Stage 694: the lent cell's value is the constructor's value from now on.
                                int whole = records[at + 3], wholeAt = depths[at / Width] - 1;
                                int wholeCell = Spill(spills, maximum, spillFlags, ValueLocation(whole), wholeAt);
                                used = ManagedValueLocationWasm.ReadLocation(code, used, wholeCell, whole);
                                used = Local(code, used, 0x21, 0);
                                continue;
                            }
                            if (records[at] == BorrowConstructorField && at + Width < records.Length && records[at + Width + 1] - 1 == pc)
                            {
                                // Stage 640: the lent field's current value replaces the field in the constructor's value.
                                int lent = records[at + 3], lentAt = depths[at / Width] - 1;
                                int lentCell = Spill(spills, maximum, spillFlags, ValueLocation(lent), lentAt);
                                int lentCopy = Spill(spills, maximum, spillFlags, lent, lentAt);
                                used = ManagedValueLocationWasm.ReadLocation(code, used, lentCell, lent);
                                used = Local(code, used, 0x21, lentCopy);
                                used = ValueFieldsWasm.Update(code, used, objects, frame[0], 0, Temporary(temporaries, frame[0], spillFlags),
                                    records[at + 1], lentCopy, lent);
                                continue;
                            }
                            if (records[at] != BorrowNativeValue || at + Width >= records.Length ||
                                records[at + Width + 1] - 1 != pc) continue;
                            int local = records[at + 1], value = records[at + 3], position = depths[at / Width] - 1;
                            int cell = Spill(spills, maximum, spillFlags, ValueLocation(value), position);
                            int copy = Spill(spills, maximum, spillFlags, value, position);
                            used = ManagedValueLocationWasm.ReadLocation(code, used, cell, value);
                            used = Local(code, used, 0x21, copy);
                            used = ValueFieldsWasm.Materialize(code, used, value, copy);
                            used = Local(code, used, 0x21, copy);
                            used = NativeAggregates.Store(code, used, nativePlans, objects, -frameCells[local], cellLocals[local], 0,
                                copy, spills, maximum, spillFlags, position);
                        }
                    if (kind == NewObject && !valueObject)
                    {
                        returned = signatures[shape + 1];
                        used = Local(code, used, 0x20, temp);
                    }
                    if (returned != Void)
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(returned), first));
                }
                else if (kind == FunctionAddress)
                {
                    used = Const(code, used, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, depth));
                }
                else if (kind == NullManagedLocation)
                {
                    int location = records[slot + 3];
                    code[used++] = 0xd0; // ref.null of the byref carrier, not the referenced value.
                    used = WasmBinary.Signed(code, used, WasmBinary.HeapType(location));
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, location, depth));
                }
                else if (kind == TestNullLocation)
                {
                    int type = states[state + top];
                    int address = Spill(spills, maximum, spillFlags, type, top);
                    used = Local(code, used, 0x20, address);
                    code[used++] = IsNativeInteger(type) ? (byte)0x45 : (byte)0xd1; // i32.eqz or ref.is_null
                    if (IsPacked16ReadLocation(type))
                        used = ManagedLocationWasm.TestCharacterAddress(code, used, address);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top));
                }
                else if (kind == CallPinnedScalarNative)
                {
                    // Decision 0186: each argument whose bit is set in records[slot + 3] is a pinned
                    // scalar location; the thunk gets a shadow-stack copy of its value (or of its array
                    // suffix) per argument, published back in reverse order before the result is
                    // stored. The result waits on the operand stack.
                    int arity = arities[operand], shape = offsets[operand], first = depth - arity;
                    int mask = records[slot + 3];
                    int index = scopedPinLocals + 4, size = scopedPinLocals + 5, pinScratchLocal = scopedPinLocals + 7;
                    var lend = new int[ScopedScalarPinWasm.ExtraLocalsPerPin];
                    int pin = 0;
                    for (int i = 0; i < arity; i++)
                    {
                        if ((mask >> i & 1) == 0) continue;
                        int cell = states[state + first + i];
                        ScopedScalarPinWasm.PinLocals(scopedPinLocals, pin++, lend);
                        used = ScopedScalarPinWasm.Prepare(code, used, Spill(spills, maximum, spillFlags, cell, first + i), cell,
                            Spill(spills, maximum, spillFlags, CellValue(cell), first + i), lend[0], lend[1], lend[2],
                            index, size, lend[3], pinScratchLocal, stackPointer, stackBase, stackLimit, frameShape[7], projections);
                    }
                    pin = 0;
                    for (int i = 0; i < arity; i++)
                    {
                        int argument = first + i;
                        if ((mask >> i & 1) != 0)
                        {
                            ScopedScalarPinWasm.PinLocals(scopedPinLocals, pin++, lend);
                            used = Local(code, used, 0x20, lend[2]);
                            continue;
                        }
                        int source = states[state + argument];
                        used = LoadOperand(code, used, Spill(spills, maximum, spillFlags, source, argument), source, signatures[shape + 1 + i]);
                    }
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, hostImports + operand);
                    for (int i = arity - 1; i >= 0; i--)
                    {
                        if ((mask >> i & 1) == 0) continue;
                        int cell = states[state + first + i];
                        ScopedScalarPinWasm.PinLocals(scopedPinLocals, --pin, lend);
                        used = ScopedScalarPinWasm.Finish(code, used, Spill(spills, maximum, spillFlags, cell, first + i), cell,
                            Spill(spills, maximum, spillFlags, CellValue(cell), first + i), lend[0], lend[1], lend[2],
                            index, lend[3], stackPointer, stackLimit, frameShape[7], projections);
                    }
                    int returned = signatures[shape];
                    if (returned != Void)
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(returned), first));
                }
                else if (kind == LendValueBegin)
                {
                    // Decision 0186 managed-lend amendment: the pinned cell's copy lives until its call publishes it.
                    int lent = operand, value = LocatedValue(frame[lent]);
                    used = ScopedValuePinWasm.Lend(code, used, objects, nativePlans, records[slot + 3], value, lent,
                        scopedPinLocals + 3, scopedPinLocals + 6, scopedPinLocals + 7, temporaries, stackPointer, stackBase, stackLimit,
                        spills, maximum, spillFlags, depth, projections, frameShape[7]);
                    used = Local(code, used, 0x20, scopedPinLocals + 3);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, depth));
                }
                else if (kind == JoinPinnedValue) { } // Stage 814: lent and published by its call
                else if (kind == LendScalarBegin)
                {
                    // Stage 813: the pinned scalar cell's shadow-stack copy lives until its managed call publishes it.
                    int lent = operand, lentCell = frame[lent];
                    var lend = new int[ScopedScalarPinWasm.ExtraLocalsPerPin];
                    ScopedScalarPinWasm.PinLocals(scopedPinLocals, 0, lend);
                    // The cell's value passes through the spill slot of this record's depth, free here and at the publish
                    // (the managed call has consumed it before its result is stored).
                    used = ScopedScalarPinWasm.Prepare(code, used, lent, lentCell, Spill(spills, maximum, spillFlags, CellValue(lentCell), depth),
                        lend[0], lend[1], lend[2], scopedPinLocals + 4, scopedPinLocals + 5, lend[3], scopedPinLocals + 7,
                        stackPointer, stackBase, stackLimit, frameShape[7], projections);
                    used = Local(code, used, 0x20, lend[2]);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, depth));
                }
                else if (kind == CallPinnedValueNative)
                {
                    // Decision 0186 (struct amendment): argument records[slot + 3] & 31 is a pinned value
                    // cell. The thunk gets a shadow-stack copy of exactly one T, published back to the
                    // cell before the result (still on the Wasm stack) is stored and before managed IL
                    // resumes.
                    int arity = arities[operand], shape = offsets[operand], first = depth - arity;
                    int position = records[slot + 3] & 31, plan = records[slot + 3] >> 5, pinnedAt = first + position;
                    int cell = states[state + pinnedAt], value = LocatedValue(cell);
                    int location = Spill(spills, maximum, spillFlags, cell, pinnedAt);
                    int address = scopedPinLocals + 3, saved = scopedPinLocals + 6, pinScratchLocal = scopedPinLocals + 7;
                    // Stage 814: each joined pin lends its own copy first (the outer lends), with its own locals.
                    int[] joined = JoinedValues(records, slot);
                    for (int j = 0; j < joined.Length; j++)
                    {
                        int joinedAt = first + (joined[j] & 31), joinedCell = states[state + joinedAt];
                        int joinedLocals = scopedPinLocals + joinedValueLocals + JoinedValueLocals * j;
                        used = ScopedValuePinWasm.Lend(code, used, objects, nativePlans, joined[j] >> 5, LocatedValue(joinedCell),
                            Spill(spills, maximum, spillFlags, joinedCell, joinedAt), joinedLocals, joinedLocals + 1, joinedLocals + 2,
                            temporaries, stackPointer, stackBase, stackLimit, spills, maximum, spillFlags, joinedAt, projections,
                            frameShape[7]);
                    }
                    used = ScopedValuePinWasm.Lend(code, used, objects, nativePlans, plan, value, location, address, saved,
                        pinScratchLocal, temporaries, stackPointer, stackBase, stackLimit, spills, maximum, spillFlags, pinnedAt,
                        projections, frameShape[7]);
                    for (int i = 0; i < arity; i++)
                    {
                        int argument = first + i;
                        if (i == position)
                        {
                            used = Local(code, used, 0x20, address);
                            continue;
                        }
                        int joinedIndex = -1;
                        for (int j = 0; j < joined.Length; j++) if ((joined[j] & 31) == i) joinedIndex = j;
                        if (joinedIndex >= 0)
                        {
                            used = Local(code, used, 0x20, scopedPinLocals + joinedValueLocals + JoinedValueLocals * joinedIndex);
                            continue;
                        }
                        int source = states[state + argument];
                        used = LoadOperand(code, used, Spill(spills, maximum, spillFlags, source, argument), source, signatures[shape + 1 + i]);
                    }
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, hostImports + operand);
                    used = ScopedValuePinWasm.Publish(code, used, nativePlans, plan, value, location, address, saved,
                        stackPointer, stackLimit, projections, frameShape[7]);
                    // The joined copies are published and released in reverse order of their lends.
                    for (int j = joined.Length - 1; j >= 0; j--)
                    {
                        int joinedAt = first + (joined[j] & 31), joinedCell = states[state + joinedAt];
                        int joinedLocals = scopedPinLocals + joinedValueLocals + JoinedValueLocals * j;
                        used = ScopedValuePinWasm.Publish(code, used, nativePlans, joined[j] >> 5, LocatedValue(joinedCell),
                            Spill(spills, maximum, spillFlags, joinedCell, joinedAt), joinedLocals, joinedLocals + 1, stackPointer,
                            stackLimit, projections, frameShape[7]);
                    }
                    int returned = signatures[shape];
                    if (returned != Void)
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(returned), first));
                }
                else if (kind == CallPinnedCharacterNative && records[slot + 3] != 0)
                {
                    // Decision 0145 thunk mode: an ordinary P/Invoke thunk call. Argument
                    // records[slot + 3] - 1 is the pinned character location; the thunk gets its
                    // native address, or a shadow-stack copy that is written back after the call.
                    int arity = arities[operand], shape = offsets[operand], first = depth - arity;
                    int pinned = first + records[slot + 3] - 1;
                    int chars = scopedPinLocals, start = scopedPinLocals + 1, count = scopedPinLocals + 2,
                        address = scopedPinLocals + 3, index = scopedPinLocals + 4, size = scopedPinLocals + 5,
                        saved = scopedPinLocals + 6, characterScratch = scopedPinLocals + 7;
                    used = ScopedCharacterPinWasm.Prepare(code, used, Spill(spills, maximum, spillFlags, CharacterLocation, pinned),
                        chars, start, count, address, size, saved, characterScratch, stackPointer, stackBase, stackLimit, index);
                    for (int i = 0; i < arity; i++)
                    {
                        int argument = first + i;
                        if (argument == pinned)
                        {
                            used = Local(code, used, 0x20, address);
                            continue;
                        }
                        int source = states[state + argument];
                        used = LoadOperand(code, used, Spill(spills, maximum, spillFlags, source, argument), source, signatures[shape + 1 + i]);
                    }
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, hostImports + operand);
                    int returned = signatures[shape];
                    if (returned != Void)
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(returned), first));
                    used = ScopedCharacterPinWasm.Finish(code, used, chars, start, count, address, index, saved, stackPointer, stackLimit);
                }
                else if (kind == CallPinnedCharacterNative)
                {
                    used = ScopedCharacterPinWasm.Call(code, used,
                        Spill(spills, maximum, spillFlags, CharacterLocation, top - 1),
                        Spill(spills, maximum, spillFlags, Native, top),
                        Spill(spills, maximum, spillFlags, I32, top - 2),
                        Spill(spills, maximum, spillFlags, I32, top - 2), operand,
                        scopedPinLocals, scopedPinLocals + 1, scopedPinLocals + 2, scopedPinLocals + 3,
                        scopedPinLocals + 4, scopedPinLocals + 5, scopedPinLocals + 6, scopedPinLocals + 7,
                        stackPointer, stackBase, stackLimit);
                }
                else if (kind == CallDynamicNative)
                {
                    // CLI: [scalar, data pointer, export token]. The host takes
                    // the token first; scalar and pointer order stays unchanged.
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, Native, top));
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, I32, top - 2));
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, Native, top - 1));
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top - 2));
                }
                else if (kind == CallNativeIndirect || kind == CallComCookieLookup)
                {
                    // IL evaluates the token last. The host validates it first,
                    // then receives the original arguments in their IL order.
                    int first = top - (kind == CallComCookieLookup ? 4 : 1);
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, Native, top));
                    for (int argument = first; argument < top; argument++)
                        used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, states[state + argument], argument));
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, operand);
                    int returned = records[slot + 3];
                    if (returned != I32) used = Gc(code, used, 0, returned);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, returned, first));
                }
                else if (kind == CallIndirect)
                {
                    // [arguments, pointer] -> [result]. The carrier supplies the signature.
                    int arity = arities[operand], shape = offsets[operand];
                    int first = depth - arity - 1;
                    for (int i = 0; i < arity; i++)
                    {
                        int argument = first + i;
                        int source = states[state + argument];
                        used = LoadOperand(code, used, Spill(spills, maximum, spillFlags, source, argument), source, signatures[shape + 1 + i]);
                    }
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, Native, depth - 1));
                    used = FunctionPointerWasm.CallIndirect(code, used, frameShape[7], pointers, records[slot + 3]);
                    int returned = signatures[shape];
                    if (returned != Void)
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(returned), first));
                }
                else if (kind == CallUnmanagedIndirect)
                {
                    // Decision 0148: [arguments, pointer] -> [result]. A table-2 slot is a guest
                    // [UnmanagedCallersOnly] target whose lowered signature is the carrier's; any other
                    // value is a host token, called with the operands as ABI words (decision 0107).
                    int arity = arities[operand], shape = offsets[operand];
                    int first = depth - arity - 1;
                    int pointer = Spill(spills, maximum, spillFlags, Native, depth - 1);
                    int returned = signatures[shape];
                    used = UnmanagedIndirectCalls.WriteGuestTest(code, used, pointer);
                    code[used++] = 0x04; // if
                    if (returned == Void) code[used++] = 0x40;
                    else used = WasmBinary.ValueType(code, used, returned);
                    for (int i = 0; i < arity; i++)
                    {
                        int argument = first + i;
                        int source = states[state + argument];
                        used = LoadOperand(code, used, Spill(spills, maximum, spillFlags, source, argument), source, signatures[shape + 1 + i]);
                    }
                    used = Local(code, used, 0x20, pointer);
                    used = FunctionPointerWasm.CallIndirect(code, used, frameShape[7], pointers, records[slot + 3]);
                    code[used++] = 0x05; // else: the host token and its words
                    used = Local(code, used, 0x20, pointer);
                    for (int i = 0; i < arity; i++)
                    {
                        int argument = first + i;
                        int source = states[state + argument], target = signatures[shape + 1 + i];
                        int spill = Spill(spills, maximum, spillFlags, source, argument);
                        if (IsNativeWordValue(objects, target))
                        {
                            // A null wrapper representation is the default value, whose field is zero.
                            used = ValueFieldsWasm.Materialize(code, used, target, spill);
                            used = Gc(code, used, 2, target); // struct.get
                            code[used++] = 0;
                        }
                        else used = LoadOperand(code, used, spill, source, target);
                    }
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, records[slot + BranchIl.Width + 1]);
                    if (returned != Void && IsNativeWordValue(objects, returned)) used = Gc(code, used, 0, returned); // struct.new
                    code[used++] = 0x0b; // end if
                    if (returned != Void)
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(returned), first));
                }
                else if (kind == ConstructValue)
                {
                    // [S, arguments] -> []. The CLR runs the constructor on the
                    // location's address. Here the callee receives the location's
                    // aggregate as it is at the call and returns the replacement,
                    // which is stored back. Copies taken earlier keep their values.
                    int arity = arities[operand], shape = offsets[operand];
                    int first = depth - arity;
                    int target = records[slot + 3];
                    int type = frame[target], backing = inlineLocations[target];
                    bool cellBacked = IsValueLocation(frameCells[target]);
                    // #232 (G1b, Stage 871): a struct local in a native frame slot (its address also escapes as a pointer,
                    // as TextExtensions.MeasureText's RECT) is read from and written back to its linear-memory bytes.
                    bool nativeSlot = frameCells[target] < 0;
                    if (nativeSlot) used = NativeAggregates.Load(code, used, nativePlans, -frameCells[target], cellLocals[target], 0);
                    else if (cellBacked) used = ManagedValueLocationWasm.ReadLocation(code, used, cellLocals[target], type);
                    else used = backing == 0 ? Local(code, used, 0x20, target) :
                        InlineObjectStorageWasm.Snapshot(code, used, type, backing, target, FieldCount(objects, type));
                    for (int i = 1; i < arity; i++)
                    {
                        int argument = first + i;
                        int source = states[state + argument];
                        used = LoadOperand(code, used, Spill(spills, maximum, spillFlags, source, argument), source, signatures[shape + 1 + i]);
                    }
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, hostImports + operand);
                    int temporary = backing == 0 && !cellBacked && !nativeSlot ? target : Temporary(temporaries, type, spillFlags);
                    used = Local(code, used, 0x21, temporary);
                    if (nativeSlot)
                    {
                        used = ValueFieldsWasm.Materialize(code, used, type, temporary);
                        used = Local(code, used, 0x21, temporary);
                        used = NativeAggregates.Store(code, used, nativePlans, objects, -frameCells[target], cellLocals[target], 0,
                            temporary, spills, maximum, spillFlags, first);
                    }
                    else if (cellBacked)
                    {
                        used = Local(code, used, 0x20, cellLocals[target]);
                        used = Local(code, used, 0x20, temporary);
                        used = ManagedValueLocationWasm.WriteSnapshot(code, used);
                    }
                    else if (backing != 0)
                        used = InlineObjectStorageWasm.Store(code, used, type, backing, target, temporary, FieldCount(objects, type));
                }
                else if (kind == BitCount)
                {
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, states[state + top], top));
                    used = BitOperationMembers.Emit(code, used, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top));
                }
                else if (kind == NativeConstant)
                {
                    used = Const(code, used, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, depth));
                }
                else if (kind == MultiplyHighUInt64)
                {
                    // [a, b, &low] -> [high]: low = a * b (wrapping) is stored through the location.
                    int a = Spill(spills, maximum, spillFlags, I64, top - 2), b = Spill(spills, maximum, spillFlags, I64, top - 1);
                    int low = Spill(spills, maximum, spillFlags, Int64Location, top);
                    used = Local(code, used, 0x20, a);
                    used = Local(code, used, 0x20, b);
                    code[used++] = 0x7e; // i64.mul
                    used = Local(code, used, 0x21, enumLocals);
                    used = ValueFieldProjectionWasm.Write(code, used, frameShape[7], low, enumLocals, Longs, Int64Location, projections);
                    used = WideMultiplyDivide.High(code, used, a, b);
                    used = Local(code, used, 0x21, a);
                }
                else if (kind == OverlayValue)
                {
                    // [TFrom] -> [TTo]: each stored TTo field is decoded from a TFrom slot at a byte shift, then
                    // struct.new TTo (UnsafeCalls.OverlayRead). A null TFrom is its default value, all zero bytes.
                    int from = records[slot + 3];
                    int source = Spill(spills, maximum, spillFlags, from, top);
                    used = ValueFieldsWasm.Materialize(code, used, from, source);
                    used = Local(code, used, 0x21, source);
                    int ordinal = 0;
                    for (int index = 0; index < PeLibrary.ObjectLayouts.FieldCount(objects, operand); index++)
                    {
                        int storage = PeLibrary.ObjectLayouts.FieldTypeAt(objects, operand, index);
                        if (storage == 0) continue;
                        int overlay = UnsafeCalls.OverlayCode(records, slot, ordinal++);
                        used = Local(code, used, 0x20, source);
                        used = ExplicitValueWasm.OverlayField(code, used, objects, from, overlay >> 3, overlay & 7, storage);
                    }
                    used = Gc(code, used, 0, operand); // struct.new
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, operand, top));
                }
                else if (kind == ArrayDataReference)
                {
                    int array = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = GuardNull(code, used, array);
                    used = Local(code, used, 0x20, array);
                    used = Const(code, used, 0);
                    // struct.new (array, 0); characters use their own location struct.
                    used = Gc(code, used, 0, operand == Chars ? CharacterLocation : ObjectLocation);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, UnsafeCalls.ElementLocation(operand), top));
                }
                else if (kind == OffsetLocation)
                {
                    int location = Spill(spills, maximum, spillFlags, UnsafeCalls.ElementLocation(operand), top - 1);
                    int count = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = ManagedLocationWasm.LoadField(code, used, location, 0);
                    used = ManagedLocationWasm.LoadField(code, used, location, 1);
                    if (frameShape[25] != 0 && (operand == Ints || operand == Chars))
                    {
                        // #232: a null owner is a native view's byte address (stackalloc'd Int32 or char spans), moved
                        // by the element size, as the CLR's pointer arithmetic is; a managed owner moves by elements.
                        used = ManagedLocationWasm.LoadField(code, used, location, 0);
                        code[used++] = 0xd1; // ref.is_null
                        code[used++] = 0x04; code[used++] = 0x7f;
                        used = Const(code, Local(code, used, 0x20, count), operand == Ints ? 2 : 1);
                        code[used++] = 0x74; // i32.shl
                        code[used++] = 0x05;
                        used = Local(code, used, 0x20, count);
                        code[used++] = 0x0b;
                    }
                    else used = Local(code, used, 0x20, count);
                    code[used++] = (byte)(records[slot + 3] == 1 ? 0x6b : 0x6a); // i32.sub (Subtract) or i32.add
                    used = Gc(code, used, 0, ObjectLocation);
                    used = Local(code, used, 0x21, location);
                }
                else if (kind == LocationCompare && records[slot + 3] == 3)
                    used = UnsafeLocationWasm.ByteOffset(code, used,
                        Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1),
                        Spill(spills, maximum, spillFlags, states[state + top], top),
                        Spill(spills, maximum, spillFlags, Native, top - 1));
                else if (kind == LocationCompare && records[slot + 3] == 2)
                    used = UnsafeLocationWasm.Same(code, used,
                        Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1),
                        Spill(spills, maximum, spillFlags, states[state + top], top),
                        Spill(spills, maximum, spillFlags, I32, top - 1));
                else if (kind == LocationCompare)
                    used = UnsafeLocationWasm.Compare(code, used,
                        Spill(spills, maximum, spillFlags, UnsafeCalls.ElementLocation(operand), top - 1),
                        Spill(spills, maximum, spillFlags, UnsafeCalls.ElementLocation(operand), top),
                        Spill(spills, maximum, spillFlags, I32, top - 1), records[slot + 3] == 1,
                        operand == Chars ? CharacterLocation : ObjectLocation);
                else if (kind == NewRankTwo)
                    used = MdArrays.EmitNew(code, used, operand, Spill(spills, maximum, spillFlags, I32, top - 1),
                        Spill(spills, maximum, spillFlags, I32, top), Spill(spills, maximum, spillFlags, operand, top - 1));
                else if (kind == SetRankTwo)
                    used = MdArrays.EmitSet(code, used, operand, Spill(spills, maximum, spillFlags, operand, top - 3),
                        Spill(spills, maximum, spillFlags, I32, top - 2), Spill(spills, maximum, spillFlags, I32, top - 1),
                        Spill(spills, maximum, spillFlags, operand == Longs ? I64 : I32, top));
                else if (kind == GetRankTwo)
                {
                    int array = Spill(spills, maximum, spillFlags, states[state + top - 2], top - 2);
                    used = MdArrays.EmitGet(code, used, operand, array, Spill(spills, maximum, spillFlags, I32, top - 1),
                        Spill(spills, maximum, spillFlags, I32, top));
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, operand == Longs ? I64 : I32, top - 2));
                }
                else if (kind == PinArray || kind == PinByteSpan)
                {
                    used = PinnedArraysWasm.Pin(code, used, arrayPins, PinnedArrays.Site(records, slot),
                        Spill(spills, maximum, spillFlags, states[state + top], top),
                        Spill(spills, maximum, spillFlags, Native, top), pinScratch);
                }
                else if (kind == UnpinByteSpan)
                {
                    // Decision 0221: an instruction trap can leave the unpin reachable but no pin; nothing was pinned then.
                    if (arrayPins != null)
                    for (int site = 0; site < arrayPins.Length / 4; site++)
                        if (arrayPins[site * 4] == operand)
                            used = PinnedArraysWasm.Unpin(code, used, arrayPins, site, pinScratch, true);
                }
                else if (kind == NativeSpanFill)
                {
                    int arity = PointerSpanFill.Arity(operand), first = top - arity + 1;
                    used = PointerSpanFill.Emit(code, used, operand, Spill(spills, maximum, spillFlags, states[state + first], first),
                        Spill(spills, maximum, spillFlags, I32, first + 1),
                        arity == 3 ? Spill(spills, maximum, spillFlags, PointerSpanFill.ValueType(operand), top) : -1,
                        scratch + 3, records[slot + 3] - 1);
                }
                else if (kind == ResizeArrayField)
                {
                    // Decisions 0105 and 0191: [old T[], size] -> [], storing into the original location.
                    int address = operand * Width, aux = records[slot + 3];
                    int shape = ArrayResizeField.Shape(aux), element = ArrayResizeField.Element(aux);
                    int vector = element != 0 ? PinnedArrays.Vector(element) : states[state + top - 1];
                    int target = shape == ArrayResizeField.StaticField ? records[address + 1] : ArrayResizeField.Location(aux);
                    used = ArrayResizeField.Emit(code, used, vector, element, primitiveArrays, frameShape[7],
                        Spill(spills, maximum, spillFlags, vector, top - 1), Spill(spills, maximum, spillFlags, I32, top),
                        shape, target, FieldAccess.Owner(records[address + 3]), records[address + 1],
                        Spill(spills, maximum, spillFlags, vector, top));
                }
                else if (kind == FillPrimitiveArray)
                {
                    int arity = ArrayFillPrimitive.Arity(operand), first = top - arity + 1;
                    used = ArrayFillPrimitive.Emit(code, used, operand,
                        Spill(spills, maximum, spillFlags, states[state + first], first),
                        Spill(spills, maximum, spillFlags, ArrayFillPrimitive.ValueType(operand), first + 1),
                        arity == 4 ? Spill(spills, maximum, spillFlags, I32, first + 2) : -1,
                        arity == 4 ? Spill(spills, maximum, spillFlags, I32, top) : -1);
                }
                else if (kind == PlatformUnsupported)
                {
                    // The member cannot run on this target (decision 0105): trap. The result local
                    // assignment after `unreachable` only satisfies validation.
                    code[used++] = 0x00;
                    if (records[slot + 3] != Void)
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, records[slot + 3], top - operand + 1));
                }
                else if (kind == WideOp)
                {
                    int arity = WideTuples.Arity(operand), first = top - arity + 1;
                    var operands = new int[arity];
                    for (int i = 0; i < arity; i++)
                        operands[i] = Spill(spills, maximum, spillFlags, states[state + first + i], first + i);
                    int wideResult = WideTuples.Result(operand);
                    used = WideTuples.Emit(code, used, operand, operands,
                        wideResult == Void ? -1 : Spill(spills, maximum, spillFlags, wideResult, first),
                        new[] { eventLocals, eventLocals + 1, eventLocals + 2, eventLocals + 3, eventLocals + 4 },
                        new[] { enumLocals, enumLocals + 1, Spill(spills, maximum, spillFlags, I64, top - 1), Spill(spills, maximum, spillFlags, I64, top) },
                        new[] { Spill(spills, maximum, spillFlags, WideTuples.Value, top - 1), Spill(spills, maximum, spillFlags, WideTuples.Value, top) });
                }
                else if (kind == CloneArray)
                {
                    // The eqref result bank and the receiver's array bank are different locals.
                    used = ArrayClone.Emit(code, used, states[state + top], Spill(spills, maximum, spillFlags, states[state + top], top),
                        Spill(spills, maximum, spillFlags, I32, top), Spill(spills, maximum, spillFlags, ObjectReference, top));
                }
                else if (kind == SimdOp)
                {
                    int arity = SimdVectors.Arity(operand, records[slot + 3]), first = top - arity + 1;
                    var operands = new int[arity];
                    for (int i = 0; i < arity; i++)
                        operands[i] = Spill(spills, maximum, spillFlags, states[state + first + i], first + i);
                    int simdResult = SimdVectors.Result(operand, records[slot + 3]);
                    // The result occupies the first operand's depth (or the next one for a nullary member).
                    int resultDepth = arity == 0 ? depth : first;
                    used = SimdVectors.Emit(code, used, operand, records[slot + 3], operands,
                        simdResult == Void ? -1 : Spill(spills, maximum, spillFlags, simdResult, resultDepth),
                        new[] { eventLocals, eventLocals + 1, eventLocals + 2 }, new[] { enumLocals, enumLocals + 1 });
                }
                else if (kind == BinarySearchPrimitiveArray)
                    used = ArrayBinarySearch.Emit(code, used, operand,
                        Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1),
                        Spill(spills, maximum, spillFlags, ArrayBinarySearch.ValueType(operand), top),
                        eventLocals, eventLocals + 1, eventLocals + 2, Spill(spills, maximum, spillFlags, I32, top - 1));
                else if (kind == SortPrimitiveArray)
                {
                    bool wide = operand >= 0x0a;
                    used = ArraySortPrimitive.Emit(code, used, operand,
                        Spill(spills, maximum, spillFlags, states[state + top], top),
                        eventLocals, eventLocals + 1, eventLocals + 2, eventLocals + 3, eventLocals + 4,
                        wide ? enumLocals : scratch + 3, wide ? enumLocals + 1 : scratch + 4);
                }
                else if (kind == PrimitiveBitCast)
                {
                    int source = Spill(spills, maximum, spillFlags, UnsafeCalls.StackType(operand), top);
                    used = Local(code, used, 0x20, source);
                    used = UnsafeCalls.Emit(code, used, operand, records[slot + 3]);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, UnsafeCalls.StackType(records[slot + 3]), top));
                }
                else if (kind == MultiplyDivideUInt64)
                {
                    int a = Spill(spills, maximum, spillFlags, I64, top - 2);
                    used = WideMultiplyDivide.Emit(code, used, a, Spill(spills, maximum, spillFlags, I64, top - 1),
                        Spill(spills, maximum, spillFlags, I64, top), enumLocals, enumLocals + 1, scratch + 3);
                }
                else if (kind == GarbageCollectorCall)
                {
                    // KeepAlive: nothing to emit; its argument stays in its spill slot and is dropped
                    // with the stack depth. Collect queues every unreachable finalizable object
                    // (Discover); WaitForPendingFinalizers runs them until the queue is empty.
                    if (operand == GarbageCollectorMembers.Collect)
                    {
                        code[used++] = 0x10;
                        used = WasmIndexFixups.Write(code, used, frameShape[7], finalizers.DiscoverFixups);
                        code[used++] = 0x1a; // drop the discovered count
                    }
                    else if (operand == GarbageCollectorMembers.WaitForPendingFinalizers)
                    {
                        code[used++] = 0x03; code[used++] = 0x40; // loop
                        code[used++] = 0x10;
                        used = WasmIndexFixups.Write(code, used, frameShape[7], finalizers.RunNextFixups);
                        code[used++] = 0x0d; code[used++] = 0; // br_if: another finalizer ran
                        code[used++] = 0x0b;
                    }
                }
                else if (kind == NativeMemoryCall)
                {
                    int arity = NativeMemoryMembers.Arity(operand), first = top - arity + 1;
                    var operands = new int[arity];
                    for (int i = 0; i < arity; i++)
                        operands[i] = Spill(spills, maximum, spillFlags, states[state + first + i], first + i);
                    // Six i32 heap locals: the event bank's five counters and one string-scratch i32.
                    var heapScratch = new int[NativeHeapWasm.ScratchCount];
                    for (int i = 0; i < 5; i++) heapScratch[i] = eventLocals + i;
                    heapScratch[5] = scratch + 3;
                    used = NativeMemoryMembers.Emit(code, used, operand, operands,
                        Spill(spills, maximum, spillFlags, Native, first), records[slot + 3], heapScratch);
                }
                else if (kind == FailFast)
                    used = ProcessExit.EmitFailFast(code, used, Spill(spills, maximum, spillFlags, states[state + top], top),
                        Spill(spills, maximum, spillFlags, I32, top), scratch, scratch + 3, scratch + 4, operand);
                else if (kind == ExitProcess)
                    used = ProcessExit.Emit(code, used, Spill(spills, maximum, spillFlags, I32, top), operand);
                else if (kind == ReadTimestamp || kind == ReadFrequency)
                {
                    used = PlatformClock.Emit(code, used, operand, records[slot + 3]);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I64, depth));
                }
                else if (kind == CharacterCall)
                {
                    int value = Spill(spills, maximum, spillFlags, I32, top);
                    used = CharacterMembers.EmitIsWhiteSpace(code, used, value);
                    used = Local(code, used, 0x21, value);
                }
                else if (kind == MathCall)
                {
                    byte type = MathWasm.Type(operand);
                    int first = top - MathWasm.Arity(operand) + 1;
                    used = MathWasm.Emit(code, used, operand, Spill(spills, maximum, spillFlags, type, first),
                        Spill(spills, maximum, spillFlags, type, first + 1 <= top ? first + 1 : top), Spill(spills, maximum, spillFlags, type, top));
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, type, first));
                }
                else if (kind == ExchangeHandlerField)
                {
                    int owner = FieldAccess.Owner(records[slot + 3]);
                    int receiver = Spill(spills, maximum, spillFlags, states[state + top], top);
                    int oldValue = Spill(spills, maximum, spillFlags, FieldAccess.Storage(records[slot + 3]), top);
                    // The fused ldflda permits only side-effect-free loads after this check.
                    used = GuardNull(code, used, receiver);
                    used = Local(code, used, 0x20, receiver);
                    used = Gc(code, used, 2, owner); // struct.get
                    used = WasmBinary.Unsigned(code, used, operand);
                    used = Local(code, used, 0x22, oldValue);
                    used = Local(code, used, 0x20, records[slot + 2 * BranchIl.Width + 1]);
                    code[used++] = 0xd3; // identity comparison
                    code[used++] = 0x04;
                    code[used++] = 0x40;
                    // This module's GC objects stay on one Wasm agent. The field
                    // read and conditional write execute with no call between them.
                    used = Local(code, used, 0x20, receiver);
                    used = Local(code, used, 0x20, records[slot + BranchIl.Width + 1]);
                    used = Gc(code, used, 5, owner);
                    used = WasmBinary.Unsigned(code, used, operand);
                    code[used++] = 0x0b;
                }
                else if (kind == Monitor && MonitorWasm.IsMember(records[slot + 3]))
                {
                    // Decision 0144: TryEnter, Pulse, PulseAll and Wait; the object sits under a timeout.
                    int extra = records[slot + 3], popped = MonitorWasm.Operands(extra), at = top - popped + 1;
                    int target = Spill(spills, maximum, spillFlags, states[state + at], at);
                    int timeout = popped == 2 ? Spill(spills, maximum, spillFlags, I32, top) : -1;
                    int monitorResult = MonitorWasm.Pushes(extra) ? Spill(spills, maximum, spillFlags, I32, at) : -1;
                    bool backed = operand > 0 && frameCells[operand - 1] == Bytes;
                    if (backed)
                    {
                        used = ManagedLocationWasm.LoadCell(code, used, cellLocals[operand - 1], Bytes, I32);
                        used = Local(code, used, 0x21, operand - 1);
                    }
                    used = MonitorWasm.EmitMember(code, used, extra, target, timeout, operand, monitorResult, frameShape[23]);
                    if (backed)
                        used = InlineObjectStorageWasm.Set(code, used, Bytes, cellLocals[operand - 1], 0, operand - 1);
                }
                else if (kind == Monitor)
                {
                    int target = Spill(spills, maximum, spillFlags, states[state + top], top);
                    bool backed = operand > 0 && frameCells[operand - 1] == Bytes;
                    if (backed)
                    {
                        used = ManagedLocationWasm.LoadCell(code, used, cellLocals[operand - 1], Bytes, I32);
                        used = Local(code, used, 0x21, operand - 1);
                    }
                    used = MonitorWasm.Emit(code, used, target, operand, frameShape[23]);
                    if (backed)
                        used = InlineObjectStorageWasm.Set(code, used, Bytes, cellLocals[operand - 1], 0, operand - 1);
                }
                else if (kind == Win32Error)
                {
                    bool setter = PeLibrary.MarshalErrorMetadata.IsSetter(operand);
                    if (setter) used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, I32, top));
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, frameShape[20] + operand - 1);
                    if (!setter) used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, depth));
                }
                else if ((kind == LoadManagedCell || kind == StoreManagedCell || kind == ClearManagedCell) && operand == 0)
                {
                    int type = records[slot + 3];
                    int position = kind == StoreManagedCell ? top - 1 : top;
                    int address = Spill(spills, maximum, spillFlags, type, position);
                    used = GuardNull(code, used, address);
                    if (kind == LoadManagedCell)
                    {
                        int value = LocatedValue(type);
                        // Location spills use eqref. Restore the exact cell heap at the load.
                        used = LoadOperand(code, used, address, type, type);
                        used = ManagedValueLocationWasm.ReadSnapshot(code, used, value, projections, frameShape[7]);
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, value, top));
                    }
                    else
                    {
                        used = LoadOperand(code, used, address, type, type);
                        if (kind == StoreManagedCell)
                            used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, states[state + top], top));
                        else
                        {
                            code[used++] = 0xd0; // ref.null eq
                            code[used++] = 0x6d;
                        }
                        used = ManagedValueLocationWasm.WriteSnapshot(code, used, projections, frameShape[7]);
                    }
                }
                else if (kind == LoadMonoCurrentThread)
                {
                    int target = Spill(spills, maximum, spillFlags, operand, depth);
                    used = CurrentThreadWasm.Load(code, used, operand, target, records[slot + 3],
                        records[slot + Width + 1], records[slot + Width + 2], records[slot + Width + 3], true);
                }
                else if (kind == SetCurrentThreadHandle)
                {
                    int location = records[slot + 3];
                    int type = CellValue(location);
                    int target = Temporary(temporaries, type, spillFlags);
                    used = CurrentThreadWasm.Load(code, used, type, target, records[slot + Width + 1],
                        records[slot + Width + 2], records[slot + Width + 3], records[slot + 2 * Width + 1]);
                    int address = Spill(spills, maximum, spillFlags, location, top);
                    used = ValueFieldProjectionWasm.Write(code, used, frameShape[7], address, target, operand, location, projections);
                }
                else if (kind == LoadManagedCell || kind == StoreManagedCell || kind == ClearManagedCell)
                {
                    int type = records[slot + 3];
                    int position = kind == StoreManagedCell ? top - 1 : top;
                    int address = Spill(spills, maximum, spillFlags, type, position);
                    if (kind == LoadManagedCell)
                    {
                        used = ValueFieldProjectionWasm.Read(code, used, frameShape[7], address, operand, type, projections);
                        if (IsReferenceLocation(type) || IsSpanLocation(type))
                            used = ManagedLocationWasm.CastCellValue(code, used, Representation(objects, CellValue(type)));
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, CellValue(type), top));
                    }
                    else if (kind == ClearManagedCell && IsPacked16Location(type))
                    {
                        // #232 (G1b, Stage 872): a 16-bit initobj stores zero, as stind.i2 does (to linear memory natively).
                        int zero = Spill(spills, maximum, spillFlags, I32, top);
                        used = Local(code, Const(code, used, 0), 0x21, zero);
                        used = frameShape[25] != 0 ? NativeCharacterViewWasm.WriteLocation(code, used, address, zero)
                            : ValueFieldProjectionWasm.Write(code, used, frameShape[7], address, zero, Chars, type, projections);
                    }
                    else if (kind == ClearManagedCell && type == WritableByteLocation)
                    {
                        // #232 (G1b): a byte initobj stores zero, to linear memory for a native view's location.
                        // The I32 spill at this depth is free: the location occupies its own bank there.
                        int zero = Spill(spills, maximum, spillFlags, I32, top);
                        used = Local(code, Const(code, used, 0), 0x21, zero);
                        used = StoreNarrowCell(code, used, frameShape[25] != 0, frameShape[7], address, zero, type, projections);
                    }
                    else
                    {
                        int source = kind == StoreManagedCell ? Spill(spills, maximum, spillFlags, states[state + top], top) : -1;
                        used = ValueFieldProjectionWasm.Write(code, used, frameShape[7], address, source, operand, type, projections);
                    }
                }
                else if (kind == LoadObject && CopiesToNative(records, depths, leaders, slot))
                {
                    // Decision 0106: `ldobj T; stobj T` between native addresses is one memory.copy of
                    // sizeof(T) bytes. T is blittable, so the bytes are the CLR's; the source is null
                    // checked first, as ldobj faults before stobj. The stobj state then emits nothing.
                    int source = Spill(spills, maximum, spillFlags, Native, top);
                    int destination = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    used = LinearMemoryWasm.GuardNull(code, used, source);
                    used = LinearMemoryWasm.GuardNull(code, used, destination);
                    used = Local(code, used, 0x20, destination);
                    used = Local(code, used, 0x20, source);
                    used = Const(code, used, nativePlans[records[slot + 3] - 1 + 1]);
                    code[used++] = 0xfc; code[used++] = 10; code[used++] = 0; code[used++] = 0; // memory.copy
                    copiedStore = records[slot + 2];
                }
                else if (kind == StoreObject && pc == copiedStore) { }
                else if (kind == LoadObject)
                {
                    int address = Spill(spills, maximum, spillFlags, Native, top);
                    used = LinearMemoryWasm.GuardNull(code, used, address);
                    used = NativeAggregates.Load(code, used, nativePlans, records[slot + 3] - 1, address, 0);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, operand, top));
                }
                else if (kind == StoreObject)
                {
                    // CLI order: address and value are evaluated, then the store checks null.
                    int address = Spill(spills, maximum, spillFlags, Native, top - 1);
                    int value = Spill(spills, maximum, spillFlags, operand, top);
                    used = LinearMemoryWasm.GuardNull(code, used, address);
                    if (states[state + top] == NullValue) used = ValueFieldsWasm.Clear(code, used, operand, value);
                    used = ValueFieldsWasm.Materialize(code, used, operand, value);
                    used = Local(code, used, 0x21, value);
                    used = NativeAggregates.Store(code, used, nativePlans, objects, records[slot + 3] - 1, address, 0,
                        value, spills, maximum, spillFlags, top);
                }
                else if (kind == InitializeNative)
                {
                    int address = Spill(spills, maximum, spillFlags, Native, top);
                    used = LinearMemoryWasm.GuardNull(code, used, address);
                    used = NativeAggregates.Clear(code, used, nativePlans, records[slot + 3] - 1, address);
                }
                else if (kind == PinScopedValue)
                    used = ScopedValuePinWasm.CopyIn(code, used, objects, nativePlans, records[slot + 3],
                        LocatedValue(frame[0]), operand, temporaries, scopedPinLocals + 1,
                        stackPointer, stackBase, stackLimit, spills, maximum, spillFlags, top, projections, frameShape[7]);
                else if (kind == PinStaticBytes)
                {
                    int address = Spill(spills, maximum, spillFlags, Native, depth);
                    int count = records[slot + 3];
                    used = Const(code, used, count);
                    used = Local(code, used, 0x21, address);
                    if (count != 0)
                    {
                        used = StackAllocationWasm.Allocate(code, used, stackPointer, stackBase, stackLimit, address, address, pcLocal);
                        used = Local(code, used, 0x20, address);
                        used = Const(code, used, operand);
                        used = Const(code, used, count);
                        code[used++] = 0xfc; code[used++] = 8; code[used++] = 0; code[used++] = 0; // memory.init 0 0
                    }
                }
                else if (kind == PinString)
                {
                    // The String scratch bank supplies the Char[] and two i32 locals.
                    int source = Spill(spills, maximum, spillFlags, String, top);
                    if (records[slot + 3] != 0) used = GuardNull(code, used, source);
                    used = Utf16MemoryWasm.Pin(code, used, source, scratch, scratch + 3, scratch + 4,
                        Spill(spills, maximum, spillFlags, Native, top), stackPointer, stackBase, stackLimit, pcLocal, pins);
                }
                else if (kind == CopyBlockUnaligned)
                {
                    int sourceType = states[state + top - 1];
                    used = CopyBlockToNative.Copy(code, used,
                        Spill(spills, maximum, spillFlags, states[state + top - 2], top - 2),
                        Spill(spills, maximum, spillFlags, sourceType, top - 1),
                        sourceType == StaticByteLocation, Spill(spills, maximum, spillFlags, I32, top));
                }
                else if (kind == InitializeBlock)
                {
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, states[state + top - 2], top - 2));
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, I32, top - 1));
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, I32, top));
                    code[used++] = 0xfc; code[used++] = 0x0b; code[used++] = 0; // memory.fill (low byte of value)
                }
                else if (kind == StaticDataCopy)
                {
                    // The static data segment (index 0) holds the field's bytes at operand.
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1));
                    used = Const(code, used, operand);
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, I32, top));
                    code[used++] = 0xfc; code[used++] = 0x08; code[used++] = 0; code[used++] = 0; // memory.init 0 0
                }
                else if (kind == CreateStructByteSpan)
                {
                    // Decision 0222: the byte view's owner and start, with count * sizeof(T) bytes. A negative count traps where
                    // CreateReadOnlySpan throws ArgumentOutOfRangeException, as does a byte length past int.MaxValue.
                    int view = Spill(spills, maximum, spillFlags, ReadOnlyByteSpan, top - 1);
                    int count = Spill(spills, maximum, spillFlags, I32, top);
                    used = Local(code, used, 0x20, count);
                    used = Const(code, used, int.MaxValue / operand);
                    code[used++] = 0x4b; // i32.gt_u: negative or too large
                    code[used++] = 0x04; code[used++] = 0x40;
                    code[used++] = 0x00; // unreachable
                    code[used++] = 0x0b;
                    used = Local(code, used, 0x20, view);
                    code[used++] = 0xd1; // ref.is_null: GetReference(default) is a null reference
                    code[used++] = 0x04; code[used++] = 0x40;
                    used = Local(code, used, 0x20, count);
                    code[used++] = 0x04; code[used++] = 0x40;
                    code[used++] = 0x00; // unreachable: a nonempty span over a null reference
                    code[used++] = 0x0b;
                    code[used++] = 0x0b;
                    used = Local(code, used, 0x20, view);
                    code[used++] = 0xd1;
                    code[used++] = 0x04;
                    used = WasmBinary.ValueType(code, used, StructByteSpan);
                    code[used++] = 0xd0; // ref.null: the empty default view
                    used = WasmBinary.Signed(code, used, WasmBinary.HeapType(StructByteSpan));
                    code[used++] = 0x05;
                    used = SpanWasm.LoadField(code, used, view, 0);
                    used = SpanWasm.LoadField(code, used, view, 1);
                    used = Local(code, used, 0x20, count);
                    used = Const(code, used, operand);
                    code[used++] = 0x6c; // i32.mul
                    used = Gc(code, used, 0, ObjectSpan); // struct.new span descriptor
                    code[used++] = 0x0b;
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StructByteSpan, top - 1));
                }
                else if (kind == ReadByteElement)
                {
                    // Decision 0222: ReadOnlySpan<T>[index] read whole: the CLR's bounds check against Length (bytes / sizeof(T)),
                    // then T's native layout decoded at start + index * sizeof(T) from the byte owner or, for a native view, memory.
                    int type = records[slot + 3];
                    int size = NativeAggregates.Size(nativePlans, operand);
                    int view = Spill(spills, maximum, spillFlags, StructByteSpan, top - 1);
                    int index = Spill(spills, maximum, spillFlags, I32, top);
                    int start = scratch + 4;
                    used = Local(code, used, 0x20, index);
                    used = SpanWasm.Length(code, used, view);
                    used = Const(code, used, size);
                    code[used++] = 0x6e; // i32.div_u
                    code[used++] = 0x4f; // i32.ge_u rejects negative indices too
                    used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.IndexTag);
                    used = SpanWasm.LoadField(code, used, view, 1);
                    used = Local(code, used, 0x20, index);
                    used = Const(code, used, size);
                    code[used++] = 0x6c; // i32.mul
                    code[used++] = 0x6a; // i32.add
                    used = Local(code, used, 0x21, start);
                    used = SpanWasm.LoadField(code, used, view, 0);
                    code[used++] = 0xd1; // ref.is_null: a native view
                    code[used++] = 0x04;
                    used = WasmBinary.ValueType(code, used, type);
                    used = NativeAggregates.Load(code, used, nativePlans, operand, start, 0);
                    code[used++] = 0x05;
                    // Decision 0222 amendment: a struct-cell owner (T[]'s cells) reads the cell at start / sizeof(T); a byte owner decodes.
                    int cells = PeLibrary.ObjectLayouts.FindArray(objects, type);
                    if (cells != 0)
                    {
                        used = SpanWasm.LoadField(code, used, view, 0);
                        code[used++] = 0xfb; code[used++] = 0x14; // ref.test (non-null) Bytes
                        used = WasmBinary.Signed(code, used, WasmBinary.HeapType(Bytes));
                        code[used++] = 0x04;
                        used = WasmBinary.ValueType(code, used, type);
                    }
                    used = NativeAggregates.LoadBytes(code, used, nativePlans, operand, view, start, 0);
                    if (cells != 0)
                    {
                        code[used++] = 0x05;
                        used = Local(code, used, 0x20, start);
                        used = Const(code, used, size);
                        code[used++] = 0x6e; // i32.div_u: the element index
                        used = Local(code, used, 0x21, start);
                        used = StructCellViewsWasm.ReadCell(code, used, cells, type, view, start, projections, frameShape[7]);
                        code[used++] = 0x0b;
                    }
                    code[used++] = 0x0b;
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, type, top - 1));
                }
                else if (kind == CellStructByteSpan)
                {
                    // Decision 0222 amendment: Span<T> -> ReadOnlySpan<T> over T[]'s struct cells, start and length in bytes.
                    int source = Spill(spills, maximum, spillFlags, ValueSpan(records[slot + 3]), top);
                    used = StructCellViewsWasm.Convert(code, used, source, Spill(spills, maximum, spillFlags, StructByteSpan, top), operand);
                }
                else if (kind == PinStructByteSpan)
                {
                    // Decision 0222 amendment: the read-only pin. The String scratch bank supplies two i32 locals (counter, cursor).
                    int type = records[slot + 3];
                    used = StructCellViewsWasm.Pin(code, used, Spill(spills, maximum, spillFlags, StructByteSpan, top),
                        Spill(spills, maximum, spillFlags, Native, top), PeLibrary.ObjectLayouts.FindArray(objects, type), type, operand,
                        NativeAggregates.Size(nativePlans, operand), scratch + 3, scratch + 4, Spill(spills, maximum, spillFlags, type, top),
                        stackPointer, stackBase, stackLimit, pcLocal, nativePlans, objects, spills, maximum, spillFlags, top,
                        projections, frameShape[7]);
                }
                else if (kind == ValueByteView)
                {
                    // Decision 0238 amendment: `MemoryMarshal.AsBytes(new Span<T>(ref value))`, a byte view whose owner is the cell.
                    int cell = Spill(spills, maximum, spillFlags, ValueLocation(records[slot + 3]), top);
                    used = Local(code, used, 0x20, cell);
                    used = Const(code, used, 0);
                    used = Const(code, used, operand);
                    used = Gc(code, used, 0, ObjectSpan); // struct.new span descriptor: owner, start 0, sizeof(T) bytes
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, WritableByteSpan, top));
                }
                else if (kind == ValueByteAddress)
                {
                    // Decision 0238 amendment: Span<byte>.get_Item over a value cell's view. After the CLR's bounds check, the location
                    // keeps the cell as its owner and ~(tag << 16 | byte offset) as its index, which the byte helpers decode.
                    int view = Spill(spills, maximum, spillFlags, WritableByteSpan, top - 1);
                    int index = Spill(spills, maximum, spillFlags, I32, top);
                    used = SpanWasm.CheckIndex(code, used, view, index);
                    used = SpanWasm.LoadField(code, used, view, 0);
                    used = SpanWasm.LoadField(code, used, view, 1);
                    used = Local(code, used, 0x20, index);
                    code[used++] = 0x6a; // i32.add: the byte offset
                    used = Const(code, used, operand << 16);
                    code[used++] = 0x72; // i32.or
                    used = Const(code, used, -1);
                    code[used++] = 0x73; // i32.xor
                    used = Gc(code, used, 0, WritableByteLocation); // struct.new traced location
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, WritableByteLocation, top - 1));
                }
                else if (kind == ReadByteValue)
                {
                    // Decision 0222: decode T's native layout from the view's byte owner at its start, or from linear memory
                    // for a native view (a null owner: the start is a byte address). A default view traps, as reading through
                    // MemoryMarshal.GetReference of a default span dereferences null.
                    int type = records[slot + 3];
                    int view = Spill(spills, maximum, spillFlags, ReadOnlyByteSpan, top);
                    int start = scratch + 4;
                    used = Local(code, used, 0x20, view);
                    code[used++] = 0xd1; // ref.is_null
                    code[used++] = 0x04; code[used++] = 0x40;
                    code[used++] = 0x00; // unreachable
                    code[used++] = 0x0b;
                    used = Local(code, SpanWasm.LoadField(code, used, view, 1), 0x21, start);
                    used = SpanWasm.LoadField(code, used, view, 0);
                    code[used++] = 0xd1; // ref.is_null: a native view
                    code[used++] = 0x04;
                    used = WasmBinary.ValueType(code, used, type);
                    used = NativeAggregates.Load(code, used, nativePlans, operand, start, 0);
                    code[used++] = 0x05;
                    used = NativeAggregates.LoadBytes(code, used, nativePlans, operand, view, start, 0);
                    code[used++] = 0x0b;
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, type, top));
                }
                else if (kind == PinCharacterSpan)
                {
                    // Decision 0112: the String scratch bank supplies the Char[] and two i32 locals.
                    used = CharacterSpanPinWasm.Pin(code, used, Spill(spills, maximum, spillFlags, records[slot + 3], top),
                        scratch, scratch + 3, scratch + 4, Spill(spills, maximum, spillFlags, Native, top),
                        stackPointer, stackBase, stackLimit, pcLocal, operand);
                }
                else if (kind == LocalAllocate)
                {
                    int size = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = StackAllocationWasm.Allocate(code, used, stackPointer, stackBase, stackLimit, size,
                        Spill(spills, maximum, spillFlags, Native, top), pcLocal);
                }
                else if (kind == LoadInlineStorage)
                {
                    used = Local(code, used, 0x20, operand);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, records[slot + 3], depth));
                }
                else if (kind == NativeFrameFieldAddress)
                {
                    used = Local(code, used, 0x20, cellLocals[operand]);
                    int offset = records[slot + 3];
                    if (offset != 0)
                    {
                        used = Const(code, used, offset);
                        code[used++] = 0x6a; // i32.add
                    }
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, depth));
                }
                else if (kind == LoadFrameLocation)
                {
                    int type = records[slot + 3];
                    int target = Spill(spills, maximum, spillFlags, type, depth);
                    if (type == Native || IsValueLocation(type))
                    {
                        used = Local(code, used, 0x20, cellLocals[operand]);
                        used = Local(code, used, 0x21, target);
                    }
                    else used = ManagedLocationWasm.TakeCell(code, used, cellLocals[operand], target, type);
                }
                else if (kind == LoadSingleFrameSpan)
                {
                    int type = records[slot + 3];
                    int target = Spill(spills, maximum, spillFlags, type, depth);
                    used = SpanWasm.CreateSingle(code, used, cellLocals[operand], target, type);
                }
                else if (kind == NewObjectSpan)
                {
                    int vector = Spill(spills, maximum, spillFlags, operand, top - 1);
                    int count = Spill(spills, maximum, spillFlags, I32, top);
                    int resultSpill = Spill(spills, maximum, spillFlags, ObjectSpan, top - 1);
                    used = SpanWasm.Create(code, used, vector, count, resultSpill);
                }
                else if (kind == StringAsSpan || kind == WritableByteArraySpan || kind == ReadOnlyByteArraySpan)
                {
                    int type = kind == StringAsSpan ? CharacterSpan : kind == ReadOnlyByteArraySpan ? ReadOnlyByteSpan : WritableByteSpan;
                    int first = top - operand;
                    int source = Spill(spills, maximum, spillFlags, states[state + first], first);
                    int view = Spill(spills, maximum, spillFlags, type, first);
                    used = SpanWasm.FromOwner(code, used, source, type, kind == StringAsSpan);
                    used = Local(code, used, 0x21, view);
                    if (operand != 0)
                    {
                        // Validate ranges against the original owner's bounds.
                        int start = Spill(spills, maximum, spillFlags, I32, first + 1);
                        int length = operand == 2 ? Spill(spills, maximum, spillFlags, I32, top) : -1;
                        used = SpanWasm.Slice(code, used, type, view, start, length, false);
                        used = Local(code, used, 0x21, view);
                    }
                }
                else if (kind == CharacterArrayAsSpan || kind == ByteArrayAsSpan || kind == ReadOnlyCharacterArraySpan ||
                    kind == Int32ArrayAsSpan || kind == WritableByteArrayAsSpan)
                {
                    int target = records[slot + 3] - 1;
                    int type = kind == ByteArrayAsSpan ? ReadOnlyByteSpan : kind == Int32ArrayAsSpan ? WritableInt32Span :
                        kind == WritableByteArrayAsSpan ? WritableByteSpan :
                        kind == ReadOnlyCharacterArraySpan ? CharacterSpan : WritableCharacterSpan;
                    // A null array gives the default span: a null view, as FromOwner gives for a null owner.
                    if (states[state + top] == NullValue)
                    {
                        code[used++] = 0xd0; // ref.null
                        used = WasmBinary.Signed(code, used, WasmBinary.HeapType(type));
                    }
                    else used = SpanWasm.FromOwner(code, used, Spill(spills, maximum, spillFlags, states[state + top], top), type, false);
                    used = StoreSpanTarget(code, used, target, Spill(spills, maximum, spillFlags, type, top), frameCells, cellLocals);
                }
                else if (kind == ValueArrayAsSpan)
                {
                    // Decision 0211: a view of the whole cell vector; a null array gives the default span.
                    int type = operand;
                    if (states[state + top] == NullValue)
                    {
                        code[used++] = 0xd0; // ref.null
                        used = WasmBinary.Signed(code, used, WasmBinary.HeapType(type));
                    }
                    else used = SpanWasm.FromOwner(code, used, Spill(spills, maximum, spillFlags, states[state + top], top), type, false);
                    int target = records[slot + 3] - 1;
                    used = StoreSpanTarget(code, used, target, Spill(spills, maximum, spillFlags, type, top), frameCells, cellLocals);
                }
                else if (kind == LocationAsSpan && IsNativeInteger(states[state + top - 1]))
                {
                    // Lane D (Stage 892): [native address, I32 length] -> the Span<T>(void*, int) native view.
                    int type = operand;
                    used = NativeCharacterViewWasm.Create(code, used,
                        Spill(spills, maximum, spillFlags, Native, top - 1), Spill(spills, maximum, spillFlags, I32, top), type);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, type, top - 1));
                }
                else if (kind == LocationAsSpan)
                {
                    // #232: Span<T>(ref T, int length). A location is (owner, element index) or, for a native view,
                    // (null, byte address); a span is (owner, start, length) with the same convention. A null reference
                    // gives the default span when the length is 0; with a nonzero length the CLR's span is unusable
                    // (any read faults), so it traps here at once.
                    int type = operand, first = top - 1;
                    int location = Spill(spills, maximum, spillFlags, states[state + first], first);
                    int length = Spill(spills, maximum, spillFlags, I32, top);
                    used = Local(code, used, 0x20, location);
                    code[used++] = 0xd1; // ref.is_null
                    code[used++] = 0x04;
                    used = WasmBinary.ValueType(code, used, type);
                    used = Local(code, used, 0x20, length);
                    code[used++] = 0x04; code[used++] = 0x40; // nonzero length: unreachable
                    code[used++] = 0x00;
                    code[used++] = 0x0b;
                    code[used++] = 0xd0; // ref.null
                    used = WasmBinary.Signed(code, used, WasmBinary.HeapType(type));
                    code[used++] = 0x05;
                    used = ManagedLocationWasm.LoadField(code, used, location, 0);
                    used = ManagedLocationWasm.LoadField(code, used, location, 1);
                    used = Local(code, used, 0x20, length);
                    used = Gc(code, used, 0, type); // struct.new span
                    code[used++] = 0x0b;
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, type, first));
                }
                else if (kind == ArrayTailSpan)
                {
                    // #232: AsSpan<T>(T[], int start): the whole view (null gives the default span), sliced from start.
                    int type = operand, first = top - 1;
                    int view = Spill(spills, maximum, spillFlags, type, first);
                    if (states[state + first] == NullValue)
                    {
                        code[used++] = 0xd0; // ref.null
                        used = WasmBinary.Signed(code, used, WasmBinary.HeapType(type));
                    }
                    else used = SpanWasm.FromOwner(code, used, Spill(spills, maximum, spillFlags, states[state + first], first), type, false);
                    used = Local(code, used, 0x21, view);
                    used = SpanWasm.Slice(code, used, type, view, Spill(spills, maximum, spillFlags, I32, top), -1, false);
                    used = Local(code, used, 0x21, view);
                }
                else if (kind == ValueArrayRangeSpan)
                {
                    // Decisions 0211/0213: view the whole vector (null gives the default span), then slice it. Slice
                    // throws ArgumentOutOfRangeException unless start <= length and count <= length - start, as the
                    // CLR constructor does, and keeps a default view for (0, 0).
                    int type = operand, first = top - 2, target = records[slot + 3] - 1;
                    // A span local in a frame cell (lane C3b) is built in the spill and then stored into its cell.
                    bool celled = target >= 0 && frameCells != null && frameCells[target] != 0;
                    int view = target >= 0 && !celled ? target : Spill(spills, maximum, spillFlags, type, first);
                    if (states[state + first] == NullValue)
                    {
                        code[used++] = 0xd0; // ref.null
                        used = WasmBinary.Signed(code, used, WasmBinary.HeapType(type));
                    }
                    else used = SpanWasm.FromOwner(code, used, Spill(spills, maximum, spillFlags, states[state + first], first), type, false);
                    used = Local(code, used, 0x21, view);
                    used = SpanWasm.Slice(code, used, type, view, Spill(spills, maximum, spillFlags, I32, first + 1),
                        Spill(spills, maximum, spillFlags, I32, top), false);
                    used = Local(code, used, 0x21, view);
                    if (celled) used = InlineObjectStorageWasm.Set(code, used, frameCells[target], cellLocals[target], 0, view);
                }
                else if (kind == StackValueSpan)
                {
                    // Decision 0211: stackalloc T[n] -> a fresh vector of n default (null) cells, viewed whole.
                    int type = operand;
                    int count = Spill(spills, maximum, spillFlags, I32, top);
                    used = Local(code, used, 0x20, count);
                    used = Gc(code, used, 0x07, PeLibrary.ObjectLayouts.FindArray(objects, SpanElement(type))); // array.new_default
                    used = Const(code, used, 0);
                    used = Local(code, used, 0x20, count);
                    used = Gc(code, used, 0, ObjectSpan); // struct.new
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, type, top));
                }
                else if (kind == NativeCharacterSpan || kind == NativeByteSpan || kind == NativeInt32Span)
                {
                    // Operand 1 marks a ReadOnlySpan<char>(void*, int) view (NativeSpanPins).
                    int viewType = kind == NativeByteSpan ? operand == 1 ? ReadOnlyByteSpan : WritableByteSpan :
                        kind == NativeInt32Span ? WritableInt32Span :
                        operand == 1 ? CharacterSpan : WritableCharacterSpan;
                    used = NativeCharacterViewWasm.Create(code, used,
                        Spill(spills, maximum, spillFlags, Native, top - 1), Spill(spills, maximum, spillFlags, I32, top), viewType);
                    int destination = records[slot + 3];
                    used = StoreSpanTarget(code, used, destination - 1, Spill(spills, maximum, spillFlags, viewType, top - 1),
                        frameCells, cellLocals);
                }
                // Read-only conversions only change the logical type.
                // Both descriptors occupy the same Wasm spill bank.
                else if (kind == SpanLength || kind == SpanIsEmpty)
                {
                    int type = records[slot + 3];
                    used = SpanWasm.Length(code, used, Spill(spills, maximum, spillFlags, type, top));
                    if (kind == SpanIsEmpty) code[used++] = 0x45; // i32.eqz
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top));
                }
                else if (kind == SpanAddress && IsValueSpan(records[slot + 3]))
                {
                    // Decision 0211: the element cell of a value span, as ldelema T takes it. Value spans
                    // are always managed, even in frames that also hold native views.
                    int type = records[slot + 3];
                    int view = Spill(spills, maximum, spillFlags, type, top - 1);
                    int index = Spill(spills, maximum, spillFlags, I32, top);
                    used = SpanWasm.CheckIndex(code, used, view, index);
                    used = ValueArrayWasm.TakeFromSpan(code, used, PeLibrary.ObjectLayouts.FindArray(objects, SpanElement(type)), view, index, rootLayout);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, ValueLocation(SpanElement(type)), top - 1));
                }
                else if (kind == SpanAddress)
                {
                    int type = records[slot + 3];
                    int location = ElementLocationType(type);
                    int vector = type == WritableByteSpan ? Bytes : type == WritableInt32Span ? Ints : Chars;
                    int view = Spill(spills, maximum, spillFlags, type, top - 1);
                    int index = Spill(spills, maximum, spillFlags, I32, top);
                    if (frameShape[25] != 0) used = NativeCharacterViewWasm.ElementLocation(code, used, view, index, ElementShift(type));
                    else
                    {
                        used = SpanWasm.Address(code, used, vector, view, index);
                        used = Gc(code, used, 0, location); // struct.new traced location
                    }
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, location, top - 1));
                }
                else if (kind == SpanFill)
                {
                    int type = records[slot + 3];
                    // The I32 bank's slot under the value is free here: the view occupies that depth.
                    used = SpanFillWasm.Emit(code, used, type, Spill(spills, maximum, spillFlags, type, top - 1),
                        Spill(spills, maximum, spillFlags, I32, top), Spill(spills, maximum, spillFlags, I32, top - 1), frameShape[25] != 0);
                }
                else if (kind == SpanClear)
                {
                    int type = records[slot + 3];
                    used = SpanClearWasm.Emit(code, used, type, Spill(spills, maximum, spillFlags, type, top), frameShape[25] != 0);
                }
                else if (kind == SpanSlice)
                {
                    int type = records[slot + 3];
                    int view = Spill(spills, maximum, spillFlags, type, top - operand);
                    int start = Spill(spills, maximum, spillFlags, I32, top - operand + 1);
                    int length = operand == 2 ? Spill(spills, maximum, spillFlags, I32, top) : -1;
                    used = SpanWasm.Slice(code, used, type, view, start, length, frameShape[25] != 0 && !IsValueSpan(type));
                    used = Local(code, used, 0x21, view);
                }
                else if (kind == EqualCharacterSpans)
                {
                    int type = records[slot + 3];
                    used = SpanWasm.Equal(code, used,
                        Spill(spills, maximum, spillFlags, type, top - 1),
                        Spill(spills, maximum, spillFlags, type, top));
                    if (operand != 0) code[used++] = 0x45; // i32.eqz
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top - 1));
                }
                else if (kind == ArrayClear)
                {
                    int first = depth - operand;
                    int vector = states[state + first];
                    int array = Spill(spills, maximum, spillFlags, vector, first);
                    // All slots containing consumed operands are dead after the clear.
                    int cursor = Spill(spills, maximum, spillFlags, I32, operand == 1 ? first : first + 1);
                    int length = operand == 1 ? -1 : Spill(spills, maximum, spillFlags, I32, top);
                    used = ArrayClearWasm.Emit(code, used, objects, vector, array, cursor, length);
                }
                else if (kind == ArrayCopy)
                {
                    int first = depth - operand, target = first + (operand == 3 ? 1 : 2);
                    int sourceType = states[state + first], targetType = states[state + target];
                    int source = Spill(spills, maximum, spillFlags, sourceType, first);
                    int destination = Spill(spills, maximum, spillFlags, targetType, target);
                    int sourceIndex = operand == 3 ? -1 : Spill(spills, maximum, spillFlags, I32, first + 1);
                    int destinationIndex = operand == 3 ? -1 : Spill(spills, maximum, spillFlags, I32, target + 1);
                    bool blockCopy = (records[slot + 3] & ArrayCopyMetadata.BlockCopy) != 0;
                    if (!blockCopy && ArrayCopyWasm.Vector(objects, sourceType, targetType, (records[slot + 3] & ArrayCopyElements.Exact) != 0) == 0 &&
                        ArrayCopyInto.IsDynamic(objects, sourceType, targetType))
                    {
                        // Decision 0218: call the source vector's helper; the 3-argument form copies from index 0 to 0.
                        int chain = reflection.ArrayCopies.Chain(sourceType);
                        if (chain < 0) return chain;
                        used = Local(code, used, 0x20, source);
                        used = sourceIndex < 0 ? Const(code, used, 0) : Local(code, used, 0x20, sourceIndex);
                        used = Local(code, used, 0x20, destination);
                        used = destinationIndex < 0 ? Const(code, used, 0) : Local(code, used, 0x20, destinationIndex);
                        used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, I32, top));
                        code[used++] = 0x10;
                        used = WasmIndexFixups.WriteAt(code, used, frameShape[7], reflection.ArrayCopies.Heads, chain);
                    }
                    else
                    {
                    int vector = blockCopy ? Bytes :
                        ArrayCopyWasm.Vector(objects, sourceType, targetType, (records[slot + 3] & ArrayCopyElements.Exact) != 0);
                    // The array operands do not use their i32 positions, and the length
                    // does not use its eqref position. These slots are dead after Copy.
                    used = ArrayCopyWasm.Emit(code, used, vector, source, sourceIndex, destination, destinationIndex,
                        Spill(spills, maximum, spillFlags, I32, top), IsValueType(objects, ArrayElement(objects, vector)),
                        (records[slot + 3] & 1) != 0, rootLayout, Spill(spills, maximum, spillFlags, I32, first),
                        Spill(spills, maximum, spillFlags, I32, target), Spill(spills, maximum, spillFlags, ObjectReference, top),
                        argumentsFirst: blockCopy);
                    }
                }
                else if (kind == SpanRead)
                {
                    int type = records[slot + 3];
                    int view = Spill(spills, maximum, spillFlags, type, top - 1);
                    int index = Spill(spills, maximum, spillFlags, IsNativeInteger(states[state + top]) ? states[state + top] : I32, top);
                    used = frameShape[25] != 0 && (type == CharacterSpan || type == ReadOnlyInt16Span ||
                        type == WritableByteSpan || type == ReadOnlyByteSpan || type == WritableInt32Span || type == ReadOnlyInt32Span)
                        ? NativeCharacterViewWasm.Read(code, used, view, index, ElementShift(type))
                        : SpanWasm.Read(code, used, operand, view, index);
                    if (type == ReadOnlyInt16Span) code[used++] = 0xc1; // i32.extend16_s
                    int resultType = type == ObjectSpan ? ObjectReference : IsReferenceSpan(type) ? SpanElement(type) :
                        type == ReadOnlyInt64Span ? I64 : I32;
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, resultType, top - 1));
                }
                else if (kind == ObjectElementAddress)
                {
                    int array = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    int index = Spill(spills, maximum, spillFlags, states[state + top], top);
                    int classElement = records[slot + 3] >= FirstClass ? 0 : ClassElementLocations.Location(objects, operand);
                    int resultSpill = Spill(spills, maximum, spillFlags, records[slot + 3] >= FirstClass ? ValueLocation(records[slot + 3]) :
                        classElement != 0 ? classElement :
                        operand == Ints ? Int32Location : operand == Longs ? Int64Location : operand == NativeVector ? NativeIntLocation :
                        operand == Bytes ? WritableByteLocation : operand == Chars ? CharacterLocation : ObjectLocation, top - 1);
                    if (records[slot + 3] >= FirstClass)
                    {
                        used = GuardNull(code, used, array);
                        used = GuardArrayIndex(code, used, array, index, false);
                        used = ValueArrayWasm.Take(code, used, operand, array, index, rootLayout);
                        used = Local(code, used, 0x21, resultSpill);
                    }
                    else used = ManagedLocationWasm.TakeElement(code, used, array, index, resultSpill);
                }
                else if (kind == LoadObjectIndirect)
                {
                    int type = states[state + top];
                    int address = Spill(spills, maximum, spillFlags, type, top);
                    // Lane C3b (#232): a T& in a body with class element addresses may own a T[] (ClassElementLocations).
                    int elementVector = classElements ? ClassElementLocations.Vector(objects, type) : 0;
                    if (elementVector != 0) used = ClassElementLocations.OpenRead(code, used, address, elementVector);
                    used = ValueFieldProjectionWasm.Read(code, used, frameShape[7], address, operand, type, projections);
                    if (elementVector != 0) code[used++] = 0x0b;
                    int value = CellValue(type);
                    used = ManagedLocationWasm.CastCellValue(code, used, Representation(objects, value));
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, value, top));
                }
                else if (kind == StoreObjectIndirect)
                {
                    int type = states[state + top - 1];
                    int address = Spill(spills, maximum, spillFlags, type, top - 1);
                    int source = Spill(spills, maximum, spillFlags, states[state + top], top);
                    int elementVector = classElements ? ClassElementLocations.Vector(objects, type) : 0;
                    if (elementVector != 0) used = ClassElementLocations.OpenWrite(code, used, address, source, elementVector, objects);
                    used = ValueFieldProjectionWasm.Write(code, used, frameShape[7], address, source, operand, type, projections);
                    if (elementVector != 0) code[used++] = 0x0b;
                }
                else if (kind == BorrowConstructorThis)
                {
                    // Stage 694: a managed cell holding the constructor's whole current value. Decision 0106: the cell
                    // has the module's layout (an owner slot while finalizers are tracked), even when this frame
                    // publishes no roots.
                    used = ValueFieldsWasm.Materialize(code, used, frame[0], 0);
                    used = ManagedValueLocationWasm.CreateCell(code, used, rootLayout);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, ValueLocation(records[slot + 3]), depth));
                }
                else if (kind == BorrowConstructorField)
                {
                    // Stage 640: a managed cell holding the constructor's own field F (records[slot + 3]'s type).
                    int lent = records[slot + 3];
                    used = ValueFieldsWasm.Materialize(code, used, frame[0], 0);
                    used = Gc(code, used, FieldAccess.LoadInstruction(lent), frame[0]);
                    used = WasmBinary.Unsigned(code, used, operand);
                    used = ManagedValueLocationWasm.CreateCell(code, used, rootLayout);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, ValueLocation(lent), depth));
                }
                else if (kind == BorrowNativeValue)
                {
                    // Decision 0158: a managed cell holding the native slot's current value.
                    used = NativeAggregates.Load(code, used, nativePlans, -frameCells[operand], cellLocals[operand], 0);
                    used = ManagedValueLocationWasm.CreateCell(code, used, rootLayout);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, ValueLocation(records[slot + 3]), depth));
                }
                else if (kind == NativeAddressView && states[state + top] == StaticByteLocation)
                {
                    // Unsafe.AsPointer(ref byte): a null location is the null pointer; a native-backed
                    // location (null owner, as over stackalloc or a pointer span) is its byte address.
                    // Managed memory has no linear address, so a traced owner traps explicitly. CoreLib's
                    // NumberBuffer.Digits is always native (stackalloc), so DigitsPtr never reaches it.
                    int location = Spill(spills, maximum, spillFlags, StaticByteLocation, top);
                    used = Local(code, used, 0x20, location);
                    code[used++] = 0xd1; // ref.is_null
                    code[used++] = 0x04; code[used++] = 0x7f; // if (result i32)
                    used = Const(code, used, 0);
                    code[used++] = 0x05;
                    used = ManagedLocationWasm.LoadField(code, used, location, 0);
                    code[used++] = 0xd1; // ref.is_null (owner)
                    code[used++] = 0x45; // owner present
                    code[used++] = 0x04; code[used++] = 0x40; code[used++] = 0x00; code[used++] = 0x0b; // if: unreachable
                    used = ManagedLocationWasm.LoadField(code, used, location, 1);
                    code[used++] = 0x0b;
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, top));
                }
                else if (kind == NativeFieldPointer)
                {
                    int address = Spill(spills, maximum, spillFlags, Native, top);
                    used = LinearMemoryWasm.GuardNull(code, used, address);
                    if (operand != 0)
                    {
                        used = Local(code, used, 0x20, address);
                        used = Const(code, used, operand);
                        code[used++] = 0x6a;
                        used = Local(code, used, 0x21, address);
                    }
                }
                else if (kind == LoadIndirect && FixedBufferElements.IsLocation(states[state + top]))
                {
                    int location = states[state + top];
                    int receiverType = frame[0], valueType = IsValueLocation(receiverType) ? receiverType - ValueLocation(0) : receiverType;
                    used = FixedBufferElements.Read(code, used, objects, receiverType, location, Spill(spills, maximum, spillFlags, I32, top),
                        Temporary(temporaries, valueType, spillFlags),
                        Temporary(temporaries, FixedBufferElements.BufferType(objects, valueType, FixedBufferElements.Ordinal(location)), spillFlags),
                        projections, frameShape[7]);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackDepths.IndirectType(operand), top));
                }
                else if (kind == StoreIndirect && FixedBufferElements.IsLocation(states[state + top - 1]))
                {
                    int location = states[state + top - 1];
                    int receiverType = frame[0], valueType = IsValueLocation(receiverType) ? receiverType - ValueLocation(0) : receiverType;
                    used = FixedBufferElements.Write(code, used, objects, receiverType, location, Spill(spills, maximum, spillFlags, I32, top - 1),
                        Spill(spills, maximum, spillFlags, states[state + top], top), Temporary(temporaries, valueType, spillFlags),
                        Temporary(temporaries, FixedBufferElements.BufferType(objects, valueType, FixedBufferElements.Ordinal(location)), spillFlags),
                        projections, frameShape[7]);
                }
                else if (kind == LoadIndirect)
                {
                    int type = states[state + top];
                    int address = Spill(spills, maximum, spillFlags, type, top);
                    bool packed = IsPacked16ReadLocation(type);
                    // Lane C3b (#232): a StaticByteLocation too, since GetReference of a native byte span is one (the
                    // current culture's IcuLocaleData.SearchCultureName compares a stackalloc'd name byte by byte).
                    bool nativeBytes = frameShape[25] != 0 &&
                        (type == WritableByteLocation || type == StaticByteLocation || type == Int32Location);
                    if (frameShape[25] != 0 && packed)
                        used = NativeCharacterViewWasm.ReadLocation(code, used, address);
                    else if (nativeBytes)
                    {
                        // #273: a null owner is a native byte or Int32 view's location (NumberBuffer digits,
                        // NumberToStringFormat's stackalloc int[4]).
                        bool ints = type == Int32Location;
                        used = NativeCharacterViewWasm.OpenByteLocation(code, used, address, I32);
                        used = LinearMemoryWasm.Load(code, used, ints ? 0x4a : 0x47); // ldind.i4 or ldind.u1
                        code[used++] = 0x05;
                        used = ValueFieldProjectionWasm.Read(code, used, frameShape[7], address, ints ? Ints : Bytes, type, projections);
                        code[used++] = 0x0b;
                    }
                    else if (packed || type == BooleanLocation || type == StaticByteLocation || type == WritableByteLocation ||
                        type == Int32Location || type == Int64Location || type == NativeIntLocation ||
                        type == SingleLocation || type == DoubleLocation)
                    {
                        int vector = type == NativeIntLocation ? NativeVector : type == SingleLocation ? Singles :
                            type == DoubleLocation ? Doubles :
                            type == Int32Location ? Ints : type == Int64Location ? Longs : packed ? Chars : Bytes;
                        if (packed) used = GuardNull(code, used, address);
                        used = ValueFieldProjectionWasm.Read(code, used, frameShape[7], address, vector, type, projections);
                    }
                    else
                    {
                        used = LinearMemoryWasm.GuardNull(code, used, address);
                        used = Local(code, used, 0x20, address);
                        used = LinearMemoryWasm.Load(code, used, operand);
                    }
                    if (type == Int16Location) code[used++] = 0xc1; // i32.extend16_s
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackDepths.IndirectType(operand), top));
                }
                else if (kind == StoreIndirect)
                {
                    // CLI order: the address and the value are both evaluated, then the
                    // store raises NullReferenceException for address 0.
                    int type = states[state + top - 1], value = states[state + top];
                    int address = Spill(spills, maximum, spillFlags, type, top - 1);
                    int source = Spill(spills, maximum, spillFlags, value, top);
                    if (frameShape[25] != 0 && IsPacked16Location(type))
                        used = NativeCharacterViewWasm.WriteLocation(code, used, address, source);
                    else if (frameShape[25] != 0 && (type == WritableByteLocation || type == Int32Location))
                        used = StoreNarrowCell(code, used, true, frameShape[7], address, source, type, projections);
                    else if (IsPacked16Location(type) || type == BooleanLocation || type == WritableByteLocation ||
                        type == Int32Location || type == Int64Location || type == NativeIntLocation ||
                        type == SingleLocation || type == DoubleLocation)
                    {
                        int vector = type == NativeIntLocation ? NativeVector : type == SingleLocation ? Singles :
                            type == DoubleLocation ? Doubles :
                            type == Int32Location ? Ints : type == Int64Location ? Longs : IsPacked16Location(type) ? Chars : Bytes;
                        // The CLI's F stack type holds either width; stind.r4 rounds to float32 and stind.r8
                        // widens exactly, as the linear-memory path below does. The converted value uses this
                        // depth's slot of the cell's own width, which nothing else holds here.
                        int width = type == SingleLocation ? F32 : type == DoubleLocation ? F64 : value;
                        if (width != value)
                        {
                            int converted = Spill(spills, maximum, spillFlags, width, top);
                            used = Local(code, used, 0x20, source);
                            code[used++] = width == F32 ? (byte)0xb6 : (byte)0xbb; // f32.demote_f64 or f64.promote_f32
                            used = Local(code, used, 0x21, converted);
                            source = converted;
                        }
                        if (IsPacked16Location(type)) used = GuardNull(code, used, address);
                        used = ValueFieldProjectionWasm.Write(code, used, frameShape[7], address, source, vector, type, projections);
                    }
                    else
                    {
                        used = LinearMemoryWasm.GuardNull(code, used, address);
                        used = Local(code, used, 0x20, address);
                        used = Local(code, used, 0x20, source);
                        if (operand == 0x56 && value == F64) code[used++] = 0xb6; // f32.demote_f64
                        if (operand == 0x57 && value == F32) code[used++] = 0xbb; // f64.promote_f32
                        used = LinearMemoryWasm.Store(code, used, operand);
                    }
                }
                else if (kind == StaticInt32)
                {
                    used = TypeInitializerWasm.Trigger(code, used, fieldInitializers, operand, hostImports);
                    used = StaticInt32Wasm.Emit(code, used, records[slot + 3], operand,
                        Spill(spills, maximum, spillFlags, StaticInt32Wasm.StackType(records[slot + 3]),
                            StaticInt32Wasm.Action(records[slot + 3]) == StaticInt32Wasm.Write ? top : depth));
                }
                else if (kind == StaticReference)
                {
                    used = TypeInitializerWasm.Trigger(code, used, fieldInitializers, operand, hostImports);
                    used = StaticReferenceWasm.Emit(code, used, records, slot, objects,
                        depth == 0 ? NullValue : states[state + top], depth, spills, maximum, spillFlags);
                }
                else if (kind == StaticValue)
                {
                    used = TypeInitializerWasm.Trigger(code, used, fieldInitializers, operand, hostImports);
                    used = StaticValueWasm.Emit(code, used, records, slot,
                        depth == 0 ? NullValue : states[state + top], depth, spills, maximum, spillFlags);
                }
                else if (kind == LoadStaticRvaPointer)
                {
                    used = NativeStaticWasm.LoadData(code, used, staticRegion, staticPages, operand,
                        records[slot + Width + 2], records[slot + Width + 1], records[slot + 3], staticAddress);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, depth));
                }
                else if (kind == StaticFieldAddress || kind == LoadNativeStatic || kind == StoreNativeStatic)
                {
                    int type = records[slot + 3];
                    int plan = records[slot + Width + 1], offset = records[slot + Width + 2];
                    used = TypeInitializerWasm.Trigger(code, used, fieldInitializers, operand, hostImports);
                    used = NativeStaticWasm.Address(code, used, staticRegion, staticPages, offset, staticAddress);
                    if (kind == StaticFieldAddress)
                    {
                        used = Local(code, used, 0x20, staticAddress);
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, depth));
                    }
                    else if (kind == LoadNativeStatic)
                    {
                        used = plan == NativeStaticWasm.PointerWordPlan ?
                            LinearMemoryWasm.Load(code, Local(code, used, 0x20, staticAddress), 0x4d) :
                            NativeAggregates.Load(code, used, nativePlans, plan, staticAddress, 0);
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, type, depth));
                    }
                    else if (plan == NativeStaticWasm.PointerWordPlan)
                    {
                        used = Local(code, used, 0x20, staticAddress);
                        used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, states[state + top], top));
                        used = LinearMemoryWasm.Store(code, used, 0xdf);
                    }
                    else
                    {
                        int value = Spill(spills, maximum, spillFlags, type, top);
                        if (states[state + top] == NullValue) used = ValueFieldsWasm.Clear(code, used, type, value);
                        used = ValueFieldsWasm.Materialize(code, used, type, value);
                        used = Local(code, used, 0x21, value);
                        used = NativeAggregates.Store(code, used, nativePlans, objects, plan, staticAddress, 0,
                            value, spills, maximum, spillFlags, top);
                    }
                }
                else if (kind == LoadStaticField)
                {
                    used = TypeInitializerWasm.Trigger(code, used, fieldInitializers, operand, hostImports);
                    code[used++] = 0x23; // global.get
                    used = WasmBinary.Unsigned(code, used, operand);
                    int storage = StackType(records[slot + 3]);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, storage, depth));
                }
                else if (kind == StoreStaticField)
                {
                    int storage = records[slot + 3], source = states[state + top];
                    used = LoadOperand(code, used, Spill(spills, maximum, spillFlags, source, top), source, storage);
                    // Globals have full-width Wasm value types. Normalize CLI
                    // byte and short assignments before persisting them.
                    used = NormalizeSlot(code, used, storage);
                    // CLI order: the right-hand side, then the initializer, then the write.
                    used = TypeInitializerWasm.Trigger(code, used, fieldInitializers, operand, hostImports);
                    code[used++] = 0x24; // global.set
                    used = WasmBinary.Unsigned(code, used, operand);
                }
                else if (kind == TakeValueFieldAddress)
                {
                    int descriptor = records[slot + 3], storage = FieldAccess.Storage(descriptor);
                    int reference = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = GuardNull(code, used, reference);
                    used = ManagedValueLocationWasm.Take(code, used, FieldAccess.Owner(descriptor), reference, operand, rootLayout);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, ValueLocation(storage), top));
                }
                else if (kind == GetReferenceField || kind == SetReferenceField || kind == TakeReferenceFieldAddress)
                {
                    int position = kind == SetReferenceField ? top - 1 : top;
                    int receiver = Spill(spills, maximum, spillFlags, states[state + position], position);
                    int source = states[state + top];
                    int value = Spill(spills, maximum, spillFlags, source, top);
                    int descriptor = records[slot + 3], vector = records[slot + BranchIl.Width + 2];
                    int resultType = FieldAccess.Storage(descriptor);
                    if (kind == TakeReferenceFieldAddress) resultType = LocationFromIdentity(objects, resultType);
                    int destination = Spill(spills, maximum, spillFlags, resultType, top);
                    used = ReferenceFieldWasm.Emit(code, used, kind, descriptor, operand, vector, receiver, source, value, destination, resultType);
                }
                else if (kind == LoadStructWord)
                {
                    // #232 (G1b): an Int32 word of argument `operand`'s struct (StructWordReads), read now.
                    int argumentType = frame[operand];
                    bool located = IsValueLocation(argumentType);
                    int type = located ? argumentType - ValueLocation(0) : argumentType;
                    int value = Temporary(temporaries, type, spillFlags);
                    used = located ? ManagedValueLocationWasm.ReadLocation(code, used, operand, type, projections, frameShape[7])
                        : Local(code, used, 0x20, operand);
                    used = Local(code, used, 0x21, value);
                    used = Local(code, ValueFieldsWasm.Materialize(code, used, type, value), 0x21, value);
                    used = StructWordWasm.Read(code, used, objects, nativePlans, records[slot + 3] >> 8, records[slot + 3] & 0xff, value);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, depth));
                }
                else if (kind == FixedElementAddress)
                {
                    // #232 (G1b): the element location is its byte offset, in the I32 bank at this depth.
                    int offsetType = states[state + top];
                    if (offsetType != I32)
                    {
                        used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, offsetType, top));
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, I32, top));
                    }
                }
                else if (kind == WriteUnalignedBytes)
                {
                    used = NativeCharacterViewWasm.WriteUnalignedBytes(code, used, frameShape[25] != 0,
                        Spill(spills, maximum, spillFlags, WritableByteLocation, top - 1), Spill(spills, maximum, spillFlags, I32, top),
                        records[slot + 3]);
                }
                else if (kind == LoadConstructorAddress)
                {
                    // The verifier owns the address. The i32 placeholder is never dereferenced.
                    used = Const(code, used, 0);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, ConstructorAddress, depth));
                }
                else if ((kind == GetField || fieldStore || kind == FieldAddress) &&
                    records.Length > slot + 2 * BranchIl.Width + 3 && records[slot + 2 * BranchIl.Width + 2] != 0 &&
                    IsNativeInteger(states[state + (fieldStore ? top - 1 : top)]))
                {
                    // Stage 143 (decision 0071): p->F in memory 0. The field offset is the memarg offset.
                    int offset = records[slot + 2 * BranchIl.Width + 2] - 1, load = records[slot + 2 * BranchIl.Width + 3];
                    int receiver = fieldStore ? top - 1 : top;
                    int address = Spill(spills, maximum, spillFlags, Native, receiver);
                    if (kind == FieldAddress)
                    {
                        // &p->F does not dereference p: plain address arithmetic, as on the CLR.
                        used = Local(code, used, 0x20, address);
                        used = Const(code, used, offset);
                        code[used++] = 0x6a;
                        used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, Native, top));
                    }
                    else if (load < 0)
                    {
                        // #356: a nested struct field (plan -load) is read or written whole at
                        // p + offset, one memory access per stored field, as LoadObject/StoreObject do.
                        int storage = FieldAccess.Storage(records[slot + 3]);
                        used = LinearMemoryWasm.GuardNull(code, used, address);
                        if (kind == GetField)
                        {
                            used = NativeAggregates.Load(code, used, nativePlans, -load, address, offset);
                            used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(storage), top));
                        }
                        else
                        {
                            int value = Spill(spills, maximum, spillFlags, storage, top);
                            if (states[state + top] == NullValue) used = ValueFieldsWasm.Clear(code, used, storage, value);
                            used = ValueFieldsWasm.Materialize(code, used, storage, value);
                            used = Local(code, used, 0x21, value);
                            used = NativeAggregates.Store(code, used, nativePlans, objects, -load, address, offset,
                                value, spills, maximum, spillFlags, top);
                        }
                    }
                    else
                    {
                        used = LinearMemoryWasm.GuardNull(code, used, address);
                        used = Local(code, used, 0x20, address);
                        if (kind == GetField)
                        {
                            used = LinearMemoryWasm.Load(code, used, load, offset);
                            used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackDepths.IndirectType(load), top));
                        }
                        else
                        {
                            int value = states[state + top];
                            used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, value, top));
                            used = LinearMemoryWasm.Store(code, used, StoreFor(load), offset);
                        }
                    }
                }
                else if (kind == TakeProjectedFieldAddress)
                {
                    int descriptor = records[slot + 3], owner = FieldAccess.Owner(descriptor);
                    int location = ValueFieldProjections.DecodeLocation(objects, FieldAccess.Storage(descriptor));
                    int source = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = ValueFieldProjectionWasm.Take(code, used, source, owner, operand, location, IsValueType(objects, owner), rootLayout);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, location, top));
                }
                else if (kind == ClearInteriorField)
                    used = ValueFieldsWasm.ClearAtLocation(code, used, objects, operand, FieldAccess.Owner(records[slot + 3]),
                        Spill(spills, maximum, spillFlags, states[state + top], top),
                        Temporary(temporaries, FieldAccess.Owner(records[slot + 3]), spillFlags),
                        states[state + top] == ConstructorAddress, projections, frameShape[7]);
                else if ((kind == GetField || kind == SetField) &&
                    FlatInlineArrays.IsLocation(states[state + (kind == GetField ? top : top - 1)]))
                {
                    // Decision 0105: E field `operand` of a flat inline-array element.
                    int receiver = kind == GetField ? top : top - 1;
                    int flatField = FlatInlineArrays.Field(records), storage = FieldAccess.Storage(records[slot + 3]);
                    int baseIndex = Spill(spills, maximum, spillFlags, states[state + receiver], receiver);
                    used = FlatInlineArrays.EmitAccess(code, used, objects, frame[0], flatField, operand, baseIndex,
                        kind == SetField ? Spill(spills, maximum, spillFlags, states[state + top], top) : -1, kind == SetField, storage);
                    if (kind == GetField) used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(storage), top));
                }
                else if (kind == FlatIndex)
                    used = FlatInlineArrays.EmitIndex(code, used, objects, frame[0], operand, records[slot + 3] & 0xffff,
                        Spill(spills, maximum, spillFlags, I32, top),
                        Spill(spills, maximum, spillFlags, FlatInlineArrays.Location(FlatInlineArrays.IndexElement(records[slot + 3])), top));
                else if (kind == GetField || kind == SetField)
                {
                    int descriptor = records[slot + 3];
                    int type = FieldAccess.Owner(descriptor);
                    int storage = FieldAccess.Storage(descriptor);
                    int address = kind == GetField ? top : top - 1;
                    int reference = states[state + address] == ConstructorAddress ? 0 :
                        Spill(spills, maximum, spillFlags, states[state + address], address);
                    if (IsValueLocation(states[state + address]) && kind == SetField && IsExplicitValue(objects, type))
                    {
                        used = GuardNull(code, used, reference);
                        used = ExplicitValueWasm.UpdateAtLocation(code, used, objects, type, reference,
                            Temporary(temporaries, type, spillFlags), operand, storage,
                            Spill(spills, maximum, spillFlags, states[state + top], top), states[state + top], projections, frameShape[7]);
                    }
                    else if (IsValueLocation(states[state + address]) && kind == SetField)
                    {
                        used = GuardNull(code, used, reference);
                        used = ValueFieldsWasm.Update(code, used, objects, type, reference,
                            Temporary(temporaries, type, spillFlags), operand,
                            Spill(spills, maximum, spillFlags, states[state + top], top), states[state + top], true,
                            projections: projections, start: frameShape[7]);
                    }
                    else if (ManagedValueLocationWasm.UsesCell(objects, type, storage))
                    {
                        used = GuardNull(code, used, reference);
                        if (kind == GetField)
                        {
                            used = ManagedValueLocationWasm.Read(code, used, type, reference, operand, storage);
                            used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(storage), top));
                        }
                        else
                        {
                            int source = states[state + top];
                            used = ManagedValueLocationWasm.Write(code, used, type, reference, operand,
                                Spill(spills, maximum, spillFlags, source, top), source, storage, rootLayout);
                        }
                    }
                    else
                    {
                        if (IsValueLocation(states[state + address]))
                        {
                            used = GuardNull(code, used, reference);
                            used = ManagedValueLocationWasm.ReadLocation(code, used, reference, type, projections, frameShape[7]);
                            reference = Temporary(temporaries, type, spillFlags);
                            used = Local(code, used, 0x21, reference);
                        }
                        if (IsValueType(objects, type))
                            used = ValueFieldsWasm.Materialize(code, used, type, reference);
                        else
                        {
                            used = GuardNull(code, used, reference);
                            used = Local(code, used, 0x20, reference);
                        }
                        if (kind == SetField)
                        {
                            int source = states[state + top];
                            used = LoadOperand(code, used, Spill(spills, maximum, spillFlags, source, top), source, storage);
                        }
                        if (UsesPackedExplicitValue(objects, type))
                            used = ExplicitValueWasm.Load(code, used, objects, type, operand, storage, Spill(spills, maximum, spillFlags, I64, top));
                        else if (HasExplicitSlots(objects, type))
                            used = ExplicitValueWasm.LoadSlot(code, used, objects, type, operand, storage, Spill(spills, maximum, spillFlags, I64, top));
                        else
                        {
                            // Packed cells truncate on assignment. The load selects the CLI extension.
                            int instruction = kind == GetField ? FieldAccess.LoadInstruction(storage) : 5;
                            used = Gc(code, used, instruction, type);
                            used = WasmBinary.Unsigned(code, used, operand);
                        }
                        if (kind == GetField) used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, StackType(storage), top));
                    }
                }
                else if (kind == ClearValue)
                {
                    if (frame[operand] == Vector128Word)
                        used = Local(code, Vector128Wasm.Zero(code, used), 0x21, operand);
                    else if (frameCells[operand] < 0)
                        used = NativeAggregates.Clear(code, used, nativePlans, -frameCells[operand], cellLocals[operand]);
                    else if (IsValueLocation(frameCells[operand]))
                        used = ManagedValueLocationWasm.ClearFrameCell(code, used, cellLocals[operand]);
                    else if (inlineLocations[operand] != 0)
                        used = InlineObjectStorageWasm.Clear(code, used, inlineLocations[operand], operand, FieldCount(objects, frame[operand]));
                    else if (frame[operand] == PeLibrary.RuntimeTypeMetadata.Handle ||
                        IsObjectReference(frame[operand]) && !IsValueType(objects, frame[operand]))
                    {
                        if (frameCells[operand] != 0)
                        {
                            used = Local(code, used, 0x20, cellLocals[operand]);
                            used = Const(code, used, 0);
                        }
                        code[used++] = 0xd0;
                        code[used++] = StackSpillWasm.NullRef;
                        used = frameCells[operand] != 0 ? Gc(code, used, 0x0e, frameCells[operand]) :
                            Local(code, used, 0x21, operand);
                    }
                    else used = ValueFieldsWasm.Clear(code, used, frame[operand], operand);
                }
                else if (kind == UpdateNestedConstructorField)
                {
                    int source = states[state + top], descriptor = records[slot + 3];
                    used = NestedConstructorFields.Emit(code, used, objects, frame[0], records[slot + Width + 1],
                        FieldAccess.Owner(descriptor), operand, FieldAccess.Storage(descriptor),
                        Spill(spills, maximum, spillFlags, source, top), source, temporaries, spillFlags);
                }
                else if (kind == UpdateValue || kind == UpdateConstructorField)
                {
                    int descriptor = records[slot + 3];
                    int type = FieldAccess.Owner(descriptor);
                    int local = kind == UpdateConstructorField ? 0 : records[slot + BranchIl.Width + 1] - 1;
                    int source = states[state + top];
                    int replacement = Spill(spills, maximum, spillFlags, source, top);
                    if (inlineLocations[local] != 0)
                        used = InlineObjectStorageWasm.Set(code, used, inlineLocations[local], local, operand, replacement);
                    else if (IsExplicitValue(objects, type) && (IsValueLocation(frameCells[local]) || IsValueLocation(frame[local])))
                        // Stage 862: an explicit-layout local whose address escaped lives in a frame cell (or is a `ref` argument).
                        used = ExplicitValueWasm.UpdateAtLocation(code, used, objects, type,
                            IsValueLocation(frameCells[local]) ? cellLocals[local] : local, Temporary(temporaries, type, spillFlags),
                            operand, FieldAccess.Storage(descriptor), replacement, source, projections, frameShape[7]);
                    else if (UsesPackedExplicitValue(objects, type))
                        used = ExplicitValueWasm.Update(code, used, objects, type, local, operand, FieldAccess.Storage(descriptor), replacement, source);
                    else if (HasExplicitSlots(objects, type))
                        used = ExplicitValueWasm.UpdateSlot(code, used, objects, type, local, Temporary(temporaries, type, spillFlags),
                            operand, FieldAccess.Storage(descriptor), replacement, source);
                    else
                    {
                        bool frameCell = IsValueLocation(frameCells[local]);
                        used = ValueFieldsWasm.Update(code, used, objects, type, frameCell ? cellLocals[local] : local,
                            Temporary(temporaries, type, spillFlags), operand, replacement, source,
                            frameCell || IsValueLocation(frame[local]), projections: projections, start: frameShape[7]);
                    }
                }
                else if (kind == NewArray || kind == InitializedArray)
                {
                    int length = Spill(spills, maximum, spillFlags, states[state + top], top);
                    if (kind == InitializedArray)
                        used = Const(code, used, records[slot + 3]);
                    else
                    {
                        // Wasm allocation interprets its length as unsigned. The CLI
                        // raises overflow for a negative length before allocation.
                        used = Local(code, used, 0x20, length);
                        used = Const(code, used, 0);
                        code[used++] = 0x48; // i32.lt_s
                        used = ExceptionTagsWasm.ThrowIf(code, used);
                    }
                    used = Local(code, used, 0x20, length);
                    int element = records[slot + BranchIl.Width + 1];
                    // The exact CLR type belongs to the allocation. Existing typed
                    // array instructions and spills consume its storage supertype.
                    code[used++] = 0xfb;
                    code[used++] = kind == NewArray ? (byte)7 : (byte)9; // default or passive data
                    used = element == 0 ? WasmBinary.Unsigned(code, used, WasmBinary.HeapType(operand)) :
                        primitiveArrays.WriteHeap(code, used, frameShape[7], element);
                    if (kind == InitializedArray) code[used++] = 0; // shared data segment index
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, operand, top));
                }
                else if (kind == ArrayLength && ArrayValues.IsMember(operand))
                {
                    int reference = Spill(spills, maximum, spillFlags, states[state + top], top);
                    // Null first (callvirt), then the rank-2 guard (decision 0218 amendment).
                    used = GuardNull(code, used, reference);
                    used = Local(code, used, 0x20, reference);
                    code[used++] = 0x10;
                    used = WasmIndexFixups.Write(code, used, frameShape[7], reflection.ArrayValueGuardFixups);
                    used = ArrayValues.Emit(code, used, operand, reference, Spill(spills, maximum, spillFlags, I32, top));
                }
                else if (kind == ArrayLength)
                {
                    int reference = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = GuardNull(code, used, reference);
                    used = Local(code, used, 0x20, reference);
                    code[used++] = 0xfb;
                    code[used++] = 0x0f;
                    int resultType = operand == I32 ? I32 : Native;
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, resultType, top));
                }
                else if ((kind == ArrayGet || kind == ArraySet) && records[slot + 3] != 0)
                {
                    used = ValueArrayWasm.EmitAccess(code, used, kind == ArrayGet, operand, records[slot + 3], state, top, states,
                        spills, maximum, spillFlags, objects, rootLayout);
                }
                else if (kind == ArrayGet)
                {
                    int array = operand == 0x9a ? states[state + top - 1] : ArrayLoadType(operand);
                    int reference = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    int index = Spill(spills, maximum, spillFlags, states[state + top], top);
                    used = GuardNull(code, used, reference);
                    used = GuardArrayIndex(code, used, reference, index, false);
                    used = Local(code, used, 0x20, reference);
                    used = Local(code, used, 0x20, index);
                    // The opcode selects the extension of packed cells. Full-
                    // width integer and floating arrays use plain array.get.
                    int instruction = array != Bytes && array != Chars ? 0x0b :
                        operand == 0x90 || operand == 0x92 ? 0x0c : 0x0d;
                    int value = operand == 0x9a ? ArrayElement(objects, array) : ArrayValueType(array);
                    if (IsEnumArray(objects, states[state + top - 1])) array = states[state + top - 1];
                    used = Gc(code, used, instruction, array);
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, value, top - 1));
                }
                else if (kind == ArraySet)
                {
                    int array = operand == 0xa2 ? states[state + top - 2] : ArrayStoreType(operand);
                    int reference = Spill(spills, maximum, spillFlags, states[state + top - 2], top - 2);
                    int index = Spill(spills, maximum, spillFlags, states[state + top - 1], top - 1);
                    used = GuardNull(code, used, reference);
                    used = GuardArrayIndex(code, used, reference, index, false);
                    used = Local(code, used, 0x20, reference);
                    used = Local(code, used, 0x20, index);
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, states[state + top], top));
                    if (IsEnumArray(objects, states[state + top - 2])) array = states[state + top - 2];
                    used = Gc(code, used, 0x0e, array);
                }

                if (fieldCell)
                {
                    // [value] -> [(new packed i16 vector [value], 0)]: a cell only this call's receiver sees.
                    int cellLocation = FieldCellLocation(FieldAccess.Storage(records[slot + 3]));
                    used = Local(code, used, 0x20, Spill(spills, maximum, spillFlags, I32, top));
                    used = Gc(code, used, 8, Chars); // array.new_fixed
                    code[used++] = 1;
                    used = Const(code, used, 0);
                    used = Gc(code, used, 0, ObjectLocation); // struct.new
                    used = Local(code, used, 0x21, Spill(spills, maximum, spillFlags, cellLocation, top));
                }

                if (tracked != 0) used = RootStackWasm.Leave(code, used, rootCount, rootFrame);

                if (kind == Return)
                {
                    // Every live array pin is copied back before the frame returns.
                    if (arrayPins != null)
                        for (int site = 0; site < arrayPins.Length / 4; site++)
                            used = PinnedArraysWasm.Unpin(code, used, arrayPins, site, pinScratch, true);
                    if (scopedValuePin >= 0)
                        used = ScopedValuePinWasm.CopyBack(code, used, nativePlans, records[scopedValuePin + 3],
                            LocatedValue(frame[0]), records[scopedValuePin + 1], projections, frameShape[7]);
                    // A value constructor's IL ret has an empty stack. Its Wasm
                    // result is the receiver's final aggregate.
                    if (valueConstructor) used = Local(code, used, 0x20, 0);
                    else if (result != Void)
                    {
                        int source = states[state + top];
                        used = LoadOperand(code, used, Spill(spills, maximum, spillFlags, source, top), source, result);
                        used = NormalizeSlot(code, used, result);
                    }
                    if (guard >= 0) used = TypeInitializerWasm.Complete(code, used, guard, activeInitializers);
                    if (pins >= 0) used = PinRegistryWasm.Release(code, used, pins, pinFrame);
                    if (stackPointer >= 0) used = StackAllocationWasm.Release(code, used, stackPointer, stackLimit, stackFrame);
                    code[used++] = 0x0f;
                }
                else if (kind == ThrowNull)
                {
                    int thrown = states[state + top];
                    if (thrown == NullValue)
                        used = ExceptionTagsWasm.Throw(code, used, ExceptionTagsWasm.NullTag);
                    else
                    {
                        // CLR throw of a null managed reference raises NullReferenceException.
                        // A non-null object travels on the object tag with its own reference.
                        int source = Spill(spills, maximum, spillFlags, thrown, top);
                        used = Local(code, used, 0x20, source);
                        code[used++] = 0xd1; // ref.is_null
                        used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.NullTag);
                        used = ExceptionDispatchWasm.ThrowObject(code, used, source);
                    }
                }
                else if (kind == ThrowFrameworkArgument)
                {
                    if (operand == PlatformExceptionThrows.Trap) code[used++] = 0x00; // unreachable (decision 0104)
                    else if (PlatformExceptionThrows.IsInstructionTrap(operand))
                    {
                        // Decision 0221: name the instruction trap for the host, then trap.
                        used = Const(code, used, records[slot + 3] >> 1);
                        code[used++] = 0x24; // global.set "\0trapMethod"
                        used = WasmBinary.Unsigned(code, used, -2 - operand);
                        code[used++] = 0x00; // unreachable
                    }
                    else used = ExceptionTagsWasm.Throw(code, used, operand);
                }
                else if (kind == Rethrow)
                    used = ExceptionDispatchWasm.ReraiseCaught(code, used, pcLocal + 2 + operand, objectBase + 1 + operand);
                else
                {
                    if (hasNull || outgoingReferences.Length != 0)
                        used = StackSpillWasm.Transfer(code, used, records, pc, depths, states,
                            outgoingNulls, outgoingReferences, maximum, spills, spillFlags);
                    if (kind == Conditional)
                    {
                        int comparison = records[slot + 3];
                        used = Const(code, used, operand);
                        used = Const(code, used, next);
                        int type = states[state + top];
                        bool compares = IsComparison(comparison);
                        int leftType = compares ? states[state + top - 1] : type;
                        if (type == NullPointer || leftType == NullPointer)
                            used = Const(code, used, comparison == 0x45 || comparison == 0x46 ? 1 : 0);
                        else
                        {
                            int width = compares && IsFloat(type) ? FloatWidth(leftType, type) : type;
                            if (compares)
                                used = NumericLocal(code, used, Spill(spills, maximum, spillFlags, leftType, top - 1), leftType, width);
                            used = NumericLocal(code, used, Spill(spills, maximum, spillFlags, type, top), type, width);
                            if (IsFloat(width)) used = FloatWasm.Binary(code, used, comparison, width);
                            else if (type == NullValue || IsReference(type))
                            {
                                code[used++] = compares ? (byte)0xd3 : (byte)0xd1; // ref.eq or ref.is_null
                                if (comparison == 0 || comparison == 0x47) code[used++] = 0x45;
                            }
                            else if (compares) code[used++] = NumericOpcode(comparison, type);
                            else if (type == I64)
                            {
                                code[used++] = 0x50; // i64.eqz produces the i32 select condition
                                if (comparison == 0) code[used++] = 0x45;
                            }
                            else if (comparison != 0) code[used++] = 0x45;
                        }
                        code[used++] = 0x1b;
                    }
                    else if (kind == Switch)
                        used = SwitchDispatch(code, used, records, operand, records[slot + 3], next, spills + top);
                    else if (kind == EndFinally)
                        used = FinallyWasm.Finish(code, used, pcLocal + 2 + operand, objectBase + 1 + operand, continuationBase + operand);
                    else if (kind == Leave && continuations != 0)
                        used = FinallyWasm.Leave(code, used, pc, operand, pcLocal, continuationBase, objectBase, catchRegion);
                    else
                    {
                        int successor = kind == Branch || kind == Leave ? operand : next;
                        used = Const(code, used, successor);
                        // States are tested in pc order. When the constant successor is the
                        // next emitted state, its test follows this one directly, so control
                        // falls through instead of re-entering the dispatch loop. pcLocal is
                        // still written, so exception dispatch observes the same state.
                        fallsThrough = successor == NextEmitted(depths, pc);
                    }
                    used = Local(code, used, 0x21, pcLocal);
                    if (!fallsThrough)
                    {
                        code[used++] = 0x0c;
                        used = WasmBinary.Unsigned(code, used, loopDepth);
                    }
                }
                code[used++] = 0x0b; // the state's block
            }
            code[used++] = 0x0b; // the default block
            code[used++] = 0;
            if (catchRegion.Length != 0)
            {
                var fixedObjects = new int[2 * ExceptionDispatchWasm.FixedObjectCount];
                for (int i = 0; i < fixedObjects.Length; i += 2)
                {
                    int function = frameShape[ExceptionDispatchWasm.FrameSlot + i];
                    fixedObjects[i] = function < 0 ? -1 : hostImports + function;
                    fixedObjects[i + 1] = frameShape[ExceptionDispatchWasm.FrameSlot + i + 1];
                }
                used = ExceptionDispatchWasm.End(code, used, pcLocal, catchRegion, exceptionLocals > 1, objectBase,
                    spills, maximum, spillFlags, fixedObjects, filters, tracksRoots ? rootCount : -1, rootFrame);
            }
            code[used++] = 0x0b;
            code[used++] = 0;
            if (tracksRoots || stackPointer >= 0 || arrayPins != null)
            {
                code[used++] = 0x0b; // end try_table
                code[used++] = 0x00;
                code[used++] = 0x0b; // the caught exnref is on the stack
                // An exception leaving the frame: every live array pin is copied back first.
                if (arrayPins != null)
                    for (int site = 0; site < arrayPins.Length / 4; site++)
                        used = PinnedArraysWasm.Unpin(code, used, arrayPins, site, pinScratch, true);
                if (tracksRoots) used = RootStackWasm.Leave(code, used, rootCount, rootFrame);
                if (pins >= 0) used = PinRegistryWasm.Release(code, used, pins, pinFrame);
                if (stackPointer >= 0) used = StackAllocationWasm.Release(code, used, stackPointer, stackLimit, stackFrame);
                code[used++] = 0x0a; // throw_ref
            }
            // Restore the frame before the initializer guard wraps the exception or traps.
            if (guard >= 0) used = TypeInitializerWasm.End(code, used, guard, epoch, activeInitializers,
                tracksRoots ? rootCount : -1, failure);
            code[used++] = 0x0b;
            return used;
        }

        // Stage 814: scratch locals per joined struct pin (address, saved stack pointer, copy scratch).
        private const int JoinedValueLocals = 3;

        // The most JoinPinnedValue records naming one call.
        private static int MaxJoinedValues(int[] records)
        {
            int most = 0;
            for (int call = 0; call < records.Length; call += Width)
                if (records[call] == CallPinnedValueNative && JoinedValues(records, call).Length > most) most = JoinedValues(records, call).Length;
            return most;
        }

        // The `position | plan << 5` of every JoinPinnedValue naming the call at record `call`, in record order.
        private static int[] JoinedValues(int[] records, int call)
        {
            int count = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
                if (records[slot] == JoinPinnedValue && records[slot + 1] == call / Width) count++;
            var joined = new int[count];
            count = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
                if (records[slot] == JoinPinnedValue && records[slot + 1] == call / Width) joined[count++] = records[slot + 3];
            return joined;
        }

        private static int InvokeCharacterSpanCallback(byte[] code, int used, int callback, int span, int state)
        {
            used = GuardNull(code, used, callback);
            used = Local(code, used, 0x20, callback);
            used = Gc(code, used, 2, CharacterSpanCallback);
            code[used++] = 0; // target
            used = Local(code, used, 0x20, span);
            used = Local(code, used, 0x20, state);
            used = Local(code, used, 0x20, callback);
            used = Gc(code, used, 2, CharacterSpanCallback);
            code[used++] = 1; // callable
            used = CastThunk(code, used, WasmBinary.CharacterSpanThunkType);
            code[used++] = 0x14; // call_ref
            return WasmBinary.Unsigned(code, used, WasmBinary.CharacterSpanThunkType);
        }

        private static int SwitchDispatch(byte[] code, int used, int[] records, int table, int count,
            int fallthrough, int selector)
        {
            // The outer block yields the next IL offset. The inner empty blocks
            // give br_table a label for each case and the default in CLI order.
            code[used++] = 0x02; // block
            code[used++] = 0x7f; // i32 result
            for (int i = 0; i <= count; i++)
            {
                code[used++] = 0x02;
                code[used++] = 0x40; // void
            }
            used = Local(code, used, 0x20, selector);
            code[used++] = 0x0e; // br_table interprets the selector as unsigned
            used = WasmBinary.Unsigned(code, used, count);
            for (int i = 0; i <= count; i++)
                used = WasmBinary.Unsigned(code, used, i);

            for (int i = 0; i < count; i++)
            {
                code[used++] = 0x0b; // end the block selected by case i
                used = Const(code, used, SwitchTarget(records, table, i));
                code[used++] = 0x0c; // branch to the result block
                used = WasmBinary.Unsigned(code, used, count - i);
            }
            code[used++] = 0x0b; // end the default block
            used = Const(code, used, fallthrough);
            code[used++] = 0x0b; // end the result block
            return used;
        }

        private static int NumericLocal(byte[] code, int used, int local, int source, int width)
        {
            used = Local(code, used, 0x20, local);
            if (source == F32 && width == F64) code[used++] = 0xbb;
            return used;
        }

        // stind.* matching a field's ldind.* opcode.
        private static int StoreFor(int load) =>
            load <= 0x47 ? 0x52 : load <= 0x49 ? 0x53 : load <= 0x4b ? 0x54 : load == 0x4c ? 0x55 :
            load == 0x4e ? 0x56 : load == 0x4f ? 0x57 : 0xdf;


        // A by-value native import operand that is a GC struct wrapper (decision 0107), as
        // opposed to a scalar, an enum lowered to its integer, or a pointer.
        private static bool IsNativeWordValue(int[] objects, int type) =>
            type >= FirstClass && IsValueType(objects, type);

        // An in-place span construction's result (on the stack) goes to frame slot `target`, or to `spill` when there is
        // none. A span local in a frame cell (lane C3b, #232: its address went to an `out` span parameter) keeps every
        // store in that cell, so the result passes through the spill into the cell instead of the unused frame local.
        private static int StoreSpanTarget(byte[] code, int used, int target, int spill, int[] frameCells, int[] cellLocals)
        {
            if (target >= 0 && (frameCells == null || frameCells[target] == 0)) return Local(code, used, 0x21, target);
            used = Local(code, used, 0x21, spill);
            return target >= 0 ? InlineObjectStorageWasm.Set(code, used, frameCells[target], cellLocals[target], 0, spill) : used;
        }

        // ReadUnaligned<uint|nint|nuint>(ref byte): four little-endian bytes at the location. Lane C3b (#232): with native views
        // in the module, a null owner is a native byte view's location (IcuLocaleData.SearchCultureName's stackalloc'd name
        // compared through SpanHelpers.LoadNUInt), read from linear memory (address 0 throws NullReferenceException), as
        // ldind.u1 through such a location already does. A managed location reads its owner's four bytes.
        private static int ReadFourBytes(byte[] code, int used, int location, bool nativeViews)
        {
            if (!nativeViews) return ManagedLocationWasm.ReadStaticUInt32(code, used, location);
            used = NativeCharacterViewWasm.OpenByteLocation(code, used, location, I32);
            used = LinearMemoryWasm.Load(code, used, 0x4a); // i32.load, any alignment
            code[used++] = 0x05; // else
            used = ManagedLocationWasm.ReadStaticUInt32(code, used, location);
            code[used++] = 0x0b;
            return used;
        }
    }
}
