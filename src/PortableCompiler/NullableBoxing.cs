using PeLibrary;
using static PortableCompiler.BranchWasm;

namespace PortableCompiler
{
    // isinst and unbox.any with a Nullable<T> operand (#232 startup row: WinForms' Application.GetSystemColorModeInternal,
    // `Registry.GetValue(...) as int?`). The CLR never boxes a Nullable<T> itself: box gives null or a boxed T. So
    // `isinst Nullable<T>` is exactly `isinst T`, and `unbox.any Nullable<T>` turns null into the default Nullable<T>
    // (no value) and a boxed T into a Nullable<T> holding it; any other object throws InvalidCastException, as
    // `unbox.any T` does. Only primitive and enum T are lowered. Other T keep their -2.
    internal static class NullableBoxing
    {
        // The identity of T (a GenericScalar key, an enum key or a value layout) when `token` is a TypeSpec of
        // Nullable<T>; 0 when it is another type; a negative status for malformed or unresolved metadata.
        internal static int Argument(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int token,
            int context, int[] objects, int[] methodArguments)
        {
            if ((uint)token >> 24 != 0x1b) return 0;
            int whole = ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps, owner, token & 0xffffff,
                context, objects, methodArguments);
            if (whole < 0) return whole == -2 ? 0 : whole;
            if (!ObjectLayouts.IsNullableValueType(objects, whole)) return 0;
            int blob = AssemblyReferences.TypeSpecBlob(image, heaps, layout, token & 0xffffff);
            if (blob < 0) return blob;
            int limit = heaps[0] + heaps[1];
            var next = new int[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int end = next[0] + size;
            int at = next[0];
            // #232: `isinst !0` (or !!0) where the type parameter is bound to Nullable<T>, as EqualityComparer<int?>'s
            // non-generic IEqualityComparer.Equals tests its object arguments (Stage 787): T is the closed Nullable
            // layout's argument. The token itself spells Nullable<T> only in the GENERICINST form below.
            if (size == 2 && (image[at] == 0x13 || image[at] == 0x1e))
                return ObjectLayouts.ArgumentCount(objects, whole) == 1 ? ObjectLayouts.Argument(objects, whole, 0) : -2;
            if (size < 4 || end > limit) return -1;
            // GENERICINST VALUETYPE <Nullable`1> 1 <T>
            if (image[at] != 0x15 || image[at + 1] != 0x11) return -1;
            if (ImageBytes.CompressedUnsigned(image, at + 2, end, next) <= 0) return -1;
            if (ImageBytes.CompressedUnsigned(image, next[0], end, next) != 1) return -1;
            int argument = ManagedReferenceSignatures.Read(bundle, image, layout, heaps, owner, next, end, context, objects, 0,
                methodArguments: methodArguments);
            return argument < 0 || next[0] == end ? argument : -1;
        }

        // The Nullable<T> snapshot holds [hasValue, value] in that order (CoreLib's field order). Checks the layout
        // has exactly those two instance fields, a Boolean then T's storage, so struct.new receives them in order.
        internal static bool HasFieldOrder(int[] objects, int nullable, int element)
        {
            int ordinal = 0;
            bool valid = true;
            for (int index = 0; index < ObjectLayouts.FieldCount(objects, nullable); index++)
            {
                int storage = ObjectLayouts.FieldTypeAt(objects, nullable, index);
                if (storage == 0) continue;
                if (ordinal == 0) valid &= storage == PrimitiveBoxing.Storage(0x02);
                else if (ordinal == 1) valid &= storage == PrimitiveBoxing.Storage(element) || ObjectLayouts.IsEnumKey(storage);
                ordinal++;
            }
            return valid && ordinal == 2;
        }

        // [object] -> [Nullable<T>]. `local` holds the object; `element` is T's scalar element or enum tag.
        internal static int Unbox(byte[] code, int used, int local, int element, int nullable, int box)
        {
            used = Local(code, used, 0x20, local);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; // if (result Nullable<T>)
            used = WasmBinary.ValueType(code, used, nullable);
            code[used++] = 0xd0; // null is the default snapshot: no value
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(nullable));
            code[used++] = 0x05;
            used = Const(code, used, 1); // hasValue
            // Throws InvalidCastException unless the object is a boxed T (or T's enum/underlying pair, as unbox.any T).
            used = PrimitiveBoxing.Unbox(code, used, local, element, box);
            used = Gc(code, used, 0, nullable); // struct.new
            code[used++] = 0x0b;
            return used;
        }
    }
}
