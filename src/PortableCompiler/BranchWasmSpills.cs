using static PortableCompiler.BranchIl;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // BranchWasm, spill banks: which Wasm local holds each verified stack slot, by stack type and the
    // extra banks a body needs, and reloading a spilled operand for a typed call.
    // One function body's spill layout: which extra banks it needs (Flags) and, densely, which class
    // types its verified states hold. Classes were banked by module-wide layout ID, so a body that
    // spilled one value of class n declared banks for every class below n: about 7,000 to 36,000 locals
    // per WinForms frame, which overflowed Edge's worker stack 12 frames deep (#232).
    internal sealed class SpillLayout
    {
        internal int Flags;
        internal int[] ClassBanks;  // (class type - FirstClass) -> dense bank + 1, 0 for none; null: one bank per class
        internal int[] BankClasses; // dense bank -> class type
        internal int ClassCount;
        internal bool Missed;
    }

    internal static partial class BranchWasm
    {
        internal static int Spill(int first, int maximum, SpillLayout spillFlags, int type, int depth) =>
            type == NullValue ? first - 1 : first + SpillBank(type, spillFlags) * maximum + depth;

        // A class's value temporary (one per class the body names, or per class with no dense map),
        // through the same map as its spill bank; a class outside it marks the layout Missed.
        internal static int Temporary(int temporaries, int type, SpillLayout layout) => temporaries + ClassBank(type, layout);

        // Adds a class type's dense bank to a layout being built (Emit), once.
        // A type in the class range that does not take a class bank is cached as -1, so the bank
        // predicates run once per type, not once per verified stack slot.
        private static void AddClassBank(SpillLayout layout, int type, int flags, int classBase, int classes)
        {
            if (type < FirstClass || type >= FirstClass + classes || layout.ClassBanks[type - FirstClass] != 0) return;
            if (SpillBank(type, flags, null) < classBase)
            {
                layout.ClassBanks[type - FirstClass] = -1;
                return;
            }
            layout.BankClasses[layout.ClassCount] = type;
            layout.ClassBanks[type - FirstClass] = ++layout.ClassCount;
        }

        // A class type's spill bank: its dense index in this function's layout, or (no dense map) its
        // layout ID. A class the dense map lacks marks the layout Missed: the caller's next pass emits that
        // function with one bank per class, which is always complete.
        private static int ClassBank(int type, SpillLayout layout)
        {
            if (layout == null || layout.ClassBanks == null) return type - FirstClass;
            int index = type - FirstClass;
            int bank = index < layout.ClassBanks.Length ? layout.ClassBanks[index] : 0;
            if (bank > 0) return bank - 1;
            layout.Missed = true;
            return 0;
        }

        private static int ExtraSpillBanks(int flags) =>
            (flags & 1) + (flags >> 1 & 1) + (flags >> 2 & 1) + (flags >> 3 & 1) + (flags >> 4 & 1) + (flags >> 5 & 1) + (flags >> 6 & 1);

        // The stack type of the extra bank at `index`: banks follow in the order location, span,
        // vector, vector pair, wide value, wide tuple array and Vector128<UInt16> (Stage 323), each present only when some verified state needs it.
        private static int ExtraBankType(int index, int flags)
        {
            int[] order = { ObjectLocation, ObjectSpan, SimdVectors.Tag(1, 0x08), SimdVectors.Pair(SimdVectors.Tag(4, 0x0a)),
                WideTuples.Value, WideTuples.TupleArray, Vector128Word };
            for (int bit = 0; bit < 7; bit++)
            {
                if ((flags >> bit & 1) == 0) continue;
                if (index-- == 0) return order[bit];
            }
            return ObjectSpan;
        }

        // The index of the extra bank `bit` among the present ones.
        private static int ExtraBank(int bit, int flags)
        {
            int index = 0;
            for (int i = 0; i < bit; i++) index += flags >> i & 1;
            return index;
        }

        // The gap between primitive tags and layout IDs has no Wasm locals.
        private static int SpillBank(int type, SpillLayout layout) => SpillBank(type, layout == null ? 0 : layout.Flags, layout);

        private static int SpillBank(int type, int flags, SpillLayout layout) =>
            // NativeZero already spills as Native. Use its otherwise vacant bank
            // for native arrays without increasing the engine's local pressure.
            type == ConstructorAddress || FlatInlineArrays.IsLocation(type) || FixedBufferElements.IsLocation(type) ? I32 - 1 :
            PeLibrary.RuntimeTypeMetadata.IsStorage(type) || IsValueLocation(type) ? ObjectReference - 1 :
            // A base Delegate slot currently accepts EventHandler lists only.
            // Both types have the same physical storage but distinct CLI stack identities.
            // Stage 221: general delegate keys share the invocation-list bank (decision 0092).
            type == DelegateReference || PeLibrary.DelegateShapes.IsKey(type) ? EventHandlerReference - 1 :
            type == CharacterSpanCallback ? Delegate - 1 :
            // ReinterpretManagedLocation is verifier-only. Both nominal
            // views keep the same reference in the shared location bank.
            IsManagedLocation(type) ? LastScalarBank :
            IsSpan(type) ? LastScalarBank + ExtraBank(1, flags) :
            SimdVectors.IsVector(type) ? LastScalarBank + ExtraBank(2, flags) :
            SimdVectors.IsPair(type) ? LastScalarBank + ExtraBank(3, flags) :
            WideTuples.IsWide(type) ? LastScalarBank + ExtraBank(4, flags) :
            type == WideTuples.TupleArray ? LastScalarBank + ExtraBank(5, flags) :
            type == Vector128Word ? LastScalarBank + ExtraBank(6, flags) :
            type >= FirstClass ? LastScalarBank + ExtraSpillBanks(flags) + ClassBank(type, layout) :
                (type == NativeZero ? Native : type == NativeVector ? NativeZero : type) - 1;

        internal static int LoadOperand(byte[] code, int used, int local, int source, int target)
        {
            if (IsValueLocation(source))
            {
                // Cell operands spill as eqref. Restore their physical type at a typed call.
                used = Local(code, used, 0x20, local);
                code[used++] = 0xfb;
                code[used++] = 0x17; // ref.cast null
                return WasmBinary.Signed(code, used, WasmBinary.ValueLocationHeap);
            }
            if (source != NativeZero || target != NullPointer) return Local(code, used, 0x20, local);
            code[used++] = 0xd0; // ref.null none
            code[used++] = StackSpillWasm.NullRef;
            return used;
        }
    }
}
