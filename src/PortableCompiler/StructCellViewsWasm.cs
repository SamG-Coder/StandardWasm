using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0222 amendment (#232, swarm G1; decision 0222 is lane C2's): a StructByteSpan (ReadOnlySpan<T> of a blittable struct
    // T) may also view T[]'s struct-cell vector (decision 0211), Graphics.DrawLines/FillRectangles' `points.AsSpan()`. The descriptor is
    // every span's (owner, start, length). For a cell owner the start and length are bytes, start = element index * sizeof(T), so
    // StructByteSpan's length and slicing arithmetic is unchanged; an element is the cell at start / sizeof(T) + index.
    internal static class StructCellViewsWasm
    {
        // [value span] -> [StructByteSpan] over the same owner, with start and length scaled by sizeof(T). A default span stays the
        // default view. A byte length past Int32.MaxValue traps: no engine holds such an array of T.
        internal static int Convert(byte[] code, int used, int view, int target, int size)
        {
            used = Local(code, used, 0x20, view);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04;
            used = WasmBinary.ValueType(code, used, StructByteSpan);
            code[used++] = 0xd0; // ref.null: the empty default view
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(StructByteSpan));
            code[used++] = 0x05;
            used = SpanWasm.LoadField(code, used, view, 2);
            used = Const(code, used, int.MaxValue / size);
            code[used++] = 0x4b; // i32.gt_u
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x00; // unreachable
            code[used++] = 0x0b;
            used = SpanWasm.LoadField(code, used, view, 0);
            used = SpanWasm.LoadField(code, used, view, 1);
            used = Const(code, used, size);
            code[used++] = 0x6c; // i32.mul
            used = SpanWasm.LoadField(code, used, view, 2);
            used = Const(code, used, size);
            code[used++] = 0x6c;
            used = Gc(code, used, 0, ObjectSpan); // struct.new span descriptor
            code[used++] = 0x0b;
            return Local(code, used, 0x21, target);
        }

        // [] -> [T]: the value of the cell at element `element` (an i32 local) of the view's cell-vector owner `array`. A null cell is
        // T's default value (decision 0211's lazily created cells), as for ldelem.
        internal static int ReadCell(byte[] code, int used, int array, int type, int view, int element,
            ValueFieldProjections projections, int start)
        {
            used = Cell(code, used, array, view, element);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04;
            used = WasmBinary.ValueType(code, used, type);
            code[used++] = 0xd0; // ref.null: the default value
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(type));
            code[used++] = 0x05;
            used = Cell(code, used, array, view, element);
            used = ManagedValueLocationWasm.ReadSnapshot(code, used, type, projections, start);
            code[used++] = 0x0b;
            return used;
        }

        private static int Cell(byte[] code, int used, int array, int view, int element)
        {
            used = SpanWasm.LoadField(code, used, view, 0);
            code[used++] = 0xfb;
            code[used++] = 0x16; // ref.cast nonnull
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(array));
            used = Local(code, used, 0x20, element);
            return Gc(code, used, 0x0b, array); // array.get
        }

        // [StructByteSpan view] -> [native address] for a read-only pin. GetPinnableReference returns a null reference for an empty or
        // default view, so the address is 0 then. A native view (null owner) pins at its own address (the start). A byte owner, or a
        // struct-cell owner (`array`, 0 when no T[] is in the program), is copied to a fresh shadow-stack block: bytes one by one, and
        // cells through T's native aggregate plan (decision 0071). StructByteSpans.LowerPins proved nothing writes through the pointer.
        internal static int Pin(byte[] code, int used, int view, int address, int array, int type, int plan, int size,
            int counter, int cursor, int value, int sp, int stackBase, int stackLimit, int scratch,
            int[] plans, int[] objects, int spills, int maximum, SpillLayout spillFlags, int depth,
            ValueFieldProjections projections, int start)
        {
            used = Local(code, Const(code, used, 0), 0x21, address);
            used = Local(code, used, 0x20, view);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x04; code[used++] = 0x40; // a non-default view
            used = SpanWasm.LoadField(code, used, view, 2);
            code[used++] = 0x04; code[used++] = 0x40; // a nonempty view
            used = SpanWasm.LoadField(code, used, view, 0);
            code[used++] = 0xd1; // ref.is_null: a native view
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, SpanWasm.LoadField(code, used, view, 1), 0x21, address);
            code[used++] = 0x05;
            used = Local(code, SpanWasm.LoadField(code, used, view, 2), 0x21, counter); // the byte size
            used = StackAllocationWasm.Allocate(code, used, sp, stackBase, stackLimit, counter, address, scratch);
            used = SpanWasm.LoadField(code, used, view, 0);
            code[used++] = 0xfb; code[used++] = 0x14; // ref.test (non-null) Bytes
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(Bytes));
            code[used++] = 0x04; code[used++] = 0x40; // a byte owner: copy the view's bytes
            used = Local(code, Const(code, used, 0), 0x21, counter);
            used = Loop(code, used, counter, view, 0, 2);
            used = Local(code, used, 0x20, address);
            used = Local(code, used, 0x20, counter);
            code[used++] = 0x6a; // address + i
            used = SpanWasm.LoadField(code, used, view, 0);
            code[used++] = 0xfb; code[used++] = 0x16; // ref.cast nonnull Bytes
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(Bytes));
            used = SpanWasm.LoadField(code, used, view, 1);
            used = Local(code, used, 0x20, counter);
            code[used++] = 0x6a; // start + i
            used = Gc(code, used, 0x0d, Bytes); // array.get_u
            used = LinearMemoryWasm.Store(code, used, 0x52); // stind.i1
            used = EndLoop(code, used, counter);
            code[used++] = 0x05; // a struct-cell owner: store each element through T's native plan
            if (array == 0) code[used++] = 0x00; // unreachable: no T[] exists to own the view
            else
            {
                used = Local(code, Const(code, used, 0), 0x21, counter);
                used = Loop(code, used, counter, view, size, 2);
                // The cell's element: start / sizeof(T) + i.
                used = SpanWasm.LoadField(code, used, view, 1);
                used = Const(code, used, size);
                code[used++] = 0x6e; // i32.div_u
                used = Local(code, used, 0x20, counter);
                code[used++] = 0x6a;
                used = Local(code, used, 0x21, cursor);
                used = ReadCell(code, used, array, type, view, cursor, projections, start);
                used = Local(code, used, 0x21, value);
                used = ValueFieldsWasm.Materialize(code, used, type, value);
                used = Local(code, used, 0x21, value);
                // The element's address: address + i * sizeof(T).
                used = Local(code, used, 0x20, address);
                used = Local(code, used, 0x20, counter);
                used = Const(code, used, size);
                code[used++] = 0x6c;
                code[used++] = 0x6a;
                used = Local(code, used, 0x21, cursor);
                used = NativeAggregates.Store(code, used, plans, objects, plan, cursor, 0, value, spills, maximum, spillFlags, depth);
                used = EndLoop(code, used, counter);
            }
            code[used++] = 0x0b; // byte or cell owner
            code[used++] = 0x0b; // native or managed owner
            code[used++] = 0x0b; // nonempty view
            code[used++] = 0x0b; // non-default view
            return used;
        }

        // block; loop; br_if out when counter >= view.length (bytes), or >= view.length / size elements when size > 0.
        private static int Loop(byte[] code, int used, int counter, int view, int size, byte field)
        {
            code[used++] = 0x02; code[used++] = 0x40;
            code[used++] = 0x03; code[used++] = 0x40;
            used = Local(code, used, 0x20, counter);
            used = SpanWasm.LoadField(code, used, view, field);
            if (size > 0)
            {
                used = Const(code, used, size);
                code[used++] = 0x6e; // i32.div_u
            }
            code[used++] = 0x4f; // i32.ge_u
            code[used++] = 0x0d; code[used++] = 1; // br_if out of the block
            return used;
        }

        private static int EndLoop(byte[] code, int used, int counter)
        {
            used = Local(code, used, 0x20, counter);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, counter);
            code[used++] = 0x0c; code[used++] = 0; // continue
            code[used++] = 0x0b; // loop
            code[used++] = 0x0b; // block
            return used;
        }
    }
}
