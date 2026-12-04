using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // A CharacterLocation backed by a GC array stores a UTF-16 element index.
    // Prove the offset's low bit is zero before expressing bytes in that ABI.
    internal static class CharacterOffsetProof
    {
        private const int Invalid = -1, Even = 0, Odd = 1, Unknown = 2;

        internal static bool IsAligned(int[] records, int slot, int[] clauses, int parameters) =>
            Parity(records, new[] { slot }, clauses, 16, parameters, new int[0]) == Even;

        // `assumed` lists the locals whose evenness is being proved (the induction hypothesis).
        private static int Parity(int[] records, int[] next, int[] clauses, int depth, int parameters, int[] assumed)
        {
            if (depth == 0 || ValueOperands.Entry(records, next[0] / Width, clauses)) return Invalid;
            int slot = next[0] - Width;
            while (slot >= 0 && records[slot] == 0) slot -= Width;
            if (slot < 0 || records[slot + 2] * Width != next[0]) return Invalid;
            next[0] = slot;

            int kind = records[slot], operand = records[slot + 1];
            if (kind == Constant || kind == WideConstant || kind == NativeConstant) return operand & 1;
            if (kind == Load) return LocalParity(records, clauses, depth, parameters, assumed, operand);
            if (kind == ConvertInteger || kind == Narrow)
                return Parity(records, next, clauses, depth - 1, parameters, assumed);
            if (kind != Binary) return Invalid;

            int right = Parity(records, next, clauses, depth - 1, parameters, assumed);
            int left = Parity(records, next, clauses, depth - 1, parameters, assumed);
            if (left == Invalid || right == Invalid) return Invalid;
            if (operand == 0x6c || operand == 0x71) // mul, and
                return left == Even || right == Even ? Even : left == Odd && right == Odd ? Odd : Unknown;
            if (operand == 0x6a || operand == 0x6b || operand == 0x73) // add, sub, xor
                return left == Unknown || right == Unknown ? Unknown : left ^ right;
            // An odd shift count is never zero modulo the operand width.
            if (operand == 0x74 && (left == Even || right == Odd)) return Even;
            return Unknown;
        }

        // A local (never a parameter, whose caller chooses the value) is always even when its address is never
        // taken and every store to it stores a value that is even whenever the local itself is: it starts at
        // zero (Wasm zero-initializes locals; CoreLib's SkipLocalsInit bodies store before they load), and by
        // induction no store makes it odd. Ordinal.EqualsIgnoreCase_Scalar's byte offset (IntPtr.Zero, then
        // += 4) is such a local.
        private static int LocalParity(int[] records, int[] clauses, int depth, int parameters, int[] assumed, int local)
        {
            if (local < parameters) return Unknown;
            var hypothesis = new int[assumed.Length + 1];
            for (int i = 0; i < assumed.Length; i++)
            {
                if (assumed[i] == local) return Even;
                hypothesis[i] = assumed[i];
            }
            hypothesis[assumed.Length] = local;
            bool stored = false;
            for (int at = 0; at < records.Length; at += Width)
            {
                if (records[at + 1] != local) continue;
                if (records[at] == FrameAddress) return Unknown;
                if (records[at] != Store) continue;
                stored = true;
                if (Parity(records, new[] { at }, clauses, depth - 1, parameters, hypothesis) != Even) return Unknown;
            }
            return stored ? Even : Unknown;
        }
    }
}
