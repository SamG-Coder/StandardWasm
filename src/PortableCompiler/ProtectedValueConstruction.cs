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
    //   - a catch or filter clause resumes this frame, so any later code may read the local;
    //     those stay rejected.
    //   - a finally (or fault) clause runs its handler and the exception then leaves this frame,
    //     so only that handler body can observe the local.
    // Construction is therefore exact when every clause covering the call is a finally and none
    // of those handler bodies names the local.
    //
    // Handlers name frame slots only through ldarg/ldarga/starg/ldloc/ldloca/stloc, which decode
    // to Load, FrameAddress and Store. Later passes rewrite those records, so the marks are taken
    // from the freshly decoded records. An address of the local stored into another slot (a ref
    // local) is a managed byref, which the address scan rejects before this rule applies (#273).
    internal static class ProtectedValueConstruction
    {
        // One byte per (clause, frame slot): 1 when that clause's handler body names the slot.
        // Null when the method has no clauses. Call before any pass rewrites the records.
        internal static byte[] MarkHandlerSlots(int[] records, int[] clauses, int slots)
        {
            if (clauses.Length == 0 || slots == 0) return null;
            var marks = new byte[clauses.Length / ExceptionClauses.Width * slots];
            int length = records.Length / Width;
            for (int pc = 0; pc < length; pc++)
            {
                int at = pc * Width, kind = records[at];
                if (kind != Load && kind != Store && kind != FrameAddress) continue;
                int slot = records[at + 1];
                for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
                {
                    if (!ExceptionClauses.InHandler(clauses, clause, pc)) continue;
                    // A slot outside the frame cannot be attributed: treat the handler as naming every slot.
                    if (slot < 0 || slot >= slots)
                        for (int any = 0; any < slots; any++) marks[clause / ExceptionClauses.Width * slots + any] = 1;
                    else marks[clause / ExceptionClauses.Width * slots + slot] = 1;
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
                if (!ExceptionClauses.IsFinally(clauses, clause)) return false;
                // Marks come only from freshly decoded IL; without them the handler is unknown.
                if (marks == null || marks.Length % count != 0) return false;
                int slots = marks.Length / count;
                if (local < 0 || local >= slots || marks[clause / ExceptionClauses.Width * slots + local] != 0) return false;
            }
            return true;
        }
    }
}
