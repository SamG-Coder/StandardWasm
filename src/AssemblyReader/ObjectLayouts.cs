using static PeLibrary.ImageBytes;

namespace PeLibrary
{
    internal static class ObjectLayouts
    {
        internal const byte ObjectReference = 12, EventArgsReference = 13, EventHandlerReference = 14;
        internal const int DelegateReference = 0x85;
        // Keep layout IDs above primitive, packed storage and generic scalar keys.
        // Decision 0214: class layout ids are [FirstClass, FirstClass + MaxClasses) = [1024, 16024). The unchanged
        // WinForms app needs more than 4096 layouts. Every verifier key range derived from an id (value and reference
        // spans, reference and flat inline-array locations) sits above it and below 65536 (FieldAccess's 16-bit storage).
        internal const int FirstClass = 0x400, MaxClasses = 15000, MaxTypeDepth = 236;
        // Header: type count, occupied field and auxiliary slots, enum list head, delegate list head,
        // descriptor widening state (decision 0110).
        private const int Header = 6, Width = 15, Assembly = 0, TypeRow = 1, FirstField = 2, Fields = 3, Storage = 4;
        private const int Base = 5, ShapeFlags = 6, FieldTable = 7, Filling = 8, Interfaces = 9;
        private const int Arguments = 10, Arity = 11, Element = 12, ExplicitSlots = 13;
        // Decision 0110: the runtime descriptor kind (Type or Module) a CoreLib class can hold.
        private const int DescriptorKindSlot = 14;
        private const int ValueShape = 0x40000000, NullableShape = 0x20000000, InlineArrayShape = 0x10000000, ByRefLikeShape = 0x08000000;
        private const int ArrayEnumerableShape = 0x04000000;
        // Swarm G4 (#232): an interface System.String implements (IComparable, IConvertible, IEnumerable<char>, ...).
        // TypeAttributes leaves bit 23 unused.
        private const int StringInterfaceShape = 0x00800000;
        private const int ArrayListShape = 0x02000000;
        // CoreLib's System.EventArgs class layout (#329, swarm G4). ECMA-335 reserves this TypeDef flag bit.
        private const int EventArgsBaseShape = 0x01000000;
        // CoreLib's System.Array class layout (decision 0218). TypeDef flags never set the sign bit.
        private const int ArrayBaseShape = unchecked((int)0x80000000);
        internal const int ExplicitSlotWidth = 8;
        private const int FieldStorageBits = 16, FieldStorageMask = (1 << FieldStorageBits) - 1;
        private const int EnumHead = 3, EnumKeyBase = 0x100000;
        internal const int DelegateHead = 4; // Stage 204: DelegateShapes entries
        // Decision 0110 (#315): bit 0 lets the current method widen a descriptor to the linked
        // Type class. Bit 1 records that some method in the program did, so a Type-class value
        // may hold a descriptor.
        private const int DescriptorWideningSlot = 5;
        // Bit 2 is a verification-only probe for a Type class that cannot share the descriptor's
        // representation (Mono): a method that verifies under it fails only on that representation.
        // Bit 3 (#334) is a verification-only probe for a covariant view of a reference array, such
        // as T[] as object[]. Reference arrays are invariant Wasm array types, so it is unsupported.
        internal const int WideningAllowed = 1, DescriptorsWidened = 2, RepresentationProbe = 4, ArrayCovarianceProbe = 8;
        internal const int FieldMapStart = Header + MaxClasses * Width;

        // The header stores the type count, occupied field and auxiliary slots,
        // and the enum identity list head. Field and auxiliary data grow inward.
        internal static int RegisterEnum(int[] registry, int assembly, int row, int storage)
        {
            int known = FindEnum(registry, assembly, row);
            if (known != 0) return known;

            int start = registry.Length - registry[2] - 4;
            if (start < FieldMapStart + registry[1]) return -3;
            registry[start] = assembly;
            registry[start + 1] = row;
            registry[start + 2] = storage;
            registry[start + 3] = registry[EnumHead];
            registry[EnumHead] = start;
            registry[2] = registry[2] + 4;
            return start + EnumKeyBase;
        }

        internal static int FindEnum(int[] registry, int assembly, int row)
        {
            for (int entry = registry[EnumHead]; entry != 0; entry = registry[entry + 3])
                if (registry[entry] == assembly && registry[entry + 1] == row)
                    return entry + EnumKeyBase;
            return 0;
        }

        // Enum keys never become heap types or evaluation-stack tags. Their
        // defining identity survives substitution until storage is requested.
        internal static bool IsEnumKey(int key) => key >= EnumKeyBase;

        internal static void EnumIdentity(int[] registry, int key, int[] identity)
        {
            int slot = key - EnumKeyBase;
            identity[0] = registry[slot];
            identity[1] = registry[slot + 1];
        }

        internal static int SignatureStorage(int[] registry, int key) =>
            IsEnumKey(key) ? registry[key - EnumKeyBase + 2] : GenericScalar.Storage(key);

        internal static int Find(int[] registry, int assembly, int row, int[] arguments)
        {
            for (int i = 0; i < registry[0]; i++)
            {
                int candidate = Slot(FirstClass + i);
                if (registry[candidate + Assembly] != assembly || registry[candidate + TypeRow] != row ||
                    registry[candidate + Arity] != arguments.Length) continue;
                int start = registry[candidate + Arguments];
                int j = 0;
                while (j < arguments.Length && registry[start + j] == arguments[j]) j++;
                if (j == arguments.Length) return FirstClass + i;
            }
            return 0;
        }

        // Aggregate shapes fill the descriptor. An enum instead returns its
        // scalar storage tag and never reserves a GC aggregate.
        internal static int ReadShape(byte[] image, int[] streams, int[] methods, int row, int[] shape,
            bool valueType = false, bool allowFixedBuffer = true) =>
            ReadSizedShape(image, streams, methods, row, shape, valueType, 0, allowFixedBuffer);

        // The caller must prove an exact sized representation before using this shape: a nonzero
        // `size` admits exactly that declared ClassSize (Vector128<UInt16>, Stage 323).
        internal static int ReadSizedShape(byte[] image, int[] streams, int[] methods, int row, int[] shape, bool valueType, uint size,
            bool allowFixedBuffer = true)
        {
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            if (start < 0 || row < 1 || row > counts[2]) return -1;
            int strings = methods[2];
            int refs = TypeRefStart(image, streams, counts, start, strings);
            int refWidth = ResolutionWidth(counts) + 2 * strings;
            int defs = refs + counts[1] * refWidth;
            int extends = CodedWidth(counts[2], counts[1], counts[27]);
            int fieldIndex = IndexWidth(counts[4]), methodIndex = IndexWidth(counts[6]);
            int fieldColumn = 4 + 2 * strings + extends;
            int defWidth = fieldColumn + fieldIndex + methodIndex;
            uint def = (uint)(defs + (row - 1) * defWidth);
            uint flags = U32(image, def);
            bool isInterface = (flags & 0x20) != 0;
            uint baseType = ReadIndex(image, def + (uint)(4 + 2 * strings), extends);
            if (isInterface ? baseType != 0 : baseType == 0 || (baseType & 3) == 3) return -2;
            int valueBase = baseType == 0 || (baseType & 3) == 2 ? 0 : ValueBase(image, streams, methods, counts, refs, baseType);
            uint first = ReadIndex(image, def + (uint)fieldColumn, fieldIndex);
            uint end = row == counts[2] ? (uint)(counts[4] + 1) :
                ReadIndex(image, def + (uint)(defWidth + fieldColumn), fieldIndex);
            if (first < 1 || end < first || end > (uint)(counts[4] + 1)) return -1;
            int fields = defs + counts[2] * defWidth;
            if (valueBase == 2)
            {
                if (!valueType || (flags & 0x138) != 0x100) return -2;
                shape[0] = fields;
                shape[1] = (int)first;
                shape[2] = (int)(end - first);
                return EnumStorage.Read(image, streams, methods, fields, (int)first, (int)end);
            }
            // LayoutMask: 0 auto, 0x08 sequential, 0x10 explicit, 0x18 reserved.
            uint layout = flags & 0x18;
            // A class may be auto or sequential. Sequential order only matters
            // to raw-address and interop views, which are diagnosed where they
            // occur. Managed field access is nominal in both layouts. Explicit
            // class offsets could overlap references, so they stay unsupported.
            if (layout == 0x18 || !valueType && layout == 0x10) return -2;
            if (!valueType && layout == 0x08)
            {
                // The CLR rejects COM-imported classes that declare managed layout.
                if ((flags & 0x1000) != 0) return -2;
                // Pack and ClassSize change the CLR object's byte extent. Keep
                // them diagnosed rather than silently dropping them.
                int supported = DefaultPacking(image, streams, methods, counts, row, IndexWidth(counts[2]));
                if (supported < 0) return supported;
            }
            int inlineLength = 0;
            if (valueType)
            {
                // Sequential values use declared managed fields. Explicit
                // field offsets are validated separately before lowering.
                if ((flags & 0x120) != 0x100 || valueBase != 1)
                    return -2;
                int attributed = ValueTypeAttributes.ReadInlineArrayLength(image, streams, methods, counts,
                    row, refs, refWidth, defs, defWidth, allowByRefLike: true);
                if (attributed == ValueTypeAttributes.ByRefLike)
                {
                    if (layout == 0x10) return -2;
                    flags |= ByRefLikeShape;
                }
                else
                {
                    if (attributed < 0) return attributed;
                    inlineLength = attributed;
                }
                if (layout != 0x10)
                {
                    // Decision 0109: CoreLib Vector64/128/256<T> declare exactly their natural size.
                    if (size == 0 && layout == 0x08)
                        size = CoreVectorLayouts.ProvenSize(image, streams, methods, counts, row, fields, first, end);
                    int supported = DefaultPacking(image, streams, methods, counts, row, IndexWidth(counts[2]),
                        layout == 0x08 ? fields : 0, first, end, size);
                    if (supported < 0)
                    {
                        if (!allowFixedBuffer || supported != -2 || layout != 0x08 || end - first != 1 ||
                            inlineLength != 0 || (flags & ByRefLikeShape) != 0) return supported;
                        inlineLength = FixedBufferMetadata.ManagedLength(image, methods, streams, counts, start,
                            row, fields, (int)first);
                        if (inlineLength < 0) return inlineLength;
                    }
                }
                if (inlineLength != 0)
                {
                    // Supported V8 engines accept at most 10,000 fields in
                    // one GC struct. Diagnose larger arrays at their type use.
                    const int MaxStructFields = 10000;
                    // The single declared instance field is element zero.
                    if (inlineLength > MaxStructFields || layout == 0x10 || end - first != 1) return -2;
                    int fieldWidth = 2 + strings + methods[3];
                    if ((U16(image, (uint)(fields + ((int)first - 1) * fieldWidth)) & 0x10) != 0)
                        return -2;
                    flags |= InlineArrayShape;
                }
                baseType = 0;
                flags |= ValueShape;
                if (IsPlatformNullable(image, streams, methods, counts, def)) flags |= NullableShape;
            }
            else if (valueBase != 0)
                return -2; // A value definition cannot enter a class slot.
            else if ((baseType & 3) == 1 && IsObjectRef(image, streams, methods, counts, refs, (int)(baseType >> 2)))
                baseType = 0;

            if (isInterface) end = first; // Interfaces have no instance fields.
            shape[0] = fields;
            shape[1] = (int)first;
            shape[2] = inlineLength != 0 ? inlineLength : (int)(end - first);
            shape[3] = (int)baseType;
            shape[4] = (int)flags;
            return 0;
        }

        internal static int Reserve(int[] registry, int assembly, int row, int[] shape, int parent, int[] arguments)
        {
            if (registry[0] >= MaxClasses) return -2;
            int count = shape[2], storage = FieldMapStart + registry[1];
            int argumentStart = registry.Length - registry[2] - arguments.Length;
            if (count > argumentStart - storage) return -3;
            // Reserve the class and its whole field slice before following
            // recursive references. Their registration may append other slices.
            int index = registry[0];
            registry[0] = index + 1;
            registry[1] = registry[1] + count;
            int slot = Slot(FirstClass + index);
            registry[slot + Assembly] = assembly;
            registry[slot + TypeRow] = row;
            registry[slot + FirstField] = shape[1];
            registry[slot + Fields] = count;
            registry[slot + Storage] = storage;
            registry[slot + Base] = parent;
            registry[slot + ShapeFlags] = shape[4];
            registry[slot + FieldTable] = shape[0];
            registry[slot + Arguments] = argumentStart;
            registry[slot + Arity] = arguments.Length;
            for (int i = 0; i < arguments.Length; i++) registry[argumentStart + i] = arguments[i];
            registry[2] = registry[2] + arguments.Length;
            return FirstClass + index;
        }

        // A placeholder argument is above every layout ID, so the type predicates treat it as unknown.
        internal const int FirstPlaceholder = FirstClass + MaxClasses, MaxPlaceholders = 1024;

        // Replaces a reservation placeholder in every recorded generic argument list.
        internal static void ReplaceArgument(int[] registry, int placeholder, int type)
        {
            for (int i = 0; i < registry[0]; i++)
            {
                int slot = Slot(FirstClass + i), start = registry[slot + Arguments];
                for (int j = 0; j < registry[slot + Arity]; j++)
                    if (registry[start + j] == placeholder) registry[start + j] = type;
            }
        }

        internal static int DeclaredShapeFieldCount(int[] shape) => (shape[4] & InlineArrayShape) != 0 ? 1 : shape[2];

        internal static int RegisterArray(int[] registry, int element)
        {
            if (IsByRefLikeValue(registry, element)) return -2;
            int existing = FindArray(registry, element);
            if (existing != 0) return existing;
            if (registry[0] >= MaxClasses) return -2;
            int type = FirstClass + registry[0];
            registry[0] = registry[0] + 1;
            registry[Slot(type) + Element] = element;
            return type;
        }

        internal static int FindArray(int[] registry, int element)
        {
            for (int i = 0; i < registry[0]; i++)
                if (registry[Slot(FirstClass + i) + Element] == element) return FirstClass + i;
            return 0;
        }

        // Key the vector by the enum's defining identity and lower its cells
        // using the declared underlying storage.
        internal static int ArrayElement(int[] registry, int type) => SignatureStorage(registry, ArrayElementKey(registry, type));

        internal static bool IsEnumArray(int[] registry, int type) => IsEnumKey(ArrayElementKey(registry, type));

        internal static int ArrayElementKey(int[] registry, int type) =>
            type >= FirstClass && type - FirstClass < registry[0] ? registry[Slot(type) + Element] : 0;

        internal static int ArgumentCount(int[] registry, int type) =>
            type >= FirstClass && type - FirstClass < registry[0] ? registry[Slot(type) + Arity] : 0;

        internal static bool HasArguments(int[] registry, int type) => ArgumentCount(registry, type) != 0;

        internal static int Argument(int[] registry, int type, int index)
        {
            if (type < FirstClass || type - FirstClass >= registry[0]) return -2;
            int slot = Slot(type);
            return index < 0 || index >= registry[slot + Arity] ? -2 : registry[registry[slot + Arguments] + index];
        }

        // Return storage directly for known types. A class signature yields
        // its image-local TypeDefOrRef code for the linker to resolve.
        internal static int ReadStorage(byte[] image, int[] streams, int[] methods, int table, int row, int[] reference, bool staticField)
        {
            reference[0] = 0;
            reference[1] = 0;
            int strings = methods[2], blobs = methods[3];
            uint at = (uint)(table + (row - 1) * (2 + strings + blobs));
            uint flags = U16(image, at);
            if (!staticField && (flags & 0x10) != 0) return 0; // Static fields have no instance storage.
            uint sig = ReadIndex(image, at + (uint)(2 + strings), blobs);
            if (sig == 0 || sig >= (uint)streams[1]) return -1;
            int limit = streams[0] + streams[1];
            int size = CompressedUnsigned(image, (int)((uint)streams[0] + sig), limit, reference);
            int blob = reference[0], end = blob + size;
            reference[0] = 0;
            if (size < 2 || size > limit - blob) return -1;
            if (image[blob] != 6) return -2;
            reference[0] = blob + 1;
            int modifier = ReadFieldModifier(image, streams, methods, reference, end);
            if (modifier < 0) return modifier;
            blob = reference[0] - 1;
            size = end - blob;
            reference[0] = 0;
            byte element = image[blob + 1];
            if (reference.Length > 2) reference[2] = element;
            if (size == 2 && (element == 8 || element == 9)) return 1;
            if (size == 2 && element >= 2 && element <= 7) return NarrowStorage.FromElement(element);
            if (size == 2 && element == 0x0e) return 6;
            if (size == 2 && element == 0x1c) return ObjectReference;
            if (size == 2 && WideStorage.IsIntegerElement(element)) return WideStorage.Scalar;
            if (size == 2 && NativeStorage.IsIntegerElement(element)) return NativeStorage.Scalar;
            byte floating = FloatStorage.FromElement(element);
            if (size == 2 && floating != 0) return floating;
            if (size == 3 && element == 0x1d)
            {
                byte type = ArrayTypeRefs.Storage(image[blob + 2]);
                if (type != 0) return type;
            }
            // Decision 0078: a function-pointer field is a native int, whatever its signature.
            if (element == 0x1b)
                return SignatureExtents.Method(image, blob + 2, end) == end ? NativeStorage.Scalar : -2;
            if (element == 0x15 || element == 0x13 || element == 0x1d || element == 0x14 || element == PointerStorage.Element)
            {
                reference[0] = -blob - 1;
                reference[1] = end;
                return 0;
            }
            if (element != 0x12 && element != 0x11) return -2;
            int coded = CompressedUnsigned(image, blob + 2, end, reference);
            if (coded <= 0 || reference[0] != end) return -2;
            reference[0] = coded;
            if (element == 0x11) reference[1] = 1;
            return 0;
        }

        // A required modifier participates in linkage even when the storage
        // bits are unchanged. Volatile ordering belongs to the IL prefix.
        internal static int ReadFieldModifier(byte[] image, int[] heaps, int[] methods, int[] cursor, int end)
        {
            int at = cursor[0];
            if (at >= end) return -1;
            if (image[at] == 0x20) return -2; // Optional modifiers need their own binding policy.
            if (image[at] != 0x1f) return 0;
            int coded = CompressedUnsigned(image, at + 1, end, cursor);
            if (coded <= 0 || cursor[0] >= end) return -1;
            return IsVolatileMarker(image, heaps, methods, coded) ? 1 : -2;
        }

        private static bool IsVolatileMarker(byte[] image, int[] heaps, int[] methods, int coded)
        {
            int tag = coded & 3, row = coded >> 2;
            if (tag > 1 || row < 1) return false;
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (start < 0) return false;
            int strings = methods[2], scope = ResolutionWidth(counts);
            int refs = TypeRefStart(image, heaps, counts, start, strings);
            int refWidth = scope + 2 * strings;
            uint name, space;
            if (tag == 1)
            {
                if (row > counts[1]) return false;
                uint at = (uint)(refs + (row - 1) * refWidth);
                uint resolution = ReadIndex(image, at, scope);
                // The other recognized facades forward IsVolatile, while
                // System.Runtime.Extensions does not export the marker.
                if ((resolution & 3) != 2 ||
                    !PlatformAssemblyIdentity.IsPlatformAssembly(image, heaps, methods, counts,
                        (int)(resolution >> 2), includeRuntimeExtensions: false))
                    return false;
                name = ReadIndex(image, at + (uint)scope, strings);
                space = ReadIndex(image, at + (uint)(scope + strings), strings);
            }
            else
            {
                if (row > counts[2] || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, methods, counts))
                    return false;
                int width = 4 + 2 * strings + CodedWidth(counts[2], counts[1], counts[27]) +
                    IndexWidth(counts[4]) + IndexWidth(counts[6]);
                uint at = (uint)(refs + counts[1] * refWidth + (row - 1) * width);
                if ((U32(image, at) & 7) != 1) return false; // The CoreLib marker is top-level and public.
                name = ReadIndex(image, at + 4, strings);
                space = ReadIndex(image, at + (uint)(4 + strings), strings);
            }
            if (!Fits(name, 11, (uint)heaps[3]) || !Fits(space, 32, (uint)heaps[3])) return false;
            uint n = (uint)heaps[2] + name, s = (uint)heaps[2] + space;
            // IsVolatile, System.Runtime.CompilerServices.
            return U32(image, n) == 0x6f567349 && U32(image, n + 4) == 0x6974616c &&
                U16(image, n + 8) == 0x656c && image[n + 10] == 0 &&
                U32(image, s) == 0x74737953 && U32(image, s + 4) == 0x522e6d65 &&
                U32(image, s + 8) == 0x69746e75 && U32(image, s + 12) == 0x432e656d &&
                U32(image, s + 16) == 0x69706d6f && U32(image, s + 20) == 0x5372656c &&
                U32(image, s + 24) == 0x69767265 && U32(image, s + 28) == 0x00736563;
        }

        // Owner's TypeDef list column (FieldList or MethodList) per image, read and validated once: Starts
        // holds each TypeDef's first member, or is null when the column is not ascending within 1..limit+1,
        // in which case Owner answers -1 for every member, as its scan does. Immutable entries in lazily
        // allocated slots (no static constructor), so parallel compiles share them safely.
        private sealed class OwnerColumn
        {
            internal readonly byte[] Image;
            internal readonly int Streams;
            internal readonly bool Field;
            internal readonly uint[] Starts;
            internal OwnerColumn(byte[] image, int streams, bool field, uint[] starts) { Image = image; Streams = streams; Field = field; Starts = starts; }
        }
        private static OwnerColumn[] ownerColumns;
        private static int nextOwnerColumn;

        internal static int Owner(byte[] image, int[] streams, int[] methods, int member, bool field)
        {
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            int limit = field ? counts[4] : counts[6];
            if (start < 0 || member < 1 || member > limit) return -1;
            OwnerColumn[] slots = ownerColumns;
            if (slots == null) ownerColumns = slots = new OwnerColumn[8];
            OwnerColumn column = null;
            for (int slot = 0; slot < slots.Length && column == null; slot++)
                if (slots[slot] != null && slots[slot].Image == image && slots[slot].Streams == streams[4] && slots[slot].Field == field)
                    column = slots[slot];
            if (column == null)
            {
                column = new OwnerColumn(image, streams[4], field, ReadOwnerColumn(image, streams, methods, counts, start, field));
                int index = nextOwnerColumn & 7;
                nextOwnerColumn = index + 1;
                slots[index] = column;
            }
            uint[] starts = column.Starts;
            if (starts == null) return -1;
            // The last TypeDef whose list starts at or before member (the column ascends), or -1 for none.
            int low = 0, high = starts.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (starts[middle] <= (uint)member) low = middle + 1;
                else high = middle;
            }
            return low == 0 ? -1 : low;
        }

        // Each TypeDef's first field or method, or null if the column is not ascending within 1..limit+1.
        private static uint[] ReadOwnerColumn(byte[] image, int[] streams, int[] methods, int[] counts, int start, bool field)
        {
            int limit = field ? counts[4] : counts[6];
            int strings = methods[2];
            int refs = TypeRefStart(image, streams, counts, start, strings);
            int defs = refs + counts[1] * (ResolutionWidth(counts) + 2 * strings);
            int fieldIndex = IndexWidth(counts[4]), methodIndex = IndexWidth(counts[6]);
            int column = 4 + 2 * strings + CodedWidth(counts[2], counts[1], counts[27]);
            int width = column + fieldIndex + methodIndex;
            if (!field) column += fieldIndex;
            int indexWidth = field ? fieldIndex : methodIndex;

            var starts = new uint[counts[2]];
            uint previous = 1;
            for (int i = 0; i < counts[2]; i++)
            {
                uint index = ReadIndex(image, (uint)(defs + i * width + column), indexWidth);
                if (index < previous || index > (uint)(limit + 1)) return null;
                starts[i] = index;
                previous = index;
            }
            return starts;
        }

        internal static bool NamedDefinition(byte[] image, int[] heaps, int[] methods, int[] counts,
            int first, int row, string space, string name, bool nested = false)
        {
            if (row < 1 || row > counts[2]) return false;
            int strings = methods[2];
            int refs = TypeRefStart(image, heaps, counts, first, strings);
            int definitions = refs + counts[1] * (ResolutionWidth(counts) + 2 * strings);
            int width = 4 + 2 * strings + CodedWidth(counts[2], counts[1], counts[27]) +
                IndexWidth(counts[4]) + IndexWidth(counts[6]);
            uint at = (uint)(definitions + (row - 1) * width);
            if (((U32(image, at) & 7) > 1) != nested) return false;
            uint namespaceIndex = ReadIndex(image, at + (uint)(4 + strings), strings);
            return MatchesAscii(image, heaps, ReadIndex(image, at + 4, strings), name) &&
                (space.Length == 0 ? namespaceIndex == 0 : MatchesAscii(image, heaps, namespaceIndex, space));
        }

        // Publish the half-open MethodDef rows [range[0], range[1]) owned by a TypeDef.
        // The #Strings indexes of a TypeDef's name and namespace: names[0] = name, names[1] = namespace.
        internal static int TypeDefinitionNames(byte[] image, int[] streams, int[] methods, int row, int[] names)
        {
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            if (start < 0 || row < 1 || row > counts[2]) return -1;
            int strings = methods[2];
            int refs = TypeRefStart(image, streams, counts, start, strings);
            int defs = refs + counts[1] * (ResolutionWidth(counts) + 2 * strings);
            int width = 4 + 2 * strings + CodedWidth(counts[2], counts[1], counts[27]) + IndexWidth(counts[4]) + IndexWidth(counts[6]);
            uint at = (uint)(defs + (row - 1) * width);
            names[0] = (int)ReadIndex(image, at + 4, strings);
            names[1] = (int)ReadIndex(image, at + 4 + (uint)strings, strings);
            return 0;
        }

        // The TypeDef Flags column (TypeAttributes), without reading the type's fields.
        internal static int TypeDefinitionFlags(byte[] image, int[] streams, int[] methods, int row)
        {
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            if (start < 0 || row < 1 || row > counts[2]) return -1;
            int strings = methods[2];
            int refs = TypeRefStart(image, streams, counts, start, strings);
            int defs = refs + counts[1] * (ResolutionWidth(counts) + 2 * strings);
            int width = 4 + 2 * strings + CodedWidth(counts[2], counts[1], counts[27]) + IndexWidth(counts[4]) + IndexWidth(counts[6]);
            return (int)(U32(image, (uint)(defs + (row - 1) * width)) & 0x7fffffff);
        }

        // Raw TypeDef.Extends retains the exact base token for reflection.
        // ReadShape discards the ValueType/Enum edge after choosing storage.
        internal static int TypeDefinitionBase(byte[] image, int[] streams, int[] methods, int row)
        {
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            if (start < 0 || row < 2 || row > counts[2]) return -1;
            int strings = methods[2];
            int refs = TypeRefStart(image, streams, counts, start, strings);
            int defs = refs + counts[1] * (ResolutionWidth(counts) + 2 * strings);
            int extends = CodedWidth(counts[2], counts[1], counts[27]);
            int column = 4 + 2 * strings;
            int width = column + extends + IndexWidth(counts[4]) + IndexWidth(counts[6]);
            uint value = ReadIndex(image, (uint)(defs + (row - 1) * width + column), extends);
            if (value == 0) return 0;
            int target = (int)(value >> 2), tag = (int)(value & 3);
            return target > 0 && tag < 3 && target <= counts[tag == 0 ? 2 : tag == 1 ? 1 : 27] ? (int)value : -1;
        }

        // The TypeDef row of a top-level type named ns.name in this image, or 0 (issue #299 uses it
        // to bind CoreLib's System.IO.FileNotFoundException). Nested types are not searched.
        internal static int FindTypeDefinition(byte[] image, int[] streams, int[] methods, string ns, string name)
        {
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            if (start < 0) return 0;
            int strings = methods[2];
            int refs = TypeRefStart(image, streams, counts, start, strings);
            int defs = refs + counts[1] * (ResolutionWidth(counts) + 2 * strings);
            int fieldIndex = IndexWidth(counts[4]), methodIndex = IndexWidth(counts[6]);
            int width = 4 + 2 * strings + CodedWidth(counts[2], counts[1], counts[27]) + fieldIndex + methodIndex;
            for (int row = 1; row <= counts[2]; row++)
            {
                uint at = (uint)(defs + (row - 1) * width);
                if ((ReadIndex(image, at, 4) & 7) > 1) continue; // nested visibility
                uint typeName = ReadIndex(image, at + 4, strings);
                uint typeNamespace = ReadIndex(image, at + 4 + (uint)strings, strings);
                if (ImageBytes.MatchesAscii(image, streams, typeName, name) &&
                    ImageBytes.MatchesAscii(image, streams, typeNamespace, ns))
                    return row;
            }
            return 0;
        }

        internal static int MethodRange(byte[] image, int[] streams, int[] methods, int typeRow, int[] range)
        {
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            if (start < 0 || typeRow < 1 || typeRow > counts[2]) return -1;
            int strings = methods[2];
            int refs = TypeRefStart(image, streams, counts, start, strings);
            int defs = refs + counts[1] * (ResolutionWidth(counts) + 2 * strings);
            int fieldIndex = IndexWidth(counts[4]), methodIndex = IndexWidth(counts[6]);
            int column = 4 + 2 * strings + CodedWidth(counts[2], counts[1], counts[27]) + fieldIndex;
            int width = column + methodIndex;
            uint first = ReadIndex(image, (uint)(defs + (typeRow - 1) * width + column), methodIndex);
            uint end = typeRow == counts[2] ? (uint)(counts[6] + 1) :
                ReadIndex(image, (uint)(defs + typeRow * width + column), methodIndex);
            if (first == 0 || end < first || end > (uint)(counts[6] + 1)) return -1;
            range[0] = (int)first;
            range[1] = (int)end;
            return 0;
        }

        private static int Slot(int type) => Header + (type - FirstClass) * Width;

        internal static int Parent(int[] registry, int type) => registry[Slot(type) + Base];
        internal static bool IsSealed(int[] registry, int type) =>
            type >= FirstClass && type - FirstClass < registry[0] && (registry[Slot(type) + ShapeFlags] & 0x100) != 0;
        internal static bool IsAbstract(int[] registry, int type) => (registry[Slot(type) + ShapeFlags] & 0x80) != 0;
        internal static bool IsInterface(int[] registry, int type) =>
            type >= FirstClass && type - FirstClass < registry[0] && (registry[Slot(type) + ShapeFlags] & 0x20) != 0;
        internal static bool IsValueType(int[] registry, int type) =>
            type >= FirstClass && type - FirstClass < registry[0] && (registry[Slot(type) + ShapeFlags] & ValueShape) != 0;
        internal static bool IsByRefLikeValue(int[] registry, int type) =>
            IsValueType(registry, type) && (registry[Slot(type) + ShapeFlags] & ByRefLikeShape) != 0;

        // Decision 0105: an explicit value proved to have pairwise disjoint fields keeps managed
        // sequential slots; its byte layout stays with the native layout reader.
        internal static void MarkDisjointExplicit(int[] registry, int type) =>
            registry[Slot(type) + ShapeFlags] = (registry[Slot(type) + ShapeFlags] & ~0x18) | 0x08;

        internal static bool IsExplicitValue(int[] registry, int type) =>
            IsValueType(registry, type) && (registry[Slot(type) + ShapeFlags] & 0x18) == 0x10;

        internal static bool HasExplicitSlots(int[] registry, int type) =>
            IsExplicitValue(registry, type) && registry[Slot(type) + ExplicitSlots] != 0;

        internal static bool UsesPackedExplicitValue(int[] registry, int type) =>
            IsExplicitValue(registry, type) && !HasExplicitSlots(registry, type);

        internal static bool SetExplicitSlots(int[] registry, int type, int[] physical, int count)
        {
            int entry = registry.Length - registry[2] - count - 1;
            if (entry < FieldMapStart + registry[1]) return false;
            registry[entry] = count;
            for (int index = 0; index < count; index++) registry[entry + 1 + index] = physical[index];
            registry[Slot(type) + ExplicitSlots] = entry;
            registry[2] += count + 1;
            return true;
        }

        // A sequential class outside the platform CoreLib needs a parent with
        // layout. CoreCLR throws TypeLoadException for a sequential class
        // derived from an auto class other than Object. The runtime that ships
        // a CoreLib defines its own types, so Mono's sequential System.Type
        // over auto MemberInfo stays loadable.
        internal static bool RequiresLayoutParent(byte[] image, int[] streams, int[] methods, int[] shape)
        {
            if ((shape[4] & (ValueShape | 0x18)) != 0x08) return false;
            var counts = new int[45];
            return MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts) < 0 ||
                !PlatformAssemblyIdentity.IsCoreLibDefinition(image, streams, methods, counts);
        }

        internal static bool HasLayout(int[] registry, int type) => (registry[Slot(type) + ShapeFlags] & 0x18) != 0;

        internal static bool IsAutoValue(int[] registry, int type) =>
            IsValueType(registry, type) && (registry[Slot(type) + ShapeFlags] & 0x18) == 0;

        internal static bool IsNullableValueType(int[] registry, int type) =>
            IsValueType(registry, type) && (registry[Slot(type) + ShapeFlags] & NullableShape) != 0;

        // Decision 0217 (compiler-structure): a value typed System.EventArgs is eqref, like Object, so it can hold the
        // compiler-owned EventArgs struct or any class layout deriving from EventArgs (PaintEventArgs keeps its own
        // fields). Decision 0218: a System.Array-typed value holds any vector (a Wasm GC array), so it is an eqref too,
        // as interface values are.
        internal static int Representation(int[] registry, int type) =>
            IsInterface(registry, type) || IsDescriptorReference(registry, type) || type == EventArgsReference ||
                IsArrayBase(registry, type) ? ObjectReference : type;

        internal static void MarkArrayBase(int[] registry, int type) =>
            registry[Slot(type) + ShapeFlags] |= ArrayBaseShape;

        internal static bool IsArrayBase(int[] registry, int type) =>
            type >= FirstClass && type - FirstClass < registry[0] && (registry[Slot(type) + ShapeFlags] & ArrayBaseShape) != 0;

        internal static int DescriptorWidening(int[] registry) => registry[DescriptorWideningSlot];
        internal static void SetDescriptorWidening(int[] registry, int state) => registry[DescriptorWideningSlot] = state;

        // The verifier accepts a descriptor where a linked Type class is expected only in the
        // fallback analysis of a method that no descriptor demand could otherwise satisfy.
        internal static bool WidensDescriptorTo(int[] registry, int descriptor, int type) =>
            DescriptorKind(registry, type) == descriptor &&
            ((registry[DescriptorWideningSlot] & WideningAllowed) != 0 && IsDescriptorReference(registry, type) ||
                (registry[DescriptorWideningSlot] & RepresentationProbe) != 0);

        // The descriptor kind of CoreLib Type, MemberInfo (Type) or Module (Module), else 0.
        internal static bool ProbesArrayCovariance(int[] registry) =>
            (registry[DescriptorWideningSlot] & ArrayCovarianceProbe) != 0;

        internal static int DescriptorKind(int[] registry, int type) =>
            type >= FirstClass && type - FirstClass < registry[0] ? registry[Slot(type) + DescriptorKindSlot] : 0;

        internal static bool IsTypeReferenceClass(int[] registry, int type) => DescriptorKind(registry, type) != 0;

        // Whether `type` or a base of it is the CoreLib class tagged with descriptor kind `kind`.
        internal static bool DerivesFromKind(int[] registry, int type, int kind)
        {
            for (int depth = 0; type >= FirstClass && type - FirstClass < registry[0] && depth < MaxTypeDepth; depth++)
            {
                if (DescriptorKind(registry, type) == kind) return true;
                type = Parent(registry, type);
            }
            return false;
        }

        internal static void MarkEventArgsBase(int[] registry, int type) =>
            registry[Slot(type) + ShapeFlags] |= EventArgsBaseShape;

        // Whether `type` is a class layout deriving from CoreLib's System.EventArgs. Such a class is an ordinary
        // layout. A value typed EventArgs is the compiler-owned EventArgsReference, represented as eqref
        // (decision 0217), so an instance of the subclass is assignable to it unchanged (#329).
        internal static bool DerivesFromEventArgs(int[] registry, int type)
        {
            for (int depth = 0; type >= FirstClass && type - FirstClass < registry[0] && depth < MaxTypeDepth; depth++)
            {
                if ((registry[Slot(type) + ShapeFlags] & EventArgsBaseShape) != 0) return true;
                type = Parent(registry, type);
            }
            return false;
        }

        // #288 probe: a user Assembly subclass object where CoreLib's Assembly descriptor storage is expected.
        internal static bool ProbesAssemblySubclass(int[] registry, int source, int expected) =>
            (registry[DescriptorWideningSlot] & RepresentationProbe) != 0 && expected == RuntimeTypeMetadata.Assembly &&
            DerivesFromKind(registry, source, RuntimeTypeMetadata.Assembly);

        internal static bool HasTypeReferenceClass(int[] registry)
        {
            for (int index = 0; index < registry[0]; index++)
                if (IsTypeReferenceClass(registry, FirstClass + index)) return true;
            return false;
        }

        // A Type-class value may be a descriptor. Operations that need a real Type subclass
        // instance (dispatch, subclass casts, GetType) cannot handle it and are diagnosed.
        internal static bool MayHoldDescriptor(int[] registry, int type) =>
            (registry[DescriptorWideningSlot] & DescriptorsWidened) != 0 && IsDescriptorReference(registry, type);

        internal static bool HasDescriptorReference(int[] registry)
        {
            for (int index = 0; index < registry[0]; index++)
                if (IsDescriptorReference(registry, FirstClass + index)) return true;
            return false;
        }

        internal static void MarkTypeReference(int[] registry, int type, int descriptor) =>
            registry[Slot(type) + DescriptorKindSlot] = descriptor;

        // Decision 0110 (#315): a linked System.Type, its MemberInfo base or System.Reflection.Module
        // without stored instance fields uses the eqref representation of its runtime descriptor.
        // A descriptor then widens to that class without a Wasm conversion and keeps its identity.
        // Every subclass keeps its own struct, which is an eqref subtype. Mono's Type stores _impl,
        // so its layout stays a struct and descriptors do not widen to it.
        internal static bool IsDescriptorReference(int[] registry, int type)
        {
            // CoreLib's Assembly class is tagged (#288) only to recognize its subclasses; it keeps its struct.
            int kind = DescriptorKind(registry, type);
            if (kind != RuntimeTypeMetadata.Type && kind != RuntimeTypeMetadata.Module) return false;
            int fields = LayoutFieldCount(registry, type);
            for (int field = 0; field < fields; field++)
                if (LayoutFieldType(registry, type, field) != 0) return false;
            return true;
        }
        internal static int AssemblyOf(int[] registry, int type) => registry[Slot(type) + Assembly];
        internal static int TypeDef(int[] registry, int type) => registry[Slot(type) + TypeRow];
        internal static int FirstRow(int[] registry, int type) => registry[Slot(type) + FirstField];
        internal static int TableOf(int[] registry, int type) => registry[Slot(type) + FieldTable];

        internal static bool BeginFields(int[] registry, int type)
        {
            int slot = Slot(type) + Filling;
            if (registry[slot] != 0) return false;
            registry[slot] = 1;
            return true;
        }

        internal static bool Inherits(int[] registry, int source, int target)
        {
            if (source < FirstClass || target < FirstClass) return false;
            for (int type = Parent(registry, source); type != 0; type = Parent(registry, type))
                if (type == target) return true;
            return false;
        }

        internal static bool AddInterface(int[] registry, int source, int target)
        {
            int edge = registry.Length - registry[2] - 2;
            if (edge < FieldMapStart + registry[1]) return false;
            int slot = Slot(source) + Interfaces;
            registry[edge] = target;
            registry[edge + 1] = registry[slot];
            registry[slot] = edge;
            registry[2] = registry[2] + 2;
            return true;
        }

        internal static bool DeclaresInterface(int[] registry, int source, int target)
        {
            for (int edge = registry[Slot(source) + Interfaces]; edge != 0; edge = registry[edge + 1])
                if (registry[edge] == target) return true;
            return false;
        }

        internal static int DeclaredInterfaceCount(int[] registry, int source)
        {
            int count = 0;
            for (int edge = registry[Slot(source) + Interfaces]; edge != 0; edge = registry[edge + 1])
                count++;
            return count;
        }

        internal static void MarkArrayEnumerable(int[] registry, int type) =>
            registry[Slot(type) + ShapeFlags] |= ArrayEnumerableShape;

        internal static void MarkArrayList(int[] registry, int type) =>
            registry[Slot(type) + ShapeFlags] |= ArrayListShape;

        internal static void MarkStringInterface(int[] registry, int type) =>
            registry[Slot(type) + ShapeFlags] |= StringInterfaceShape;

        // Whether System.String implements the interface layout `type` (marked when the layout completed).
        internal static bool IsStringInterface(int[] registry, int type) =>
            IsInterface(registry, type) && (registry[Slot(type) + ShapeFlags] & StringInterfaceShape) != 0;

        // Swarm G4 (#232): an interface an SZ array implements through SZArrayHelper (IList<T>, ICollection<T>,
        // IReadOnlyList<T>, IReadOnlyCollection<T>) or the enumerator factory (IEnumerable<T>).
        internal static bool IsArrayCollectionInterface(int[] registry, int target) =>
            IsInterface(registry, target) &&
            (registry[Slot(target) + ShapeFlags] & (ArrayListShape | ArrayEnumerableShape)) != 0;

        internal static bool IsArrayEnumerableInterface(int[] registry, int target) =>
            IsInterface(registry, target) && (registry[Slot(target) + ShapeFlags] & ArrayEnumerableShape) != 0;

        internal static bool IsExactArrayList(int[] registry, int source, int target)
        {
            if (!IsInterface(registry, target) || (registry[Slot(target) + ShapeFlags] & ArrayListShape) == 0)
                return false;
            // The VM supplies the interface on the SZ array object, so the
            // caller passes the original reference and retains array identity.
            int element = ArrayElementKey(registry, source);
            return element >= FirstClass && element - FirstClass < registry[0] &&
                element == Argument(registry, target, 0);
        }

        internal static bool IsExactArrayEnumerable(int[] registry, int source, int target)
        {
            if (!IsInterface(registry, target) || (registry[Slot(target) + ShapeFlags] & ArrayEnumerableShape) == 0)
                return false;
            int element = ArrayElementKey(registry, source);
            return element >= FirstClass && element - FirstClass < registry[0] &&
                ArrayElementKey(registry, element) == 0 && !IsInterface(registry, element) && !IsValueType(registry, element) &&
                element == Argument(registry, target, 0);
        }

        internal static bool Implements(int[] registry, int source, int target)
        {
            if (source < FirstClass || !IsInterface(registry, target)) return false;
            return IsExactArrayEnumerable(registry, source, target) || IsExactArrayList(registry, source, target) ||
                FindInterface(registry, source, target);
        }

        // Every interface Implements(source, T) finds through InterfaceImpl edges, each listed once in `output`
        // (sized to the registry), for a caller that would otherwise ask Implements for each T. It is the same walk
        // as FindInterface without a target: the source's base chain, then each reached type's own chain and edges.
        // Array sources (IsExactArrayEnumerable/IsExactArrayList) are not covered. Returns the count.
        internal static int ReachableInterfaces(int[] registry, int source, int[] output)
        {
            if (source < FirstClass) return 0;
            return CollectInterfaces(registry, source, output, 0, new byte[registry[0]]);
        }

        // seen: bit 0 = this type's chain was walked, bit 1 = listed in output.
        private static int CollectInterfaces(int[] registry, int source, int[] output, int count, byte[] seen)
        {
            for (int type = source; type != 0; type = Parent(registry, type))
            {
                int index = type - FirstClass;
                if ((seen[index] & 1) != 0) break;
                seen[index] |= 1;
                for (int edge = registry[Slot(type) + Interfaces]; edge != 0; edge = registry[edge + 1])
                {
                    int next = registry[edge];
                    if ((seen[next - FirstClass] & 2) == 0)
                    {
                        seen[next - FirstClass] |= 2;
                        output[count++] = next;
                    }
                    count = CollectInterfaces(registry, next, output, count, seen);
                }
            }
            return count;
        }

        // Interface inheritance can form diamonds. Visit each type once, including every class base whose
        // InterfaceImpl rows apply: true when an edge from any visited type reaches `target`. Visited types are a
        // short list, not a registry-sized array (#232: allocating 15,000 bytes per query made Implements a
        // build-time hot spot), since a type's base chain and interface closure are small. The answer is the same
        // reachability as the former recursive walk.
        private static bool FindInterface(int[] registry, int source, int target)
        {
            int[] visited = new int[16], pending = new int[16];
            int count = 0, top = 0;
            pending[top++] = source;
            while (top > 0)
            {
                int start = pending[--top];
                for (int type = start; type != 0; type = Parent(registry, type))
                {
                    if (Listed(visited, count, type)) break;
                    if (count == visited.Length) visited = Grown(visited);
                    visited[count++] = type;
                    for (int edge = registry[Slot(type) + Interfaces]; edge != 0; edge = registry[edge + 1])
                    {
                        int next = registry[edge];
                        if (next == target) return true;
                        if (top == pending.Length) pending = Grown(pending);
                        pending[top++] = next;
                    }
                }
            }
            return false;
        }

        private static bool Listed(int[] values, int count, int value)
        {
            for (int i = 0; i < count; i++)
                if (values[i] == value) return true;
            return false;
        }

        private static int[] Grown(int[] values)
        {
            var grown = new int[values.Length * 2];
            for (int i = 0; i < values.Length; i++) grown[i] = values[i];
            return grown;
        }

        internal static int LayoutFieldCount(int[] registry, int type)
        {
            if (UsesPackedExplicitValue(registry, type)) return 1;
            if (HasExplicitSlots(registry, type)) return registry[registry[Slot(type) + ExplicitSlots]];
            int count = 0;
            for (int current = type; current != 0; current = Parent(registry, current))
                count += FieldCount(registry, current);
            return count;
        }

        internal static int LayoutFieldType(int[] registry, int type, int index) =>
            LayoutFieldStorage(registry, type, index) & FieldStorageMask;

        internal static int LayoutReferenceFieldVector(int[] registry, int type, int index) =>
            LayoutFieldStorage(registry, type, index) >> FieldStorageBits;

        private static int LayoutFieldStorage(int[] registry, int type, int index)
        {
            // The GC type stores shared bytes in one immutable i64. Its CLI
            // field metadata and bit offsets remain independently addressable.
            if (UsesPackedExplicitValue(registry, type)) return WideStorage.Scalar;
            if (HasExplicitSlots(registry, type)) return registry[registry[Slot(type) + ExplicitSlots] + 1 + index];
            // Base fields are the prefix required by Wasm struct subtyping.
            int current = type;
            while (true)
            {
                int parent = Parent(registry, current);
                int prefix = LayoutFieldCount(registry, parent);
                if (index >= prefix)
                    return registry[registry[Slot(current) + Storage] + index - prefix];
                current = parent;
            }
        }

        internal static bool IsInlineArray(int[] registry, int type) =>
            (registry[Slot(type) + ShapeFlags] & InlineArrayShape) != 0;

        internal static int FieldCount(int[] registry, int type) => registry[Slot(type) + Fields];

        internal static int DeclaredFieldCount(int[] registry, int type) =>
            IsInlineArray(registry, type) ? 1 : FieldCount(registry, type);

        internal static int FieldTypeAt(int[] registry, int type, int offset) =>
            registry[registry[Slot(type) + Storage] + offset] & FieldStorageMask;

        internal static void SetFieldType(int[] registry, int type, int offset, int fieldType) =>
            registry[registry[Slot(type) + Storage] + offset] = fieldType;

        // Decision 0137: an explicit member with no slot lowering (PropertyValue.Scalar.AsGuid). Its
        // storage reads as 0, so no copy or enumeration treats it as a slot, and FieldOrdinal reports
        // -2, so every access is diagnosed where it occurs. A represented entry never has zero storage.
        private const int UnrepresentedField = unchecked((int)0xffff0000);

        internal static void SetUnrepresentedField(int[] registry, int type, int index) =>
            SetFieldType(registry, type, index, UnrepresentedField);

        internal static void SetExplicitField(int[] registry, int type, int index, int storage, int offset) =>
            SetFieldType(registry, type, index, storage | ((offset + 1) << FieldStorageBits));

        // Class fields retain their CLI type in the low bits. Marked fields
        // physically hold an array so ordinary loads and byrefs share storage.
        internal static void SetReferenceFieldVector(int[] registry, int type, int row, int vector)
        {
            int entry = registry[Slot(type) + Storage] + row - FirstRow(registry, type);
            registry[entry] = (registry[entry] & FieldStorageMask) | (vector << FieldStorageBits);
        }

        internal static int FieldType(int[] registry, int type, int row) =>
            registry[registry[Slot(type) + Storage] + row - FirstRow(registry, type)] & FieldStorageMask;

        internal static int FieldOrdinal(int[] registry, int type, int field)
        {
            int slot = Slot(type);
            int index = field - registry[slot + FirstField], storage = registry[slot + Storage];
            if (index < 0 || index >= DeclaredFieldCount(registry, type) || registry[storage + index] == 0)
                return -1;
            if (registry[storage + index] == UnrepresentedField) return -2;
            if (IsExplicitValue(registry, type))
                return (int)((uint)registry[storage + index] >> FieldStorageBits) - 1;
            int ordinal = 0;
            for (int parent = Parent(registry, type); parent != 0; parent = Parent(registry, parent))
                for (int i = 0; i < FieldCount(registry, parent); i++)
                    if (FieldTypeAt(registry, parent, i) != 0) ordinal++;
            for (int i = 0; i < index; i++)
                if (FieldTypeAt(registry, type, i) != 0) ordinal++;
            return ordinal;
        }

        internal static bool IsConstructor(byte[] image, int[] streams, int[] methods, int row)
        {
            int name = MethodDefinitions.ReadColumn(image, methods, row, 3);
            if (name <= 0 || (uint)name > (uint)streams[3] || !Fits((uint)name, 6, (uint)streams[3]))
                return false;
            uint at = (uint)(streams[2] + name);
            return U32(image, at) == 0x6f74632e && U16(image, at + 4) == 0x72;
        }

        internal static bool IsObjectConstructor(byte[] image, int[] streams, int[] methods, int row)
        {
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            if (start < 0 || row < 1 || row > counts[10]) return false;
            int strings = methods[2], blobs = methods[3];
            int cursor = methods[0] + counts[6] * methods[1];
            int limit = streams[4] + streams[5];
            for (int table = 8; table <= 10; table++)
            {
                int width = StandaloneSignatures.Width(counts, table, strings, blobs);
                int skip = table == 10 ? row : counts[table];
                if (skip > (limit - cursor) / width) return false;
                cursor += skip * width;
            }
            int memberWidth = StandaloneSignatures.Width(counts, 10, strings, blobs);
            uint at = (uint)(cursor - memberWidth);
            int parentWidth = memberWidth - strings - blobs;
            uint parent = ReadIndex(image, at, parentWidth);
            if ((parent & 7) != 1 ||
                !IsObjectRef(image, streams, methods, counts, TypeRefStart(image, streams, counts, start, strings), (int)(parent >> 3)))
                return false;

            uint name = ReadIndex(image, at + (uint)parentWidth, strings);
            uint sig = ReadIndex(image, at + (uint)(parentWidth + strings), blobs);
            if (!Fits(name, 6, (uint)streams[3]) || !Fits(sig, 4, (uint)streams[1])) return false;
            uint nameAt = (uint)streams[2] + name, blob = (uint)streams[0] + sig;
            return U32(image, nameAt) == 0x6f74632e && U16(image, nameAt + 4) == 0x72 &&
                U32(image, blob) == 0x01002003; // .ctor, HASTHIS, zero args, void
        }

        internal static bool IsCoreObjectType(byte[] image, int[] streams, int[] methods, int coded)
        {
            int tag = coded & 3, row = coded >> 2;
            if (tag > 1 || row < 1) return false;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            if (first < 0) return false;
            int strings = methods[2];
            int refs = TypeRefStart(image, streams, counts, first, strings);
            if (tag == 1) return IsObjectRef(image, streams, methods, counts, refs, row);
            if (row > counts[2]) return false;
            int defs = refs + counts[1] * (ResolutionWidth(counts) + 2 * strings);
            int extends = CodedWidth(counts[2], counts[1], counts[27]);
            int fieldWidth = IndexWidth(counts[4]);
            int fieldColumn = 4 + 2 * strings + extends;
            int width = fieldColumn + fieldWidth + IndexWidth(counts[6]);
            uint at = (uint)(defs + (row - 1) * width);
            uint startField = ReadIndex(image, at + (uint)fieldColumn, fieldWidth);
            uint endField = row == counts[2] ? (uint)(counts[4] + 1) :
                ReadIndex(image, at + (uint)(width + fieldColumn), fieldWidth);
            return (U32(image, at) & 0x1bf) == 1 &&
                ReadIndex(image, at + (uint)(4 + 2 * strings), extends) == 0 &&
                startField != 0 && startField == endField &&
                IsObjectName(image, streams, ReadIndex(image, at + 4, strings),
                    ReadIndex(image, at + (uint)(4 + strings), strings)) &&
                PlatformAssemblyIdentity.IsCoreLibDefinition(image, streams, methods, counts);
        }

        internal static bool IsCoreObjectConstructor(byte[] image, int[] streams, int[] methods, int row)
        {
            if (!IsConstructor(image, streams, methods, row)) return false;
            int owner = Owner(image, streams, methods, row, false);
            if (owner < 1 || !IsCoreObjectType(image, streams, methods, owner << 2)) return false;
            int sig = MethodDefinitions.ReadColumn(image, methods, row, 4);
            if (sig <= 0 || sig > streams[1] - 4 || U32(image, (uint)(streams[0] + sig)) != 0x01002003)
                return false;
            // Same-image method definitions can have arbitrary bodies. Only
            // the actual empty CoreLib constructor can be lowered as a no-op.
            uint rva = unchecked((uint)MethodDefinitions.ReadColumn(image, methods, row, 0));
            var body = new int[6];
            return MethodBodies.Read(image, rva, body) == 0 && body[1] == 1 && body[5] == 0 && image[body[0]] == 0x2a;
        }

        private static bool IsObjectRef(byte[] image, int[] streams, int[] methods, int[] counts, int refs, int row)
        {
            if (row < 1 || row > counts[1]) return false;
            int strings = methods[2];
            int scopeWidth = ResolutionWidth(counts);
            uint start = (uint)(refs + (row - 1) * (scopeWidth + 2 * strings));
            uint scope = ReadIndex(image, start, scopeWidth);
            if ((scope & 3) != 2) return false;
            uint name = ReadIndex(image, start + (uint)scopeWidth, strings);
            uint ns = ReadIndex(image, start + (uint)(scopeWidth + strings), strings);
            return IsObjectName(image, streams, name, ns) &&
                PlatformAssemblyIdentity.IsPlatformAssembly(image, streams, methods, counts, (int)(scope >> 2));
        }

        private static bool IsObjectName(byte[] image, int[] streams, uint name, uint ns)
        {
            if (!Fits(name, 7, (uint)streams[3]) || !Fits(ns, 7, (uint)streams[3])) return false;
            uint n = (uint)streams[2] + name, s = (uint)streams[2] + ns;
            return U32(image, n) == 0x656a624f && U16(image, n + 4) == 0x7463 && image[n + 6] == 0 &&
                U32(image, s) == 0x74737953 && U16(image, s + 4) == 0x6d65 && image[s + 6] == 0;
        }

        internal static bool IsPlatformValueType(byte[] image, int[] streams, int[] methods, int[] counts, int start, int coded) =>
            coded > 0 && (coded & 3) <= 1 &&
            ValueBase(image, streams, methods, counts, TypeRefStart(image, streams, counts, start, methods[2]), (uint)coded) == 1;

        private static bool IsPlatformNullable(byte[] image, int[] streams, int[] methods, int[] counts, uint definition)
        {
            int strings = methods[2];
            uint name = ReadIndex(image, definition + 4, strings);
            uint space = ReadIndex(image, definition + (uint)(4 + strings), strings);
            if (!Fits(name, 11, (uint)streams[3]) || !Fits(space, 7, (uint)streams[3])) return false;
            uint n = (uint)streams[2] + name, s = (uint)streams[2] + space;
            return U32(image, n) == 0x6c6c754e && U32(image, n + 4) == 0x656c6261 &&
                U16(image, n + 8) == 0x3160 && image[n + 10] == 0 &&
                U32(image, s) == 0x74737953 && U16(image, s + 4) == 0x6d65 && image[s + 6] == 0 &&
                PlatformAssemblyIdentity.IsCoreLibDefinition(image, streams, methods, counts);
        }

        private static int ValueBase(byte[] image, int[] streams, int[] methods, int[] counts, int refs, uint coded)
        {
            int row = (int)(coded >> 2);
            int tag = (int)(coded & 3), strings = methods[2], scope = ResolutionWidth(counts);
            int refWidth = scope + 2 * strings;
            if (row < 1 || row > counts[tag == 1 ? 1 : 2]) return 0;
            uint name, space, resolution = 0;
            if (tag == 1)
            {
                uint at = (uint)(refs + (row - 1) * refWidth);
                resolution = ReadIndex(image, at, scope);
                if ((resolution & 3) != 2) return 0;
                name = ReadIndex(image, at + (uint)scope, strings);
                space = ReadIndex(image, at + (uint)(scope + strings), strings);
            }
            else
            {
                int width = 4 + 2 * strings + CodedWidth(counts[2], counts[1], counts[27]) +
                    IndexWidth(counts[4]) + IndexWidth(counts[6]);
                uint at = (uint)(refs + counts[1] * refWidth + (row - 1) * width);
                name = ReadIndex(image, at + 4, strings);
                space = ReadIndex(image, at + (uint)(4 + strings), strings);
            }
            if (!Fits(name, 5, (uint)streams[3]) || !Fits(space, 7, (uint)streams[3])) return 0;
            uint n = (uint)streams[2] + name, s = (uint)streams[2] + space;
            if (U32(image, s) != 0x74737953 || U16(image, s + 4) != 0x6d65 || image[s + 6] != 0) return 0;
            int kind = 0;
            if (U32(image, n) == 0x6d756e45 && image[n + 4] == 0) kind = 2; // Enum
            else if (Fits(name, 10, (uint)streams[3]) && U32(image, n) == 0x756c6156 &&
                U32(image, n + 4) == 0x70795465 && U16(image, n + 8) == 0x65) kind = 1; // ValueType
            if (kind == 0) return 0;
            bool platform = tag == 1
                ? PlatformAssemblyIdentity.IsPlatformAssembly(image, streams, methods, counts,
                    (int)(resolution >> 2), includeRuntimeExtensions: false)
                : PlatformAssemblyIdentity.IsCoreLibDefinition(image, streams, methods, counts);
            return platform ? kind : 0;
        }

        private static int DefaultPacking(byte[] image, int[] heaps, int[] methods, int[] counts,
            int row, int typeIndex, int fields = 0, uint first = 0, uint end = 0, uint allowedSize = 0)
        {
            if (counts[15] == 0) return 0;
            int table = MetadataTableRows.TableStart(heaps, methods, counts, 15);
            if (table < 0) return -1;
            int width = 6 + typeIndex;
            for (int i = 0; i < counts[15]; i++)
            {
                uint at = (uint)(table + i * width);
                if (ReadIndex(image, at + 6, typeIndex) != (uint)row) continue;
                uint size = U32(image, at + 2);
                uint packing = U16(image, at);
                // Lane C2 (#329): Pack = n changes nothing when every instance field is a primitive no wider
                // than n. Each field's alignment is then min(size, n) = size, so the offsets, the extent and the
                // value's own alignment are those of the default layout. CsWin32's ICONDIR (three ushorts, Pack = 2)
                // is one; System.Drawing's Icon.Initialize declares it as a local.
                if (packing != 0 && (fields == 0 || size != 0 || !NaturalPacking(image, heaps, methods, fields, first, end, packing)))
                    return -2;
                if (size == 0) continue;
                if (fields != 0 && size == allowedSize) continue;
                // A managed empty sequential value may declare one byte of
                // nominal size. The value still has no managed fields.
                if (size != 1 || fields == 0) return -2;
                int fieldWidth = 2 + methods[2] + methods[3];
                for (uint field = first; field < end; field++)
                    if ((U16(image, (uint)fields + (field - 1) * (uint)fieldWidth) & 0x10) == 0) return -2;
            }
            return 0;
        }

        // True when Pack = packing (a power of two) leaves the sequential layout of fields [first, end) unchanged:
        // at least one instance field, and every instance field a primitive (bool, char, integers, floats, native
        // integers) of size at most packing, without custom modifiers.
        private static bool NaturalPacking(byte[] image, int[] heaps, int[] methods, int fields, uint first, uint end, uint packing)
        {
            if (packing > 128 || (packing & (packing - 1)) != 0) return false;
            int strings = methods[2], blobs = methods[3];
            int width = 2 + strings + blobs;
            bool any = false;
            for (uint field = first; field < end; field++)
            {
                uint at = (uint)fields + (field - 1) * (uint)width;
                if ((U16(image, at) & 0x10) != 0) continue; // static
                uint sig = ReadIndex(image, at + (uint)(2 + strings), blobs);
                if (sig == 0 || sig + 3 > (uint)heaps[1]) return false;
                uint blob = (uint)heaps[0] + sig;
                // FieldSig: length 2, FIELD (06), one primitive element.
                if (image[blob] != 2 || image[blob + 1] != 0x06) return false;
                int element = image[blob + 2];
                // Native integers are 4 bytes on wasm32, as on the x86 CLR.
                uint bytes = element == 0x02 || element == 0x04 || element == 0x05 ? 1u :
                    element == 0x03 || element == 0x06 || element == 0x07 ? 2u :
                    element == 0x08 || element == 0x09 || element == 0x0c || element == 0x18 || element == 0x19 ? 4u :
                    element == 0x0a || element == 0x0b || element == 0x0d ? 8u : 0u;
                if (bytes == 0 || bytes > packing) return false;
                any = true;
            }
            return any;
        }

        // Zero for an ordinary value type, the element count for a valid [InlineArray(n)],
        // and a diagnostic for other layout-changing attributes (IsByRefLike).
        internal static int CheckValueAttributes(byte[] image, int[] streams, int[] methods, int row, bool allowByRefLike = false)
        {
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            if (start < 0 || row < 1 || row > counts[2]) return -1;
            int strings = methods[2];
            int refs = TypeRefStart(image, streams, counts, start, strings);
            int refWidth = ResolutionWidth(counts) + 2 * strings;
            int defs = refs + counts[1] * refWidth;
            int defWidth = 4 + 2 * strings + CodedWidth(counts[2], counts[1], counts[27]) +
                IndexWidth(counts[4]) + IndexWidth(counts[6]);
            return ValueTypeAttributes.ReadInlineArrayLength(image, streams, methods, counts, row, refs, refWidth, defs, defWidth, allowByRefLike);
        }

        // Zero when the type has no ClassLayout packing or size, otherwise -2. Byte-level
        // views (sizeof, struct pointers) use natural alignment, which Pack and Size change.
        internal static int CheckDefaultPacking(byte[] image, int[] streams, int[] methods, int row)
        {
            var counts = new int[45];
            int start = MetadataTableRows.ReadCounts(image, streams[4], streams[5], counts);
            if (start < 0 || row < 1 || row > counts[2]) return -1;
            int strings = methods[2];
            int refs = TypeRefStart(image, streams, counts, start, strings);
            int defs = refs + counts[1] * (ResolutionWidth(counts) + 2 * strings);
            int fieldIndex = IndexWidth(counts[4]);
            int fieldColumn = 4 + 2 * strings + CodedWidth(counts[2], counts[1], counts[27]);
            int defWidth = fieldColumn + fieldIndex + IndexWidth(counts[6]);
            uint def = (uint)(defs + (row - 1) * defWidth);
            uint first = ReadIndex(image, def + (uint)fieldColumn, fieldIndex);
            uint end = row == counts[2] ? (uint)(counts[4] + 1) : ReadIndex(image, def + (uint)(fieldColumn + defWidth), fieldIndex);
            if (first < 1 || end < first || end > (uint)(counts[4] + 1)) return -1;
            // Decision 0058: a sequential value with no instance fields may declare Size = 1.
            bool sequential = (U32(image, def) & 0x18) == 0x08;
            return DefaultPacking(image, streams, methods, counts, row, IndexWidth(counts[2]),
                sequential ? defs + counts[2] * defWidth : 0, first, end);
        }

        private static int TypeRefStart(byte[] image, int[] streams, int[] counts, int first, int strings) =>
            first + counts[0] * (2 + strings + 3 * ((image[streams[4] + 6] & 2) == 0 ? 2 : 4));

        private static int ResolutionWidth(int[] counts) =>
            CodedWidth(counts[0], counts[26], counts[35]) == 4 || counts[1] >= 16384 ? 4 : 2;

        private static int CodedWidth(int a, int b, int c) => a < 16384 && b < 16384 && c < 16384 ? 2 : 4;
        private static int IndexWidth(int count) => count < 65536 ? 2 : 4;

        private static uint ReadIndex(byte[] image, uint offset, int width) =>
            width == 2 ? U16(image, offset) : U32(image, offset);
    }
}
