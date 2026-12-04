using PeLibrary;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0186, managed-lend amendment (lane C2, #329, Stage 667): CsWin32's
    //   SendMessage<THwnd, TLParam>(THwnd hWnd, MessageId msg, WPARAM wParam, ref TLParam lParam)
    //   { fixed (void* p = &lParam) return SendMessage(hWnd, msg, wParam, (LPARAM)p); }
    // pins its `ref TLParam` and hands the address, as an LPARAM, to a managed overload. That overload runs
    // managed code (IHandle.Handle, and the native SendMessage's window procedures) before it returns.
    //
    // The stub lends a shadow-stack copy of exactly one TLParam from the pointer load to the return of that
    // managed call, then publishes it back. The lend is exact because of a call-site rule: every call to such a
    // stub must pass `ldloca L` of a value-type local L of the calling frame whose address is taken nowhere else,
    // outside any protected region. Then no managed code running inside the call can reach L except through the
    // LPARAM, which points at the copy. A throw inside the call leaves L unpublished, but no handler of the
    // calling frame can observe it. Every other call site is a located -2, so the stub never runs otherwise.
    internal static class ManagedValueLends
    {
        // The stub's shape over decoded records: [pinned parameter, pinned local, pointer local] or null.
        //   ldarg p; stloc P; ldloc P; conv.u; stloc Q; <argument pushes>; ldloc Q; call f; call M
        // f converts the pointer (one Native argument); M is the managed call that receives it.
        internal static int[] StubShape(int[] records, int[] clauses)
        {
            if (clauses.Length != 0 || records.Length < 7 * Width) return null;
            int at = 0;
            if (records[at] != Load) return null;
            int parameter = records[at + 1];
            at = Next(records, at);
            if (at < 0 || records[at] != Store) return null;
            int pinned = records[at + 1];
            at = Next(records, at);
            if (at < 0 || records[at] != Load || records[at + 1] != pinned) return null;
            at = Next(records, at);
            if (at < 0 || records[at] != ConvertInteger || records[at + 1] != 0xe0) return null;
            at = Next(records, at);
            if (at < 0 || records[at] != Store) return null;
            int pointer = records[at + 1];
            if (pointer == pinned || pointer == parameter) return null;
            // Argument pushes until the pointer's one load.
            for (at = Next(records, at); at >= 0 && at < records.Length; at = Next(records, at))
            {
                int kind = records[at];
                if (kind == Load && records[at + 1] == pointer) break;
                if (kind != Load && kind != Constant && kind != WideConstant) return null;
                if (kind == Load && records[at + 1] == pinned) return null;
            }
            if (at < 0 || at >= records.Length) return null;
            int convert = Next(records, at);
            if (convert < 0 || !IsCall(records[convert])) return null;
            int call = Next(records, convert);
            if (call < 0 || !IsCall(records[call])) return null;
            // Neither local is used again, except P's optional unpin store.
            for (int slot = Next(records, call); slot >= 0 && slot < records.Length; slot = Next(records, slot))
            {
                int kind = records[slot];
                if (kind == Branch || kind == Conditional || kind == Switch || kind == Leave) return null;
                if ((kind == Load || kind == FrameAddress) && (records[slot + 1] == pinned || records[slot + 1] == pointer))
                    return null;
            }
            return new[] { parameter, pinned, pointer };
        }

        private static bool IsCall(int kind) => kind == Call || kind == MemberCall || kind == MethodSpecCall;

        // Callee side, after linking: the pointer load lends the pinned parameter's value cell (LendValueBegin) and
        // the managed call two records later publishes it. Returns true when lowered.
        internal static bool LowerStub(int[] records, int[] frame, int[] pinned, int parameters, int locals, int[] clauses,
            int[] frameCells, ScopedCharacterPins.Thunks thunks)
        {
            if (thunks == null || thunks.Objects == null || thunks.Plans == null || clauses.Length != 0) return false;
            int[] shape = StubShape(records, clauses);
            if (shape == null) return false;
            int parameter = shape[0], pin = shape[1], pointer = shape[2];
            if (pin < parameters || pin - parameters >= locals || parameter >= parameters ||
                frameCells[pin] != 0 || frameCells[pointer] != 0 || pointer < parameters) return false;
            // Stage 813: a pinned Int32, Int64 or native int (SendMessage<TextBoxBase, int>) lends its scalar cell.
            bool scalar = pinned[pin - parameters] == PinnedLocals.Scalar && ScopedCharacterPins.IsScalarCell(frame[parameter]);
            if (!scalar && (pinned[pin - parameters] != PinnedLocals.Value || !IsValueLocation(frame[parameter]))) return false;
            int cell = frame[parameter];
            int plan = scalar ? 0 : NativeAggregates.Plan(thunks.Bundle, thunks.Objects, LocatedValue(cell), thunks.Plans);
            if (!scalar && (plan <= 0 || NativeAggregates.Size(thunks.Plans.Plans, plan) <= 0)) return false;

            int store = Next(records, 0), load = Next(records, store), convert = Next(records, load), save = Next(records, convert);
            int use = Next(records, save);
            while (!(records[use] == Load && records[use + 1] == pointer)) use = Next(records, use);
            int call = Next(records, Next(records, use));
            if (records[call] != Call) return false;
            // The managed callee runs code before it returns: only a non-P/Invoke callee takes this path.
            frame[pin] = cell;
            frame[pointer] = cell;
            records[store + 3] = 0;
            records[convert] = Nop;
            records[use] = scalar ? LendScalarBegin : LendValueBegin;
            records[use + 3] = plan;
            return true;
        }

        // The managed call that publishes the lend begun at `begin`.
        internal static int PublishingCall(int[] records, int begin) => Next(records, Next(records, begin));

        // Caller side, before linking: a call to a lending stub must pass `ldloca L` of an exclusive value-type frame
        // local outside any protected region. Returns the record of the first violating call, or -1.
        internal static int CheckCallers(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int source,
            int context, int methodCount, int[] records, int[] clauses, int parameters, int[] frame, int[] objects)
        {
            int callerType = ObjectLayouts.Owner(image, heaps, layout, source, false);
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if (!IsCall(kind) || kind == MemberCall && records[slot + 3] != 0x28) continue;
                int lent = LentArgument(bundle, image, layout, heaps, owner, context, callerType, methodCount,
                    kind, records[slot + 1], objects);
                if (lent < 0) continue;
                if (!ExclusiveLocalArgument(records, clauses, parameters, frame, objects, slot, lent & 0xff, lent >> 8))
                    return slot;
            }
            return -1;
        }

        // Walks back from the call over the arguments after `argument` (one simple push each, conversions free) to
        // the lent argument's own push, which must be `ldloca L` of a value-type local whose address is taken nowhere
        // else; nothing between it and the call may be a branch target, and the call is in no protected region.
        private static bool ExclusiveLocalArgument(int[] records, int[] clauses, int parameters, int[] frame, int[] objects,
            int call, int argument, int arity)
        {
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
                if (ExceptionClauses.InProtectedRange(clauses, clause, call / Width) || ExceptionClauses.InHandler(clauses, clause, call / Width))
                    return false;
            var previous = new int[records.Length / Width];
            for (int i = 0; i < previous.Length; i++) previous[i] = -1;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int next = Next(records, slot);
                if (next > slot && next < records.Length) previous[next / Width] = slot;
            }
            int at = previous[call / Width], after = arity - 1 - argument;
            while (at >= 0)
            {
                if (ValueOperands.Entry(records, at / Width, clauses)) return false;
                int kind = records[at];
                if (kind == ConvertInteger || kind == Nop) { at = previous[at / Width]; continue; }
                if (after == 0) break;
                if (kind != Load && kind != Constant && kind != WideConstant && kind != NullLiteral && kind != LoadString &&
                    kind != FrameAddress) return false;
                after--;
                at = previous[at / Width];
            }
            if (at < 0 || records[at] != FrameAddress) return false;
            int local = records[at + 1];
            // Stage 813: a scalar local (int, long or native int) lent to a scalar stub is exclusive the same way.
            if (local < parameters || !ObjectLayouts.IsValueType(objects, frame[local]) &&
                frame[local] != I32 && frame[local] != I64 && frame[local] != Native) return false;
            for (int other = 0; other < records.Length; other += Width)
                if (other != at && (records[other] == FrameAddress || records[other] == LoadFrameLocation) &&
                    records[other + 1] == local && !(records[other] == FrameAddress && ConsumedInPlace(records, other))) return false;
            return true;
        }

        // An address use that leaves no alias: `initobj`, a field read, or a field store of one pushed value.
        private static bool ConsumedInPlace(int[] records, int address)
        {
            int next = Next(records, address);
            if (next < 0) return false;
            int kind = records[next];
            if (kind == InitializeValue || kind == GetField) return true;
            if (kind != Load && kind != Constant && kind != WideConstant && kind != NullLiteral) return false;
            int store = Next(records, next);
            return store >= 0 && records[store] == SetField;
        }

        // The argument index (receiver counted) that the call's target lends across managed code, or -1.
        private static int LentArgument(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int callerType, int methodCount, int kind, int operand, int[] objects)
        {
            int targetOwner = owner, row = operand;
            bool reference = kind == MemberCall;
            if (kind == MethodSpecCall)
            {
                var counts = new int[45];
                var specification = new int[MethodSpecifications.Width];
                if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                    MethodSpecifications.Read(image, heaps, layout, counts, operand, specification) < 0) return -1;
                int target = specification[MethodSpecifications.Target];
                // MethodDefOrRef: a MemberRef generic target, as WinForms calls PInvokeCore.SendMessage<,>.
                row = target >> 1;
                reference = (target & 1) != 0;
            }
            if (reference)
            {
                var symbol = new int[7];
                if (callerType < 1 || AssemblyBundle.Resolve(bundle, image, layout, heaps, owner, row, 0x28, false, objects,
                    symbol, context, callerType) < 0) return -1;
                targetOwner = symbol[0];
                row = symbol[1];
            }
            byte[] target2 = bundle.Get(targetOwner);
            if (target2 == null) return -1;
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            int methods = CompressedTables.FindWithHeaps(target2, targetLayout, targetHeaps);
            if (methods < 0 || row < 1 || row > methods) return -1;
            int flags = MethodDefinitions.ReadColumn(target2, targetLayout, row, 2);
            if ((flags & 0x10) == 0 || (flags & 0x2000) != 0) return -1; // a static, non-P/Invoke method
            int arguments = NativeFrameWasm.ArgumentCount(target2, targetLayout, targetHeaps, methods, Call, row);
            if (arguments < 1) return -1;
            var body = new int[6];
            uint rva = unchecked((uint)MethodDefinitions.ReadColumn(target2, targetLayout, row, 0));
            if (rva == 0 || MethodBodies.Read(target2, rva, body) != 0 || body[1] < 1 || body[1] > 512 || body[5] != 0) return -1;
            var decoded = new int[body[1] * Width];
            // The stub's locals only bound the decoder's operand check; StubShape reads their indices.
            if (Decode(target2, body[0], body[1], arguments, 256, decoded, new int[0], false) != 0) return -1;
            int[] shape = StubShape(decoded, new int[0]);
            // [lent argument | argument count << 8]
            return shape == null || shape[0] >= arguments || arguments > 255 ? -1 : shape[0] | arguments << 8;
        }

        private static int Next(int[] records, int at) =>
            at >= 0 && at < records.Length && records[at + 2] * Width > at ? records[at + 2] * Width : -1;
    }
}
