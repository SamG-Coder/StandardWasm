using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0218: Array.Copy into a System.Array-typed destination, from a source that is statically a
    // vector S of reference elements (List<T>'s ICollection.CopyTo, reached from WinForms' Control.CreateControl).
    // The destination's vector type is known only at run time, so each call site calls a helper generated per S
    // once the module's vector layouts are final:
    //
    //   (S source, int32 sourceIndex, eqref destination, int32 destinationIndex, int32 length) -> void
    //
    // It checks in CoreCLR CopyImpl's order: null source, then null destination (ArgumentNull), negative length,
    // then negative source and destination indices (ArgumentOutOfRange), then the source and destination ranges
    // against each actual vector's length (Argument). Then one arm per registered reference-element vector V
    // tests the destination (ref.test is exact: Wasm array types of distinct element types are distinct):
    //   V == S                                  array.copy (it handles a source equal to its destination)
    //   element(S) assignable to element(V)     element loop, each store cast to V's element representation
    //   element(V) an exactly testable class    element loop; a non-null element that fails ref.test raises
    //     below element(S), or element(S) an    InvalidCast (decision 0054) after the earlier stores, as
    //     interface or Object                   CoreCLR's CopyImplSlow does
    //   both exact classes, neither assignable  CoreLib's ThrowHelper.ThrowArrayTypeMismatchException, so a
    //                                           managed catch observes the real exception object
    // Any other destination (an interface downcast, a value-type or primitive element: boxing, unboxing or
    // widening, which the CLR performs) reaches `unreachable`: never a guessed copy. A primitive source is
    // diagnosed in StackDepths instead, because packed heaps erase CLI element distinctions (bool/byte, int/uint).
    internal sealed class ArrayCopyInto
    {
        private const int Capacity = 64;
        private readonly int[] sources = new int[Capacity];
        private readonly int[] heads = new int[Capacity];
        private int count;
        private int mismatch = -1;

        // Whether the record copies a reference-element vector into an Array-typed destination.
        internal static bool IsDynamic(int[] objects, int source, int destination) =>
            IsArrayBase(objects, destination) && IsReferenceVector(objects, source);

        private static bool IsReferenceVector(int[] objects, int type) =>
            type >= FirstClass && type - FirstClass < objects[0] && ArrayElement(objects, type) != 0 &&
            IsReferenceElement(objects, ArrayElementKey(objects, type));

        private static bool IsReferenceElement(int[] objects, int element) =>
            element != 0 && IsObjectReference(element) && !IsValueType(objects, element) && !IsEnumKey(element);

        // A call site: the fixup chain of S's helper (WasmIndexFixups.WriteAt), or -3 when the table is full.
        internal int Chain(int source)
        {
            for (int index = 0; index < count; index++)
                if (sources[index] == source) return index;
            if (count == Capacity) return -3;
            sources[count] = source;
            return count++;
        }

        internal int[] Heads => heads;
        internal int Count => count;
        internal int Source(int index) => sources[index];

        // Binds the mismatch thrower when the method reaches a copy into an Array-typed destination.
        internal int BindFailures(BundleImages bundle, int[] records, int[] depths, int[] states, int maximum, int[] owners,
            int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects,
            int functions, int[] location)
        {
            for (int pc = 0; pc < depths.Length && mismatch < 0; pc++)
            {
                int slot = pc * BranchIl.Width;
                if (records[slot] != BranchIl.ArrayCopy || depths[pc] == 0 || (records[slot + 3] & ArrayCopyMetadata.BlockCopy) != 0)
                    continue;
                // depths[pc] is the stack depth before the record plus one (0 marks unreachable code).
                int arity = records[slot + 1], start = pc * maximum + depths[pc] - 1 - arity;
                if (!IsDynamic(objects, states[start], states[start + (arity == 3 ? 1 : 2)])) continue;
                if (location.Length != 0) location[2] = pc;
                functions = BindMismatch(bundle, owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions);
                if (functions < 0) return functions;
            }
            return functions;
        }

        // Registers ThrowHelper.ThrowArrayTypeMismatchException (static, no parameters, void) from CoreLib.
        internal int BindMismatch(BundleImages bundle, int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices,
            int[] arities, int[] offsets, int[] signatures, int[] objects, int functions)
        {
            if (mismatch >= 0) return functions;
            var identity = new int[2];
            int status = RuntimeTypeTokens.FindCoreType(bundle, "ThrowHelper", identity);
            if (status < 0) return status == -6 ? -2 : status;
            int owner = identity[0];
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            int row = FindThrower(image, heaps, layout, identity[1]);
            if (row <= 0) return -2;
            if (indices[bases[owner] + row] == 0)
            {
                functions = MethodCompiler.Register(bundle, image, layout, heaps, owner, row, 0, owners, rows, contexts,
                    bases, indices, arities, offsets, signatures, objects, functions);
                if (functions < 0) return functions;
            }
            mismatch = indices[bases[owner] + row] - 1;
            return functions;
        }

        private static int FindThrower(byte[] image, int[] heaps, int[] layout, int type)
        {
            var range = new int[2];
            if (MethodRange(image, heaps, layout, type, range) < 0) return 0;
            var cursor = new int[1];
            for (int row = range[0]; row < range[1]; row++)
            {
                if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0 ||
                    !ImageBytes.MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3),
                        "ThrowArrayTypeMismatchException")) continue;
                int end = SignatureReader.ReadStatic(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4), 0, cursor);
                if (end >= 0 && SignatureReader.TakeElement(image, cursor, end, SignatureReader.Void) && cursor[0] == end)
                    return row;
            }
            return 0;
        }

        // The helper's signature: void (S, int32, Object, int32, int32).
        internal static void WriteSignature(int[] signatures, int offset, int source)
        {
            signatures[offset] = Void;
            signatures[offset + 1] = source;
            signatures[offset + 2] = I32;
            signatures[offset + 3] = ObjectReference;
            signatures[offset + 4] = I32;
            signatures[offset + 5] = I32;
        }

        private const int SourceLocal = 0, SourceIndex = 1, Destination = 2, DestinationIndex = 3, Length = 4,
            Cursor = 5, Element = 6;

        // The body of S's helper. `hostImports` offsets the CoreLib thrower's index.
        internal int Write(byte[] code, int used, int[] objects, int source, int hostImports, BundleImages bundle)
        {
            if (mismatch < 0) return -2;
            if (code.Length - used < 160 + 2 * ArrayValueGuard.TestCapacity) return -3;
            code[used++] = 2; // local groups: one i32 cursor, one eqref element
            code[used++] = 1; code[used++] = 0x7f;
            code[used++] = 1; code[used++] = 0x6d;
            used = ThrowIfNull(code, used, SourceLocal);
            used = ThrowIfNull(code, used, Destination);
            // Decision 0218 amendment: a destination that may be a rank-2 array traps where CoreCLR checks rank.
            // The source is a reference-element vector, which is never a rank-2 array.
            used = ArrayValueGuard.WriteTests(code, used, bundle, Destination);
            used = ThrowIfNegative(code, used, Length);
            used = ThrowIfNegative(code, used, SourceIndex);
            used = ThrowIfNegative(code, used, DestinationIndex);
            used = ThrowIfPastEnd(code, used, SourceLocal, SourceIndex, false);
            used = ThrowIfPastEnd(code, used, Destination, DestinationIndex, true);
            int sourceElement = ArrayElementKey(objects, source);
            for (int i = 0; i < objects[0]; i++)
            {
                int vector = FirstClass + i;
                if (!IsReferenceVector(objects, vector)) continue;
                int element = ArrayElementKey(objects, vector);
                int arm = vector == source ? Same :
                    Assignable(sourceElement, element, objects) ? Upcast :
                    ExactlyTestable(objects, element) && (Assignable(element, sourceElement, objects) ||
                        IsInterface(objects, sourceElement) || sourceElement == ObjectReference) ? Downcast :
                    ExactlyTestable(objects, element) && ExactlyTestable(objects, sourceElement) ? Mismatch : 0;
                if (arm == 0) continue;
                if (code.Length - used < 128) return -3;
                used = Local(code, used, 0x20, Destination);
                code[used++] = 0xfb; code[used++] = 20; // ref.test (ref V)
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(vector));
                code[used++] = 0x04; code[used++] = 0x40; // if
                if (arm == Same)
                {
                    used = CastDestination(code, used, vector);
                    used = Local(code, used, 0x20, DestinationIndex);
                    used = Local(code, used, 0x20, SourceLocal);
                    used = Local(code, used, 0x20, SourceIndex);
                    used = Local(code, used, 0x20, Length);
                    used = Gc(code, used, 0x11, vector); // array.copy V S
                    used = WasmBinary.Unsigned(code, used, WasmBinary.HeapType(source));
                }
                else if (arm == Mismatch)
                {
                    code[used++] = 0x10; // call ThrowHelper.ThrowArrayTypeMismatchException, which always throws
                    used = WasmBinary.Unsigned(code, used, hostImports + mismatch);
                    code[used++] = 0x00;
                }
                else
                    used = ElementLoop(code, used, objects, source, vector, Representation(objects, element), arm == Downcast);
                code[used++] = 0x0f; // return
                code[used++] = 0x0b; // end if
            }
            if (code.Length - used < 2) return -3;
            code[used++] = 0x00; // no covered relation: trap, never a guessed copy
            code[used++] = 0x0b;
            return used;
        }

        private const int Same = 1, Upcast = 2, Downcast = 3, Mismatch = 4;

        // A class layout (not an interface, array, delegate or descriptor) or String: ref.test on its heap is exactly
        // the CLR's cast to it, since class heaps declare their base as their Wasm supertype.
        private static bool ExactlyTestable(int[] objects, int element) =>
            element == String || element >= FirstClass && element - FirstClass < objects[0] && !IsInterface(objects, element) &&
            !IsValueType(objects, element) && ArrayElement(objects, element) == 0 && !IsDescriptorReference(objects, element) &&
            !IsArrayBase(objects, element) && !DelegateShapes.IsKey(element) && Representation(objects, element) == element;

        // for (cursor = 0; cursor < length; cursor++) destination[destinationIndex + cursor] = source[sourceIndex + cursor],
        // testing each non-null element against V's element first when `test`.
        private static int ElementLoop(byte[] code, int used, int[] objects, int source, int vector, int element, bool test)
        {
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, Cursor);
            code[used++] = 0x02; code[used++] = 0x40; // block
            code[used++] = 0x03; code[used++] = 0x40; // loop
            used = Local(code, used, 0x20, Cursor);
            used = Local(code, used, 0x20, Length);
            code[used++] = 0x4e; // i32.ge_s
            code[used++] = 0x0d; code[used++] = 1; // br_if out of the block
            used = Local(code, used, 0x20, SourceLocal);
            used = Local(code, used, 0x20, SourceIndex);
            used = Local(code, used, 0x20, Cursor);
            code[used++] = 0x6a;
            used = Gc(code, used, 0x0b, source); // array.get S
            used = Local(code, used, 0x21, Element);
            if (test && element != ObjectReference)
            {
                used = Local(code, used, 0x20, Element);
                code[used++] = 0xd1; // ref.is_null
                code[used++] = 0x45; // i32.eqz
                code[used++] = 0x04; code[used++] = 0x40; // if non-null
                used = Local(code, used, 0x20, Element);
                code[used++] = 0xfb; code[used++] = 20; // ref.test (ref element(V))
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(element));
                code[used++] = 0x45; // i32.eqz
                used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.InvalidCastTag);
                code[used++] = 0x0b;
            }
            used = CastDestination(code, used, vector);
            used = Local(code, used, 0x20, DestinationIndex);
            used = Local(code, used, 0x20, Cursor);
            code[used++] = 0x6a;
            used = Local(code, used, 0x20, Element);
            if (element != ObjectReference)
            {
                code[used++] = 0xfb; code[used++] = 23; // ref.cast null element(V)
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(element));
            }
            used = Gc(code, used, 0x0e, vector); // array.set V
            used = Local(code, used, 0x20, Cursor);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, Cursor);
            code[used++] = 0x0c; code[used++] = 0; // br to the loop
            code[used++] = 0x0b; // end loop
            code[used++] = 0x0b; // end block
            return used;
        }

        private static int CastDestination(byte[] code, int used, int vector)
        {
            used = Local(code, used, 0x20, Destination);
            code[used++] = 0xfb; code[used++] = 22; // ref.cast (ref V)
            return WasmBinary.Signed(code, used, WasmBinary.HeapType(vector));
        }

        private static int ThrowIfNull(byte[] code, int used, int local)
        {
            used = Local(code, used, 0x20, local);
            code[used++] = 0xd1;
            return ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.ArgumentNullTag);
        }

        private static int ThrowIfNegative(byte[] code, int used, int local)
        {
            used = Local(code, used, 0x20, local);
            used = Const(code, used, 0);
            code[used++] = 0x48; // i32.lt_s
            return ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.ArgumentOutOfRangeTag);
        }

        // (uint)(index + length) > array.Length: both are nonnegative Int32 values, so the sum fits in uint32.
        private static int ThrowIfPastEnd(byte[] code, int used, int array, int index, bool anyArray)
        {
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, Length);
            code[used++] = 0x6a;
            used = Local(code, used, 0x20, array);
            if (anyArray) { code[used++] = 0xfb; code[used++] = 22; code[used++] = 0x6a; } // ref.cast (ref array)
            code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            code[used++] = 0x4b; // i32.gt_u
            return ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.ArgumentTag);
        }
    }
}
