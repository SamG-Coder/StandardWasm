using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Keep a fixed byref as a traced alias until its synchronous native use.
    // Only a single direct call, with no way to take or store the pointer,
    // can use the temporary UTF-16 buffer. Unproven forms reach the existing
    // located diagnostic at the pinned-local store.
    //
    // Decision 0145: the pointer may instead reach an argument of an ordinary P/Invoke thunk call
    // (`fixed (char* p = &buffer) return __PInvoke(name, p, size);`, Kernel32.GetEnvironmentVariable).
    // The lend happens exactly around that call, so managed code between the pin and the call sees
    // the owner array as the CLR does.
    //
    // Decision 0186: a pinned int32&, int64& or native int& (`fixed (int* p = &value)` in a
    // LibraryImport stub for `out int value`) takes the same thunk-mode path. ScopedScalarPinWasm
    // lends the cell, or the owner array's suffix, around the one P/Invoke call.
    //
    // Decision 0186's struct amendment (lane C2, #329): a pinned valuetype& of a blittable struct
    // (`fixed (MSG* p = &msg)` in a LibraryImport or CsWin32 stub for `ref MSG msg`) takes the same
    // path when it is stored from a managed value cell. ScopedValuePinWasm lends exactly one T per pin;
    // further pins of the same call join it (JoinPinnedValue, Stage 814).
    internal static class ScopedCharacterPins
    {
        // The linked functions a thunk-mode call can name.
        internal sealed class Thunks
        {
            internal readonly BundleImages Bundle;
            internal readonly int[] Owners, Rows, Arities, Offsets, Signatures;
            // The struct amendment's layouts and native aggregate plans; null disables value pins.
            internal readonly int[] Objects;
            internal readonly NativeAggregatePlans Plans;

            internal Thunks(BundleImages bundle, int[] owners, int[] rows, int[] arities, int[] offsets, int[] signatures,
                int[] objects = null, NativeAggregatePlans plans = null)
            {
                Objects = objects;
                Plans = plans;
                Bundle = bundle;
                Owners = owners;
                Rows = rows;
                Arities = arities;
                Offsets = offsets;
                Signatures = signatures;
            }
        }

        internal static bool Lower(int[] records, int[] frame, int[] pinned, int parameters, int locals, int[] clauses, int[] frameCells, NativeImportTable imports, int nativeBase,
            Thunks thunks = null)
        {
            if (clauses.Length != 0) return false;
            bool lowered = false;
            for (int i = 0; i < locals; i++)
            {
                int mode = pinned[i] == PinnedLocals.Character ? CharacterMode : pinned[i] == PinnedLocals.Scalar ? ScalarMode :
                    pinned[i] == PinnedLocals.Value ? ValueMode : -1;
                if (mode < 0) continue;
                if (LowerLocal(records, frame, parameters, parameters + i, clauses, frameCells, imports, nativeBase,
                    thunks, mode)) lowered = true;
            }
            return lowered;
        }

        // Decision 0186: the scalar cells a pinned int32&, int64& or native int& can lend.
        internal static bool IsScalarCell(int location) =>
            location == Int32Location || location == Int64Location || location == NativeIntLocation;

        private const int CharacterMode = 0, ScalarMode = 1, ValueMode = 2;

        private static bool LowerLocal(int[] records, int[] frame, int parameters, int local, int[] clauses, int[] frameCells, NativeImportTable imports, int nativeBase,
            Thunks thunks, int mode)
        {
            bool scalar = mode == ScalarMode, value = mode == ValueMode;
            // The pinned local's managed cell type: char& for decision 0145, else the scalar or
            // value cell of the location it is stored from.
            int cell = mode == CharacterMode ? CharacterLocation : 0;
            if (frameCells[local] != 0) return false;
            var ternaries = new int[4];
            int ternaryCount = 0;
            int start = -1, load = -1, clear = -1, zero = -1, clearConvert = -1;
            int previous = -1, beforePrevious = -1;
            for (int slot = 0; slot < records.Length; slot = Next(records, slot))
            {
                int kind = records[slot];
                if (UsesLocal(kind) && records[slot + 1] == local)
                {
                    if (kind == Load && load < 0)
                        load = slot;
                    else if (kind == Store && start < 0 && previous >= 0 && records[previous] == Load &&
                        (scalar ? IsScalarCell(frame[records[previous + 1]]) :
                            value ? IsValueLocation(frame[records[previous + 1]]) : frame[records[previous + 1]] == CharacterLocation))
                    {
                        start = slot;
                        cell = frame[records[previous + 1]];
                    }
                    else if (kind == Store && clear < 0 && IsUnsignedConversion(records, previous) &&
                        beforePrevious >= 0 && records[beforePrevious] == Constant && records[beforePrevious + 1] == 0)
                    {
                        clear = slot;
                        zero = beforePrevious;
                        clearConvert = previous;
                    }
                    else return false;
                }
                beforePrevious = previous;
                previous = slot;
            }
            if (start < 0 || load <= start) return false;
            int conversion = Next(records, load);
            if (!IsUnsignedConversion(records, conversion)) return false;
            int use = Next(records, conversion), pointer = -1;
            if (use < records.Length && records[use] == Store)
            {
                pointer = records[use + 1];
                if (pointer < parameters || frame[pointer] != Native || frameCells[pointer] != 0) return false;
                int store = use;
                use = -1;
                for (int slot = 0; slot < records.Length; slot = Next(records, slot))
                {
                    if (!UsesLocal(records[slot]) || records[slot + 1] != pointer || slot == store) continue;
                    if (slot <= store || records[slot] != Load || use >= 0) return false;
                    use = slot;
                }
            }
            if (use < 0 || use >= records.Length) return false;
            int token = pointer < 0 ? use : Next(records, use);
            int call = -1, position = -1;
            if (token < records.Length && records[token] == Load && IsNativeInteger(frame[records[token + 1]]))
                call = Next(records, token);
            // A scalar or value pin has no dynamic-export form: only thunk mode below applies.
            if (scalar || value || call < 0 || call >= records.Length || records[call] != CallDynamicNative)
            {
                // Thunk mode: after the pointer, only argument pushes, then a P/Invoke thunk call
                // whose parameter at the pointer's position is a native pointer.
                call = -1;
                if (thunks == null) return false;
                int pushes = 0;
                for (int at = token; at < records.Length; at = Next(records, at))
                {
                    int kind = records[at];
                    // Stage 814: CsWin32's optional pointer argument (`clip.HasValue ? &clipValue : null` in
                    // PInvoke.DrawThemeBackground) is one push: a condition, then two arms of simple pushes.
                    if (kind == Conditional && pushes > 0)
                    {
                        int armEnd = TernaryEnd(records, at);
                        if (armEnd < 0 || ternaryCount == ternaries.Length) return false;
                        ternaries[ternaryCount++] = at;
                        at = armEnd;
                        continue;
                    }
                    // Lane C2 (#329): another frame slot's address (`&gpFont` beside Font.FromLogFont's pinned
                    // LOGFONT) is a distinct cell, so it cannot alias the lent location.
                    if (kind == Load || kind == Constant || kind == WideConstant || kind == FrameAddress ||
                        kind == LoadFrameLocation) pushes++;
                    // Decision 0186: a scalar pin may join a call that an earlier scalar pin of
                    // the same stub already rewrote (GetProcessTimes passes four).
                    else if (kind == Call && records[at + 3] == 0 && records[at + 1] >= 0 &&
                        records[at + 1] < thunks.Arities.Length && thunks.Arities[records[at + 1]] <= pushes)
                    {
                        // Lane C2 (#329): a call that consumes only temporaries above the pointer, such as the
                        // `Marshal.SetLastSystemError(0)` LibraryImport puts between `&wndClass` and __PInvoke
                        // (SystemEvents' User32.RegisterClassW). It runs before the lend begins at the P/Invoke,
                        // so it sees the location as the CLR does; its result, if any, is one more push.
                        int temporaryCall = records[at + 1];
                        pushes -= thunks.Arities[temporaryCall];
                        if (thunks.Signatures[thunks.Offsets[temporaryCall]] != Void) pushes++;
                    }
                    // Lane C2 (#329): Marshal.SetLastSystemError(0) (lowered to Win32Error) between the pointer and
                    // LibraryImport's __PInvoke touches only the thread's last error, never the pinned location.
                    else if (kind == Win32Error)
                    {
                        if (PeLibrary.MarshalErrorMetadata.IsSetter(records[at + 1]))
                        {
                            if (pushes == 0) return false;
                            pushes--;
                        }
                        else pushes++;
                    }
                    else if (kind == Call || scalar && kind == CallPinnedScalarNative || value && kind == CallPinnedValueNative)
                    {
                        call = at;
                        break;
                    }
                    else if (kind != ConvertInteger && kind != Nop) return false;
                }
                if (call < 0 || records[call] == Call && records[call + 3] != 0) return false;
                int function = records[call + 1];
                if (function < 0 || function >= thunks.Arities.Length) return false;
                position = thunks.Arities[function] - 1 - pushes;
                if (position < 0 || (scalar || value) && position >= 31 || thunks.Signatures[thunks.Offsets[function] + 1 + position] != Native ||
                    !IsPlatformInvoke(thunks, function)) return false;
            }
            if (clear >= 0 && clear <= call) return false;
            // The struct's native layout (Stage 143) is the lent block; a struct without one keeps the -2.
            int plan = 0;
            if (value)
            {
                if (thunks.Objects == null || thunks.Plans == null) return false;
                plan = NativeAggregates.Plan(thunks.Bundle, thunks.Objects, LocatedValue(cell), thunks.Plans);
                if (plan <= 0 || NativeAggregates.Size(thunks.Plans.Plans, plan) <= 0 || plan > int.MaxValue >> 5) return false;
            }

            int last = clear >= 0 ? clear : call;
            for (int slot = start; slot <= last; slot = Next(records, slot))
            {
                int kind = records[slot];
                if (InTernary(records, ternaries, ternaryCount, slot)) continue;
                if (kind == Branch || kind == Conditional || kind == Switch || kind == Leave || kind == Return ||
                    ValueOperands.Entry(records, slot / Width, clauses)) return false;
            }

            // Stage 814: a value pin of a call another value pin already rewrote joins it, at its own argument.
            bool join = value && records[call] == CallPinnedValueNative;
            if (join && (position == (records[call + 3] & 31) || JoinedAt(records, call, position))) return false;
            frame[local] = cell;
            records[start + 3] = 0;
            if (pointer >= 0) frame[pointer] = cell;
            if (join)
            {
                records[conversion] = JoinPinnedValue;
                records[conversion + 1] = call / Width;
                records[conversion + 3] = position | plan << 5;
                return true;
            }
            records[conversion] = Nop;
            records[call] = scalar ? CallPinnedScalarNative : value ? CallPinnedValueNative : CallPinnedCharacterNative;
            // Thunk mode keeps the function operand. A scalar call records the set of pinned
            // argument positions as a bit mask; a value call its one position and the plan; a
            // character call records one position + 1.
            if (scalar) records[call + 3] |= 1 << position;
            else if (value) records[call + 3] = position | plan << 5;
            else if (position >= 0) records[call + 3] = position + 1;
            else records[call + 1] = nativeBase + NativeIndirectImports.RegisterScopedUtf16(imports);
            if (clear >= 0)
            {
                records[zero] = Nop;
                records[clear + 3] = 0;
                records[clearConvert] = NullManagedLocation;
                records[clearConvert + 3] = cell;
            }
            return true;
        }

        // Stage 814: for the Conditional at `conditional`, the last record of its second arm when the two arms are
        //   <arm A: simple pushes>; br J;  T: <arm B: simple pushes>;  J: ...
        // with the conditional jumping to T and each arm pushing exactly one value. Else -1.
        private static int TernaryEnd(int[] records, int conditional)
        {
            int target = records[conditional + 1];
            int armA = 0, slot = Next(records, conditional);
            for (; slot < records.Length && records[slot] != Branch; slot = Next(records, slot))
            {
                int delta = SimplePush(records[slot]);
                if (delta < 0) return -1;
                armA += delta;
            }
            if (slot >= records.Length || armA != 1 || Next(records, slot) != target * Width) return -1;
            int join = records[slot + 1], armB = 0, end = -1;
            if (join <= target) return -1;
            for (slot = target * Width; slot < join * Width; slot = Next(records, slot))
            {
                int delta = SimplePush(records[slot]);
                if (delta < 0) return -1;
                armB += delta;
                end = slot;
            }
            return armB == 1 && slot == join * Width ? end : -1;
        }

        // A record an optional-pointer arm may hold: 1 for a simple push, 0 for a conversion, else -1.
        private static int SimplePush(int kind) =>
            kind == Load || kind == Constant || kind == WideConstant || kind == FrameAddress || kind == LoadFrameLocation || kind == NullLiteral ? 1 :
            kind == ConvertInteger || kind == Nop ? 0 : -1;

        // Whether `slot` is a recognized ternary's conditional, its first arm's branch, or either arm's entry.
        private static bool InTernary(int[] records, int[] ternaries, int count, int slot)
        {
            for (int i = 0; i < count; i++)
            {
                int conditional = ternaries[i], target = records[conditional + 1] * Width;
                if (slot == conditional || slot == target) return true;
                int branch = Next(records, conditional);
                while (branch < records.Length && records[branch] != Branch) branch = Next(records, branch);
                if (slot == branch || slot == records[branch + 1] * Width) return true;
            }
            return false;
        }

        // Whether a JoinPinnedValue already names `call`'s argument `position`.
        private static bool JoinedAt(int[] records, int call, int position)
        {
            for (int slot = 0; slot < records.Length; slot += Width)
                if (records[slot] == JoinPinnedValue && records[slot + 1] == call / Width && (records[slot + 3] & 31) == position) return true;
            return false;
        }

        // A static PinvokeImpl method: its thunk passes the pointer straight to the host import.
        // Lane C2 (#329): or CsWin32's SetLastError wrapper, which forwards every argument once to one
        // such method and touches only the last-error state (ScopedValuePins.ForwardingLeaf), or (Stage 895) its plain forwarder.
        private static bool IsPlatformInvoke(Thunks thunks, int function)
        {
            int owner = thunks.Owners[function], row = thunks.Rows[function];
            if (owner < 0 || row <= 0) return false;
            byte[] image = thunks.Bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            int methods = PeLibrary.CompressedTables.FindWithHeaps(image, layout, heaps);
            if (methods < 0) return false;
            int flags = PeLibrary.MethodDefinitions.ReadColumn(image, layout, row, 2);
            if ((flags & 0x2010) == 0x2010) return true; // PinvokeImpl | Static
            return (flags & 0x10) != 0 && ScopedValuePins.ForwardingLeaf(image, layout, heaps, row, methods, thunks.Arities[function],
                plainForwarders: true) > 0;
        }

        private static int Next(int[] records, int slot)
        {
            int next = records[slot + 2] * Width;
            return next > slot ? next : slot + Width;
        }

        private static bool UsesLocal(int kind) =>
            kind == Load || kind == Store || kind == FrameAddress || kind == LoadFrameLocation;

        private static bool IsUnsignedConversion(int[] records, int slot) =>
            slot >= 0 && slot < records.Length && records[slot] == ConvertInteger && records[slot + 1] == 0xe0;
    }
}
