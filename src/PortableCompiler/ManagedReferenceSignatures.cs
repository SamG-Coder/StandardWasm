using PeLibrary;
using static PeLibrary.ImageBytes;
using static PeLibrary.SignatureReader;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class ManagedReferenceSignatures
    {
        internal static int ReadStorage(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int[] next, int end, int context, int[] objects, int[] methodArguments = null) =>
            ObjectLayouts.SignatureStorage(objects, Read(bundle, image, layout, heaps, owner,
                next, end, context, objects, 0, methodArguments: methodArguments));

        // Read the element identity before mapping its by-reference ABI.
        // Boolean and Int32 share Wasm i32 values but have different locations.
        internal static int ReadLocation(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int[] next, int end, int context, int[] objects, int[] methodArguments = null)
        {
            int at = next[0];
            if (at >= end) return -1;
            int element = image[at];
            // Decision 0105: a T*& cell holds a wasm32 address, the same carrier as native int&.
            if (element == PointerStorage.Element)
            {
                int after = SignatureExtents.Type(image, at, end);
                if (after < 0) return -2;
                next[0] = after;
                return NativeIntLocation;
            }
            if (element != 2 && element != 3 && element != 5 && element != 6 && element != 7 && element != 8 && element != 9 &&
                element != 0x0a && element != 0x0b && element != 0x0c && element != 0x0d && element != 0x0e && element != 0x1c &&
                element != 0x11 && element != 0x12 && element != 0x13 && element != 0x15 && element != 0x18 && element != 0x19 && element != 0x1e) return -2;
            int type = Read(bundle, image, layout, heaps, owner, next, end, context, objects, 0,
                methodArguments: methodArguments);
            if (type < 0) return type;
            int location = ElementLocation(objects, type);
            return location != 0 ? location : -2;
        }

        internal static int ElementLocation(int[] objects, int type)
        {
            int location = LocationFromIdentity(objects, type);
            // Lane C3b (#232): `out ReadOnlySpan<T>` / `ref Span<T>` of a char, byte or int span.
            if (location == 0) location = SpanLocationType(type);
            int storage = ObjectLayouts.IsEnumKey(type) ? ObjectLayouts.SignatureStorage(objects, type) : type;
            if (location == 0 && ObjectLayouts.IsEnumKey(type))
                location = storage == I32 ? Int32Location : storage == I64 ? Int64Location : 0;
            // #401: 16-bit storage (ushort, a ushort or short enum such as CalendarId) uses the packed
            // 16-bit cells: CharacterLocation zero-extends like ldind.u2, Int16Location sign-extends.
            if (location == 0) location = Packed16Location(storage);
            return location;
        }

        // Whether frame slot `slot` of method `row` (argument 0 is `this` for an instance method) is a bool parameter:
        // a Boolean element, or a VAR/MVAR that the closed context or method arguments resolve to bool. A bool and a
        // byte parameter share the 8-bit frame storage; their addresses differ only in location type.
        internal static bool IsBooleanParameter(byte[] image, int[] layout, int[] heaps, int row, int slot,
            int context, int[] objects, int[] methodArguments)
        {
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int at = next[0];
            if (size < 3 || size > limit - at) return false;
            int end = at + size, flags = image[at++];
            if ((flags & 0x10) != 0) { if (CompressedUnsigned(image, at, end, next) < 0) return false; at = next[0]; }
            int count = CompressedUnsigned(image, at, end, next);
            if (count < 0) return false;
            at = next[0];
            int index = slot - ((flags & 0x20) != 0 ? 1 : 0);
            if (index < 0 || index >= count) return false;
            at = SignatureExtents.Type(image, at, end); // the return type
            for (int i = 0; i < index && at >= 0; i++) at = SignatureExtents.Type(image, at, end);
            if (at < 0 || at >= end) return false;
            int element = image[at];
            if (element == Boolean) return true;
            if ((element != 0x13 && element != 0x1e) || at + 1 >= end) return false;
            int number = CompressedUnsigned(image, at + 1, end, next);
            int resolved = element == 0x1e
                ? methodArguments != null && number >= 0 && number < methodArguments.Length ? methodArguments[number] : 0
                : context > 0 ? ObjectLayouts.Argument(objects, context, number) : 0;
            return resolved == GenericScalar.Key(Boolean);
        }

        // Decision 0110 amendment (#232, Stage 882): whether frame slot `slot` of method `row` (argument 0 is `this` for an
        // instance method) is declared as a generic parameter (VAR or MVAR) rather than a closed type.
        internal static bool IsGenericParameter(byte[] image, int[] layout, int[] heaps, int row, int slot)
        {
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int at = next[0];
            if (size < 3 || size > limit - at) return false;
            int end = at + size, flags = image[at++];
            if ((flags & 0x10) != 0) { if (CompressedUnsigned(image, at, end, next) < 0) return false; at = next[0]; }
            int count = CompressedUnsigned(image, at, end, next);
            if (count < 0) return false;
            at = next[0];
            int index = slot - ((flags & 0x20) != 0 ? 1 : 0);
            if (index < 0 || index >= count) return false;
            at = SignatureExtents.Type(image, at, end); // the return type
            for (int i = 0; i < index && at >= 0; i++) at = SignatureExtents.Type(image, at, end);
            return at >= 0 && at < end && (image[at] == 0x13 || image[at] == 0x1e);
        }

        internal static int Packed16Location(int storage) =>
            storage == Unsigned16 || storage == SignatureTypes.Character || storage == GenericScalar.Key(7) ? CharacterLocation :
            storage == Signed16 || storage == GenericScalar.Key(6) ? Int16Location : 0;

        internal static int TypeSpecLocation(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int row, int context, int[] objects, int[] methodArguments)
        {
            int type = TypeSpecIdentity(bundle, image, layout, heaps, owner, row, context, objects, methodArguments);
            if (type < 0) return type;
            int location = ElementLocation(objects, type);
            return location != 0 ? location : -2;
        }

        internal static int TypeSpecIdentity(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int row, int context, int[] objects, int[] methodArguments)
        {
            int blob = AssemblyReferences.TypeSpecBlob(image, heaps, layout, row);
            if (blob < 0) return blob;
            int limit = heaps[0] + heaps[1];
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int start = next[0];
            if (size < 1 || size > limit - start) return -1;
            int end = start + size;
            int type = Read(bundle, image, layout, heaps, owner, next, end, context, objects, 0, methodArguments: methodArguments);
            return type < 0 || next[0] == end ? type : -1;
        }

        internal static int ReadInstantiation(BundleImages bundle, byte[] image,
            int[] layout, int[] heaps, int owner, int blob, int[] objects, int context = 0, int[] methodArguments = null)
        {
            // context is the closed layout whose arguments substitute VAR in
            // the TypeSpec, such as Holder<!0> referenced from Holder<int>.
            int limit = heaps[0] + heaps[1];
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int start = next[0];
            if (size < 1 || size > limit - start) return -1;
            if (image[start] != 0x15) return -2;
            int end = start + size;
            int type = Read(bundle, image, layout, heaps, owner, next, end, context, objects, 0, methodArguments: methodArguments);
            return type < 0 || next[0] == end ? type : -1;
        }

        // Decision 0222: the resolved generic arguments of a GENERICINST TypeSpec blob (ReadOnlySpan<T>'s T), written to
        // `arguments`; their count, or a negative status.
        internal static int ReadInstantiationArguments(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int blob, int[] objects, int context, int[] methodArguments, int[] arguments)
        {
            int limit = heaps[0] + heaps[1];
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int start = next[0];
            if (size < 1 || size > limit - start || image[start] != 0x15) return -1;
            int end = start + size;
            next[0] = start + 1;
            var head = new int[2];
            int count = ReadGenericHeader(image, next, end, head);
            if (count < 1 || count > arguments.Length) return count < 0 ? count : -1;
            var read = new int[count];
            int status = ReadArguments(bundle, image, layout, heaps, owner, next, end, context, objects, 1, null, read, methodArguments);
            if (status < 0) return status;
            for (int i = 0; i < count; i++) arguments[i] = read[i];
            return count;
        }

        internal static int Read(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int[] next, int end, int context, int[] objects, int depth, int[] substitutions = null, int[] methodArguments = null)
        {
            int at = next[0];
            if (at >= end) return -1;
            if (depth >= ObjectLayouts.MaxTypeDepth) return -2;
            int element = image[at];
            next[0] = at + 1;
            int scalar = GenericScalar.Key(element);
            if (scalar != 0) return scalar;
            if (element == 0x11)
            {
                int token = CompressedUnsigned(image, at + 1, end, next);
                if (token <= 0) return -1;
                // Decision 0105: System.UInt128 (WideTuples).
                if (WideTuples.IsUInt128(image, layout, heaps, token)) return WideTuples.Value;
                int primitive = ArrayTypeRefs.PrimitiveElement(image, heaps, layout, token);
                if (primitive > 0) return GenericScalar.Key(primitive);
                if (primitive != -2) return primitive;

                int type = BundleLayouts.RegisterType(bundle, image, layout, heaps, owner, token, objects, true, true);
                return type;
            }
            if (element == 0x0e) return String;
            if (element == 0x1c) return ObjectLayouts.ObjectReference;
            if (element == 0x12 || element == 0x13 || element == 0x1e)
            {
                int token = CompressedUnsigned(image, at + 1, end, next);
                if (token < 0) return -1;
                if (element == 0x1e)
                    return methodArguments != null && token < methodArguments.Length ? methodArguments[token] : -2;
                if (element == 0x13)
                {
                    if (substitutions == null && context == CharacterSpan && token == 0) return GenericScalar.Key(3);
                    if (substitutions == null) return ObjectLayouts.Argument(objects, context, token);
                    return token < substitutions.Length ? substitutions[token] : -2;
                }
                return BundleLayouts.RegisterReference(bundle, image, layout, heaps, owner, token, objects);
            }
            // Decision 0105: a rank-2 zero-based Int32/Int64 ARRAY shares its element's vector (MdArrays).
            if (element == 0x14) return MdArrays.ReadArraySignature(image, next, end);
            if (element == 0x1d)
            {
                int item = Read(bundle, image, layout, heaps, owner, next, end, context, objects, depth + 1, substitutions, methodArguments);
                if (item < 0) return item;
                if (IsSpan(item) || item == Vector128Word) return -2; // Byref-like values and Vector128<UInt16> (Stage 323) are not array elements.
                if (SimdVectors.IsSimd(item)) return -2; // decision 0105: vector arrays are not lowered
                if (item == WideTuples.Tuple) return WideTuples.TupleArray;
                if (item == WideTuples.Value || item == WideTuples.TupleArray) return -2;
                return GenericScalar.IsScalar(item) ? GenericScalar.VectorKey(item) : ObjectLayouts.RegisterArray(objects, item);
            }
            if (element != 0x15) return -2;
            var head = new int[2];
            int count = ReadGenericHeader(image, next, end, head);
            if (count < 0) return count;
            var arguments = new int[count];
            int status = ReadArguments(bundle, image, layout, heaps, owner, next, end, context, objects,
                depth + 1, substitutions, arguments, methodArguments);
            if (status < 0) return status;
            // Decision 0105: Vector128/256/512<T> and ValueTuple pairs of them (SimdVectors).
            if (head[1] == 0x11)
            {
                int simd = SimdVectors.Instantiation(image, layout, heaps, head[0], arguments, count);
                if (simd != 0) return simd;
                int wide = WideTuples.Instantiation(image, layout, heaps, head[0], arguments, count);
                if (wide != 0) return wide;
            }
            if (head[1] == 0x11 && count == 1)
            {
                if (arguments[0] == GenericScalar.Key(7) && VectorLaneCount.IsVector128(image, layout, heaps, head[0]))
                    return Vector128Layouts.ProvesWordStorage(bundle) ? Vector128Word : -2;
                int type = arguments[0] == ObjectLayouts.ObjectReference ? ObjectSpan :
                    arguments[0] == GenericScalar.Key(3) ? CharacterSpan :
                    // #273: bool[] is stored as Bytes (ArrayTypeRefs.Storage), so spans of bool are byte spans,
                    // as in SearchValues.TryGetSingleRange's Span<bool> seen.
                    arguments[0] == GenericScalar.Key(5) || arguments[0] == GenericScalar.Key(2) ? ReadOnlyByteSpan :
                    arguments[0] == GenericScalar.Key(6) ? ReadOnlyInt16Span :
                    // #401: ReadOnlySpan<uint> (DateTime's DaysToMonth tables) shares the int32
                    // representation: the same 4-byte elements, read with ldind.u4 instead of
                    // ldind.i4 (identical int32 stack bits). Valid IL cannot pass one where the
                    // other is expected without MemoryMarshal.Cast.
                    arguments[0] == GenericScalar.Key(8) || arguments[0] == GenericScalar.Key(9) ? ReadOnlyInt32Span :
                    // #232 (G1b, Stage 875): ReadOnlySpan<ulong> (Grisu3's CachedPowersSignificand) shares the int64
                    // representation in the same way, read with ldind.i8.
                    arguments[0] == GenericScalar.Key(0x0a) || arguments[0] == GenericScalar.Key(0x0b) ? ReadOnlyInt64Span : 0;
                if (type != 0 && SpanMetadata.IsDefinition(image, layout, heaps, head[0])) return type;
                // Decision 0213: ReadOnlySpan<string>, over string[]'s vector (MemoryExtensions.Split's separators).
                if (arguments[0] == String && SpanMetadata.IsDefinition(image, layout, heaps, head[0]))
                {
                    int vector = ObjectLayouts.RegisterArray(objects, String);
                    if (vector < 0) return vector;
                    return ReferenceSpan(String);
                }
                if (type == CharacterSpan && SpanMetadata.IsDefinition(image, layout, heaps, head[0], writable: true))
                    return WritableCharacterSpan;
                if (type == ReadOnlyByteSpan && SpanMetadata.IsDefinition(image, layout, heaps, head[0], writable: true))
                    return WritableByteSpan;
                // #273: Span<int>, for example NumberToStringFormat's stackalloc int[4].
                if (type == ReadOnlyInt32Span && SpanMetadata.IsDefinition(image, layout, heaps, head[0], writable: true))
                    return WritableInt32Span;
                // Decision 0222: ReadOnlySpan<T> of a blittable struct T is a read-only byte view (StructByteSpan); only
                // StructByteSpans' shapes use it, and every other member of it stays unsupported.
                if (type == 0 && ObjectLayouts.IsValueType(objects, arguments[0]) &&
                    !ObjectLayouts.IsExplicitValue(objects, arguments[0]) && !ObjectLayouts.IsByRefLikeValue(objects, arguments[0]) &&
                    SpanMetadata.IsDefinition(image, layout, heaps, head[0]) &&
                    NativeValueLayouts.Measure(bundle, ObjectLayouts.AssemblyOf(objects, arguments[0]),
                        ObjectLayouts.TypeDef(objects, arguments[0]), new int[2]) == 0)
                    return StructByteSpan;
                // Decision 0211: Span<T> of a managed-layout value type T (FrameworkName's Span<Range>). The
                // owner is T[]'s cell vector, registered here so every span of T can name it.
                if (type == 0 && ObjectLayouts.IsValueType(objects, arguments[0]) &&
                    !ObjectLayouts.IsExplicitValue(objects, arguments[0]) && !ObjectLayouts.IsByRefLikeValue(objects, arguments[0]) &&
                    SpanMetadata.IsDefinition(image, layout, heaps, head[0], writable: true))
                {
                    int vector = ObjectLayouts.RegisterArray(objects, arguments[0]);
                    if (vector < 0) return vector;
                    return ValueSpan(arguments[0]);
                }
            }
            if (head[1] == 0x12 && count == 2 && arguments[0] == GenericScalar.Key(3) &&
                arguments[1] == GenericScalar.Key(0x18) &&
                SpanMetadata.IsPlatformType(image, layout, heaps, head[0], "System.Buffers", "SpanAction`2"))
                return CharacterSpanCallback;
            if (head[1] == 0x12)
            {
                // Stage 204 (decision 0091): System.Func`n / Action`n instantiations get a delegate key.
                int general = GeneralDelegates.Storage(image, layout, heaps, head[0], arguments, count, objects);
                if (general != 0) return general;
            }
            return BundleLayouts.RegisterInstantiation(bundle, image, layout, heaps, owner, head[0], objects, arguments, head[1] == 0x11);
        }

        // TypeSpec extends is read while the child has no layout. Interpret
        // VAR in the child's argument vector and reserve the parent only.
        internal static int ReserveBase(BundleImages bundle, byte[] image, int[] layout,
            int[] heaps, int owner, int row, int[] objects, int[] substitutions)
        {
            int blob = AssemblyReferences.TypeSpecBlob(image, heaps, layout, row);
            if (blob < 0) return blob;
            int limit = heaps[0] + heaps[1];
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int start = next[0];
            if (size < 1 || size > limit - start) return -1;
            if (image[start] != 0x15) return -2;
            int end = start + size;
            next[0] = start + 1;
            var head = new int[2];
            int count = ReadGenericHeader(image, next, end, head);
            if (count < 0) return count;
            if (head[1] != 0x12) return -2;
            var arguments = new int[count];
            // Only the self class's own base read takes the placeholder; bases reserved while its
            // arguments resolve see a disarmed state.
            bool self = bundle.SelfPlaceholder == -1 && bundle.SelfBaseOwner == owner;
            if (bundle.SelfPlaceholder == -1) bundle.SelfPlaceholder = 0;
            int placeholder = 0;
            for (int i = 0; i < count; i++)
            {
                // CRTP: the class being reserved, named directly as a base argument, has no ID yet.
                // Its base must precede it, so the argument is a placeholder until then.
                if (self && NamesSelf(image, next, end, bundle.SelfBaseRow, bundle.SelfBaseArity))
                {
                    if (placeholder == 0)
                    {
                        if (bundle.SelfPlaceholders >= ObjectLayouts.MaxPlaceholders) return -2;
                        placeholder = ObjectLayouts.FirstPlaceholder + bundle.SelfPlaceholders++;
                    }
                    arguments[i] = placeholder;
                    continue;
                }
                int argument = Read(bundle, image, layout, heaps, owner, next, end, 0, objects, 0, substitutions, null);
                if (argument < 0) return argument;
                arguments[i] = argument;
            }
            if (next[0] != end) return -1;
            if (placeholder != 0)
            {
                var symbol = new int[2];
                int status = AssemblyBundle.ClassIdentity(bundle, image, layout, heaps, owner, head[0], symbol);
                if (status < 0) return status;
                var identity = new int[2 + count];
                identity[0] = symbol[0];
                identity[1] = symbol[1];
                for (int i = 0; i < count; i++) identity[2 + i] = arguments[i];
                bundle.SelfPlaceholder = placeholder;
                bundle.SelfBaseIdentity = identity;
            }
            return BundleLayouts.ReserveParent(bundle, image, layout, heaps, owner, head[0], objects, arguments);
        }

        // The class itself at the cursor: `CLASS TypeDef(row)`, or for a generic class
        // `GENERICINST CLASS TypeDef(row) n !0 .. !n-1` (its own parameters, so the same closed
        // instantiation). The cursor advances past it when it matches.
        private static bool NamesSelf(byte[] image, int[] cursor, int end, int row, int arity)
        {
            int at = cursor[0];
            if (arity > 0)
            {
                if (at + 1 >= end || image[at] != 0x15) return false;
                at++;
            }
            if (at >= end || image[at] != 0x12) return false;
            var next = new int[1];
            int coded = CompressedUnsigned(image, at + 1, end, next);
            if (coded < 1 || (coded & 3) != 0 || coded >> 2 != row) return false;
            at = next[0];
            if (arity > 0)
            {
                if (CompressedUnsigned(image, at, end, next) != arity) return false;
                at = next[0];
                for (int i = 0; i < arity; i++)
                {
                    if (at >= end || image[at] != 0x13) return false;
                    if (CompressedUnsigned(image, at + 1, end, next) != i) return false;
                    at = next[0];
                }
            }
            cursor[0] = at;
            return true;
        }

        private static int ReadArguments(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int[] cursor, int end, int context, int[] objects, int depth, int[] substitutions, int[] arguments, int[] methodArguments)
        {
            for (int i = 0; i < arguments.Length; i++)
            {
                int argument = Read(bundle, image, layout, heaps, owner, cursor, end, context, objects, depth, substitutions, methodArguments);
                if (argument < 0) return argument;
                arguments[i] = argument;
            }
            return 0;
        }
    }
}
