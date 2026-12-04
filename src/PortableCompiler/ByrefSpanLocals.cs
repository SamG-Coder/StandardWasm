using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Lane C2 (#329): Roslyn's `ref Span<T>` temporary for a range on a span local. Font.Initialize,
    // which every WinForms form reaches through its default Font, compiles `familyName = familyName[1..]` as
    //   ldloca S; stloc R; ldloc R; ldc.i4.1; ldloc R; call get_Length; ...; call Slice; stloc S
    // where R is a `ref ReadOnlySpan<char>` local. SignatureTypes gives R decision 0104's placeholder.
    // When R is stored once, from `ldloca S` of a span local S, and every read of R is a later `ldloc R` in
    // the same straight-line run (no branch target or handler entry between the store and the last read),
    // R aliases S's frame slot for its whole live range. Each `ldloc R` then becomes `ldloca S` and the store
    // disappears, which is exactly the CLR's meaning. Any other shape leaves R in use, and the placeholder
    // check reports it as before.
    internal static class ByrefSpanLocals
    {
        internal static void Lower(int[] records, int[] frame, bool[] unresolved, int parameters, int[] clauses)
        {
            if (unresolved == null) return;
            for (int local = 0; local < unresolved.Length; local++)
                if (unresolved[local]) LowerLocal(records, frame, parameters + local, parameters, clauses);
        }

        private static void LowerLocal(int[] records, int[] frame, int alias, int parameters, int[] clauses)
        {
            int store = -1, address = -1, lastRead = -1, previous = -1;
            for (int slot = 0; slot < records.Length; slot = Next(records, slot))
            {
                if (slot < 0) return;
                int kind = records[slot];
                if ((kind == Load || kind == Store || kind == FrameAddress) && records[slot + 1] == alias)
                {
                    if (kind == Store && store < 0 && previous >= 0 && records[previous] == FrameAddress &&
                        records[previous + 1] >= parameters && SignatureTypes.IsSpan(frame[records[previous + 1]]))
                    {
                        store = slot;
                        address = previous;
                    }
                    else if (kind == Load && store >= 0) lastRead = slot;
                    else return;
                }
                previous = slot;
            }
            if (store < 0 || lastRead < 0 || ValueOperands.Entry(records, address / Width, clauses) ||
                ValueOperands.Entry(records, store / Width, clauses)) return;
            for (int slot = Next(records, store); slot >= 0 && slot <= lastRead; slot = Next(records, slot))
                if (ValueOperands.Entry(records, slot / Width, clauses)) return;

            int span = records[address + 1];
            records[address] = Nop;
            records[store] = Nop;
            // Link the preceding record past the removed pair, so passes that read an operand's next
            // record directly (SpanOperands.Bind for `dest.CopyTo(span[1..])`) see the first read.
            for (int slot = 0; slot < records.Length; slot += Width)
                if (records[slot] != Nop && records[slot + 2] * Width == address) records[slot + 2] = records[store + 2];
            for (int slot = Next(records, store); slot >= 0 && slot <= lastRead; slot = Next(records, slot))
                if (records[slot] == Load && records[slot + 1] == alias) records[slot] = FrameAddress;
            for (int slot = Next(records, store); slot >= 0 && slot <= lastRead; slot = Next(records, slot))
                if (records[slot] == FrameAddress && records[slot + 1] == alias) records[slot + 1] = span;
        }

        private static int Next(int[] records, int at) =>
            at >= 0 && at < records.Length && records[at + 2] * Width > at ? records[at + 2] * Width : -1;
    }
}
