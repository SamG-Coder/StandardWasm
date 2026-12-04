using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class ReachabilityWasm
    {
        internal const int Table = 4;
        internal const int GlobalKey = int.MinValue + 18;
        internal const int Mark = 2, Contains = 3, Clear = 4, Add = 5, End = 6;

        internal static int Write(byte[] code, int used, int entry, int first, int roots, int marks, int pending, int pins,
            int handles, int[] globals)
        {
            if (code.Length - used < 512 || globals[0] > (code.Length - used - 512) / 24) return -3;
            if (entry == Mark) used = Walk(code, used, first, roots, marks, pending, pins, handles, globals);
            else if (entry == Contains) used = Find(code, used, marks);
            else if (entry == Clear) used = Reset(code, used, marks);
            else used = Append(code, used, marks, first + Contains);
            code[used++] = 0x0b;
            return used;
        }

        private static int Walk(byte[] code, int used, int first, int roots, int marks, int pending, int pins,
            int handles, int[] globals)
        {
            // Locals cursor, edge and limit are i32; the current receiver is eqref.
            code[used++] = 2; code[used++] = 3; code[used++] = 0x7f;
            code[used++] = 1; code[used++] = 0x6d;
            used = Call(code, used, first + Clear);
            for (int index = 0; index < globals[0]; index++)
            {
                // CLI statics, cached initialization failures and the runtime current thread are roots.
                int owner = StaticFields.Owner(globals, index), row = StaticFields.Row(globals, index);
                int storage = StaticFields.Storage(globals, index);
                if (owner < 0 || (row <= 0 && row != CurrentThreadWasm.RootKey && !InitializerFailures.IsCacheRow(owner, row)) ||
                    (!IsObjectReference(storage) && !StaticFields.IsReferenceCell(storage) && !IsValueLocation(storage))) continue;
                used = Index(code, used, 0x23, index);
                if (StaticFields.IsReferenceCell(storage))
                {
                    // The immutable global keeps the cell itself alive.
                    // Only its current payload is a CLI static root.
                    used = Const(code, used, 0);
                    used = Gc(code, used, 0x0b, StaticFields.CellVector(storage));
                }
                else if (IsValueLocation(storage))
                    used = ManagedValueLocationWasm.ReadRawSnapshot(code, used);
                used = Call(code, used, first + Add);
            }

            used = Seed(code, used, RootStackWasm.Table, roots, first + Add, 1);
            used = Seed(code, used, FinalizerQueueWasm.PendingTable, pending, first + Add, 1);
            // Live pins are [managed owner, encoded native address] pairs.
            if (pins >= 0) used = Seed(code, used, PinRegistryWasm.Table, pins, first + Add, 2);
            // Normal and Pinned handles contribute their target, not their occupancy marker. Weak ones do not
            // (decision 0220): a collection clears them when nothing else reaches their target.
            if (handles >= 0) used = SeedStrongHandles(code, used, handles, first + Add);

            used = Const(code, used, 0);
            used = Local(code, used, 0x21, 0);
            // Decision 0220 amendment (dependent handles): an outer loop reruns the worklist while the ephemeron scan
            // below marks dependents of marked targets, until nothing new is marked.
            code[used++] = 0x03; code[used++] = 0x40; // loop
            // The marked prefix doubles as a worklist. Appending a distinct
            // receiver extends the loop without revisiting an alias or cycle.
            used = BeginWasmLoop(code, used);
            used = StopAtGlobal(code, used, 0, marks);
            used = Local(code, used, 0x20, 0);
            used = Index(code, used, 0x25, Table);
            used = Local(code, used, 0x22, 3);
            used = Call(code, used, first); // typed edge count
            used = Local(code, used, 0x21, 2);
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, 1);
            used = BeginWasmLoop(code, used);
            used = Local(code, used, 0x20, 1);
            used = Local(code, used, 0x20, 2);
            used = StopAtLimit(code, used);
            used = Local(code, used, 0x20, 3);
            used = Local(code, used, 0x20, 1);
            used = Call(code, used, first + 1); // typed edge read
            used = Call(code, used, first + Add);
            used = Advance(code, used, 1);
            used = EndBeginWasmLoop(code, used);
            used = Advance(code, used, 0);
            used = EndBeginWasmLoop(code, used);
            if (handles >= 0)
            {
                used = MarkDependents(code, used, handles, first);
                used = Index(code, used, 0x23, marks);
                used = Local(code, used, 0x20, 0);
                code[used++] = 0x4b; // i32.gt_u: the scan marked something the worklist has not visited
                code[used++] = 0x0d; code[used++] = 0; // br_if the outer loop
            }
            code[used++] = 0x0b; // end loop
            return Index(code, used, 0x23, marks);
        }

        // Ephemerons (DependentHandles): a dependent handle whose target is marked marks its dependent, as CoreCLR's
        // dependent-handle scans promote a secondary only through its primary. Locals: index (2, i32), scratch (3, eqref).
        private static int MarkDependents(byte[] code, int used, int handles, int first)
        {
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, 2);
            used = BeginWasmLoop(code, used);
            used = StopAtGlobal(code, used, 2, handles);
            used = HandleMarker(code, used, 2, 3);
            used = Const(code, used, DependentHandles.DependentMarker);
            code[used++] = 0x46; // i32.eq
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, used, 0x20, 2);
            used = Index(code, used, 0x25, GcHandleWasm.Table);
            used = Call(code, used, first + Contains); // a null target is never marked
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, used, 0x20, 2);
            used = Const(code, used, 2);
            code[used++] = 0x6a;
            used = Index(code, used, 0x25, GcHandleWasm.Table); // the dependent; Add skips null and marked values
            used = Call(code, used, first + Add);
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            used = Advance(code, used, 2, 2);
            return EndBeginWasmLoop(code, used);
        }

        // Seeds each live handle entry whose marker is Normal or Pinned (3 or 4). Dependent handles' markers (5, 6;
        // DependentHandles) and the weak ones are never roots.
        // Locals: cursor (0, i32) and a scratch eqref (3).
        private static int SeedStrongHandles(byte[] code, int used, int count, int add)
        {
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, 0);
            used = BeginWasmLoop(code, used);
            used = StopAtGlobal(code, used, 0, count);
            used = HandleMarker(code, used, 0, 3);
            used = Const(code, used, GcHandleWasm.StrongMarker);
            code[used++] = 0x6b; // i32.sub
            used = Const(code, used, 1);
            code[used++] = 0x4d; // i32.le_u: marker - 3 is 0 (Normal) or 1 (Pinned); a freed 0 wraps above
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, used, 0x20, 0);
            used = Index(code, used, 0x25, GcHandleWasm.Table);
            used = Call(code, used, add);
            code[used++] = 0x0b;
            used = Advance(code, used, 0, 2);
            return EndBeginWasmLoop(code, used);
        }

        // [] -> [i32]: the marker of the handle pair at `cursor` (0 for a freed entry), using `scratch` (eqref).
        internal static int HandleMarker(byte[] code, int used, int cursor, int scratch)
        {
            used = Local(code, used, 0x20, cursor);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Index(code, used, 0x25, GcHandleWasm.Table);
            used = Local(code, used, 0x22, scratch);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; code[used++] = 0x7f; // if (result i32)
            used = Const(code, used, 0);
            code[used++] = 0x05;
            used = Local(code, used, 0x20, scratch);
            code[used++] = 0xfb; code[used++] = 0x16; code[used++] = 0x6c; // ref.cast (ref i31)
            code[used++] = 0xfb; code[used++] = 0x1e; // i31.get_u
            code[used++] = 0x0b;
            return used;
        }

        private static int Seed(byte[] code, int used, int table, int count, int add, int stride)
        {
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, 0);
            used = BeginWasmLoop(code, used);
            used = StopAtGlobal(code, used, 0, count);
            used = Local(code, used, 0x20, 0);
            used = Index(code, used, 0x25, table);
            used = Call(code, used, add);
            used = Advance(code, used, 0, stride);
            return EndBeginWasmLoop(code, used);
        }

        private static int Find(byte[] code, int used, int marks)
        {
            code[used++] = 1; code[used++] = 1; code[used++] = 0x7f; // cursor
            used = BeginWasmLoop(code, used);
            used = StopAtGlobal(code, used, 1, marks);
            used = Local(code, used, 0x20, 1);
            used = Index(code, used, 0x25, Table);
            used = Local(code, used, 0x20, 0);
            code[used++] = 0xd3; // ref.eq
            code[used++] = 0x04; code[used++] = 0x40;
            used = Const(code, used, 1);
            code[used++] = 0x0f;
            code[used++] = 0x0b;
            used = Advance(code, used, 1);
            used = EndBeginWasmLoop(code, used);
            return Const(code, used, 0);
        }

        private static int Reset(byte[] code, int used, int marks)
        {
            code[used++] = 0;
            used = Const(code, used, 0);
            used = Null(code, used);
            used = Index(code, used, 0x23, marks);
            used = TableOp(code, used, 17); // table.fill
            used = Const(code, used, 0);
            return Index(code, used, 0x24, marks);
        }

        private static int Append(byte[] code, int used, int marks, int contains)
        {
            code[used++] = 0;
            used = Local(code, used, 0x20, 0);
            code[used++] = 0xd1; // ref.is_null
            used = Local(code, used, 0x20, 0);
            used = Call(code, used, contains);
            code[used++] = 0x72; // i32.or
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x0f;
            code[used++] = 0x0b;
            return Push(code, used, Table, marks, 0);
        }

        internal static int Push(byte[] code, int used, int table, int count, int value)
        {
            used = Index(code, used, 0x23, count);
            used = TableOp(code, used, 16, table); // table.size
            code[used++] = 0x46;
            code[used++] = 0x04; code[used++] = 0x40;
            used = Null(code, used);
            used = Const(code, used, 1);
            used = TableOp(code, used, 15, table); // table.grow
            used = Const(code, used, -1);
            code[used++] = 0x46;
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x00;
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            used = Index(code, used, 0x23, count);
            used = Local(code, used, 0x20, value);
            used = Index(code, used, 0x26, table);
            used = Index(code, used, 0x23, count);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            return Index(code, used, 0x24, count);
        }

        internal static int BeginWasmLoop(byte[] code, int used)
        {
            code[used++] = 0x02; code[used++] = 0x40;
            code[used++] = 0x03; code[used++] = 0x40;
            return used;
        }

        internal static int EndBeginWasmLoop(byte[] code, int used)
        {
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; code[used++] = 0x0b;
            return used;
        }

        internal static int StopAtGlobal(byte[] code, int used, int local, int global)
        {
            used = Local(code, used, 0x20, local);
            used = Index(code, used, 0x23, global);
            return StopAtLimit(code, used);
        }

        private static int StopAtLimit(byte[] code, int used)
        {
            code[used++] = 0x4f; // i32.ge_u
            code[used++] = 0x0d; code[used++] = 1;
            return used;
        }

        internal static int Advance(byte[] code, int used, int local, int stride = 1)
        {
            used = Local(code, used, 0x20, local);
            used = Const(code, used, stride);
            code[used++] = 0x6a;
            return Local(code, used, 0x21, local);
        }

        internal static int Null(byte[] code, int used)
        {
            code[used++] = 0xd0; code[used++] = 0x6d;
            return used;
        }

        internal static int TableOp(byte[] code, int used, byte op, int table = Table)
        {
            code[used++] = 0xfc; code[used++] = op; code[used++] = (byte)table;
            return used;
        }

        internal static int Call(byte[] code, int used, int function) => Index(code, used, 0x10, function);

        internal static int Index(byte[] code, int used, byte opcode, int index)
        {
            code[used++] = opcode;
            return WasmBinary.Unsigned(code, used, index);
        }
    }
}
