using static PortableCompiler.BranchWasm;

namespace PortableCompiler
{
    internal static class MonitorWasm
    {
        private const string Module = "standardwasm:threading", Member = "changeMonitorDepth";
        internal const int TypeBytes = 6, Capacity = 160;
        // Decision 0144 (Stage 417). A Monitor record's extra field holds FirstMember + a MonitorMetadata
        // member for the members added after Enter/Exit; a smaller value is the original Enter, Exit or
        // EnterTaken record. The host's changeMonitorDepth also takes delta 0, which reports whether this
        // thread holds the lock (1) or not (0), and delta WaitDelta, which the host diagnoses: a wait that
        // only another thread's Pulse could end.
        internal const int FirstMember = 0x100, WaitDelta = 2;

        internal static bool IsMember(int extra) => extra >= FirstMember;

        // MonitorMetadata members that take the lockTaken flag (folded from their ldloca) and those
        // lowered directly at the call (decision 0144).
        internal static bool TakesFlag(int member) =>
            member == PeLibrary.MonitorMetadata.EnterTaken || member == PeLibrary.MonitorMetadata.TryEnterTaken ||
            member == PeLibrary.MonitorMetadata.TryEnterTimeoutTaken;

        internal static bool IsLowered(int member) =>
            member == PeLibrary.MonitorMetadata.TryEnter || member == PeLibrary.MonitorMetadata.TryEnterTimeout ||
            member >= PeLibrary.MonitorMetadata.Pulse && member <= PeLibrary.MonitorMetadata.WaitTimeout;
        private static int Of(int extra) => extra - FirstMember;

        private static bool HasTimeout(int member) =>
            member == PeLibrary.MonitorMetadata.TryEnterTimeout || member == PeLibrary.MonitorMetadata.TryEnterTimeoutTaken ||
            member == PeLibrary.MonitorMetadata.WaitTimeout;

        // Stack transition: the object, then the timeout when present; TryEnter and Wait push a bool.
        internal static int Operands(int extra) => IsMember(extra) && HasTimeout(Of(extra)) ? 2 : 1;

        internal static bool Pushes(int extra)
        {
            if (!IsMember(extra)) return false;
            int member = Of(extra);
            return member == PeLibrary.MonitorMetadata.TryEnter || member == PeLibrary.MonitorMetadata.TryEnterTimeout ||
                member == PeLibrary.MonitorMetadata.Wait || member == PeLibrary.MonitorMetadata.WaitTimeout;
        }

        internal static int EntryBytes(int type) => Module.Length + Member.Length + 3 + WasmBinary.UnsignedSize(type);

        internal static int WriteType(byte[] output, int cursor)
        {
            output[cursor++] = 0x60;
            output[cursor++] = 2;
            output[cursor++] = 0x6d; // eqref
            output[cursor++] = 0x7f; // depth delta
            output[cursor++] = 1;
            output[cursor++] = 0x7f; // zero means an unmatched Exit
            return cursor;
        }

        internal static int WriteEntry(byte[] output, int cursor, int type)
        {
            cursor = Win32ErrorWasm.WriteName(output, cursor, Module);
            cursor = Win32ErrorWasm.WriteName(output, cursor, Member);
            output[cursor++] = 0;
            return WasmBinary.Unsigned(output, cursor, type);
        }

        // One thread is the only possible owner, so TryEnter always succeeds and nests, as Enter does;
        // its timeout is only validated. Pulse and PulseAll need ownership and then have no waiter to wake.
        // Wait needs ownership; with timeout 0 it releases and reacquires at once and reports false. Any
        // other wait could only end by another thread's Pulse, so the host diagnoses it (WaitDelta).
        // timeout is the spilled int (or -1 when the form has none); result the bool's spill (or -1).
        internal static int EmitMember(byte[] code, int used, int extra, int target, int timeout, int action,
            int result, int import)
        {
            int member = Of(extra);
            bool wait = member == PeLibrary.MonitorMetadata.Wait || member == PeLibrary.MonitorMetadata.WaitTimeout;
            if (member == PeLibrary.MonitorMetadata.TryEnterTaken || member == PeLibrary.MonitorMetadata.TryEnterTimeoutTaken)
            {
                if (timeout >= 0) used = CheckTimeout(code, used, timeout);
                return Emit(code, used, target, action, import);
            }
            used = GuardNull(code, used, target, ExceptionTagsWasm.ArgumentNullTag);
            if (timeout >= 0) used = CheckTimeout(code, used, timeout);
            if (member == PeLibrary.MonitorMetadata.TryEnter || member == PeLibrary.MonitorMetadata.TryEnterTimeout)
            {
                used = Call(code, used, target, 1, import);
                code[used++] = 0x1a; // an Enter always succeeds on the owning agent
                used = Const(code, used, 1);
                return Local(code, used, 0x21, result);
            }
            // Pulse, PulseAll and Wait: SynchronizationLockException unless this thread holds the lock.
            used = Call(code, used, target, 0, import);
            code[used++] = 0x45; // i32.eqz
            used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.SynchronizationLockTag);
            if (!wait) return used;
            // Wait(object) never times out; Wait(object, 0) returns at once; other timeouts are diagnosed.
            if (timeout >= 0)
            {
                used = Local(code, used, 0x20, timeout);
                code[used++] = 0x04; // if timeout != 0
                code[used++] = 0x40;
            }
            used = Call(code, used, target, WaitDelta, import);
            code[used++] = 0x1a;
            if (timeout >= 0) code[used++] = 0x0b;
            used = Const(code, used, 0);
            return Local(code, used, 0x21, result);
        }

        private static int Call(byte[] code, int used, int target, int delta, int import)
        {
            used = Local(code, used, 0x20, target);
            used = Const(code, used, delta);
            code[used++] = 0x10;
            return WasmBinary.Unsigned(code, used, import);
        }

        // A timeout below -1 (Timeout.Infinite) is ArgumentOutOfRangeException, as on the CLR.
        private static int CheckTimeout(byte[] code, int used, int timeout)
        {
            used = Local(code, used, 0x20, timeout);
            used = Const(code, used, -1);
            code[used++] = 0x48; // i32.lt_s
            return ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.ArgumentOutOfRangeTag);
        }

        internal static int Emit(byte[] code, int used, int target, int action, int import)
        {
            if (action > 0)
            {
                used = Local(code, used, 0x20, action - 1);
                used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.ArgumentTag);
            }
            used = GuardNull(code, used, target, ExceptionTagsWasm.ArgumentNullTag);
            used = Local(code, used, 0x20, target);
            used = Const(code, used, action < 0 ? -1 : 1);
            code[used++] = 0x10;
            used = WasmBinary.Unsigned(code, used, import);
            if (action < 0)
            {
                code[used++] = 0x45;
                return ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.SynchronizationLockTag);
            }
            code[used++] = 0x1a; // an Enter always succeeds on the owning agent
            if (action == 0) return used;
            used = Const(code, used, 1);
            return Local(code, used, 0x21, action - 1);
        }
    }
}
