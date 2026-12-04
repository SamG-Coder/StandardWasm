using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.ReachabilityWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0220 amendment (lane A, Stage 799): System.Runtime.DependentHandle, the ephemeron behind
    // ConditionalWeakTable<TKey, TValue> (SharedArrayPool<T>'s per-thread buckets, WinForms' per-object state).
    //
    // A dependent handle takes two consecutive pairs of decision 0220's handle table:
    //   [target, i31(DependentMarker)] [dependent, i31(DependentValueMarker)]
    // Its token is the first pair's, (slot + 2) * 2, so GCHandle's decoder validates it. Neither marker seeds the mark
    // (ReachabilityWasm.SeedStrongHandles seeds only Normal and Pinned).
    //
    // The CLR keeps the dependent alive exactly while the target is alive, and clears both when the target dies. A
    // collection (FinalizerQueueWasm.Discover) models that: ReachabilityWasm.Walk marks the dependent of every marked
    // target until nothing new is marked (an ephemeron fixpoint, in both of Discover's marks), and after the second mark
    // a dependent handle whose target is still unmarked loses its target and its dependent, in the phase CoreCLR clears
    // dependent handles (with the resurrection-tracking weak ones, after finalization). Without a collection the handle
    // holds both, as a CLR handle does while no GC runs.
    internal static class DependentHandles
    {
        internal const int Allocate = 1, GetTarget = 2, GetDependent = 3, GetBoth = 4, SetDependent = 5, SetTargetToNull = 6,
            Free = 7, FreeVoid = 8;
        internal const int DependentMarker = 5, DependentValueMarker = 6;

        // The primitive `row` implements, or 0. Bodies are replaced whole: they are the runtime's own (FCalls, or the
        // managed fast/slow wrappers around them).
        internal static int Identify(byte[] image, int[] layout, int[] heaps, int row)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0) return 0;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            int operation =
                MatchesAscii(image, heaps, name, "InternalAlloc") || MatchesAscii(image, heaps, name, "InternalAllocWithGCTransition")
                    ? Allocate :
                MatchesAscii(image, heaps, name, "InternalGetTarget") ? GetTarget :
                MatchesAscii(image, heaps, name, "InternalGetDependent") ? GetDependent :
                MatchesAscii(image, heaps, name, "InternalGetTargetAndDependent") ? GetBoth :
                MatchesAscii(image, heaps, name, "InternalSetDependent") ? SetDependent :
                MatchesAscii(image, heaps, name, "InternalSetTargetToNull") ? SetTargetToNull :
                MatchesAscii(image, heaps, name, "InternalFree") ? Free :
                MatchesAscii(image, heaps, name, "InternalFreeWithGCTransition") ? FreeVoid : 0;
            if (operation == 0) return 0;
            byte[] signature =
                operation == Allocate ? new byte[] { 0, 2, 0x18, 0x1c, 0x1c } :
                operation == GetBoth ? new byte[] { 0, 2, 0x1c, 0x18, 0x10, 0x1c } :
                operation == SetDependent ? new byte[] { 0, 2, 1, 0x18, 0x1c } :
                operation == SetTargetToNull || operation == FreeVoid ? new byte[] { 0, 1, 1, 0x18 } :
                operation == Free ? new byte[] { 0, 1, 2, 0x18 } : new byte[] { 0, 1, 0x1c, 0x18 };
            if (!Signature(image, layout, heaps, row, signature)) return 0;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return 0;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            return ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System.Runtime", "DependentHandle")
                ? operation : 0;
        }

        private static bool Signature(byte[] image, int[] layout, int[] heaps, int row, byte[] expected)
        {
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            if (size != expected.Length || size > end - next[0]) return false;
            for (int i = 0; i < size; i++)
                if (image[next[0] + i] != expected[i]) return false;
            return true;
        }

        internal static bool Matches(int operation, int[] signatures, int offset, int arity)
        {
            int result = signatures[offset];
            if (operation == Allocate)
                return arity == 2 && result == Native &&
                    signatures[offset + 1] == ObjectLayouts.ObjectReference && signatures[offset + 2] == ObjectLayouts.ObjectReference;
            if (signatures[offset + 1] != Native) return false;
            if (operation == GetTarget || operation == GetDependent) return arity == 1 && result == ObjectLayouts.ObjectReference;
            if (operation == GetBoth)
                return arity == 2 && result == ObjectLayouts.ObjectReference &&
                    IsReferenceLocation(signatures[offset + 2]) && CellValue(signatures[offset + 2]) == ObjectLayouts.ObjectReference;
            if (operation == SetDependent) return arity == 2 && result == Void && signatures[offset + 2] == ObjectLayouts.ObjectReference;
            if (operation == Free) return arity == 1 && result == I32;
            return arity == 1 && result == Void;
        }

        // `count` is the handle table's global; `failure` throws InvalidOperationException for a token that names no live
        // dependent handle; `vector` is the Object cell vector (GetBoth's out parameter).
        internal static int WriteBody(byte[] code, int used, int operation, int count, int failure, int vector, int location,
            ValueFieldProjections projections)
        {
            if (code.Length - used < 256) return -3;
            if (operation == Allocate) return Allocated(code, used, count);
            // Locals after the parameters: the slot (i32) and, for GetBoth, the dependent (eqref).
            int arity = operation == GetBoth || operation == SetDependent ? 2 : 1;
            int slot = arity, dependent = arity + 1;
            if (operation == GetBoth) { code[used++] = 2; code[used++] = 1; code[used++] = 0x7f; code[used++] = 1; code[used++] = 0x6d; }
            else { code[used++] = 1; code[used++] = 1; code[used++] = 0x7f; }
            used = Decode(code, used, slot, count, failure);
            if (operation == GetTarget) used = Read(code, used, slot, 0);
            else if (operation == GetDependent) used = Read(code, used, slot, 2);
            else if (operation == GetBoth)
            {
                used = Read(code, used, slot, 2);
                used = Local(code, used, 0x21, dependent);
                used = ValueFieldProjectionWasm.Write(code, used, 0, 1, dependent, vector, location, projections);
                used = Read(code, used, slot, 0);
            }
            else if (operation == SetDependent) used = Store(code, used, slot, 2, 1);
            else if (operation == SetTargetToNull) used = Store(code, used, slot, 0, -1);
            else
            {
                // The CLR frees both pairs; the token is never reused (decision 0220).
                used = Local(code, used, 0x20, slot);
                used = Null(code, used);
                used = Const(code, used, 4);
                used = TableOp(code, used, 17, GcHandleWasm.Table); // table.fill
                if (operation == Free) used = Const(code, used, 1); // freed without a GC transition
            }
            code[used++] = 0x0b;
            return used;
        }

        private static int Allocated(byte[] code, int used, int count)
        {
            const int target = 0, dependent = 1, slot = 2;
            code[used++] = 1; code[used++] = 1; code[used++] = 0x7f;
            used = Null(code, used);
            used = Const(code, used, 4);
            used = TableOp(code, used, 15, GcHandleWasm.Table); // table.grow by two pairs
            used = Local(code, used, 0x22, slot);
            used = Const(code, used, -1);
            code[used++] = 0x46;
            code[used++] = 0x04; code[used++] = 0x40; code[used++] = 0x00; code[used++] = 0x0b; // exhaustion traps
            used = Pair(code, used, slot, 0, target, DependentMarker);
            used = Pair(code, used, slot, 2, dependent, DependentValueMarker);
            used = Local(code, used, 0x20, slot);
            used = Const(code, used, 4);
            code[used++] = 0x6a;
            used = Index(code, used, 0x24, count);
            used = Local(code, used, 0x20, slot);
            used = Const(code, used, 2);
            code[used++] = 0x6a;
            used = Const(code, used, 1);
            code[used++] = 0x74; // token = (slot + 2) * 2, as GCHandle's
            code[used++] = 0x0b;
            return used;
        }

        private static int Pair(byte[] code, int used, int slot, int offset, int value, int marker)
        {
            used = Local(code, used, 0x20, slot);
            if (offset != 0) { used = Const(code, used, offset); code[used++] = 0x6a; }
            used = Local(code, used, 0x20, value);
            used = Index(code, used, 0x26, GcHandleWasm.Table);
            used = Local(code, used, 0x20, slot);
            used = Const(code, used, offset + 1);
            code[used++] = 0x6a;
            used = Const(code, used, marker);
            code[used++] = 0xfb; code[used++] = 0x1c; // ref.i31
            return Index(code, used, 0x26, GcHandleWasm.Table);
        }

        // GCHandle's decoder, then the entry must be a dependent handle's first pair.
        private static int Decode(byte[] code, int used, int slot, int count, int failure)
        {
            used = GcHandleWasm.DecodeToken(code, used, slot, count, failure);
            used = Local(code, used, 0x20, slot);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Index(code, used, 0x25, GcHandleWasm.Table);
            code[used++] = 0xfb; code[used++] = 0x16; code[used++] = 0x6c; // ref.cast (ref i31): live markers are i31
            code[used++] = 0xfb; code[used++] = 0x1e; // i31.get_u
            used = Const(code, used, DependentMarker);
            code[used++] = 0x47; // i32.ne
            code[used++] = 0x04; code[used++] = 0x40;
            if (failure >= 0) used = Call(code, used, failure);
            code[used++] = 0x00;
            code[used++] = 0x0b;
            return used;
        }

        private static int Read(byte[] code, int used, int slot, int offset)
        {
            used = Local(code, used, 0x20, slot);
            if (offset != 0) { used = Const(code, used, offset); code[used++] = 0x6a; }
            return Index(code, used, 0x25, GcHandleWasm.Table);
        }

        private static int Store(byte[] code, int used, int slot, int offset, int value)
        {
            used = Local(code, used, 0x20, slot);
            if (offset != 0) { used = Const(code, used, offset); code[used++] = 0x6a; }
            used = value < 0 ? Null(code, used) : Local(code, used, 0x20, value);
            return Index(code, used, 0x26, GcHandleWasm.Table);
        }
    }
}
