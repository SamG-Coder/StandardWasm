using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class ScopedValuePinWasm
    {
        internal static int CopyIn(byte[] code, int used, int[] objects, int[] plans, int plan, int type,
            int address, int temporaries, int scratch, int sp, int stackBase, int limit, int spills, int maximum,
            SpillLayout spillFlags, int depth, ValueFieldProjections projections, int start)
        {
            used = Local(code, Const(code, used, 0), 0x21, address);
            used = Local(code, used, 0x20, 0);
            code[used++] = 0xd1; code[used++] = 0x45; // allow a null CLR byref to pass a zero pointer
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, Const(code, used, NativeAggregates.Size(plans, plan)), 0x21, address);
            used = StackAllocationWasm.Allocate(code, used, sp, stackBase, limit, address, address, scratch);
            int snapshot = BranchWasm.Temporary(temporaries, type, spillFlags);
            used = ManagedValueLocationWasm.ReadLocation(code, used, 0, type, projections, start);
            used = Local(code, used, 0x21, snapshot);
            used = NativeFrameWasm.StoreAggregate(code, used, plans, objects, plan, address,
                snapshot, type, type, spills, maximum, spillFlags, depth);
            code[used++] = 0x0b;
            return used;
        }

        // Decision 0186 (struct amendment, lane C2): lends the value cell in `location` to one P/Invoke
        // thunk call. A `ref T` parameter names one variable of type T, so the stub's `T*` reaches
        // exactly sizeof(T) bytes (C# defines pointer access only inside the pinned variable). Leaves
        // in `address` the shadow-stack copy's address, or 0 for a null location: the CLR pins a null
        // byref to the null pointer.
        internal static int Lend(byte[] code, int used, int[] objects, int[] plans, int plan, int type, int location,
            int address, int saved, int scratch, int temporaries, int sp, int stackBase, int limit, int spills, int maximum,
            SpillLayout spillFlags, int depth, ValueFieldProjections projections, int start)
        {
            used = Local(code, Const(code, used, 0), 0x21, address);
            used = LoadOperand(code, used, location, ValueLocation(type), ValueLocation(type));
            code[used++] = 0xd1; code[used++] = 0x45; // non-null location
            code[used++] = 0x04; code[used++] = 0x40;
            used = StackAllocationWasm.Begin(code, used, sp, saved);
            used = Local(code, Const(code, used, NativeAggregates.Size(plans, plan)), 0x21, address);
            used = StackAllocationWasm.Allocate(code, used, sp, stackBase, limit, address, address, scratch);
            int snapshot = BranchWasm.Temporary(temporaries, type, spillFlags);
            used = ManagedValueLocationWasm.ReadLocation(code, used, location, type, projections, start);
            used = Local(code, used, 0x21, snapshot);
            used = NativeFrameWasm.StoreAggregate(code, used, plans, objects, plan, address,
                snapshot, type, type, spills, maximum, spillFlags, depth);
            code[used++] = 0x0b;
            return used;
        }

        // Publishes the callee's writes (even when its result reports failure) and releases the copy.
        // The thunk's result may stay on the operand stack below this code; the block is balanced.
        internal static int Publish(byte[] code, int used, int[] plans, int plan, int type, int location, int address,
            int saved, int sp, int limit, ValueFieldProjections projections, int start)
        {
            used = Local(code, used, 0x20, address);
            code[used++] = 0x04; code[used++] = 0x40;
            used = LoadOperand(code, used, location, ValueLocation(type), ValueLocation(type));
            used = NativeAggregates.Load(code, used, plans, plan, address, 0);
            used = ManagedValueLocationWasm.WriteSnapshot(code, used, projections, start);
            used = StackAllocationWasm.Release(code, used, sp, limit, saved);
            code[used++] = 0x0b;
            return used;
        }

        internal static int CopyBack(byte[] code, int used, int[] plans, int plan, int type, int address,
            ValueFieldProjections projections, int start)
        {
            // The proven wrapper makes one non-reentrant synchronous call.
            // Publish writes even when the native return value reports failure.
            used = Local(code, used, 0x20, address);
            code[used++] = 0x04; code[used++] = 0x40;
            used = LoadOperand(code, used, 0, ValueLocation(type), ValueLocation(type));
            used = NativeAggregates.Load(code, used, plans, plan, address, 0);
            used = ManagedValueLocationWasm.WriteSnapshot(code, used, projections, start);
            code[used++] = 0x0b;
            return used;
        }
    }
}
