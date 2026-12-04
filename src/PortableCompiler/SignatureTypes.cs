using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    internal static class SignatureTypes
    {
        internal const byte Void = 0, I32 = 1, Bytes = ArrayTypeRefs.Bytes, Ints = ArrayTypeRefs.Ints, Delegate = 4,
            MethodPointer = 5, String = 6, Chars = ArrayTypeRefs.Packed16, I64 = WideStorage.Scalar, Longs = WideStorage.Array,
            F32 = FloatStorage.Single, F64 = FloatStorage.Double, Singles = ArrayTypeRefs.Singles, Doubles = ArrayTypeRefs.Doubles, Native = NativeStorage.Scalar,
            NativeVector = NativeStorage.Vector;
        // A location is a traced alias outside the ordinary reference
        // conversion lattice. CLI int32& and unsigned int32& share one
        // verification type (ECMA-335 I.8.7.2). The 64-bit pair similarly shares a cell.
        internal const int ObjectLocation = 0x80, ObjectSpan = 0x81, CharacterSpan = 0x82;
        internal const int CharacterLocation = 0x83, WritableCharacterSpan = 0x84, BooleanLocation = 0x86, StringLocation = 0x87;
        internal const int ReadOnlyByteSpan = 0x88, StaticByteLocation = 0x89, CharacterSpanCallback = 0x8a, Int32Location = 0x8b;
        internal const int EventHandlerLocation = 0x8c, Int16Location = 0x8d, NativeIntLocation = 0x8e, ReadOnlyCharacterLocation = 0x8f;
        internal const int ReadOnlyInt32Span = 0x90, Int64Location = 0x91;
        internal const int WritableByteSpan = 0x92, WritableByteLocation = 0x93;
        // The Mono line (8f248bc1) numbered ReadOnlyInt16Span 0x94, which main had given to
        // RuntimeTypeLocation; it takes the next free code when both histories meet.
        internal const int RuntimeTypeLocation = 0x94, ReadOnlyInt16Span = 0x95, ReadOnlyInt64Span = 0x97;
        // float& and double& (lane C3b, #329): System.Drawing's `ref Matrix3x2` updates and `out float` locals.
        // A cell holds the exact IEEE value, so ldind.r4/stind.r4 through it neither widen nor round.
        internal const int SingleLocation = 0x98, DoubleLocation = 0x99;
        // Decision 0222 (lane C2): ReadOnlySpan<T> of a blittable struct T, as a read-only byte view (owner byte[] or a native
        // address, byte start, byte length). One key for every such T; each rewrite site reads T from its own TypeSpec.
        internal const int StructByteSpan = 0x9A;
        // Span& (lane C3b, #232: Icon.Initialize's SpanReader<byte>.TryRead(int, out ReadOnlySpan<T>)). A span local whose
        // address goes to an `out`/`ref` span parameter lives in a one-element cell of the shared object vector holding
        // its descriptor, as a class-typed local does, and every load, store and address of it uses that cell. The
        // location keeps the span kind, so only the same span type is assignable through it.
        // Codes 0xB0-0xB6 (decision 0231), clear of lane B's 0xA0-0xA7 and lane C2's 0x9A (StructByteSpan).
        internal const int CharacterSpanLocation = 0xB0, WritableCharacterSpanLocation = 0xB1, ReadOnlyByteSpanLocation = 0xB2,
            WritableByteSpanLocation = 0xB3, ReadOnlyInt32SpanLocation = 0xB4, WritableInt32SpanLocation = 0xB5,
            StructByteSpanLocation = 0xB6;

        internal static bool IsSpanLocation(int type) => type >= CharacterSpanLocation && type <= StructByteSpanLocation;

        internal static int SpanLocationType(int span) =>
            span == CharacterSpan ? CharacterSpanLocation : span == WritableCharacterSpan ? WritableCharacterSpanLocation :
            span == ReadOnlyByteSpan ? ReadOnlyByteSpanLocation : span == WritableByteSpan ? WritableByteSpanLocation :
            span == ReadOnlyInt32Span ? ReadOnlyInt32SpanLocation : span == WritableInt32Span ? WritableInt32SpanLocation :
            span == StructByteSpan ? StructByteSpanLocation : 0;

        private static int LocatedSpan(int location) =>
            location == CharacterSpanLocation ? CharacterSpan : location == WritableCharacterSpanLocation ? WritableCharacterSpan :
            location == ReadOnlyByteSpanLocation ? ReadOnlyByteSpan : location == WritableByteSpanLocation ? WritableByteSpan :
            location == ReadOnlyInt32SpanLocation ? ReadOnlyInt32Span : location == WritableInt32SpanLocation ? WritableInt32Span :
            StructByteSpan;
        // Lane B type codes 0xA0-0xA7 (#273, #329).
        internal const int WritableInt32Span = 0xA0;
        internal const int Vector128Word = SimdValueStorage.Vector128Word; // Nominal Vector128<UInt16>, Wasm v128 (Stage 323).
        // Reference locations retain their nominal element type in the verifier,
        // even when their Wasm representation is the shared object cell.
        private const int ReferenceLocationBase = 32768;
        internal static bool IsManagedLocation(int type) =>
            IsReferenceLocation(type) || IsSpanLocation(type) || IsPacked16ReadLocation(type) || type == BooleanLocation ||
            type == StaticByteLocation || type == WritableByteLocation ||
            type == Int32Location || type == Int64Location || type == NativeIntLocation ||
            type == SingleLocation || type == DoubleLocation;

        internal static bool IsPacked16Location(int type) => type == CharacterLocation || type == Int16Location;

        // A readonly span anchor uses the same Wasm carrier, with a distinct
        // verifier type so it cannot become a writable managed argument.
        internal static bool IsPacked16ReadLocation(int type) =>
            IsPacked16Location(type) || type == ReadOnlyCharacterLocation;

        internal static bool IsReferenceLocation(int type) =>
            type == ObjectLocation || type == StringLocation || type == EventHandlerLocation || type == RuntimeTypeLocation ||
            type >= ReferenceLocationBase + ObjectLayouts.FirstClass &&
            type < ReferenceLocationBase + ObjectLayouts.FirstClass + ObjectLayouts.MaxClasses;

        internal static int LocationFromIdentity(int[] objects, int type) =>
            type == ObjectLayouts.ObjectReference ? ObjectLocation : type == String ? StringLocation :
            type == RuntimeTypeMetadata.Type ? RuntimeTypeLocation :
            type == ObjectLayouts.EventHandlerReference ? EventHandlerLocation :
            type == GenericScalar.Key(3) ? CharacterLocation : type == GenericScalar.Key(2) ? BooleanLocation :
            type == GenericScalar.Key(6) ? Int16Location :
            // IntPtr& and UIntPtr& share the native-word cell, as int& and uint& share Int32Location.
            type == GenericScalar.Key(0x18) || type == GenericScalar.Key(0x19) ? NativeIntLocation :
            type == GenericScalar.Key(5) ? StaticByteLocation :
            type == GenericScalar.Key(8) || type == GenericScalar.Key(9) ? Int32Location :
            type == GenericScalar.Key(0x0a) || type == GenericScalar.Key(0x0b) ? Int64Location :
            type == GenericScalar.Key(0x0c) ? SingleLocation : type == GenericScalar.Key(0x0d) ? DoubleLocation :
            ObjectLayouts.IsValueType(objects, type) ? ValueLocation(type) :
            type >= ObjectLayouts.FirstClass && type - ObjectLayouts.FirstClass < objects[0] ? ReferenceLocationBase + type : 0;
        internal static int CellValue(int location) =>
            IsValueLocation(location) ? LocatedValue(location) : IsSpanLocation(location) ? LocatedSpan(location) :
            location == BooleanLocation || location == Int32Location ? I32 : location == Int64Location ? I64 :
            location == SingleLocation ? F32 : location == DoubleLocation ? F64 :
            location == NativeIntLocation ? Native : location == StringLocation ? String :
            location == ObjectLocation ? ObjectLayouts.ObjectReference :
            location == RuntimeTypeLocation ? RuntimeTypeMetadata.Type :
            location == EventHandlerLocation ? ObjectLayouts.EventHandlerReference : location - ReferenceLocationBase;

        internal static bool IsSpan(int type) => type == ObjectSpan || type == CharacterSpan || type == WritableCharacterSpan ||
            type == ReadOnlyByteSpan || type == WritableByteSpan || type == ReadOnlyInt32Span || type == WritableInt32Span ||
            type == ReadOnlyInt16Span ||
            type == ReadOnlyInt64Span || // #273: CoreLib's static long tables (FormattingHelpers.CountDigits)
            IsValueSpan(type) || IsReferenceSpan(type) || type == StructByteSpan;

        // Decision 0211: Span<T> of a value type T keeps T's layout id in the verifier. The range sits
        // between class layouts (FirstClass + MaxClasses) and reference locations (32768). Its Wasm
        // descriptor is every span's (owner, start, length); the owner is T[]'s cell vector (0067).
        private const int ValueSpanBase = 16024; // decision 0214: right above the placeholders' ids
        internal static int ValueSpan(int element) => ValueSpanBase + element;
        internal static bool IsValueSpan(int type) =>
            type >= ValueSpanBase + ObjectLayouts.FirstClass && type < ValueSpanBase + ObjectLayouts.FirstClass + ObjectLayouts.MaxClasses;

        // Decision 0213: ReadOnlySpan<string> (MemoryExtensions.Split's separators) keeps its element type
        // in the verifier, above the value spans (ValueSpanBase + FirstClass + MaxClasses = 32048, decision 0214)
        // and below reference locations. The owner is string[]'s vector, so element reads give strings.
        private const int ReferenceSpanBase = 32048;
        internal static int ReferenceSpan(int element) => ReferenceSpanBase + element;
        internal static bool IsReferenceSpan(int type) => type == ReferenceSpanBase + String;

        // A span whose owner is the registered T[] vector of its element: value (0211) or reference (0213).
        internal static bool IsVectorSpan(int type) => IsValueSpan(type) || IsReferenceSpan(type);
        internal static int SpanElement(int vectorSpan) =>
            IsReferenceSpan(vectorSpan) ? vectorSpan - ReferenceSpanBase : vectorSpan - ValueSpanBase;

        internal static bool IsWritableSpan(int type) =>
            type == WritableCharacterSpan || type == WritableByteSpan || type == WritableInt32Span;

        // log2 of a writable span's element size, which native views (#273) scale by.
        internal static int ElementShift(int type) =>
            type == WritableByteSpan || type == ReadOnlyByteSpan ? 0 : type == WritableInt32Span || type == ReadOnlyInt32Span ? 2 : 1;

        // #232: the array vector a char or Int32 span views for Span<T>(T[], int, int), or 0 (MemoryExtensions.AsSpan).
        internal static int PrimitiveArrayVector(int type) =>
            type == CharacterSpan || type == WritableCharacterSpan ? Chars :
            type == ReadOnlyInt32Span || type == WritableInt32Span ? Ints : 0;

        // #232: the array vector of a writable primitive span (MemoryExtensions.AsSpan<T>(T[], int)), or 0.
        internal static int WritableArrayVector(int type) =>
            type == WritableCharacterSpan ? Chars : type == WritableByteSpan ? Bytes : type == WritableInt32Span ? Ints : 0;

        // #232: whether a location of type `location` addresses the cells a span of type `span` views, for
        // Span<T>(ref T, int): the same packed char, byte or Int32 cells; string data only for a read-only char span.
        internal static bool LocationViews(int span, int location) =>
            (span == CharacterSpan || span == WritableCharacterSpan) && location == CharacterLocation ||
            span == CharacterSpan && location == ReadOnlyCharacterLocation ||
            (span == ReadOnlyByteSpan || span == WritableByteSpan) && (location == WritableByteLocation || location == BooleanLocation) ||
            span == ReadOnlyByteSpan && location == StaticByteLocation ||
            (span == ReadOnlyInt32Span || span == WritableInt32Span) && location == Int32Location;

        // #232: the array vector Span<T>.ToArray() creates for a char, byte/bool or Int32 span, or 0.
        internal static int ToArrayVector(int type) =>
            type == CharacterSpan || type == WritableCharacterSpan ? Chars :
            type == ReadOnlyByteSpan || type == WritableByteSpan ? Bytes :
            type == ReadOnlyInt32Span || type == WritableInt32Span ? Ints : 0;

        // #232: the element location MemoryMarshal.GetReference gives for a primitive span, or 0.
        internal static int ReferenceLocationType(int type) =>
            type == CharacterSpan || type == WritableCharacterSpan ? CharacterLocation :
            type == ReadOnlyByteSpan || type == WritableByteSpan ? WritableByteLocation :
            type == ReadOnlyInt32Span || type == WritableInt32Span ? Int32Location :
            // CountDigits' static ulong table (RuntimeHelpers.CreateSpan<ulong>): always a managed Longs owner.
            type == ReadOnlyInt64Span ? Int64Location : 0;

        // The managed location that a writable span's element address gives.
        internal static int ElementLocationType(int type) =>
            type == WritableByteSpan ? WritableByteLocation : type == WritableInt32Span ? Int32Location : CharacterLocation;
        internal const byte NullPointer = PointerStorage.NullPointer, NativeZero = PointerStorage.NativeZero;
        // Keep the located CLI type in the verifier even though all cells share a Wasm heap.
        private const int ValueLocationBase = 65536;
        // This address only names argument zero in the enclosing value constructor.
        internal const int ConstructorAddress = ValueLocationBase - 1;
        internal static int ValueLocation(int type) => ValueLocationBase + type;
        internal static bool IsValueLocation(int type) => type >= ValueLocationBase;
        internal static int LocatedValue(int type) => type - ValueLocationBase;

        // Signature and frame tags keep the CLI storage width. Narrow types
        // are distinct from evaluation-stack types.
        internal const int Signed8 = NarrowStorage.Signed8, Unsigned8 = NarrowStorage.Unsigned8,
            Signed16 = NarrowStorage.Signed16, Unsigned16 = NarrowStorage.Unsigned16, Character = NarrowStorage.Character;

        internal static bool IsNarrow(int type) => type >= Signed8 && type <= Character;
        internal static int StackType(int type) => IsNarrow(type) ? I32 : type;
        internal static bool IsInteger(int type) => type == I32 || type == I64 || IsNarrow(type);

        internal static bool IsFloat(int type) => type == F32 || type == F64;

        internal static bool IsNativeInteger(int type) => type == Native || type == NativeZero;

        internal static bool IsScalar(int type) => IsInteger(type) || IsFloat(type) || IsNativeInteger(type);

        internal static byte IntegerConversionType(int opcode) =>
            opcode == 0x6a || opcode == 0x6e ? I64 : opcode == 0xd3 || opcode == 0xe0 ? Native : I32;

        // Widen classes, strings, and primitive GC vectors without allocating or losing identity.
        // Boxing and other CLR reference conversions use separate IL operations.
        internal static bool IsObjectReference(int type) =>
            type == String || type == CharacterSpanCallback || type == ObjectLayouts.DelegateReference || RuntimeTypeMetadata.IsReference(type) || IsArray(type) ||
            DelegateShapes.IsKey(type) || // Stage 204/221: general delegates are invocation lists (decision 0092)
            type >= ObjectLayouts.FirstClass && type < ObjectLayouts.FirstClass + ObjectLayouts.MaxClasses ||
            type >= ObjectLayouts.ObjectReference && type <= ObjectLayouts.EventHandlerReference;

        // Zero denotes the CLI null literal in a live stack slot and void in a method signature.
        internal const byte NullValue = 0;

        internal static bool IsReference(int type) =>
            type == Delegate || IsObjectReference(type);

        // ECMA-335 III.1.5 (Table III.4): ceq, beq and bne.un accept any two object references, and
        // equality is identity. Neither static type has to be assignable to the other: WinForms'
        // Form.AfterControlRemoved compares a Control with an IButtonControl (Stage 645). Every object
        // reference lowers to a GC struct or array reference (or eqref), so ref.eq validates for any pair.
        internal static bool ReferenceComparison(int left, int right, int[] objects) =>
            (left == NullValue && (right == NullValue || IsReference(right))) ||
            (right == NullValue && IsReference(left)) ||
            (IsObjectReference(left) && IsObjectReference(right));

        internal static bool Assignable(int source, int target, int[] objects)
        {
            int expected = StackType(target);
            if (source == expected) return true;
            if (source == CharacterLocation && expected == ReadOnlyCharacterLocation) return true;
            // Lane C3b (#232, the current culture's MemoryExtensions.SequenceCompareTo<byte>): a writable byte location
            // where `ref byte` (a StaticByteLocation) is expected, as in GetReference<byte>(ReadOnlySpan<byte>)'s return.
            // Both read the same Bytes carrier, and the verifier admits no store through a StaticByteLocation, so the
            // narrowing only drops write access, as CharacterLocation -> ReadOnlyCharacterLocation does above.
            if (source == WritableByteLocation && expected == StaticByteLocation) return true;
            if (IsManagedLocation(source) || IsManagedLocation(expected)) return false;
            if (source >= ConstructorAddress || expected >= ConstructorAddress) return false;
            // Decision 0110 probe: a RuntimeTypeHandle descriptor where the CoreLib struct is expected.
            if (source == RuntimeTypeMetadata.Handle && ObjectLayouts.WidensDescriptorTo(objects, source, expected)) return true;
            // Decision 0110 probe (#288): a user Assembly subclass where an Assembly descriptor is expected.
            if (ObjectLayouts.ProbesAssemblySubclass(objects, source, expected)) return true;
            if (ObjectLayouts.IsValueType(objects, source) || ObjectLayouts.IsValueType(objects, expected)) return false;
            return source == NullValue && IsReference(expected) ||
                source == NativeZero && (target == Native || target == NullPointer) ||
                target == ObjectLayouts.ObjectReference && IsObjectReference(source) ||
                // Swarm G4 (#232): an SZ array where a generic collection interface it implements with its own element is
                // expected (C# converts T[] to IList<T> without a cast).
                SzArrayEnumeration.IsArrayInterface(objects, source, expected) ||
                // Swarm G4 (#232): a string where an interface String implements is expected. Interface dispatch has a
                // String arm for it (VirtualDispatch.ExpandString).
                source == String && ObjectLayouts.IsStringInterface(objects, expected) ||
                // Decision 0217: an EventArgs subclass where EventArgs is expected (Form.WmClose passes a
                // FormClosedEventArgs to OnClosed(EventArgs)); both are eqref, so the instance passes unchanged.
                target == ObjectLayouts.EventArgsReference && ObjectLayouts.DerivesFromEventArgs(objects, source) ||
                // #334: a covariant reference-array view, accepted only by the verification probe.
                ObjectLayouts.ProbesArrayCovariance(objects) && CovariantArray(source, expected, objects) ||
                // Decision 0110 (#315): the descriptor is the runtime Type object itself.
                (source == RuntimeTypeMetadata.Type || source == RuntimeTypeMetadata.Module) &&
                    ObjectLayouts.WidensDescriptorTo(objects, source, expected) ||
                target == ObjectLayouts.DelegateReference && source == ObjectLayouts.EventHandlerReference ||
                target == ObjectLayouts.DelegateReference && DelegateShapes.IsKey(source) ||
                DelegateShapes.IsKey(source) && DelegateShapes.IsKey(expected) &&
                    DelegateVariance.Assignable(objects, source, expected) ||
                ObjectLayouts.Inherits(objects, source, expected) || ObjectLayouts.Implements(objects, source, expected) ||
                // Decision 0218: every vector is a System.Array.
                ObjectLayouts.IsArrayBase(objects, expected) && IsVectorValue(source, objects);
        }

        // A CLI vector: a primitive vector heap or a registered T[] layout (decision 0218).
        internal static bool IsVectorValue(int type, int[] objects) =>
            IsArray(type) || type >= ObjectLayouts.FirstClass && type - ObjectLayouts.FirstClass < objects[0] &&
                ObjectLayouts.ArrayElementKey(objects, type) != 0;

        // T[] viewed as U[] where T is a reference type assignable to U (ECMA-335 I.8.7.1).
        private static bool CovariantArray(int source, int target, int[] objects)
        {
            int from = ObjectLayouts.ArrayElementKey(objects, source), to = ObjectLayouts.ArrayElementKey(objects, target);
            if (from == 0 || to == 0 || from == to || ObjectLayouts.IsValueType(objects, from) ||
                !IsObjectReference(from)) return false;
            return to == ObjectLayouts.ObjectReference || Assignable(from, to, objects);
        }

        internal static byte FloatWidth(int left, int right) => left == F64 || right == F64 ? F64 : F32;

        // Stage 164 (decision 0088): the storage of a GENERICINST delegate type, shared by method
        // and local signatures (Read) and field storage (BundleLayouts.ReadFieldStorage), so one
        // closed delegate type has one representation wherever it is declared. Func`1<int32> is
        // the scalar Delegate closure; 0 means "not a recognized delegate", and the caller reads
        // the type as an ordinary generic instance. next[0] receives the position after it.
        internal static int GenericDelegateStorage(byte[] image, int[] heaps, int[] layout, int start, int end, int[] next)
        {
            int after = DelegateMetadata.ParseFunc(image, heaps, layout, start, end);
            if (after < 0) return 0;
            next[0] = after;
            return Delegate;
        }

        internal static bool IsArray(int type) =>
            type == Bytes || type == Ints || type == Chars || type == Longs || type == Singles || type == Doubles || type == NativeVector;

        internal static byte ArrayValueType(int array) =>
            array == Longs ? I64 : array == Singles ? F32 : array == Doubles ? F64 : array == NativeVector ? Native : I32;

        internal static byte ArrayLoadType(int opcode)
        {
            if (opcode <= 0x91) return Bytes;
            if (opcode <= 0x93) return Chars;
            if (opcode <= 0x95) return Ints;
            if (opcode == 0x96) return Longs;
            if (opcode == 0x97) return NativeVector;
            return opcode == 0x98 ? Singles : Doubles;
        }

        internal static byte ArrayStoreType(int opcode)
        {
            if (opcode == 0x9b) return NativeVector;
            if (opcode == 0x9c) return Bytes;
            if (opcode == 0x9d) return Chars;
            if (opcode == 0x9e) return Ints;
            if (opcode == 0x9f) return Longs;
            return opcode == 0xa0 ? Singles : Doubles;
        }

        internal static byte EnumArrayStorage(int[] objects, int array)
        {
            if (!ObjectLayouts.IsEnumArray(objects, array)) return 0;
            int element = ObjectLayouts.ArrayElement(objects, array);
            if (element == Signed8 || element == Unsigned8) return Bytes;
            if (element == Signed16 || element == Unsigned16) return Chars;
            return element == I64 ? Longs : Ints;
        }

        // The number of locals a LOCAL_SIG blob declares (its header, read as Read reads it), or 0 when the
        // header is malformed (Read then fails on the same check). Read marks unresolvedLocals only below
        // this count, so it sizes that array.
        internal static int LocalCount(byte[] image, int[] heap, int index)
        {
            if (index <= 0 || index >= heap[1]) return 0;
            int limit = heap[0] + heap[1];
            var next = new int[1];
            int size = CompressedUnsigned(image, heap[0] + index, limit, next);
            int cursor = next[0];
            if (size < 2 || size > limit - cursor || image[cursor] != 7) return 0;
            int count = CompressedUnsigned(image, cursor + 1, cursor + size, next);
            return count < 0 || count > cursor + size - next[0] ? 0 : count;
        }

        // Destination for a method is [result, parameters...]. Local signatures
        // write only their slots. Stack values normalize CLI small integers to i32.
        // context is the closed declaring layout that supplies VAR arguments,
        // or zero when the declaring type is not generic.
        internal static int Read(BundleImages bundle, byte[] image, int[] heap, int index, int[] types, int offset, int receiver, int[] methods, int[] objects, int assembly, int context, int[] methodArguments = null, int[] pinned = null, int[] filters = null, byte[] localElements = null,
            bool[] unresolvedLocals = null, int unmanagedConvention = 0)
        {
            if (index <= 0 || index >= heap[1])
                return -2;
            bool locals = receiver < 0;
            int limit = heap[0] + heap[1];
            var next = new int[1];
            int size = CompressedUnsigned(image, heap[0] + index, limit, next);
            int cursor = next[0];
            int callingConvention = locals ? 7 : receiver == 0 ? 0 : 0x20;
            if (!locals && methodArguments != null) callingConvention |= 0x10;
            // Decision 0148: a static unmanaged calli signature (stdcall 0x02 or platform 0x09) has the
            // same parameter layout as a managed one.
            if (unmanagedConvention != 0 && receiver == 0) callingConvention = unmanagedConvention;
            if (size < 2 || size > limit - cursor || image[cursor] != callingConvention)
                return -2;
            int end = cursor + size;
            cursor++;
            if (!locals && methodArguments != null)
            {
                int arity = CompressedUnsigned(image, cursor, end, next);
                if (arity < 1 || arity != methodArguments.Length) return -2;
                cursor = next[0];
            }
            int count = CompressedUnsigned(image, cursor, end, next);
            cursor = next[0];
            if (count < 0 || count > end - cursor)
                return -2;
            int total = locals ? count : count + 1;
            int implicitSlots = receiver > 0 ? 1 : 0;
            if (total + implicitSlots > types.Length - offset)
                return -3;
            for (int i = 0; i < total; i++)
            {
                if (cursor >= end)
                    return -2;
                int element = image[cursor++];
                // `modreq(InAttribute)` precedes a byref return (`ref readonly`) or, on virtual and
                // abstract methods, a byref parameter (`in T`). Read-only is a compiler rule the CLR
                // does not enforce, so the slot is an ordinary managed byref.
                if (!locals && element == 0x1f)
                {
                    next[0] = cursor - 1;
                    if (ReadOnlyReferenceReturns.ReadModifier(bundle, image, methods, heap, assembly, next, end))
                        element = 0x10;
                    else
                    {
                        next[0] = cursor - 1;
                        if (!ReadOnlyReferenceReturns.ReadInitOnly(bundle, image, methods, heap, assembly, next, end)) return -2;
                        element = 0x01;
                    }
                    cursor = next[0] + 1;
                }
                int filterLocal = locals && filters != null ? ExceptionFilters.LocalKind(filters, i) : 0;
                if (filterLocal == 2 && element != 2) return -2;
                if (filterLocal == 1 && element != 0x12) return -2;
                if (locals && pinned != null) pinned[i] = 0;
                // Evaluation-stack tags can merge distinct local widths. Preserve
                // the declared element for planners that need physical storage.
                if (locals && localElements != null) localElements[i] = (byte)element;
                // Stage 824: a `!!N` or `!N` local closed over bool records Boolean, so its address is a
                // BooleanLocation like a declared bool local's (System.Value.GetValue<bool> passes `out T` of its
                // own T local to TryGetValue<T>, whose parameter is a BooleanLocation).
                if (locals && localElements != null && (element == 0x1e || element == 0x13) && cursor < end && image[cursor] < 0x80)
                {
                    int number = image[cursor];
                    int resolved = element == 0x1e
                        ? methodArguments != null && number < methodArguments.Length ? methodArguments[number] : 0
                        : context > 0 && objects != null ? ObjectLayouts.Argument(objects, context, number) : 0;
                    if (resolved == GenericScalar.Key(SignatureReader.Boolean)) localElements[i] = SignatureReader.Boolean;
                }
                int target = offset + i + (i == 0 ? 0 : implicitSlots);
                if (element == PinnedLocals.Pinned)
                {
                    // Stage 149 (decision 0077): only the two fixed-string forms are pinned.
                    // A pinned string stays a String reference (Wasm GC never moves it); a
                    // pinned char& holds the native address of the frame's UTF-16 copy.
                    int kind = locals && pinned != null && cursor < end ? PinnedLocals.Kind(image, cursor, end) : 0;
                    // Lane C2 (#329): a pinned `!!N&` of a closed generic method (`fixed (TChar* p =
                    // &MemoryMarshal.GetReference(value))` in CoreLib's Number parsing) takes the kind of
                    // its primitive argument: char, byte or an integer cell. The pin lowerings then see
                    // the same records as for the non-generic form.
                    if (kind == 0 && locals && pinned != null && methodArguments != null && end - cursor > 2 &&
                        image[cursor] == 0x10 && image[cursor + 1] == 0x1e && image[cursor + 2] < 0x80 &&
                        image[cursor + 2] < methodArguments.Length &&
                        (GenericScalar.IsScalar(methodArguments[image[cursor + 2]]) ||
                            objects != null && ObjectLayouts.IsValueType(objects, methodArguments[image[cursor + 2]])))
                    {
                        // A struct argument (SystemParametersInfo<NONCLIENTMETRICSW>) is decision 0186's struct pin.
                        int argument = methodArguments[image[cursor + 2]];
                        int closed = GenericScalar.IsScalar(argument) ? PinnedLocals.ElementKind(GenericScalar.Element(argument)) :
                            PinnedLocals.Value;
                        if (closed != 0)
                        {
                            pinned[i] = closed;
                            cursor += 3;
                            types[target] = Native;
                            continue;
                        }
                    }
                    if (kind == 0 && locals && pinned != null && end - cursor > 2 &&
                        image[cursor] == 0x10 && image[cursor + 1] == 0x11)
                    {
                        // A blittable pinned byref can hold a stable native address.
                        int storage = PointerSignatures.ReadStorage(bundle, image, methods, heap, assembly, cursor + 1, end, next);
                        if (storage != Native) return storage < 0 ? storage : -2;
                        cursor = next[0];
                        types[target] = Native;
                        // Decision 0186 (struct amendment): a managed value cell stored here may be lent
                        // to one P/Invoke thunk call; every other store keeps its located -2.
                        pinned[i] = PinnedLocals.Value;
                        continue;
                    }
                    if (kind == 0 && locals && pinned != null && end - cursor > 2 &&
                        image[cursor] == 0x10 && image[cursor + 1] == PointerStorage.Element)
                    {
                        int storage = PointerSignatures.ReadStorage(bundle, image, methods, heap, assembly, cursor + 2, end, next);
                        if (storage != Native) return storage < 0 ? storage : -2;
                        // Unlike a managed object, a proven static pointer word can live
                        // at a stable address in the module's linear memory.
                        pinned[i] = PinnedLocals.StaticPointer;
                        cursor = next[0];
                        types[target] = Native;
                        continue;
                    }
                    if (kind == 0 && locals && pinned != null && end - cursor >= 2 && image[cursor] == 0x1d &&
                        PinnedArrays.Vector(image[cursor + 1]) != 0)
                    {
                        // Decision 0105: a pinned primitive array keeps its array storage; PinnedArrays
                        // gives its address a proved alias-free copy in the module heap.
                        pinned[i] = PinnedLocals.Array;
                        types[target] = PinnedArrays.Vector(image[cursor + 1]);
                        cursor += 2;
                        continue;
                    }
                    if (kind == 0) return -2;
                    pinned[i] = kind;
                    cursor += kind == PinnedLocals.Text ? 1 : 2;
                    types[target] = kind == PinnedLocals.Text ? String : Native;
                    continue;
                }
                if (!locals && i == 0 && element == 1)
                    types[target] = Void;
                else if (element == 2 || element == 8 || element == 9)
                    types[target] = I32;
                else if (element >= 3 && element <= 7)
                    types[target] = NarrowStorage.FromElement(element);
                else if (WideStorage.IsIntegerElement(element))
                    types[target] = I64;
                else if (NativeStorage.IsIntegerElement(element))
                    types[target] = Native;
                else if (element == PointerStorage.Element)
                {
                    int storage = PointerSignatures.ReadClosedStorage(bundle, image, methods, heap,
                        assembly, cursor, end, next, objects, context, methodArguments);
                    if (storage < 0) return storage;
                    cursor = next[0];
                    types[target] = storage;
                }
                else if (element == 0x1b)
                {
                    // ELEMENT_TYPE_FNPTR (decision 0078): a native-size code address, whatever
                    // its signature. Only calli reads that signature, from its own token.
                    int after = PeLibrary.SignatureExtents.Method(image, cursor, end);
                    if (after < 0) return -2;
                    cursor = after;
                    types[target] = Native;
                }
                else if (element == 0x0c || element == 0x0d)
                    types[target] = FloatStorage.FromElement(element);
                else if (element == 0x0e)
                    types[target] = String;
                else if (element == 0x1c)
                    types[target] = ObjectLayouts.ObjectReference;
                else if (element == 0x10)
                {
                    next[0] = cursor;
                    int location = ManagedReferenceSignatures.ReadLocation(bundle, image, methods, heap,
                        assembly, next, end, context, objects, methodArguments);
                    // A `ref Span<T>` local keeps decision 0104's placeholder even though span parameters now have a
                    // location type (lane C3b): ByrefSpanLocals folds it away, and nothing creates its cell.
                    if ((location < 0 || IsSpanLocation(location)) && locals && unresolvedLocals != null)
                    {
                        // Lane C2 (#329): a `ref Span<T>` local, Roslyn's temporary for `span = span[1..]`
                        // (Font.Initialize). It gets decision 0104's placeholder; ByrefSpanLocals then
                        // replaces each read with the span local's own address, or the method keeps the -2.
                        next[0] = cursor;
                        int referent = ManagedReferenceSignatures.ReadStorage(bundle, image, methods, heap,
                            assembly, next, end, context, objects, methodArguments);
                        if (referent > 0 && IsSpan(referent))
                        {
                            cursor = next[0];
                            types[target] = I32;
                            unresolvedLocals[i] = true;
                            continue;
                        }
                    }
                    if (location < 0) return location;
                    // Internal calls return the tracked location itself. The
                    // compiler entry-point check still rejects host byref exports.
                    cursor = next[0];
                    types[target] = location;
                }
                else if (element == 0x1d && cursor < end)
                {
                    int storage = ArrayTypeRefs.Storage(image[cursor]);
                    if (storage == 0)
                    {
                        next[0] = cursor - 1;
                        storage = ManagedReferenceSignatures.ReadStorage(bundle, image, methods, heap,
                            assembly, next, end, context, objects, methodArguments);
                        if (storage < 0) return storage;
                        cursor = next[0];
                    }
                    else cursor++;
                    types[target] = storage;
                }
                else if (element == 0x15)
                {
                    var afterDelegate = new int[1];
                    int delegateStorage = GenericDelegateStorage(image, heap, methods, cursor - 1, end, afterDelegate);
                    if (delegateStorage != 0)
                    {
                        cursor = afterDelegate[0];
                        types[target] = delegateStorage;
                    }
                    else
                    {
                        next[0] = cursor - 1;
                        int type = ManagedReferenceSignatures.ReadStorage(bundle, image, methods, heap,
                            assembly, next, end, context, objects, methodArguments);
                        // -4: the type's assembly is not in the bundle (decision 0080), such as
                        // System.Runtime.Intrinsics for a console publish without framework packs.
                        if ((type == -2 || type == -4) && locals && unresolvedLocals != null)
                        {
                            // Decision 0104: a generic local this target cannot lay out (such as a
                            // Vector512<T> in a pruned accelerated path) gets an i32 placeholder. The
                            // caller rejects any live instruction that still reads, writes or
                            // addresses it, so the placeholder is never observed.
                            int after = PeLibrary.SignatureExtents.Type(image, cursor - 1, end);
                            if (after < 0) return -2;
                            cursor = after;
                            types[target] = I32;
                            unresolvedLocals[i] = true;
                            continue;
                        }
                        if (type < 0) return type;
                        cursor = next[0];
                        types[target] = type;
                    }
                }
                else if (element == 0x13 || element == 0x1e)
                {
                    // VAR and MVAR select distinct argument vectors. Convert
                    // the CLI type identity to its Wasm slot only after lookup.
                    next[0] = cursor - 1;
                    int storage = ManagedReferenceSignatures.ReadStorage(bundle, image, methods, heap,
                        assembly, next, end, context, objects, methodArguments);
                    if (storage < 0) return storage;
                    cursor = next[0];
                    types[target] = storage;
                }
                else if (element == 0x12 || element == 0x11)
                {
                    int coded = CompressedUnsigned(image, cursor, end, next);
                    if (coded <= 0) return -2;
                    cursor = next[0];
                    bool valueType = element == 0x11;
                    if (filterLocal == 1)
                    {
                        if ((coded & 3) != 1 || !ExceptionFilters.IsExceptionGuard(image, methods, heap, 0x01000000 | (coded >> 2)))
                            return -2;
                        types[target] = ObjectLayouts.ObjectReference; // Elided filter scratch.
                        continue;
                    }
                    int type = RuntimeTypeMetadata.Storage(image, heap, methods, coded, valueType);
                    // Keep the upstream System.Type layout when this bundle supplies it.
                    // The opaque descriptor is the fallback for libraries without that definition.
                    // A single-image compile has no framework assembly lookup.
                    if (type == RuntimeTypeMetadata.Type && bundle.Length != 0 &&
                        AssemblyBundle.ClassIdentity(bundle, image, methods, heap, assembly, coded, new int[2]) != -4)
                        type = 0;
                    if (type == 0)
                        type = BundleLayouts.RegisterType(bundle, image, methods, heap, assembly, coded, objects, valueType);
                    if (type < 0) return type;
                    types[target] = type;
                }
                else
                    return -2;
            }
            if (cursor != end) return -2;
            if (receiver > 0)
                types[offset + 1] = receiver;
            return count + implicitSlots;
        }

    }
}
