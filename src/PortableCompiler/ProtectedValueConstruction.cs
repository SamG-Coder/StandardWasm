using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Decision 0108: in-place value construction (`ldloca s; ...; call S::.ctor`) inside a
    // protected range.
    //
    // Value constructors use the receiver-in, value-out ABI of decision 0042: the callee's writes
    // reach the local only when it returns. On the CLR a constructor that throws part way leaves
    // its earlier field writes in the local. The two are indistinguishable unless code in this
    // frame reads the local after the throw. That code can only be a handler of a clause whose
    // protected range contains the call:
    //   - a catch or filter clause that can resume this frame (its handler has a `leave`, or the
    //     clause has a filter) lets any later code read the local; those stay rejected.
    //   - a finally (or fault) clause runs its handler and the exception then leaves this frame,
    //     so only that handler body can observe the local.
    //   - a catch handler without a `leave` can only exit by throwing (`catch { Cleanup(); throw; }`,
    //     Lock.TryEnterSlow): the exception leaves this frame, or reaches an enclosing clause that
    //     also covers the call and is checked on its own, so again only the handler body can
    //     observe the local.
    // Construction is therefore exact when every clause covering the call cannot resume this frame
    // and none of those handler bodies names the local.
    //
    // Handlers name frame slots only through ldarg/ldarga/starg/ldloc/ldloca/stloc, which decode
    // to Load, FrameAddress and Store. Later passes rewrite those records, so the marks are taken
    // from the freshly decoded records. An address of the local stored into another slot (a ref
    // local) is a managed byref, which the address scan rejects before this rule applies (#273).
    internal static class ProtectedValueConstruction
    {
        // Per clause, slots + 1 bytes: byte `slot` is 1 when that clause's handler body names the
        // frame slot, and the last byte is 1 when the clause can resume this frame (a non-finally
        // clause with a filter or with a `leave` in its handler). Null when the method has no
        // clauses. Call before any pass rewrites the records.
        internal static byte[] MarkHandlerSlots(int[] records, int[] clauses, int slots)
        {
            if (clauses.Length == 0 || slots == 0) return null;
            int stride = slots + 1;
            var marks = new byte[clauses.Length / ExceptionClauses.Width * stride];
            int length = records.Length / Width;
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
            {
                if (ExceptionClauses.IsFinally(clauses, clause)) continue;
                // A filter's code is decoded as FilterSkip records just before its handler.
                int handler = ExceptionClauses.HandlerOffset(clauses, clause);
                if (handler < 1 || handler > length || records[(handler - 1) * Width] == FilterSkip)
                    marks[clause / ExceptionClauses.Width * stride + slots] = 1;
            }
            for (int pc = 0; pc < length; pc++)
            {
                int at = pc * Width, kind = records[at];
                if (kind != Load && kind != Store && kind != FrameAddress && kind != Leave) continue;
                int slot = records[at + 1];
                for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
                {
                    if (!ExceptionClauses.InHandler(clauses, clause, pc)) continue;
                    int row = clause / ExceptionClauses.Width * stride;
                    if (kind == Leave) marks[row + slots] = 1;
                    // A slot outside the frame cannot be attributed: treat the handler as naming every slot.
                    else if (slot < 0 || slot >= slots)
                        for (int any = 0; any < slots; any++) marks[row + any] = 1;
                    else marks[row + slot] = 1;
                }
            }
            return marks;
        }

        // True when no handler in this frame can observe `local` after a constructor called at pc throws.
        internal static bool Unobservable(byte[] marks, int[] clauses, int pc, int local)
        {
            int count = clauses.Length / ExceptionClauses.Width;
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
            {
                if (!ExceptionClauses.InProtectedRange(clauses, clause, pc)) continue;
                // Marks come only from freshly decoded IL; without them the handler is unknown.
                if (marks == null || marks.Length % count != 0) return false;
                int stride = marks.Length / count, slots = stride - 1, row = clause / ExceptionClauses.Width * stride;
                if (marks[row + slots] != 0) return false; // this clause can resume the frame
                if (local < 0 || local >= slots || marks[row + local] != 0) return false;
            }
            return true;
        }
    }
}
