using static PortableCompiler.BranchWasm;
using static PortableCompiler.ReachabilityWasm;

namespace PortableCompiler
{
    // Registrations are strong Wasm references but are excluded from the mark
    // seeds until they are pending. This lets their original fields survive.
    internal static class FinalizerQueueWasm
    {
        internal const int RegisteredTable = 5, PendingTable = 6;
        internal const int RegisteredKey = int.MinValue + 19, PendingKey = int.MinValue + 20;
        internal const int Register = ReachabilityWasm.End, Discover = Register + 1, Pop = Discover + 1, RunNext = Pop + 1, End = RunNext + 1;

        internal static int Write(byte[] code, int used, int entry, int first, int registered, int pending, int handles = -1)
        {
            if (code.Length - used < 768) return -3;
            if (entry == Register) used = RegisterReceiver(code, used, registered);
            else if (entry == Discover) used = DiscoverReceivers(code, used, first, registered, pending, handles);
            else used = PopReceiver(code, used, pending, first + FinalizerSuppressionWasm.Consume);
            code[used++] = 0x0b;
            return used;
        }

        private static int RegisterReceiver(byte[] code, int used, int registered)
        {
            code[used++] = 0;
            used = Local(code, used, 0x20, 0);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x0f;
            code[used++] = 0x0b;
            return Push(code, used, RegisteredTable, registered, 0);
        }

        private static int DiscoverReceivers(byte[] code, int used, int first, int registered, int pending, int handles)
        {
            const int cursor = 0, kept = 1, discovered = 2, receiver = 3, oldPending = 4;
            code[used++] = 3; code[used++] = 3; code[used++] = 0x7f;
            code[used++] = 1; code[used++] = 0x6d;
            code[used++] = 1; code[used++] = 0x7f;
            used = Index(code, used, 0x23, pending);
            used = Local(code, used, 0x21, oldPending);
            used = Call(code, used, first + Mark);
            code[used++] = 0x1a; // drop the mark count
            // Decision 0220: a short weak handle loses an unreachable target before finalization is considered.
            if (handles >= 0)
            {
                used = ClearWeak(code, used, first, handles, GcHandleWasm.WeakMarker, cursor, receiver);
                used = Const(code, used, 0);
                used = Local(code, used, 0x21, cursor);
            }

            // Reserve capacity before changing either queue. Suppression can
            // reduce the number moved during the second pass.
            // Both passes use the same snapshot, including previous pending roots.
            used = BeginWasmLoop(code, used);
            used = StopAtGlobal(code, used, cursor, registered);
            used = ReadRegistered(code, used, cursor);
            used = Call(code, used, first + Contains);
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x04; code[used++] = 0x40;
            used = Advance(code, used, discovered);
            code[used++] = 0x0b;
            used = Advance(code, used, cursor);
            used = EndBeginWasmLoop(code, used);
            used = ReservePending(code, used, pending, discovered, first + Clear);

            used = Const(code, used, 0);
            used = Local(code, used, 0x21, cursor);
            used = BeginWasmLoop(code, used);
            used = StopAtGlobal(code, used, cursor, registered);
            used = ReadRegistered(code, used, cursor);
            used = Local(code, used, 0x22, receiver);
            used = Call(code, used, first + Contains);
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, used, 0x20, kept);
            used = Local(code, used, 0x20, receiver);
            used = Index(code, used, 0x26, RegisteredTable);
            used = Advance(code, used, kept);
            code[used++] = 0x05; // else: move the registration to pending
            used = Local(code, used, 0x20, receiver);
            used = Call(code, used, first + FinalizerSuppressionWasm.Consume);
            code[used++] = 0x45;
            code[used++] = 0x04; code[used++] = 0x40;
            used = Push(code, used, PendingTable, pending, receiver);
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            used = Advance(code, used, cursor);
            used = EndBeginWasmLoop(code, used);

            used = Local(code, used, 0x20, kept);
            used = Null(code, used);
            used = Index(code, used, 0x23, registered);
            used = Local(code, used, 0x20, kept);
            code[used++] = 0x6b; // i32.sub
            used = TableOp(code, used, 17, RegisteredTable); // clear the old suffix
            used = Local(code, used, 0x20, kept);
            used = Index(code, used, 0x24, registered);
            // Decision 0220: a WeakTrackResurrection handle keeps a target that finalization resurrected. Marking
            // again from the roots, now including the new pending receivers, finds what is still dead.
            if (handles >= 0)
            {
                used = Call(code, used, first + Mark);
                code[used++] = 0x1a;
                used = ClearWeak(code, used, first, handles, GcHandleWasm.WeakTrackResurrectionMarker, cursor, receiver);
                // Dependent handles clear in the same phase (CoreCLR scans them for clearing after finalization): a
                // target still unmarked loses both itself and its dependent.
                used = ClearWeak(code, used, first, handles, DependentHandles.DependentMarker, cursor, receiver, true);
            }
            used = Call(code, used, first + Clear);
            used = Index(code, used, 0x23, pending);
            used = Local(code, used, 0x20, oldPending);
            code[used++] = 0x6b;
            return used;
        }

        // Clears the target of every handle entry with `marker` whose target is not marked. Uses `cursor` (i32)
        // and `scratch` (eqref).
        private static int ClearWeak(byte[] code, int used, int first, int handles, int marker, int cursor, int scratch,
            bool dependent = false)
        {
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, cursor);
            used = BeginWasmLoop(code, used);
            used = StopAtGlobal(code, used, cursor, handles);
            used = HandleMarker(code, used, cursor, scratch);
            used = Const(code, used, marker);
            code[used++] = 0x46; // i32.eq
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, used, 0x20, cursor);
            used = Index(code, used, 0x25, GcHandleWasm.Table);
            used = Local(code, used, 0x22, scratch);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, used, 0x20, scratch);
            used = Call(code, used, first + Contains);
            code[used++] = 0x45; // i32.eqz: unmarked
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, used, 0x20, cursor);
            used = Null(code, used);
            used = Index(code, used, 0x26, GcHandleWasm.Table); // the entry stays allocated; its target is gone
            if (dependent)
            {
                // A dependent handle's dependent is in the following pair.
                used = Local(code, used, 0x20, cursor);
                used = Const(code, used, 2);
                code[used++] = 0x6a;
                used = Null(code, used);
                used = Index(code, used, 0x26, GcHandleWasm.Table);
            }
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            used = Advance(code, used, cursor, 2);
            return EndBeginWasmLoop(code, used);
        }

        private static int ReadRegistered(byte[] code, int used, int cursor)
        {
            used = Local(code, used, 0x20, cursor);
            return Index(code, used, 0x25, RegisteredTable);
        }

        private static int ReservePending(byte[] code, int used, int pending, int discovered, int clear)
        {
            used = Needed(code, used, pending, discovered);
            used = TableOp(code, used, 16, PendingTable); // table.size
            code[used++] = 0x4b; // i32.gt_u
            code[used++] = 0x04; code[used++] = 0x40;
            used = Null(code, used);
            used = Needed(code, used, pending, discovered);
            used = TableOp(code, used, 16, PendingTable);
            code[used++] = 0x6b;
            used = TableOp(code, used, 15, PendingTable); // table.grow
            used = Const(code, used, -1);
            code[used++] = 0x46;
            code[used++] = 0x04; code[used++] = 0x40;
            used = Call(code, used, clear);
            code[used++] = 0x00;
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            return used;
        }

        private static int Needed(byte[] code, int used, int pending, int discovered)
        {
            used = Index(code, used, 0x23, pending);
            used = Local(code, used, 0x20, discovered);
            code[used++] = 0x6a;
            return used;
        }

        private static int PopReceiver(byte[] code, int used, int pending, int consume)
        {
            // The probe exposes dequeue order only for deterministic testing.
            code[used++] = 2; code[used++] = 1; code[used++] = 0x7f;
            code[used++] = 1; code[used++] = 0x6d;
            code[used++] = 0x03; code[used++] = 0x40;
            used = Index(code, used, 0x23, pending);
            code[used++] = 0x45;
            code[used++] = 0x04; code[used++] = 0x40;
            used = Null(code, used);
            code[used++] = 0x0f;
            code[used++] = 0x0b;
            used = Index(code, used, 0x23, pending);
            used = Const(code, used, 1);
            code[used++] = 0x6b;
            used = Local(code, used, 0x22, 0);
            used = Index(code, used, 0x24, pending);
            used = Local(code, used, 0x20, 0);
            used = Index(code, used, 0x25, PendingTable);
            used = Local(code, used, 0x21, 1);
            used = Local(code, used, 0x20, 0);
            used = Null(code, used);
            used = Index(code, used, 0x26, PendingTable);
            used = Local(code, used, 0x20, 1);
            used = Call(code, used, consume);
            code[used++] = 0x0d; code[used++] = 0; // skip a suppressed entry
            used = Local(code, used, 0x20, 1);
            code[used++] = 0x0f;
            code[used++] = 0x0b;
            code[used++] = 0x00;
            return used;
        }
    }
}
