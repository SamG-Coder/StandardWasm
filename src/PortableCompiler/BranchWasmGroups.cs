using static PortableCompiler.BranchIl;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // BranchWasm, dispatch groups (decision 0106): how the state dispatch loop is split into groups,
    // and which states keep their `pc == state` test (leaders) or fall through from the state before.
    internal static partial class BranchWasm
    {
        // Bodies with at most this many states keep the flat dispatch chain.
        internal const int MinimumGroupedStates = 32;
        // Bytes BeginGroup and its closing `end` add per group, at most.
        internal const int GroupBytes = 16;

        // About the square root of the state count balances the groups skipped on the way
        // to a state against the states tested inside its group.
        internal static int GroupSize(int states)
        {
            int size = 8;
            while (size * size < states) size++;
            return size;
        }

        // block; br_if 0 (pc >= the first pc of the next group). A pc past every state
        // skips all groups and reaches the loop's trailing unreachable, as before.
        private static int BeginGroup(byte[] code, int used, int[] depths, int pc, int groupSize, int pcLocal)
        {
            int end = pc, counted = 0;
            while (end < depths.Length && counted < groupSize)
            {
                if (depths[end] != 0) counted++;
                end++;
            }
            while (end < depths.Length && depths[end] == 0) end++;
            code[used++] = 0x02;
            code[used++] = 0x40;
            used = Local(code, used, 0x20, pcLocal);
            used = Const(code, used, end);
            code[used++] = 0x4e; // i32.ge_s
            code[used++] = 0x0d;
            code[used++] = 0;
            return used;
        }

        // Decision 0106: the states that keep their `pc == state` test. Every other state is entered
        // only by falling through from the state before it, which then leaves its `if` open, so the
        // state runs with no dispatch test (pc is still written before every state ends, so exception
        // dispatch and the helpers that use pc as scratch observe the same values as before).
        //   - the first state, the first state of each dispatch group, and any state the dispatch
        //     loop can re-enter: branch, leave and switch targets, a conditional's fall-through, and
        //     every exception clause boundary, resume point and handler;
        //   - any state after one that does not fall through (a branch to another state, a
        //     conditional, switch, return, throw, rethrow, endfinally or a leave through finally);
        //   - every state of a method with exception filters, which keep their dispatch unchanged.
        private static bool[] Leaders(int[] records, int[] depths, int[] clauses, bool filtered, int groupSize, bool continuations)
        {
            var leaders = new bool[depths.Length];
            int ordinal = 0, previous = -1;
            for (int pc = 0; pc < depths.Length; pc++)
            {
                if (depths[pc] == 0) continue;
                if (filtered || previous < 0 || groupSize != 0 && ordinal % groupSize == 0 || !FallsThrough(records, depths, previous, continuations))
                    leaders[pc] = true;
                ordinal++;
                previous = pc;
                int slot = pc * BranchIl.Width, kind = records[slot];
                if (kind == Branch || kind == Conditional || kind == Leave) Mark(leaders, records[slot + 1]);
                if (kind == Conditional) Mark(leaders, records[slot + 2]);
                if (kind == Switch)
                {
                    for (int i = 0; i < records[slot + 3]; i++) Mark(leaders, BranchIl.SwitchTarget(records, records[slot + 1], i));
                    Mark(leaders, records[slot + 2]);
                }
            }
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
            {
                Mark(leaders, clauses[clause]);
                Mark(leaders, clauses[clause + 1]);
                Mark(leaders, clauses[clause + 1] + clauses[clause + 2]);
                Mark(leaders, clauses[clause + 3]);
                Mark(leaders, clauses[clause + 3] + clauses[clause + 4]);
            }
            return leaders;
        }

        // `ldobj T` whose value goes straight to `stobj T` (the next state, not a dispatch target) at a
        // native address below it on the stack.
        private static bool CopiesToNative(int[] records, int[] depths, bool[] leaders, int slot)
        {
            int next = records[slot + 2];
            if ((uint)next >= (uint)depths.Length || depths[next] == 0 || leaders[next]) return false;
            int store = next * BranchIl.Width;
            return records[store] == StoreObject && records[store + 1] == records[slot + 1] && records[store + 3] == records[slot + 3];
        }

        private static void Mark(bool[] leaders, int pc)
        {
            if ((uint)pc < (uint)leaders.Length) leaders[pc] = true;
        }

        // Mirrors the state epilogue: true when the state at `pc` ends by writing the next emitted
        // state to pc without branching back to the dispatch loop.
        private static bool FallsThrough(int[] records, int[] depths, int pc, bool continuations)
        {
            int slot = pc * BranchIl.Width, kind = records[slot];
            if (kind == Return || kind == ThrowNull || kind == ThrowFrameworkArgument || kind == Rethrow ||
                kind == Conditional || kind == Switch || kind == EndFinally || kind == Leave && continuations) return false;
            int successor = kind == Branch || kind == Leave ? records[slot + 1] : records[slot + 2];
            return successor == NextEmitted(depths, pc);
        }

        // The next pc the dispatch loop emits a state for, or depths.Length past the last.
        private static int NextEmitted(int[] depths, int pc)
        {
            int candidate = pc + 1;
            while (candidate < depths.Length && depths[candidate] == 0) candidate++;
            return candidate;
        }
    }
}
