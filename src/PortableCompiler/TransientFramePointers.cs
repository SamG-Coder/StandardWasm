using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Decision 0215 (lane C2, #329): a native frame slot whose pointers are all transient.
    //
    // Decision 0158 lends a native-frame struct to a `ref` call as a managed copy that is published back
    // after the call. That is exact only while no pointer to the slot can be used during the call, so
    // 0158 rejects a borrow when a pointer is derived before it, or when a loop could re-enter with one.
    // WinForms' message loop (LightThreadContext.FPushMessageLoop) passes `&msg` to PeekMessage,
    // GetMessage, DispatchMessage and FContinueMessageLoop, and `ref msg` to PreTranslateMessage and
    // TranslateMessage, all in one loop.
    //
    // A pointer is transient when its derivation (`ldloca s; conv.u`) reaches, through argument pushes
    // and calls that consume only temporaries, one direct call that is not the borrowing call, and that
    // callee keeps no copy of it past its return:
    //   - a static PinvokeImpl method, or CsWin32's SetLastError wrapper around one (decision 0186's
    //     premise: a P/Invoke callee keeps no pointer past its return);
    //   - a managed method whose parameter is only tested (brtrue/brfalse, or compared with null) or
    //     read through (ldfld), and never stored, passed on or address-taken.
    // When every pointer to the slot is transient, none is live when a borrow begins, whichever path
    // reached it, so the borrow is exact inside loops too. The exception-region rules of 0158 still apply.
    internal sealed class TransientPointerScope
    {
        internal readonly BundleImages Bundle;
        internal readonly int Owner, Source, Context;
        internal readonly int[] MethodArguments, Objects;

        internal TransientPointerScope(BundleImages bundle, int owner, int source, int context, int[] methodArguments, int[] objects)
        {
            Bundle = bundle;
            Owner = owner;
            Source = source;
            Context = context;
            MethodArguments = methodArguments;
            Objects = objects;
        }
    }

    internal static class TransientFramePointers
    {
        internal static bool All(TransientPointerScope scope, byte[] image, int[] layout, int[] heaps, int methodCount,
            int[] records, int[] clauses, int local, int borrowCall)
        {
            if (scope == null) return false;
            var consumer = new int[2];
            bool any = false;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if (records[slot + 1] != local) continue;
                bool derivation = kind == FrameAddress && NativeFrameWasm.ConvertsToPointer(records, slot, clauses) ||
                    kind == LoadFrameLocation && records[slot + 3] == SignatureTypes.Native &&
                    !NativeFrameWasm.StoresField(image, layout, heaps, methodCount, records, slot, clauses);
                if (!derivation) continue;
                any = true;
                if (!Consumer(image, layout, heaps, methodCount, records, clauses, slot, consumer) || consumer[0] == borrowCall ||
                    !KeepsNoCopy(scope, image, layout, heaps, methodCount, records[consumer[0]], records[consumer[0] + 1], consumer[1]))
                    return false;
            }
            return any;
        }

        internal static bool ConsumerOf(byte[] image, int[] layout, int[] heaps, int methodCount, int[] records, int[] clauses,
            int at, int[] result) => Consumer(image, layout, heaps, methodCount, records, clauses, at, result);

        // The direct call that consumes the pointer derived at `at`: result[0] its slot, result[1] the
        // pointer's argument index (a receiver counts as argument 0).
        private static bool Consumer(byte[] image, int[] layout, int[] heaps, int methodCount, int[] records, int[] clauses,
            int at, int[] result)
        {
            int next = records[at + 2] * Width;
            if (next < records.Length && (records[next] == ConvertInteger || records[next] == Nop))
                next = records[next + 2] * Width;
            int temporaries = 0;
            while (next < records.Length && !ValueOperands.Entry(records, next / Width, clauses))
            {
                int kind = records[next];
                if (kind == Call && records[next + 3] == 0 || kind == MemberCall && records[next + 3] == 0x28)
                {
                    int arguments = NativeFrameWasm.ArgumentCount(image, layout, heaps, methodCount, kind, records[next + 1]);
                    if (arguments < 0) return false;
                    if (arguments > temporaries)
                    {
                        result[0] = next;
                        result[1] = arguments - 1 - temporaries;
                        return true;
                    }
                    int after = ValueOperands.TemporaryCallDepth(image, layout, heaps, methodCount, kind, records[next + 1],
                        temporaries, false);
                    if (after < 0) return false;
                    temporaries = after;
                }
                else if (kind == Load || kind == Constant || kind == WideConstant || kind == NullLiteral ||
                    kind == LoadStaticField || kind == SizeOf) temporaries++;
                // Arithmetic and reads over the temporaries above the pointer (an offset, a length).
                else if (kind == GetField || kind == ConvertInteger || kind == Unary || kind == ArrayLength)
                {
                    if (temporaries == 0) return false;
                }
                else if (kind == Binary)
                {
                    if (temporaries < 2) return false;
                    temporaries--;
                }
                else if (kind != Nop) return false;
                next = records[next + 2] * Width;
            }
            return false;
        }

        // Lane C2 (#329): the borrowing call's target only pins its arguments and calls one P/Invoke (a static
        // PinvokeImpl, or CsWin32's SetLastError wrapper around one), as CsWin32's `TranslateMessage(in MSG)` does:
        //   ldarg.0; stloc P (pinned); ldloc P; conv.u; call TranslateMessage(MSG*); ret
        // Then no managed code runs while the borrow lasts, and the native callee holds no earlier pointer to the slot
        // (decision 0186's premise), so no other pointer can be used during it: the borrow is exact wherever the slot's
        // other pointers go, as for a pure field getter. Only argument and local loads, pinned-local stores, conversions,
        // constants, sizeof, one call, pop and ret are allowed, in straight-line code.
        internal static bool NativeForwarder(TransientPointerScope scope, byte[] image, int[] layout, int[] heaps, int methodCount,
            int kind, int row)
        {
            if (scope == null || kind != Call && kind != MemberCall) return false;
            byte[] target = image;
            int[] targetLayout = layout, targetHeaps = heaps;
            int targetMethods = methodCount;
            if (kind == MemberCall)
            {
                int callerType = ObjectLayouts.Owner(image, heaps, layout, scope.Source, false);
                var symbol = new int[7];
                if (callerType < 1 || AssemblyBundle.Resolve(scope.Bundle, image, layout, heaps, scope.Owner, row, 0x28, false,
                    scope.Objects, symbol, scope.Context, callerType, callerMethodArguments: scope.MethodArguments) < 0) return false;
                row = symbol[1];
                target = scope.Bundle.Get(symbol[0]);
                if (target == null) return false;
                targetLayout = new int[4];
                targetHeaps = new int[8];
                targetMethods = CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps);
                if (targetMethods < 0) return false;
            }
            if (row < 1 || row > targetMethods) return false;
            int flags = MethodDefinitions.ReadColumn(target, targetLayout, row, 2);
            if ((flags & 0x2010) != 0x10) return false; // a static managed method
            int arguments = NativeFrameWasm.ArgumentCount(target, targetLayout, targetHeaps, targetMethods, Call, row);
            if (arguments < 0) return false;
            var body = new int[6];
            uint rva = unchecked((uint)MethodDefinitions.ReadColumn(target, targetLayout, row, 0));
            if (rva == 0 || MethodBodies.Read(target, rva, body) != 0 || body[1] < 1 || body[1] > 256 || body[5] != 0) return false;
            var records = new int[body[1] * Width];
            if (Decode(target, body[0], body[1], arguments, 256, records, new int[0], false) != 0) return false;
            int calls = 0;
            for (int slot = 0; slot >= 0 && slot < records.Length; slot = Next(records, slot))
            {
                int record = records[slot];
                if (record == Return) return calls == 1;
                if (record == Call)
                {
                    int callee = records[slot + 1];
                    if (++calls > 1 || records[slot + 3] != 0 || callee < 1 || callee > targetMethods) return false;
                    int calleeFlags = MethodDefinitions.ReadColumn(target, targetLayout, callee, 2);
                    if ((calleeFlags & 0x2010) == 0x2010) continue; // PinvokeImpl | Static
                    int calleeArguments = NativeFrameWasm.ArgumentCount(target, targetLayout, targetHeaps, targetMethods, Call, callee);
                    if ((calleeFlags & 0x10) == 0 || calleeArguments < 0 ||
                        ScopedValuePins.ForwardingLeaf(target, targetLayout, targetHeaps, callee, targetMethods, calleeArguments) <= 0)
                        return false;
                    continue;
                }
                if (record != Load && record != Store && record != ConvertInteger && record != Constant && record != WideConstant &&
                    record != SizeOf && record != Nop && record != Pop) return false;
            }
            return false;
        }

        private static bool KeepsNoCopy(TransientPointerScope scope, byte[] image, int[] layout, int[] heaps, int methodCount,
            int kind, int row, int argument)
        {
            int targetOwner = scope.Owner;
            byte[] target = image;
            int[] targetLayout = layout, targetHeaps = heaps;
            int targetMethods = methodCount;
            if (kind == MemberCall)
            {
                int callerType = ObjectLayouts.Owner(image, heaps, layout, scope.Source, false);
                var symbol = new int[7];
                if (callerType < 1 || AssemblyBundle.Resolve(scope.Bundle, image, layout, heaps, scope.Owner, row, 0x28, false,
                    scope.Objects, symbol, scope.Context, callerType, callerMethodArguments: scope.MethodArguments) < 0) return false;
                targetOwner = symbol[0];
                row = symbol[1];
                target = scope.Bundle.Get(targetOwner);
                targetLayout = new int[4];
                targetHeaps = new int[8];
                targetMethods = CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps);
                if (target == null || targetMethods < 0) return false;
            }
            if (row < 1 || row > targetMethods) return false;
            int flags = MethodDefinitions.ReadColumn(target, targetLayout, row, 2);
            if ((flags & 0x2010) == 0x2010) return true; // PinvokeImpl | Static
            int arguments = NativeFrameWasm.ArgumentCount(target, targetLayout, targetHeaps, targetMethods, Call, row);
            if (arguments < 0) return false;
            if ((flags & 0x10) != 0 &&
                ScopedValuePins.ForwardingLeaf(target, targetLayout, targetHeaps, row, targetMethods, arguments) > 0) return true;
            return TestsOrReadsOnly(target, targetLayout, row, arguments, argument);
        }

        // The managed callee's parameter `argument` is only tested against null or read through.
        private static bool TestsOrReadsOnly(byte[] image, int[] layout, int row, int arguments, int argument)
        {
            var body = new int[6];
            uint rva = unchecked((uint)MethodDefinitions.ReadColumn(image, layout, row, 0));
            if (rva == 0 || MethodBodies.Read(image, rva, body) != 0 || body[1] < 1 || body[1] > 4096 || body[5] != 0) return false; // no exception clauses
            var records = new int[body[1] * Width];
            // The callee's locals only bound the decoder's operand check (FContinueMessageLoop stores one).
            if (Decode(image, body[0], body[1], arguments, 256, records, new int[0], false) != 0) return false;
            for (int slot = 0; slot < records.Length; slot = Next(records, slot))
            {
                if (slot < 0) return false;
                int kind = records[slot];
                if (records[slot + 1] != argument) continue;
                if (kind == Store || kind == FrameAddress || kind == LoadFrameLocation) return false;
                if (kind != Load) continue;
                int next = Next(records, slot);
                if (next < 0) return false;
                int use = records[next];
                if (use == Conditional || use == GetField) continue;
                // `p == null` / `p != null`: ldc.i4.0; conv.u; beq / bne.un.
                if (use == Constant && records[next + 1] == 0)
                {
                    int test = Next(records, next);
                    if (test >= 0 && records[test] == ConvertInteger) test = Next(records, test);
                    if (test >= 0 && records[test] == Conditional) continue;
                }
                return false;
            }
            return true;
        }

        private static int Next(int[] records, int at) =>
            at >= 0 && at < records.Length && records[at + 2] * Width > at ? records[at + 2] * Width : -1;
    }
}
