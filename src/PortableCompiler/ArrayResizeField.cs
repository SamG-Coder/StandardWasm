using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0105: `Array.Resize<T>(ref r.F, newSize)` for a primitive T and a class field F,
    // in the shape C# emits:
    //   ldarg/ldloc r; ldflda T[] F; <newSize: pure straight-line arithmetic>; call Resize<T>(!!0[]&, int32)
    // The compiler has no location for an array-typed field, so the byref never materializes:
    //   ldflda F becomes ldfld F (the CLR reads the array inside Resize; the size expression only
    //   loads locals, arguments, fields and constants, so nothing can write F in between), and
    //   the call becomes ResizeArrayField: [old array, newSize] -> [], storing the result into r.F
    //   with r reloaded from its local, which the size expression cannot assign.
    // Decision 0191 adds the other locations C# passes and the other element types:
    //   ldsflda F (a static field)  -> ldsfld F, and the call stores the result with global.set;
    //   ldloca/ldarga L (a local)   -> ldloc L, and the call stores the result with local.set;
    //   a reference element type (class, interface, array, string, generic instance, or a generic
    //   parameter that the closed layout resolves to one), with T[] taken from the location's type.
    // The load happens where the address was taken, so a static field's type initializer runs at the
    // same point as on the CLR. A static size expression may also read the same static field, which
    // triggers nothing new; any other static read could run another initializer that writes F, so it
    // stays diagnosed. CoreLib's own calls reach Resize through a MethodSpec of its MethodDef.
    // Resize itself follows the CLR: newSize < 0 -> ArgumentOutOfRangeException; a null array
    // becomes new T[newSize]; a different length copies min(length, newSize) elements into a new
    // T[] of the exact element type; the same length keeps the array (and its identity). Arrays of
    // value-type aggregates and native integers stay -2: copying their element cells would alias.
    internal static class ArrayResizeField
    {
        internal const int Capacity = 120;

        // Where the resized array lives (aux bits 8-9).
        internal const int InstanceField = 0, StaticField = 1, FrameLocal = 2;

        // The call record: operand = the address record index (now a load); aux = location << 10 |
        // shape << 8 | element, where location is the receiver's or the local's frame index and
        // element is the primitive CLI element, or 0 when T[] comes from the location's type.
        internal static void Lower(byte[] image, int[] layout, int[] heaps, int[] records, int[] clauses,
            UnsafeCalls.Context context = null)
        {
            int[] counts = null;
            for (int call = 0; call < records.Length; call += Width)
            {
                // Bit 0 of a MethodSpecCall's flags marks a branch target; the region check below
                // admits branches into the call only from inside the size expression.
                if (records[call] != MethodSpecCall || (records[call + 3] & ~1) != 0) continue;
                if (counts == null)
                {
                    counts = new int[45];
                    if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return;
                }
                int element = Element(image, layout, heaps, counts, records[call + 1], context);
                if (element < 0) continue;
                // The nearest earlier address whose region up to the call is a pure size expression.
                int address = -1;
                for (int at = call - Width, tried = 0; at >= 0 && tried < 8; at -= Width)
                {
                    int kind = records[at];
                    if (kind != FieldAddress && kind != StaticFieldAddress && kind != FrameAddress) continue;
                    tried++;
                    if (PureRegion(records, clauses, at, call, kind == StaticFieldAddress))
                    {
                        address = at;
                        break;
                    }
                }
                if (address < 0) continue;
                int shape = records[address] == FieldAddress ? InstanceField :
                    records[address] == StaticFieldAddress ? StaticField : FrameLocal;
                int location = 0;
                if (shape == InstanceField)
                {
                    int receiver = Previous(records, clauses, address);
                    if (receiver < 0 || records[receiver] != Load || records[receiver + 1] < 0) continue;
                    location = records[receiver + 1];
                    records[address] = GetField;
                }
                else if (shape == StaticField) records[address] = LoadStaticField;
                else
                {
                    location = records[address + 1];
                    records[address] = Load;
                    // A Load that is a branch target carries flag 1 (BranchIl.NoteTarget).
                    records[address + 3] = ValueOperands.Entry(records, address / Width, clauses) ? 1 : 0;
                }
                records[call] = ResizeArrayField;
                records[call + 1] = address / Width;
                records[call + 3] = location << 10 | shape << 8 | element;
            }
        }

        // Decision 0191: whether every path from `address` to `call` runs only pure records and forward
        // branches that stay inside the region, enters it only through `address`, and arrives at the
        // call with exactly the size above the address's value (which nothing consumes). A static
        // address (`reread`) may also be reloaded by the region; no other static read is pure, as it
        // could run a type initializer. C#'s `n == 0 ? 4 : 2 * n` sizes are such regions.
        private static bool PureRegion(int[] records, int[] clauses, int address, int call, bool reread)
        {
            int first = address / Width + 1, last = call / Width;
            if (first > last) return false;
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
            {
                int tryStart = clauses[clause + 1], handler = clauses[clause + 3];
                if (Within(tryStart, first, last) || Within(tryStart + clauses[clause + 2], first, last) ||
                    Within(handler, first, last) || Within(handler + clauses[clause + 4], first, last)) return false;
            }
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot], from = slot / Width;
                bool inside = from >= first - 1 && from < last;
                if ((kind == Branch || kind == Conditional || kind == Leave) && !inside && Within(records[slot + 1], first, last))
                    return false;
                if (kind == Switch)
                    for (int i = 0; i < records[slot + 3]; i++)
                        if (Within(SwitchTarget(records, records[slot + 1], i), first, last)) return false;
            }
            var depths = new int[last - first + 1];
            for (int i = 0; i < depths.Length; i++) depths[i] = -1;
            if (!Flow(depths, first, address / Width, records[address + 2], 0)) return false;
            for (int offset = first; offset < last; offset++)
            {
                int slot = offset * Width, kind = records[slot];
                if (kind == 0) continue;
                int depth = depths[offset - first];
                if (depth < 0) continue; // not reachable from the address
                if (kind == Branch)
                {
                    if (!Flow(depths, first, offset, records[slot + 1], depth)) return false;
                    continue;
                }
                if (kind == Conditional)
                {
                    int tested = records[slot + 3] == 0x45 || records[slot + 3] == 0 ? 1 : 2;
                    if (depth < tested || !Flow(depths, first, offset, records[slot + 1], depth - tested) ||
                        !Flow(depths, first, offset, records[slot + 2], depth - tested)) return false;
                    continue;
                }
                int after;
                if (kind == LoadStaticField)
                {
                    if (!reread || records[slot + 1] != records[address + 1] || records[slot + 3] != records[address + 3])
                        return false;
                    after = depth + 1;
                }
                else
                {
                    int effect = Effect(kind);
                    int pops = kind == GetField || kind == ArrayLength || kind == ConvertInteger || kind == Unary ? 1 :
                        kind == Binary ? 2 : 0;
                    if (effect == Impure || depth < pops) return false;
                    after = depth + effect;
                }
                if (!Flow(depths, first, offset, records[slot + 2], after)) return false;
            }
            return depths[last - first] == 1;
        }

        private static bool Within(int offset, int first, int last) => offset >= first && offset <= last;

        // Records `depth` at a forward `target` inside the region; paths that meet must agree.
        private static bool Flow(int[] depths, int first, int from, int target, int depth)
        {
            if (target <= from || target - first >= depths.Length || target < first) return false;
            int at = target - first;
            if (depths[at] >= 0 && depths[at] != depth) return false;
            depths[at] = depth;
            return true;
        }

        private const int Impure = int.MinValue;

        // Net stack effect of a pure size-expression record, or Impure.
        private static int Effect(int kind) =>
            kind == Load || kind == Constant || kind == WideConstant ? 1 :
            kind == GetField || kind == ArrayLength || kind == ConvertInteger || kind == Unary || kind == Nop ? 0 :
            kind == Binary ? -1 : Impure;

        // The records strictly between `field` and `call` push exactly one value and never consume
        // a value from below their own start (the ldflda's byref). `reread`, when not -1, is a static
        // address record whose own field the expression may load (same token and table).
        internal static bool Balanced(int[] records, int field, int call, int reread = -1)
        {
            int depth = 0;
            for (int at = records[field + 2] * Width; at != call; at = records[at + 2] * Width)
            {
                int kind = records[at];
                int pops = kind == GetField || kind == ArrayLength || kind == ConvertInteger || kind == Unary ? 1 :
                    kind == Binary ? 2 : 0;
                if (depth < pops) return false;
                if (kind == LoadStaticField)
                {
                    if (reread < 0 || records[at + 1] != records[reread + 1] || records[at + 3] != records[reread + 3])
                        return false;
                    depth++;
                    continue;
                }
                int effect = Effect(kind);
                if (effect == Impure) return false;
                depth += effect;
            }
            return depth == 1;
        }

        // The unique straight-line predecessor of `slot` that is not a branch target, or -1.
        private static int Previous(int[] records, int[] clauses, int slot)
        {
            if (ValueOperands.Entry(records, slot / Width, clauses)) return -1;
            int found = -1;
            for (int at = 0; at < records.Length; at += Width)
                if (records[at] != 0 && records[at] != Branch && records[at] != Return && records[at + 2] * Width == slot)
                {
                    if (found >= 0) return -1;
                    found = at;
                }
            return found;
        }

        // `void Array.Resize<T>(!!0[]&, int32)`, through a MemberRef or CoreLib's own MethodDef:
        // the primitive CLI element of T, 0 when T is any other type (its array type comes from the
        // resized location), or -1 when the MethodSpec is not Resize.
        private static int Element(byte[] image, int[] layout, int[] heaps, int[] counts, int row,
            UnsafeCalls.Context context)
        {
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, row, spec) < 0 ||
                spec[MethodSpecifications.Arity] != 1) return -1;
            int start = spec[MethodSpecifications.Arguments];
            int element = start + 1 == spec[MethodSpecifications.End] ? image[start] : 0;
            if (PinnedArrays.Vector(element) == 0)
            {
                // T written as a generic parameter (Stack<T>.Grow): a primitive argument of the closed
                // context keeps its exact CLI element, which T[]'s shared storage vector does not.
                element = 0;
                var types = new int[1];
                if (context != null && MethodInstantiations.ReadArguments(context.Bundle, image, layout, heaps, context.Owner,
                        context.Type, context.Objects, context.MethodArguments, spec, types) >= 0 &&
                    GenericScalar.IsScalar(types[0]) && PinnedArrays.Vector(GenericScalar.Element(types[0])) != 0)
                    element = GenericScalar.Element(types[0]);
            }
            int target = spec[MethodSpecifications.Target];
            if ((target & 1) == 0)
                return CoreStringRange.IsMethod(image, layout, heaps, counts, MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]),
                    target >> 1, "System", "Array", "Resize", new byte[] { 0x10, 1, 2, 1, 0x10, 0x1d, 0x1e, 0, 0x08 }, true) &&
                    PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ? element : -1;
            var member = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, target >> 1, member) < 0 ||
                member[AssemblyReferences.Depth] != 0 || !MatchesAscii(image, heaps, (uint)member[4], "Resize") ||
                !SpanMetadata.IsPlatformType(image, layout, heaps, member[AssemblyReferences.ParentType], "System", "Array"))
                return -1;
            int blob = member[5];
            if (blob < 1 || !Fits((uint)blob, 9, (uint)heaps[1])) return -1;
            uint s = (uint)(heaps[0] + blob);
            // void Resize<T>(!!0[]&, int32): 09 10 01 02 01 10 1d 1e 00 08
            return image[s] == 9 && image[s + 1] == 0x10 && image[s + 2] == 1 && image[s + 3] == 2 &&
                image[s + 4] == 1 && image[s + 5] == 0x10 && image[s + 6] == 0x1d && image[s + 7] == 0x1e &&
                image[s + 8] == 0 && image[s + 9] == 0x08 ? element : -1;
        }

        internal static int Element(int aux) => aux & 0xff;

        internal static int Shape(int aux) => aux >> 8 & 3;

        internal static int Location(int aux) => aux >> 10;

        // The Wasm array type of the resized T[], or 0: the primitive storage vector, or the
        // location's registered array type for any other T. A registered array of value-type
        // aggregates is refused, because its elements are cells that a copy would alias.
        internal static int Vector(int[] objects, int aux, int storage)
        {
            if (Element(aux) != 0) return PinnedArrays.Vector(Element(aux)) == storage ? storage : 0;
            int element = ObjectLayouts.ArrayElement(objects, storage);
            return element != 0 && !ObjectLayouts.IsValueType(objects, element) ? storage : 0;
        }

        // The resized location's type after classification, or 0 when the address record did not
        // stay a plain field read, global read or Wasm local.
        internal static int Storage(int[] records, int[] objects, int[] frame, int[] frameCells, int[] inlineLocations,
            int slot)
        {
            int address = records[slot + 1] * Width, aux = records[slot + 3], location = Location(aux);
            if (address >= records.Length) return 0;
            int shape = Shape(aux);
            if (shape == StaticField) return records[address] == LoadStaticField ? records[address + 3] : 0;
            if (location >= frameCells.Length || frameCells[location] != 0 || inlineLocations[location] != 0) return 0;
            if (shape == FrameLocal) return records[address] == Load ? frame[location] : 0;
            if (records[address] != GetField) return 0;
            int owner = FieldAccess.Owner(records[address + 3]), storage = FieldAccess.Storage(records[address + 3]);
            return ObjectLayouts.IsValueType(objects, owner) || ObjectLayouts.HasExplicitSlots(objects, owner) ||
                ManagedValueLocationWasm.UsesCell(objects, owner, storage) ? 0 : storage;
        }

        // After classification: the record index of the first ResizeArrayField whose location did
        // not stay a plain class field, static global or Wasm local of a supported T[] (see Vector),
        // or whose receiver is not an ordinary Wasm local; -1 when every one qualifies.
        internal static int Validate(int[] records, int[] objects, int[] frame, int[] frameCells, int[] inlineLocations)
        {
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != ResizeArrayField) continue;
                int storage = Storage(records, objects, frame, frameCells, inlineLocations, slot);
                if (storage == 0 || Vector(objects, records[slot + 3], storage) == 0) return slot / Width;
            }
            return -1;
        }

        // [old, size] -> []: location = Resize(old, size). `fresh` is a scratch local of the vector
        // type; `old` receives the result, as the old array is dead after the copy. A primitive T
        // allocates the exact CLI array type, as newarr does (element != 0); any other T allocates
        // the location's registered T[]. `target` is the receiver local, the global or the local.
        internal static int Emit(byte[] code, int used, int vector, int element, PrimitiveArrayWasm primitiveArrays,
            int bodyStart, int old, int size, int shape, int target, int owner, int fieldIndex, int fresh)
        {
            // size < 0 -> ArgumentOutOfRangeException
            used = Local(code, used, 0x20, size);
            used = Const(code, used, 0);
            code[used++] = 0x48; // i32.lt_s
            used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.ArgumentOutOfRangeTag);
            // if (old == null || old.length != size) { fresh = new T[size]; copy; old = fresh }
            used = Local(code, used, 0x20, old);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; code[used++] = 0x7f; // if (result i32)
            used = Const(code, used, 1);
            code[used++] = 0x05;
            used = Local(code, used, 0x20, old);
            code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            used = Local(code, used, 0x20, size);
            code[used++] = 0x47; // i32.ne
            code[used++] = 0x0b;
            code[used++] = 0x04; code[used++] = 0x40; // if
            used = Local(code, used, 0x20, size);
            code[used++] = 0xfb; code[used++] = 0x07; // array.new_default
            used = element != 0 ? primitiveArrays.WriteHeap(code, used, bodyStart, element) :
                WasmBinary.Unsigned(code, used, WasmBinary.HeapType(vector));
            used = Local(code, used, 0x21, fresh);
            used = Local(code, used, 0x20, old);
            code[used++] = 0xd1;
            code[used++] = 0x45; // non-null
            code[used++] = 0x04; code[used++] = 0x40;
            // array.copy fresh[0..] <- old[0..min(length, size)]
            used = Local(code, used, 0x20, fresh);
            used = Const(code, used, 0);
            used = Local(code, used, 0x20, old);
            used = Const(code, used, 0);
            used = Local(code, used, 0x20, old);
            code[used++] = 0xfb; code[used++] = 0x0f;
            used = Local(code, used, 0x20, size);
            used = Local(code, used, 0x20, old);
            code[used++] = 0xfb; code[used++] = 0x0f;
            used = Local(code, used, 0x20, size);
            code[used++] = 0x49; // i32.lt_u
            code[used++] = 0x1b; // select: min(length, size)
            used = Gc(code, used, 0x11, vector); // array.copy: destination type, then source type
            used = WasmBinary.Unsigned(code, used, WasmBinary.HeapType(vector));
            code[used++] = 0x0b;
            used = Local(code, used, 0x20, fresh);
            used = Local(code, used, 0x21, old);
            code[used++] = 0x0b;
            if (shape == StaticField)
            {
                // The address was taken after the type initializer ran; the write triggers nothing.
                used = Local(code, used, 0x20, old);
                code[used++] = 0x24; // global.set
                return WasmBinary.Unsigned(code, used, target);
            }
            if (shape == FrameLocal)
            {
                used = Local(code, used, 0x20, old);
                return Local(code, used, 0x21, target);
            }
            // r.F = old
            used = GuardNull(code, used, target);
            used = Local(code, used, 0x20, target);
            used = Local(code, used, 0x20, old);
            used = Gc(code, used, 5, owner); // struct.set
            return WasmBinary.Unsigned(code, used, fieldIndex);
        }
    }
}
