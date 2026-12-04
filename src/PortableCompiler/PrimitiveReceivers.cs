using PeLibrary;
using static PeLibrary.ImageBytes;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class PrimitiveReceivers
    {
        internal static bool IsNominalContext(int[] objects, int context, int owner, int declaring) =>
            context >= ObjectLayouts.FirstClass && context - ObjectLayouts.FirstClass < objects[0] &&
            ObjectLayouts.AssemblyOf(objects, context) == owner && ObjectLayouts.TypeDef(objects, context) == declaring;

        // The CLI this of a primitive value is a managed address. CoreLib's
        // signed Int32 body, and the Int64 and UInt64 bodies, can use the
        // existing cell without creating a nominal struct or changing the boxed
        // virtual dispatch ABI. The receiver's location type is the cell's.
        // Int64Location admits ldind.i8 only, the one read Int64 and UInt64
        // bodies make of `this` (JapaneseCalendar.CompareEraRanges calls
        // Int64.CompareTo on the address of a class field, #232 G1b). IntPtr
        // and UIntPtr bodies read `this` only with ldind.i, which NativeIntLocation
        // admits (Stage 672: Dictionary<nuint, ...> hashes its key through
        // `constrained. !0 callvirt GetHashCode`, #232). Stage 704: Boolean, Single and Double bodies read `this`
        // only with ldind.u1, ldind.r4 and ldind.r8, which their existing cells admit
        // (WinForms' PropertyStore.AddOrRemoveValue<bool> and <double> call `value.Equals(defaultValue)`).
        internal static int DirectReceiver(byte[] image, int[] layout, int[] heaps, int declaring, int method)
        {
            int direct = DirectScalar32(image, layout, heaps, declaring, method, SignatureReader.Int32);
            if (direct != 0) return direct;
            int flags = MethodDefinitions.ReadColumn(image, layout, method, 2);
            if ((flags & 0x2410) != 0 || MethodDefinitions.ReadColumn(image, layout, method, 0) == 0) return 0;
            int element = ArrayTypeRefs.PrimitiveElement(image, heaps, layout, declaring << 2);
            return element == SignatureReader.Int32 || element == 0x09 ? 0 : ConstrainedCell(element);
        }

        // Int32 and UInt32 bodies both read their receiver through the four-byte Int32Location cell.
        private static int DirectScalar32(byte[] image, int[] layout, int[] heaps, int declaring, int method, int element)
        {
            int flags = MethodDefinitions.ReadColumn(image, layout, method, 2);
            return (flags & 0x2410) == 0 && MethodDefinitions.ReadColumn(image, layout, method, 0) != 0 &&
                ArrayTypeRefs.PrimitiveElement(image, heaps, layout, declaring << 2) == element
                ? SignatureTypes.Int32Location : 0;
        }

        // The managed cell a constrained call on primitive `element` passes as `this`: the four-byte
        // Int32Location for int32 and uint32, Stage 650's Int64Location for int64 and uint64, and
        // NativeIntLocation for nint and nuint (#232), and Stage 704's BooleanLocation, SingleLocation and
        // DoubleLocation, and (#232 G1b) a byte location for byte, whose bodies read `this` only with ldind.u1
        // (SpanHelpers.SequenceCompareTo(ref byte, ...) calls Byte.CompareTo on `Unsafe.AddByteOffset(ref first, i)`).
        // Lane C3b: the read-only StaticByteLocation, which `ref byte` parameters such as that `first` have; a writable
        // byte location (an array element, a local's cell) narrows to it (SignatureTypes.Assignable).
        // 0 for any other primitive, which keeps the caller's diagnostic.
        internal static int ConstrainedCell(int element) =>
            element == SignatureReader.Int32 || element == 0x09 ? Int32Location :
            element == 0x0a || element == 0x0b ? Int64Location :
            element == 0x18 || element == 0x19 ? NativeIntLocation :
            element == SignatureReader.Boolean ? BooleanLocation : element == 0x0c ? SingleLocation : element == 0x0d ? DoubleLocation :
            element == 0x05 ? StaticByteLocation :
            // Lane C3b (#232, Color.GetHashCode's `state.GetHashCode()`): Int16 bodies read `this` with ldind.i2, which
            // Int16Location admits; UInt16 and Char bodies read it with ldind.u2, which CharacterLocation admits.
            element == 0x06 ? Int16Location : element == 0x07 || element == 0x03 ? CharacterLocation : 0;

        // Whether `method`, an instance body of the primitive TypeDef `declaring`, takes its receiver
        // as `cell`: DirectScalar32 for the four-byte cell, Stage 650's DirectReceiver for the others.
        private static bool TakesCell(byte[] image, int[] layout, int[] heaps, int declaring, int method, int element, int cell) =>
            cell == Int32Location ? DirectScalar32(image, layout, heaps, declaring, method, element) == Int32Location :
            DirectReceiver(image, layout, heaps, declaring, method) == cell;

        // constrained. int32|uint32|int64|uint64 callvirt Object::Equals(object), Object::GetHashCode()
        // or Object::ToString(). These primitives override all three, so ECMA-335 III.2.1 calls the
        // override on the receiver address without boxing. Any other Object slot returns -2 and
        // keeps the caller's ordinary value-receiver handling or diagnostic.
        internal static int ResolveConstrainedScalarObjectSlot(BundleImages bundle, int[] objects,
            int owner, int declaration, int[] target, int element)
        {
            int cell = ConstrainedCell(element);
            if (cell == 0) return -2;
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            int name = MethodDefinitions.ReadColumn(image, layout, declaration, 3);
            int signature = MethodDefinitions.ReadColumn(image, layout, declaration, 4);
            bool equals = MatchesAscii(image, heaps, (uint)name, "Equals") && signature > 0 &&
                Fits((uint)signature, 5, (uint)heaps[1]) &&
                U32(image, (uint)(heaps[0] + signature)) == 0x02012004 &&
                image[heaps[0] + signature + 4] == 0x1c; // instance bool (object)
            // #232: Dictionary<long, …>.TryInsert hashes its key through `constrained. !0 callvirt GetHashCode`.
            bool hash = MatchesAscii(image, heaps, (uint)name, "GetHashCode") && signature > 0 &&
                Fits((uint)signature, 4, (uint)heaps[1]) &&
                U32(image, (uint)(heaps[0] + signature)) == 0x08002003; // instance int32 (); length prefix 3
            if (!equals && !hash && !RuntimeTypeMetadata.IsCoreObjectToString(image, heaps, layout, declaration)) return -2;

            int definition = CoreDefinitions.Find(bundle, image, heaps, layout, element);
            if (definition <= 0) return definition < 0 ? definition : -2;
            // The nominal layout is used only to resolve the real Object slot.
            // The original override executes on the live scalar location.
            int nominal = BundleLayouts.RegisterValue(bundle, image, layout, heaps, owner, definition, objects);
            if (nominal < 0) return nominal;
            int selected = VirtualSlots.SelectVirtualBody(bundle, objects, nominal, true, ObjectReference,
                owner, declaration, target, exactValue: true);
            if (selected < 0) return selected;
            if (target[0] != owner || Owner(image, heaps, layout, target[1], false) != definition ||
                !TakesCell(image, layout, heaps, definition, target[1], element, cell)) return -2;
            target[2] = 0; // Share the existing direct scalar ABI, separate from the boxed nominal ABI.
            return cell;
        }

        // constrained. int32|uint32|int64|uint64 callvirt IComparable<T>::CompareTo(T), e.g. CoreLib's
        // ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)index, (uint)length) or its long overload (#232),
        // or IEquatable<T>::Equals(T), e.g. GenericEqualityComparer<int>.Equals (#329 swarm G4).
        internal static int ResolveConstrainedScalarCompare(BundleImages bundle, int[] objects, int declared,
            int owner, int declaration, int[] target, int element)
        {
            int cell = ConstrainedCell(element);
            int key = GenericScalar.Key(element);
            if (cell == 0 || ArgumentCount(objects, declared) != 1 || Argument(objects, declared, 0) != key ||
                AssemblyOf(objects, declared) != owner) return -2;

            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return -1;
            int declaring = TypeDef(objects, declared);
            // IComparable<T>.CompareTo(T) -> int, or (#329 swarm G4) IEquatable<T>.Equals(T) -> bool, which CoreLib's
            // GenericEqualityComparer<T>.Equals calls through `constrained. !T` for T = int, uint, long or ulong.
            bool compare = NamedDefinition(image, heaps, layout, counts, first, declaring, "System", "IComparable`1");
            bool equatable = !compare && NamedDefinition(image, heaps, layout, counts, first, declaring, "System", "IEquatable`1");
            if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) || !compare && !equatable ||
                Owner(image, heaps, layout, declaration, false) != declaring ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, declaration, 3),
                    compare ? "CompareTo" : "Equals"))
                return -2;

            var cursor = new int[1];
            int end = SignatureReader.ReadInstance(image, heaps,
                MethodDefinitions.ReadColumn(image, layout, declaration, 4), 1, cursor);
            if (end < 0 || !SignatureReader.TakeElement(image, cursor, end, compare ? SignatureReader.Int32 : SignatureReader.Boolean) ||
                !SignatureReader.TakeElement(image, cursor, end, 0x13) || // VAR 0
                CompressedUnsigned(image, cursor[0], end, cursor) != 0 || cursor[0] != end) return -2;

            return SelectInterfaceCellBody(bundle, objects, image, layout, heaps, declared, owner, declaration, target,
                element, cell, new[] { owner, declaring, key });
        }

        // constrained. int32|uint32|int64|uint64|nint|nuint callvirt a method of a non-generic CoreLib interface the
        // primitive implements, e.g. ISpanFormattable.TryFormat, which StringBuilder.AppendSpanFormattable<int> (and so
        // StringBuilder.Append(int)) calls through `constrained. !!0` (#232). The selected CoreLib body must take its
        // receiver as the scalar's cell; Int32.TryFormat reads `this` only with ldind.i4.
        internal static int ResolveConstrainedScalarInterface(BundleImages bundle, int[] objects, int declared,
            int owner, int declaration, int[] target, int element)
        {
            int cell = ConstrainedCell(element);
            if (cell == 0 || ArgumentCount(objects, declared) != 0 || AssemblyOf(objects, declared) != owner) return -2;
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return -1;
            int declaring = TypeDef(objects, declared);
            if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                Owner(image, heaps, layout, declaration, false) != declaring) return -2;
            return SelectInterfaceCellBody(bundle, objects, image, layout, heaps, declared, owner, declaration, target,
                element, cell, new[] { owner, declaring });
        }

        // The primitive's CoreLib body for interface method `declaration`, called on the scalar's cell. `required` is the
        // closed interface [owner, TypeDef, arguments...] whose InterfaceImpl is proven on the primitive's original TypeDef;
        // its nominal layout selects the real slot while the call uses the cell. Returns the cell, or -2.
        private static int SelectInterfaceCellBody(BundleImages bundle, int[] objects, byte[] image, int[] layout,
            int[] heaps, int declared, int owner, int declaration, int[] target, int element, int cell, int[] required)
        {
            int implements = BundleConstraints.Implements(bundle, objects, GenericScalar.Key(element), required, 0);
            if (implements <= 0) return implements < 0 ? implements : -2;
            int definition = CoreDefinitions.Find(bundle, image, heaps, layout, element);
            if (definition <= 0) return definition < 0 ? definition : -2;
            int nominal = BundleLayouts.RegisterValue(bundle, image, layout, heaps, owner, definition, objects);
            if (nominal < 0) return nominal;
            int selected = InterfaceSlots.SelectBody(bundle, objects, nominal, declared, owner, declaration, target,
                primitiveMap: true);
            if (selected < 0) return selected;
            if (target[0] != owner || Owner(image, heaps, layout, target[1], false) != definition ||
                !TakesCell(image, layout, heaps, definition, target[1], element, cell)) return -2;
            target[2] = 0;
            return cell;
        }
    }
}
