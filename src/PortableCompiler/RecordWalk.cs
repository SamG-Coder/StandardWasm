using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Shared navigation over decoded BranchIl records (#329 consolidation). Records are Width ints per
    // IL byte offset: [kind, operand, next pc, operand 3]. A slot is a record's index times Width, and a
    // kind of 0 marks an offset inside another instruction. These helpers replace identical private
    // copies in the lowering passes; each keeps the exact semantics of the copies it replaced.
    internal static class RecordWalk
    {
        // The record that falls through to `slot`, or -1. The next record must not be a handler
        // entry (a branch target that changes the evaluation stack), must follow `slot`, and must be
        // inside the records.
        internal static int Forward(int[] records, int slot, int[] clauses)
        {
            int pc = records[slot + 2], next = pc * Width;
            return next > slot && next < records.Length && !ValueOperands.Entry(records, pc, clauses) ? next : -1;
        }

        // The record after `slot` in instruction order, unless it is a handler entry. Unlike Forward,
        // a backward next pc is followed.
        internal static int Following(int[] records, int slot, int[] clauses)
        {
            int next = records[slot + 2];
            return next < records.Length / Width && !ValueOperands.Entry(records, next, clauses) ? next * Width : -1;
        }

        // Following for a slot that may already be -1 (a chain of lookups that failed earlier).
        internal static int FollowingFrom(int[] records, int slot, int[] clauses)
        {
            if (slot < 0) return -1;
            int next = records[slot + 2] * Width;
            return next < records.Length && !ValueOperands.Entry(records, next / Width, clauses) ? next : -1;
        }

        // The next record after `slot` when it lies forward and inside the records, ignoring handlers.
        internal static int Successor(int[] records, int slot)
        {
            int next = records[slot + 2] * Width;
            return next > slot && next < records.Length ? next : -1;
        }

        // The next pc of any slot inside the records (unchecked forward or backward), or -1.
        internal static int NextOf(int[] records, int at) =>
            at >= 0 && at < records.Length ? records[at + 2] * Width : -1;

        // The nearest earlier instruction, when its Successor is `slot`; otherwise -1.
        internal static int Predecessor(int[] records, int slot)
        {
            for (int at = slot - Width; at >= 0; at -= Width)
            {
                if (records[at] == 0) continue;
                return Successor(records, at) == slot ? at : -1;
            }
            return -1;
        }

        // The only record that falls through to `slot` (branches and returns never fall through), or -1
        // when `slot` is a handler entry or more than one record falls through to it.
        internal static int OnlyFallthroughPredecessor(int[] records, int[] clauses, int slot)
        {
            if (ValueOperands.Entry(records, slot / Width, clauses)) return -1;
            int found = -1;
            for (int at = 0; at < records.Length; at += Width)
                if (records[at] != 0 && records[at] != Branch && records[at] != Return && records[at + 2] * Width == slot)
                {
                    if (found >= 0) return -1;
                    found = at;
                }
            return found;
        }

        // Whether `at` is a record of `kind` (with `operand`, unless it is negative) inside the records.
        internal static bool At(int[] records, int at, int kind, int operand) =>
            at >= 0 && at < records.Length && records[at] == kind && (operand < 0 || records[at + 1] == operand);

        // Every pc that a branch, conditional or switch can enter other than by falling through.
        internal static bool[] BranchTargets(int[] records)
        {
            int length = records.Length / Width;
            var targets = new bool[length];
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if ((kind == Branch || kind == Conditional) && records[slot + 1] >= 0 && records[slot + 1] < length)
                    targets[records[slot + 1]] = true;
                else if (kind == Switch)
                    for (int i = 0; i < records[slot + 3]; i++)
                    {
                        int target = SwitchTarget(records, records[slot + 1], i);
                        if (target >= 0 && target < length) targets[target] = true;
                    }
            }
            return targets;
        }
    }
}
