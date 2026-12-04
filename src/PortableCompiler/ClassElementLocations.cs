using PeLibrary;
using static PortableCompiler.BranchIl;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Lane C3b (#232, TableLayout's SorterObjectArray.QuickSort): `ldelema T` on a T[] of a class T, as C# emits
    // for `ref keys[i]` and for the tuple swap `(keys[i], keys[j]) = (keys[j], keys[i])`.
    //
    // A T& keeps its verifier type ReferenceLocation(T). Every other T& is the shared object cell (an
    // `(array (mut eqref))` owner), but a T[] is its own `(array (mut (ref null $T)))` vector. Mutable Wasm arrays
    // are invariant, so neither vector is a subtype of the other, and a location carries one of two owner kinds:
    // - The element address builds the usual (owner, index) pair over the T[] vector. Its null and bounds checks
    //   run at the ldelema, as on the CLR. No ArrayTypeMismatchException is possible: the array's static type is
    //   that exact vector, and Wasm array types admit no subtype.
    // - ldind.ref/stind.ref through a T& in such a body test the owner: the T[] vector is read or written
    //   directly, and anything else takes the existing object-cell path.
    // - Callees are compiled without that test, so such a location must not leave its body. Escape rejects any body
    //   in which a T& is consumed by anything other than a local store, a field or element read, arithmetic, or
    //   ldind.ref/stind.ref (so no call, return or field store), as a located -2.
    internal static class ClassElementLocations
    {
        // A class layout (not Object, String, an interface, an array or a value type) whose T[] has its own vector.
        internal static bool IsElementClass(int[] objects, int type) =>
            type >= ObjectLayouts.FirstClass && type - ObjectLayouts.FirstClass < objects[0] &&
            !ObjectLayouts.IsValueType(objects, type) && !ObjectLayouts.IsInterface(objects, type) &&
            ObjectLayouts.ArrayElementKey(objects, type) == 0;

        // The element location type of an ObjectElementAddress over `vector`, or 0 for the other element kinds.
        internal static int Location(int[] objects, int vector)
        {
            int element = ObjectLayouts.ArrayElementKey(objects, vector);
            return element != 0 && IsElementClass(objects, element) ? LocationFromIdentity(objects, element) : 0;
        }

        // The T[] vector a T& may own in a body with class element addresses, or 0.
        internal static int Vector(int[] objects, int location)
        {
            if (!IsReferenceLocation(location)) return 0;
            int element = CellValue(location);
            return IsElementClass(objects, element) ? ObjectLayouts.FindArray(objects, element) : 0;
        }

        internal static bool Present(int[] records, int[] objects)
        {
            for (int slot = 0; slot < records.Length; slot += Width)
                if (records[slot] == ObjectElementAddress && Location(objects, records[slot + 1]) != 0) return true;
            return false;
        }

        // No reachable record may consume a reference location unless it is one that cannot carry it out of this
        // body. Returns the failing record's pc, or -1.
        internal static int Escape(int[] records, int[] depths, int[] states, int maximum, int[] objects)
        {
            if (!Present(records, objects)) return -1;
            for (int pc = 0; pc < depths.Length && pc * Width < records.Length; pc++)
            {
                if (depths[pc] == 0) continue;
                int kind = records[pc * Width];
                if (kind == Load || kind == Store || kind == Constant || kind == GetField || kind == ArrayGet ||
                    kind == ArrayLength || kind == ObjectElementAddress || kind == LoadObjectIndirect ||
                    kind == StoreObjectIndirect || kind == Nop || kind == Dup || kind == Pop || kind == Binary ||
                    kind == ConvertInteger || kind == NullLiteral) continue;
                // Every transition pushes at most one value (StackDepths.Push), so the slots below the successor's
                // depth minus one were not consumed. A record without a reached successor (a return, a throw, a
                // branch) may have consumed all of them.
                int depth = depths[pc] - 1, next = records[pc * Width + 2];
                int untouched = next > 0 && next < depths.Length && depths[next] != 0 ? depths[next] - 2 : 0;
                for (int i = untouched < 0 ? 0 : untouched; i < depth; i++)
                    if (IsReferenceLocation(states[pc * maximum + i])) return pc;
            }
            return -1;
        }

        // ldind.ref: [T&] -> [eqref]. Opens `if (owner is T[]) { T[][index] } else {` for the object-cell read.
        internal static int OpenRead(byte[] code, int used, int address, int vector)
        {
            used = TestOwner(code, used, address, vector);
            code[used++] = 0x04; // if
            code[used++] = 0x6d; // eqref, the object cell's element type
            used = ManagedLocationWasm.AccessElement(code, used, address, vector);
            used = Gc(code, used, 0x0b, vector); // array.get
            code[used++] = 0x05; // else
            return used;
        }

        // stind.ref: [T&, T] -> []. The stack checked that the value is assignable to T, so the cast is exact.
        internal static int OpenWrite(byte[] code, int used, int address, int source, int vector, int[] objects)
        {
            used = TestOwner(code, used, address, vector);
            code[used++] = 0x04; // if
            code[used++] = 0x40; // void
            used = ManagedLocationWasm.AccessElement(code, used, address, vector);
            if (source >= 0) used = Local(code, used, 0x20, source);
            else
            {
                code[used++] = 0xd0; // ref.null eq
                code[used++] = 0x6d;
            }
            code[used++] = 0xfb;
            code[used++] = 0x17; // ref.cast null $T
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(ObjectLayouts.Representation(objects, ObjectLayouts.ArrayElementKey(objects, vector))));
            used = Gc(code, used, 0x0e, vector); // array.set
            code[used++] = 0x05; // else
            return used;
        }

        private static int TestOwner(byte[] code, int used, int address, int vector)
        {
            used = ManagedLocationWasm.LoadField(code, used, address, 0);
            code[used++] = 0xfb;
            code[used++] = 0x14; // ref.test (ref $vector)
            return WasmBinary.Signed(code, used, WasmBinary.HeapType(vector));
        }
    }
}
