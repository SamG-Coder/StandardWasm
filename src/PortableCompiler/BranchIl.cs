using PeLibrary;

namespace PortableCompiler
{
    internal static class BranchIl
    {
        internal const int Width = 4;
        internal const int Load = 1, Store = 2, Constant = 3, Unary = 4, Binary = 5,
            Return = 6, Branch = 7, Conditional = 8, Nop = 9, Dup = 10, Pop = 11, Call = 12, NewArray = 13, ArrayLength = 14, ArrayGet = 15, ArraySet = 16, Narrow = 17, NewObject = 18, GetField = 19, SetField = 20, BaseCtor = 21, LoadFunction = 22, NewDelegate = 23, InvokeDelegate = 24, MemberCall = 25, LoadString = 26, StringLength = 27, StringCharacter = 28, JoinStrings = 29, StringFromChars = 30, NullLiteral = 31, WideConstant = 32, ConvertInteger = 33, Switch = 34, SingleConstant = 35, DoubleConstant = 36, ConvertFloat = 37;
        internal const int UnsignedSingle = 0x100;
        internal const int LoadEventArgsEmpty = 38, NewEventArgs = 39, CombineHandler = 40, CastHandler = 41, RemoveHandler = 42;
        internal const int FieldAddress = 43, MethodSpecCall = 44, ExchangeHandlerField = 45;
        internal const int FieldToken = 46, InitializedArray = 47;
        internal const int CheckedInteger = 48, CheckedConversion = 49, Leave = 50, Rethrow = 51, EndFinally = 52;
        internal const int CastClass = 53, TestClass = 54, ThrowNull = 55;
        internal const int FrameAddress = 56, InitializeValue = 57, UpdateValue = 58, ClearValue = 59;
        // Console.Out/Error push a host stream; the operand is the stream number.
        // ConsoleWrite consumes a stream and, unless writing an empty line, a String.
        internal const int ConsoleWriter = 61, ConsoleWrite = 62;
        internal const int LoadStaticField = 63, StoreStaticField = 64;
        internal const int VirtualCall = 65;
        // call S::.ctor on the managed address of a local or of a value
        // constructor's receiver: [S, arguments] -> []. The operand is the
        // function and the auxiliary field is the addressed frame index.
        internal const int ConstructValue = 66;
        internal const int LoadTypeToken = 67, TypeFromHandle = 68;
        // newobj System.Object::.ctor: a fresh plain object (decision 0057). [] -> [Object].
        internal const int NewRootObject = 69;
        // ldind.* / stind.* through an unmanaged pointer into memory 0 (decision 0060).
        // [address] -> [value] and [address, value] -> []. The operand is the opcode.
        internal const int LoadIndirect = 70, StoreIndirect = 71;
        // localloc: [size] -> [address] on the shadow stack in memory 0.
        internal const int LocalAllocate = 72;
        internal const int ReadReflection = 73, StringEquals = 74, ResourceLookup = 75;
        internal const int TakeValueFieldAddress = 76;
        internal const int LoadConstructorAddress = 78, UpdateConstructorField = 79;
        internal const int BoxValue = 80, UnboxValue = 81, TestBox = 82, ConstrainedStatic = 83;
        // A traced address is different from a native linear-memory address.
        internal const int ObjectElementAddress = 100, LoadObjectIndirect = 101, StoreObjectIndirect = 102;
        internal const int LoadInlineStorage = 103, BoundObjectElement = 1;
        internal const int NewObjectSpan = 104, SpanLength = 105, SpanRead = 106, StringAsSpan = 108;
        internal const int CharacterArrayAsSpan = 109, SpanAddress = 110, SpanAsReadOnly = 111;
        // sizeof <type>: lowered to an int32 Constant once the layout is measured.
        internal const int GetObjectType = 116, EqualRuntimeDescriptors = 117, Win32Error = 119, NativePointerConstructor = 120;
        internal const int SizeOf = 112; // clear of the reflection kinds 73–75 (Stage 131)
        // ldobj / stobj / initobj of a blittable struct through a native address (decision 0073).
        // Operand: the registry value type; auxiliary: native plan index + 1.
        internal const int LoadObject = 113, StoreObject = 114, InitializeNative = 115; // clear of Stage 131
        // A fixed string's address (decision 0077): [String] -> [Native], a frame-owned UTF-16
        // copy with a NUL terminator, or 0 for null. Auxiliary 1: null raises NullReferenceException.
        // 118 matches the integration line, where 116 and 117 are runtime-type kinds.
        internal const int PinString = 118;
        internal const int StaticFieldAddress = 121, LoadNativeStatic = 122, StoreNativeStatic = 123, Monitor = 124, FilterSkip = 125, LoadSingleFrameSpan = 126;
        internal const int LoadFrameLocation = 127;
        internal const int LoadManagedCell = 128, StoreManagedCell = 129, ClearManagedCell = 130;
        internal const int WidenReference = 131, ConstrainedInstance = 132;
        internal const int StringFirstCodeUnit = 133, LoadStaticByteSpan = 134;
        internal const int TakeStaticByteLocation = 135, OffsetStaticByteLocation = 136, ReadStaticUInt16 = 137;
        // Managed function pointers (decision 0078). CallIndirect: calli, operand the
        // StandAloneSig row, then linked to a carrier function index. FunctionAddress:
        // ldftn into a pointer, operand the table-2 slot. [] -> [Native].
        internal const int CallIndirect = 138, FunctionAddress = 139;
        // Decision 0148: an unmanaged calli over ABI words. [arguments, pointer] -> [result]; operand the
        // carrier function, auxiliary its fixup chain, and records[slot + Width + 1] the host import.
        internal const int CallUnmanagedIndirect = 480;
        internal const int StringRange = 140;
        internal const int SuppressFinalizer = 141; // [object] -> []
        internal const int NativeCharacterSpan = 142, BoundScopedFieldLoad = 143, BoundScopedFieldStore = 144;
        // [managed address of the containing struct] -> []; replace one field with its CLI default.
        internal const int ClearInteriorField = 145;
        // Console.ReadLine: [] -> [String or null at EOF].
        internal const int ConsoleReadLine = 146;
        internal const int StaticInt32 = 147;
        internal const int AllocateString = 148, StringConstructionSpan = 149, ThrowFrameworkArgument = 150;
        internal const int StringContainsCodeUnit = 151;
        internal const int StaticReference = 152;
        internal const int GetReferenceField = 153, SetReferenceField = 154, TakeReferenceFieldAddress = 155;
        internal const int SpanSlice = 156;
        internal const int SpanIsEmpty = 157;
        internal const int ArrayCopy = 158;
        internal const int StringFromSpan = 159;
        internal const int ByteArrayAsSpan = 160, TakeCharacterSpanLocation = 161, RuntimeTypeDisplayName = 162;
        // Synthetic native thunks use absolute imports. The message is a UTF-16 data range.
        internal const int NativePresent = 163, NativeHelper = 164, CallNative = 165, LoadNativeMessage = 166;
        internal const int EnumHasFlag = 169, TakeProjectedFieldAddress = 170, CallNativeIndirect = 171;
        internal const int NativeAddressView = 172, NullManagedLocation = 173, TestNullLocation = 174;
        internal const int BoxAggregate = 175, UnboxAggregate = 176, TestAggregateBox = 177, UnboxAggregateAddress = 178;
        internal const int CallDynamicNative = 179, CallPinnedCharacterNative = 180, ReinterpretManagedLocation = 181, CopyCharacterSpan = 182, PinStaticBytes = 183, ArrayClear = 184;
        // [ReadOnlySpan<char>, char, char] -> [first matching index or -1].
        internal const int FindCharacterInSpan = 186, EqualCharacterSpans = 187, TakeReadOnlyCharacterLocation = 188;
        internal const int NativeFieldPointer = 189, NativeFrameFieldAddress = 190, FormatEnum = 191, TypeToHandle = 192;
        internal const int LoadStaticPrimitiveSpan = 193;
        internal const int SetCurrentThreadHandle = 224; // [scoped Thread&] -> []
        internal const int LoadMonoCurrentThread = 225; // [] -> [Thread]
        internal const int BoxAggregateToInterface = 226; // [aggregate] -> [verified interface]
        internal const int RuntimeTypeIsGeneric = 227; // [canonical Type] -> [Boolean]
        internal const int RuntimeTypeGenericDefinition = 228; // [canonical Type] -> [canonical Type]
        // Decision 0188 (#329 swarm G4, record ids 760-779): Type.GetEnumUnderlyingType on a descriptor.
        internal const int RuntimeTypeEnumUnderlying = 760; // [canonical Type] -> [canonical Type]
        internal const int RuntimeTypeAssignableFrom = 761; // [canonical Type, Type or null] -> [Boolean]
        internal const int RuntimeTypeSubclassOf = 762; // [canonical Type, Type or null] -> [Boolean]
        internal const int RuntimeTypeMemberType = 763; // [canonical Type] -> [Int32 MemberTypes] (lane C2, #329)
        internal const int RuntimeTypeGenericArguments = 229; // [canonical Type] -> [descriptor Type[]]
        internal const int RuntimeTypeIsEnum = 230; // [canonical Type] -> [Boolean]
        internal const int WritableByteArraySpan = 233, ByteSpanAsReadOnly = 234;
        internal const int StaticValue = 235;
        internal const int RuntimeTypeIsValue = 237; // [canonical Type] -> [Boolean]
        internal const int UpdateNestedConstructorField = 240; // [constructor this, scalar] -> []
        internal const int PinScopedValue = 241; // [traced value address] -> [] and store a borrowed native address
        internal const int CopyConstructionString = 245; // [fresh String, offset, source String] -> []
        internal const int LoadStaticRvaPointer = 246; // [] -> [stable native address of immutable PE bytes]
        internal const int CallComCookieLookup = 247; // [receiver, cookie, id, out pointer, token] -> [HRESULT]
        internal const int NativeUtf16Length = 248; // [native pointer] -> [count before NUL]
        internal const int CopyNativeConstructionString = 249; // [fresh String, pointer, count] -> []
        internal const int CoreVersionOutCall = 250; // Unlinked native-backed call to the original managed wrapper.
        internal const int ScalarBitCast = 251; // [integer or float] -> [equal-width bit reinterpretation]
        // #326 (Claude): reserved high so parallel work does not collide. The operand is the CLI element
        // type (8..11) of System.{Int32,UInt32,Int64,UInt64}::ToString() (decision 0104).
        internal const int FormatPrimitive = 420; // [Int32Location or Int64Location] -> [String]
        internal const int JoinStringArray = 421; // [String[]] -> [String] for String.Concat(string[])
        // [String x arity] -> [String] for Concat(string, string, string[, string]); operand 3 is the arity.
        internal const int JoinManyStrings = 422;
        internal const int CharacterCall = 423; // [char] -> [Boolean]; the operand is a CharacterMembers id
        // Stopwatch.GetTimestamp / Stopwatch.Frequency through kernel32 QueryPerformanceCounter /
        // QueryPerformanceFrequency: [] -> [i64]. The operand becomes the native function index and
        // operand 3 is the NativeMemory heap global whose control block holds the LARGE_INTEGER.
        internal const int ReadTimestamp = 424, ReadFrequency = 436;
        // Decision 0105: [T[]] -> [native address of a heap copy]; operand = the pinned local,
        // operand 3 = the NativeMemory heap global. The following record stores the address.
        internal const int PinArray = 437;
        // Decision 0105: T[,]::Get(int32, int32): [array, i, j] -> [element]; the operand is the vector.
        internal const int GetRankTwo = 438;
        // Decision 0105: new ReadOnlySpan<byte>(byte[], int32 start, int32 length): [array, start, length] -> [span].
        internal const int ReadOnlyByteArraySpan = 439;
        // Decision 0105: an array-backed byte span pin: [span] -> [native address]; the operand is the pinned local.
        internal const int PinByteSpan = 440;
        // Decision 0105: ends an array-backed byte span pin: [] -> []; the operand is the pinned local.
        internal const int UnpinByteSpan = 441;
        // Decision 0105: Array.Fill<T> for a primitive T: [array, value(, start, count)] -> [] (ArrayFillPrimitive).
        internal const int FillPrimitiveArray = 442;
        // Decision 0105: Array.Resize<T>(ref r.F, n): [old F, n] -> [] (ArrayResizeField).
        internal const int ResizeArrayField = 443;
        // Decision 0105: new Span<T>(void*, n).Fill(V)/Clear(): [pointer, n(, V)] -> [] (PointerSpanFill).
        internal const int NativeSpanFill = 444;
        // Decision 0105: Environment.FailFast(string): [message] -> (no return); the operand is the exit-status global.
        internal const int FailFast = 445;
        // Decision 0105: element i of a flat inline-array field: [i] -> [FlatInlineLocation(E)] (FlatInlineArrays).
        internal const int FlatIndex = 446;
        // Decision 0105: Array.BinarySearch<T>(T[], T) for 32/64-bit integers: [array, value] -> [index].
        internal const int BinarySearchPrimitiveArray = 447;
        // Decision 0105: a Vector128/256/512 member; operand = SimdVectors member, aux = its vector tag.
        internal const int SimdOp = 448;
        // Decision 0105: callvirt Array::Clone() on a one-dimensional array: [array] -> [object] (ArrayClone).
        internal const int CloneArray = 449;
        // Decision 0105: a UInt128 / (UInt128, int) tuple member; the operand is the WideTuples member.
        internal const int WideOp = 450;
        // Decision 0105: an X86/Arm/Wasm intrinsic member that traps; operand = parameters, aux = result type.
        internal const int PlatformUnsupported = 451;
        // Decision 0105: new T[rows, cols] without an initializer: [rows, cols] -> [array]; T[,]::Set: [array, i, j, v] -> [].
        internal const int NewRankTwo = 452, SetRankTwo = 453;
        // Decision 0111: a fresh string's Chars array ([String] -> [Chars]) and a wrapper over it ([Chars] -> [String]).
        internal const int StringChars = 454, WrapStringChars = 455;
        // FreshStringMoves: `ldflda String::_firstChar` of a fresh string ([String] -> [CharacterLocation]) and
        // Buffer.Memmove<char> between character locations ([destination, source, count] -> []).
        internal const int TakeFreshCharacterLocation = 456, MoveCharacters = 457;
        // TakeFreshCharacterLocation's operand for any string (#502): null-check it first, as ldflda does.
        internal const int CheckedStringCharacters = 1;
        // NativeSpanPins: GetPinnableReference of a Span<char> over linear memory ([span] -> [native address or 0]).
        internal const int NativeSpanPointer = 466;
        // Lane B records take ids 470-479 (#273).
        internal const int NativeByteSpan = 470, ReadOnlyCharacterArraySpan = 471, NativeInt32Span = 472,
            Int32ArrayAsSpan = 473,
            // Decision 0112: a proved read-only pin of a char span ([span] -> [native address]).
            PinCharacterSpan = 474,
            // #273: Unsafe.CopyBlockUnaligned(ref byte, ref byte, uint) into linear memory.
            CopyBlockUnaligned = 475;
        // SequenceEqual/StartsWith/EndsWith of two char spans, operand = mode.
        internal const int CompareCharacterSpans = 476;
        // #273: Span<byte>/Span<bool> from a byte[] or bool[] (both Bytes), a writable managed view.
        internal const int WritableByteArrayAsSpan = 477;
        // Decision 0158: [] -> [ValueLocation(S)]. A native-frame struct local lent to one call as `ref S`:
        // a managed cell loaded from the slot, written back right after the consuming call (whose
        // pc + 1 is kept in the ldloca operand byte's record, which has no IL entry).
        internal const int BorrowNativeValue = 482; // 480 is CallUnmanagedIndirect (#475)
        // #315: Type.IsGenericTypeDefinition on a canonical descriptor ([canonical Type] -> [Boolean]).
        internal const int RuntimeTypeIsGenericDefinition = 478;
        // #315: static Type.GetTypeCode(Type) on a descriptor or null, [canonical Type] -> [TypeCode].
        internal const int RuntimeTypeCode = 479;
        // Swarm G1 records continue at 700-719 (#329).
        // Decision 0182: Span<T>.Clear() on a writable primitive span, [view] -> []; operand 3 is the span type.
        internal const int SpanClear = 700;
        // Span<T>.Fill(T) on a writable primitive span, [view, I32 value] -> []; operand 3 is the span type (SpanFillWasm).
        internal const int SpanFill = 702;
        // Decision 0211: Span<T> of a value type over T[] (.ctor(!0[]) or op_Implicit), [array] -> [span];
        // operand 1 is the ValueSpan type, operand 3 the destination local + 1 (or 0 to push).
        internal const int ValueArrayAsSpan = 703;
        // Decision 0211: `stackalloc T[n]` consumed only by Span<T>(void*, int), [I32 n] -> [span]: a fresh cell
        // vector of n elements; operand 1 is the ValueSpan type.
        internal const int StackValueSpan = 704;
        // Decisions 0211/0213: newobj Span<T>/ReadOnlySpan<string>(T[], int start, int length), [array, I32, I32] -> [span];
        // operand 1 is the vector span type. The whole-array view is sliced with the CLR's range checks (String.JoinCore).
        internal const int ValueArrayRangeSpan = 705;
        // #232: String.JoinCore(ReadOnlySpan<char>, ReadOnlySpan<string>), [separator, values] -> [String];
        // operand 1 is the String.Empty literal global (StringSpanJoinWasm).
        internal const int JoinStringSpans = 706;
        // #232: `ref span._reference` (MemoryMarshal.GetReference's body) on a primitive span, [view] -> [location of
        // element 0, or null for the default span]; operand 3 is the span type.
        internal const int SpanReference = 707;
        // #232: MemoryExtensions.AsSpan<T>(T[], int start) for char, byte/bool and Int32 elements, [array or null, I32] ->
        // [span]: the whole-array view sliced from start (ArgumentOutOfRangeException past the end; null admits only 0).
        // Operand 1 is the span type.
        internal const int ArrayTailSpan = 708;
        // #232: Span<T>/ReadOnlySpan<T>(ref T, int length) for char, byte/bool and Int32 spans, [location, I32] -> [span]:
        // the location's owner and index (or a native view's address) with that length. Operand 1 is the span type.
        // MemoryMarshal.CreateReadOnlySpan, StringBuilder.AppendWithExpansion and get_RemainingCurrentChunk.
        internal const int LocationAsSpan = 709;
        // #232: Span<T>/ReadOnlySpan<T>.ToArray() for char, byte/bool and Int32 spans, [view] -> [array]: a fresh array of
        // the span's length holding a copy of its elements (managed or native owner). Operand 3 is the span type.
        // UTF8EncodingSealed.GetBytesForSmallInput copies its stackalloc'd buffer this way.
        internal const int SpanToArray = 710;
        // #232: Buffer.Memmove<char>(ref char, ref char, nuint) outside FreshStringMoves, [destination, source, count] -> []
        // (CharacterMoveWasm).
        internal const int CharacterMove = 711;
        // Swarm G4 records are 870-879 (#232). SpanHelpers.Memmove(ref byte, ref byte, nuint) and Buffer.Memmove<byte> in
        // CoreLib, [destination, source, length] -> []: each operand a byte location or a native address (ByteMoveWasm).
        internal const int ByteMove = 870;
        // A VirtualCall operation (records[slot + Width + 2]): an instance virtual declared by CoreLib's System.Reflection.Assembly.
        // On the Assembly descriptor (the sealed RuntimeAssembly) it runs RuntimeAssembly's override, or Assembly's own body
        // (ManifestBasedResourceGroveler: GetManifestResourceStream(string), GetName()).
        internal const int AssemblyDescriptorSlot = 871;
        // Swarm G3 records are 740-759 (#329).
        // Decision 0186: a P/Invoke thunk call (operand: function) whose argument records[slot + 3] - 1
        // is a pinned Int32/Int64/NativeInt location; the thunk receives a native address of its value.
        internal const int CallPinnedScalarNative = 740;
        // Lane C2 records are 780-799 (#329).
        // Decision 0186 (struct amendment): a P/Invoke thunk call (operand: function) whose argument
        // records[slot + 3] & 31 is a pinned value cell of a blittable struct; records[slot + 3] >> 5 is
        // the struct's native aggregate plan. The thunk receives the address of a shadow-stack copy.
        internal const int CallPinnedValueNative = 780;
        // Decision 0186 managed-lend amendment (Stage 667): [] -> [Native]. Operand: the local holding the pinned value
        // cell; records[slot + 3]: its native aggregate plan. Lends a shadow-stack copy until the managed call two
        // records later returns and publishes it (ManagedValueLends).
        internal const int LendValueBegin = 781;
        // Decision 0186, joined struct pins (lane D, #329, Stage 814): [] -> [], in place of a second pinned value's conv.u.
        // A P/Invoke may take several pinned blittable structs (PInvoke.GetThemeBackgroundContentRect pins `in RECT` and
        // `out RECT`). The first pin rewrites the call to CallPinnedValueNative; each further pin of the same call records
        // here the call (operand: the call's record index) and its argument (records[slot + 3]: position | plan << 5).
        // The call lends every joined cell, with its own scratch locals, before its own lend and publishes them after it.
        internal const int JoinPinnedValue = 785;
        // Decision 0186 managed-lend amendment, scalar form (lane D, #329, Stage 813): [] -> [Native]. As LendValueBegin for a
        // pinned Int32, Int64 or native int cell (SendMessage<TextBoxBase, int>(…, ref int lParam)). Operand: the local holding
        // the pinned scalar cell. Lends a shadow-stack copy (ScopedScalarPinWasm) until the managed call two records later
        // returns and publishes it.
        internal const int LendScalarBegin = 786;
        // Decision 0222: [ReadOnlySpan<byte>] -> [T], Unsafe.ReadUnaligned<T>(ref As<byte, byte>(ref GetReference(span))) for a
        // blittable struct T (operand: T's native aggregate plan; records[slot + 3]: T). Decoded from the byte owner, or from linear
        // memory for a native view.
        internal const int ReadByteValue = 782;
        // Decision 0222: [ReadOnlySpan<byte>, count] -> [StructByteSpan], MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<byte, T>(ref
        // GetReference(span)), count): the same owner and start, length count * sizeof(T) bytes (operand: sizeof(T)).
        internal const int CreateStructByteSpan = 783;
        // Decision 0222: [StructByteSpan, index] -> [T], ROS<T>.get_Item(index) + ldobj T: a bounds-checked native-layout decode at
        // start + index * sizeof(T) (operand: T's plan; records[slot + 3]: T).
        internal const int ReadByteElement = 784;
        // Decision 0222 amendment (#232, swarm G1): [Span<T> value span] -> [StructByteSpan], Span<T>.op_Implicit to ReadOnlySpan<T>
        // of a blittable struct T. The view keeps T[]'s struct-cell vector as its owner (a third owner kind), with start and length
        // scaled to bytes (operand: sizeof(T); records[slot + 3]: T).
        internal const int CellStructByteSpan = 815;
        // Decision 0222 amendment: [StructByteSpan] -> [native address], `fixed (T* p = span)` proved read-only. A native view pins at
        // its address; a byte or struct-cell owner is copied to a shadow-stack block; an empty view gives 0 (operand: T's native
        // aggregate plan; records[slot + 3]: T).
        internal const int PinStructByteSpan = 816;
        // Decision 0238 amendment (#232, swarm G1, Guid.TryParseExactD's `MemoryMarshal.AsBytes(new Span<GuidResult>(ref result))`):
        // [T location] -> [Span<byte>], a writable byte view whose owner is the value cell itself (start 0, length sizeof(T)).
        // operand: sizeof(T); records[slot + 3]: T. ValueByteViews proves the view local is only indexed.
        internal const int ValueByteView = 817;
        // Decision 0238 amendment: [view, index] -> [byte location], Span<byte>.get_Item over a ValueByteView after the CLR's bounds
        // check. The location's owner is the cell and its index ~(tag << 16 | byte offset): the byte projection helpers read and
        // rewrite that byte of the snapshot (operand: the view's tag in ValueFieldProjections; records[slot + 3]: T).
        internal const int ValueByteAddress = 818;
        // Lane C3b (Stage 640): `ldarg.0; ldflda F` in a value constructor, lent to one direct call: [struct F's value in a
        // fresh cell]. operand: F's ordinal in the constructor's value; extra: F's value type; the consuming call writes
        // the cell back into the constructor's snapshot (decision 0075 keeps the address itself inside the frame).
        internal const int BorrowConstructorField = 790;
        // Lane C3b (Stage 694): `ldarg.0` in a value constructor, lent to one direct call (the constructor calling its
        // own property setter: CsWin32's RegionScope `Region = ...`). operand: the consuming call's pc + 1; extra: the
        // constructor's value type. The call's cell becomes the constructor's value when it returns.
        internal const int BorrowConstructorThis = 791;
        // Lane C3b (#232, System.Drawing.Color.GetHashCode's `state.GetHashCode()`): `ldflda F` of a value receiver's own
        // 16-bit field, consumed by an instance call on a primitive (a readonly struct, so the call only reads `this`). Typed
        // and emitted as `ldfld F`, then the value is wrapped in a fresh one-element packed cell whose location is pushed:
        // [owner] -> [Int16Location | CharacterLocation]. Nothing between the address and the call can change F.
        internal const int FieldValueCell = 792;
        internal static int FieldCellLocation(int storage) =>
            storage == SignatureTypes.Signed16 ? SignatureTypes.Int16Location :
            storage == SignatureTypes.Unsigned16 || storage == SignatureTypes.Character ? SignatureTypes.CharacterLocation : 0;
        // #232 (int formatting): Number.TryUInt32ToDecStr<char> / TryUInt64ToDecStr<char> lowered to their contract
        // (IntegerSpanFormatting): [I32 or I64 value, writable char span, Int32Location charsWritten] -> [Boolean].
        // operand: IntegerSpanFormatting.Narrow or Wide.
        internal const int FormatDecimalIntoSpan = 795;
        // #232: Number.TryInt32ToHexStr<char> / TryInt64ToHexStr<char> lowered to their contract (IntegerSpanFormatting):
        // [I32 or I64 value, I32 hexBase, I32 digits, writable char span, Int32Location charsWritten] -> [Boolean].
        internal const int FormatHexIntoSpan = 796;
        // #232 (lane A): unbox.any Nullable<T> for a primitive or enum T (NullableBoxing): [object] -> [Nullable<T>].
        // The operand is T's element or enum tag; the auxiliary field is the Nullable<T> layout.
        internal const int UnboxNullableValue = 797;
        // Lane A (Stage 797): `ldelema T; ...; Interlocked.CompareExchange<T>(ref array[i], value, comparand)` for a reference
        // T (ElementCompareExchange): [array, index, value, comparand] -> [T]. Operand: the T[] vector; auxiliary: T.
        internal const int CompareExchangeElement = 798;
        // Lane A (Stage 810, decision 0227): `callvirt object Delegate::DynamicInvoke(object[])` (DelegateDynamicInvoke):
        // [delegate, object[]] -> [object]. Operand: the object[] vector; auxiliary: the call site's check trap ordinal (0 when
        // not trapping).
        internal const int DynamicInvokeDelegate = 810;
        // Lane A (Stage 841, decision 0229): CoreLib's `callvirt Assembly::GetCustomAttributes(Type, bool)` (AssemblyAttributes):
        // [Assembly, Type, bool] -> [Attribute[]]. Operand: the Attribute[] vector.
        internal const int AssemblyAttributesCall = 841;
        // Lane A (Stage 841, decision 0229): CoreLib's `callvirt Assembly::IsDefined(Type, bool)`: [Assembly, Type, bool] ->
        // [Boolean], counting matches without constructing them (as the CLR's IsDefined).
        internal const int AssemblyAttributeDefined = 842;
        // Lane A (Stage 811, #232 row #520): Type.IsInterface on a canonical Type descriptor (RuntimeTypePredicates):
        // [canonical Type] -> [Boolean].
        internal const int RuntimeTypeIsInterface = 811;
        // #232 (G1b): Unsafe.WriteUnaligned<ushort|uint>(ref byte, T): [WritableByteLocation, I32] -> []. Extra: the byte
        // width (2 or 4). A native location stores to linear memory; a managed one writes the owner's bytes little-endian.
        internal const int WriteUnalignedBytes = 833;
        // #232 (G1b): an Int32 word of a blittable struct argument read through a `ref int` alias (StructWordReads):
        // [] -> [I32]. Operand: the argument (the struct, or a `ref S` location); extra: native plan << 8 | byte offset.
        internal const int LoadStructWord = 834;
        // #232 (G1b): an element address of a fixed buffer in `this` (FixedBufferElements): [byte offset] ->
        // [FixedElementLocation]; extra: the location tag.
        internal const int FixedElementAddress = 835;
        // Lane B records continue at 620-639 (#329).
        // initblk over linear memory: [native address, I32 value, I32 count] -> [] (memory.fill).
        internal const int InitializeBlock = 620;
        // A stackalloc initializer's RVA bytes: [native destination, I32 count] -> [] (memory.init from the
        // static data segment at operand). StackallocInitializers proves the count is within the field's data.
        internal const int StaticDataCopy = 621;
        // System.Text.Ascii.ToUpper/ToLower(ReadOnlySpan<char>, Span<char>, out int) and their InPlace forms,
        // [source, destination, Int32Location] or [value, Int32Location] -> [OperationStatus]; the operand holds
        // AsciiCaseConversions' Upper and InPlace bits.
        internal const int AsciiChangeCase = 622;
        // [string] -> [StaticByteLocation]: Unsafe.As<char, byte>(ref s._firstChar) as a read-only byte view
        // over a fresh little-endian copy of the characters (String.GetHashCode's Marvin input). Lane A's
        // records continue at 600-619 (#329).
        internal const int StringByteView = 481;
        internal const int ExitProcess = 425; // [status] -> (traps); the operand is the exit-status global
        // NativeMemory members (decision 0104); the operand is the member id and operand 3 becomes
        // the alloc import index. [args...] -> [void*] or [].
        internal const int NativeMemoryCall = 426;
        // GC.Collect/WaitForPendingFinalizers ([] -> []) and GC.KeepAlive ([object] -> []).
        internal const int GarbageCollectorCall = 427;
        // (ulong)((UInt128)a * b / c) with UInt128 temporaries: [a, b, c] -> [uint64] (decision 0104).
        internal const int MultiplyDivideUInt64 = 428;
        // Unsafe.BitCast<TFrom, TTo> over equal-size primitives; operand and operand 3 are the element types.
        internal const int PrimitiveBitCast = 429;
        internal const int SortPrimitiveArray = 430; // [T[]] -> [] for Array.Sort<T>; the operand is T's element type
        // MemoryMarshal.GetArrayDataReference<T>: [T[]] -> [location of element 0]; the operand is the vector.
        internal const int ArrayDataReference = 431;
        // #232 (swarm G1): Unsafe.As<TFrom, TTo>(ref TFrom) read at once by ldobj TTo, over an explicit-layout TFrom value
        // (GuidResult.ToGuid): [TFrom] -> [TTo], each TTo field decoded from TFrom's raw slot bytes at its offset. The
        // operand is TTo, operand 3 TFrom (UnsafeCalls.OverlayRead).
        internal const int OverlayValue = 812;
        // Unsafe.Add<T>(ref T, int): [location, offset] -> [location]; the operand is the vector.
        // Operand 3 is 1 for Unsafe.Subtract, which moves the index back by the offset.
        internal const int OffsetLocation = 432;
        // Math.BigMul(ulong, ulong, out ulong low): [a, b, low location] -> [high].
        internal const int MultiplyHighUInt64 = 433;
        // IntPtr.Size and UIntPtr.MaxValue on wasm32: [] -> [native int constant operand].
        internal const int NativeConstant = 434;
        // BitOperations.LeadingZeroCount/TrailingZeroCount/PopCount: [value] -> [int32]; see BitOperationMembers.
        internal const int BitCount = 435;
        // Unsafe.IsAddressLessThan/GreaterThan<T>(ref T, ref T): [location, location] -> [int32]; the
        // operand is the vector and operand 3 is 1 for GreaterThan. See UnsafeCalls.CoreLocationCall.
        internal const int LocationCompare = 483;
        internal const int Vector128WordCall = 260;
        internal const int OffsetCharacterLocation = 168; // 167 is reserved for the constrained span integration.
        internal const int ProvenNativeZero = 2;
        internal const int MethodSpecCallvirt = 2;
        // A platform System.Math call lowered in place. The operand is a PlatformMembers intrinsic id.
        internal const int MathCall = 60;
        // #256 (Claude): reserved high so integration slices do not collide. Operand 1 negates.
        internal const int DelegateEquality = 401; // [Delegate, Delegate] -> [Boolean]
        // #256 ldvirtftn (Claude): pops the dup'd object, null-checks it, pushes the thunk pointer.
        internal const int LoadVirtualFunction = 402; // [object] -> [method pointer]
        // Stage 621 (#329 lane A, record ids 600-619): ReadOnlySpan<char>.TryCopyTo(Span<char>) as in CoreLib's
        // CultureData.NormalizeCultureName. Copies when the source fits and pushes 1, else copies nothing and
        // pushes 0; never throws. records[slot + 3] is the source span type.
        internal const int TryCopyCharacterSpan = 600; // [source span, writable span] -> [Boolean]

        // Records are keyed by IL byte offset. Operand bytes retain kind zero.
        // Record fields are kind, operand, next IL offset and auxiliary operand (such as a comparison or high literal word).
        internal static int Decode(byte[] image, int start, int length, int arguments, int locals,
            int[] records, int[] location, bool hasCatches, int first = 0, int[] filterEnds = null)
        {
            int pc = first;
            while (pc < length)
            {
                if (location.Length != 0) location[2] = pc;
                int slot = pc * Width;
                if (filterEnds != null && filterEnds[pc] != 0)
                {
                    pc = filterEnds[pc];
                    records[slot] = FilterSkip;
                    records[slot + 2] = pc;
                    continue;
                }
                int op = image[start + pc++];
                if (op == 0xfe && pc < length && image[start + pc] == 0x13)
                {
                    pc++;
                    if (pc >= length) return -1;
                    op = image[start + pc++];
                    // GC fields and Wasm globals belong to one execution agent.
                    // Keep these accesses in sequence. Indirect and shared
                    // memory accesses need their own memory model.
                    if (op != 0x7b && op != 0x7d && op != 0x7e && op != 0x80) return -2;
                }
                // #273: unaligned. before cpblk or initblk only states that the addresses may be unaligned.
                // Wasm memory.copy and memory.fill have no alignment requirement, so the prefix shares the
                // block instruction's record. Before any other instruction it stays unsupported.
                if (op == 0xfe && pc < length && image[start + pc] == 0x12)
                {
                    if (length - pc < 4) return -1;
                    int alignment = image[start + pc + 1];
                    if (alignment != 1 && alignment != 2 && alignment != 4) return -1;
                    int block = image[start + pc + 3];
                    if (image[start + pc + 2] != 0xfe || block != 0x17 && block != 0x18) return -2;
                    pc += 3; // the 0xfe of cpblk or initblk is now op
                }
                int kind, operand = 0, comparison = 0;
                if (op >= 2 && op <= 5 || op == 0x0e)
                {
                    kind = Load;
                    operand = op - 2;
                    if (op == 0x0e)
                    {
                        if (pc >= length) return -1;
                        operand = image[start + pc++];
                    }
                    if (operand >= arguments) return -1;
                }
                else if (op == 0x0f || op == 0x10)
                {
                    kind = op == 0x0f ? FrameAddress : Store;
                    if (pc >= length) return -1;
                    operand = image[start + pc++];
                    if (operand >= arguments) return -1;
                }
                else if (op >= 6 && op <= 13 || op >= 0x11 && op <= 0x13)
                {
                    bool store = op == 0x13 || (op >= 10 && op <= 13);
                    kind = op == 0x12 ? FrameAddress : store ? Store : Load;
                    if (op >= 0x11)
                    {
                        if (pc >= length) return -1;
                        operand = image[start + pc++];
                    }
                    else
                    {
                        operand = op - (store ? 10 : 6);
                    }
                    if (operand >= locals) return -1;
                    operand += arguments;
                }
                else if (op >= 0x15 && op <= 0x20)
                {
                    kind = Constant;
                    operand = op - 0x16;
                    if (op == 0x1f)
                    {
                        if (pc >= length) return -1;
                        operand = SignedByte(image[start + pc++]);
                    }
                    else if (op == 0x20)
                    {
                        if (length - pc < 4) return -1;
                        operand = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                        pc += 4;
                    }
                }
                else if (op == 0x21)
                {
                    if (length - pc < 8) return -1;
                    kind = WideConstant;
                    operand = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                    comparison = unchecked((int)ImageBytes.U32(image, (uint)(start + pc + 4)));
                    pc += 8;
                }
                else if (op == 0x22 || op == 0x23)
                {
                    int size = op == 0x22 ? 4 : 8;
                    if (length - pc < size) return -1;
                    kind = op == 0x22 ? SingleConstant : DoubleConstant;
                    operand = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                    if (size == 8) comparison = unchecked((int)ImageBytes.U32(image, (uint)(start + pc + 4)));
                    pc += size;
                }
                else if (op >= 0x2b && op <= 0x44)
                {
                    int branch = op <= 0x37 ? op - 0x2b : op - 0x38;
                    if (op >= 0x38)
                    {
                        if (length - pc < 4) return -1;
                        operand = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                        pc += 4;
                    }
                    else
                    {
                        if (pc >= length) return -1;
                        operand = SignedByte(image[start + pc++]);
                    }
                    if (operand < -pc || operand >= length - pc) return -1;
                    operand += pc;
                    kind = branch == 0 ? Branch : Conditional;
                    comparison = Comparison(branch);
                }
                else if (op == 0x45)
                {
                    if (length - pc < 4) return -1;
                    uint count = ImageBytes.U32(image, (uint)(start + pc));
                    pc += 4;
                    if (count > (uint)((length - pc) / 4)) return -1;
                    kind = Switch;
                    comparison = (int)count;
                    operand = pc;
                    pc += comparison * 4;
                    if (pc >= length) return -1;

                    // Offsets are relative to the end of the table. Keep target
                    // offsets in the unused operand records, with kind still zero.
                    for (int i = 0; i < comparison; i++)
                    {
                        int entry = operand + i * 4;
                        int delta = unchecked((int)ImageBytes.U32(image, (uint)(start + entry)));
                        if (delta < -pc || delta >= length - pc) return -1;
                        records[entry * Width + 1] = pc + delta;
                    }
                }
                else if (op == 0xdc)
                {
                    if (!hasCatches) return -1;
                    kind = EndFinally;
                }
                else if (op == 0xdd || op == 0xde)
                {
                    int size = op == 0xdd ? 4 : 1;
                    if (length - pc < size) return -1;
                    int delta = size == 4 ? unchecked((int)ImageBytes.U32(image, (uint)(start + pc))) : SignedByte(image[start + pc]);
                    pc += size;
                    if (delta < -pc || delta >= length - pc) return -1;
                    operand = pc + delta;
                    kind = Leave;
                }
                else if (op == 0x28 || op == 0x6f || op == 0x73 || op == 0x7b || op == 0x7c || op == 0x7d || op == 0x7e || op == 0x7f || op == 0x80)
                {
                    if (length - pc < 4) return -1;
                    uint token = ImageBytes.U32(image, (uint)(start + pc));
                    pc += 4;
                    uint table = token >> 24;
                    operand = (int)(token & 0xffffff);
                    if (operand == 0) return -1;
                    if (op == 0x7b || op == 0x7c || op == 0x7d)
                    {
                        if (table != 4 && table != 0x0a) return -2;
                        kind = op == 0x7b ? GetField : op == 0x7c ? FieldAddress : SetField;
                        comparison = table == 0x0a ? 1 : 0;
                    }
                    else if (op == 0x7e || op == 0x7f || op == 0x80)
                    {
                        if (table != 4 && table != 0x0a) return -2;
                        kind = op == 0x7e ? LoadStaticField : op == 0x7f ? StaticFieldAddress : StoreStaticField;
                        comparison = table == 0x0a ? 1 : 0;
                    }
                    else if (table == 0x2b && (op == 0x28 || op == 0x6f))
                    {
                        kind = MethodSpecCall;
                        comparison = op == 0x6f ? MethodSpecCallvirt : 0;
                    }
                    else if (table == 0x0a)
                    {
                        kind = MemberCall;
                        comparison = op;
                    }
                    else
                    {
                        if (table != 6) return -2;
                        kind = op == 0x73 ? NewObject : Call;
                        comparison = op == 0x6f ? 1 : 0;
                    }
                }
                else if (op == 0x29)
                {
                    if (length - pc < 4) return -1;
                    uint token = ImageBytes.U32(image, (uint)(start + pc));
                    pc += 4;
                    if (token >> 24 != 0x11 || (token & 0xffffff) == 0) return -1;
                    kind = CallIndirect;
                    operand = (int)(token & 0xffffff);
                }
                else if (op == 0x74 || op == 0x75)
                {
                    if (length - pc < 4) return -1;
                    uint token = ImageBytes.U32(image, (uint)(start + pc));
                    pc += 4;
                    uint table = token >> 24;
                    if (table != 1 && table != 2 && table != 0x1b) return -2;
                    int row = (int)(token & 0xffffff);
                    if (row == 0) return -1;
                    kind = op == 0x74 ? CastClass : TestClass;
                    operand = (row << 2) | (table == 0x1b ? 2 : table == 1 ? 1 : 0);
                }
                else if (op == 0x14) kind = NullLiteral;
                else if (op == 0x7a) kind = ThrowNull; // Stack analysis verifies the operand.
                else if (op == 0x72)
                {
                    if (length - pc < 4) return -1;
                    uint token = ImageBytes.U32(image, (uint)(start + pc));
                    pc += 4;
                    if ((token >> 24) != 0x70) return -1;
                    kind = LoadString;
                    operand = (int)(token & 0xffffff);
                }
                else if (op == 0x8c || op == 0xa5 || op == 0x79)
                {
                    if (length - pc < 4) return -1;
                    operand = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                    pc += 4;
                    kind = op == 0x8c ? BoxValue : op == 0xa5 ? UnboxValue : UnboxAggregateAddress;
                }
                else if (op == 0x8d)
                {
                    kind = NewArray;
                    if (length - pc < 4) return -1;
                    operand = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                    pc += 4;
                }
                else if (op == 0xd0)
                {
                    if (length - pc < 4) return -1;
                    uint token = ImageBytes.U32(image, (uint)(start + pc));
                    pc += 4;
                    operand = (int)(token & 0xffffff);
                    uint table = token >> 24;
                    if (table == 4) kind = FieldToken;
                    else if (table == 1 || table == 2 || table == 0x1b)
                    {
                        if (operand == 0) return -1;
                        kind = LoadTypeToken;
                        operand = (operand << 2) | (table == 2 ? 0 : table == 1 ? 1 : 2);
                    }
                    else return -2;
                }
                else if (op == 0x8e) kind = ArrayLength;
                else if (op == 0x8f)
                {
                    if (length - pc < 4) return -1;
                    uint token = ImageBytes.U32(image, (uint)(start + pc));
                    pc += 4;
                    uint table = token >> 24;
                    if (table != 1 && table != 2 && table != 0x1b) return -2;
                    int row = (int)(token & 0xffffff);
                    if (row == 0) return -1;
                    operand = row << 2 | (table == 1 ? 1 : table == 2 ? 0 : 2);
                    kind = ObjectElementAddress;
                }
                else if (op >= 0x90 && op <= 0x9a)
                {
                    kind = ArrayGet;
                    operand = op;
                }
                else if (op >= 0x9b && op <= 0xa2)
                {
                    kind = ArraySet;
                    operand = op;
                }
                else if (op == 0xa3 || op == 0xa4)
                {
                    if (length - pc < 4) return -1;
                    comparison = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                    pc += 4;
                    if (comparison == 0) return -1;
                    kind = op == 0xa3 ? ArrayGet : ArraySet;
                }
                else if (op == 0xd2 || op == 0xd1 || op == 0x67 || op == 0x68)
                {
                    kind = Narrow;
                    operand = op;
                }
                else if (op == 0xfe)
                {
                    if (pc >= length) return -1;
                    int extended = image[start + pc++];
                    if (extended == 6)
                    {
                        if (length - pc < 4) return -1;
                        uint token = ImageBytes.U32(image, (uint)(start + pc));
                        pc += 4;
                        // A MethodDef row, or (negated) a MemberRef row: a method of another bundle
                        // assembly or of a closed generic type, such as a lambda in a generic class.
                        if (token >> 24 != 6 && token >> 24 != 0x0a) return -2;
                        kind = LoadFunction;
                        operand = token >> 24 == 6 ? (int)(token & 0xffffff) : -(int)(token & 0xffffff);
                    }
                    else if (extended == 7)
                    {
                        // ldvirtftn: the MethodDef's override for the popped object (a MemberRef
                        // target, a method of another assembly, stays a located diagnostic).
                        if (length - pc < 4) return -1;
                        uint token = ImageBytes.U32(image, (uint)(start + pc));
                        pc += 4;
                        if (token >> 24 != 6) return -2;
                        kind = LoadVirtualFunction;
                        operand = (int)(token & 0xffffff);
                    }
                    else if (extended >= 0x09 && extended <= 0x0e)
                    {
                        if (length - pc < 2) return -1;
                        operand = (int)ImageBytes.U16(image, (uint)(start + pc));
                        pc += 2;
                        bool argument = extended <= 0x0b;
                        if (operand >= (argument ? arguments : locals)) return -1;
                        // The wide forms use the same frame slots as their
                        // short counterparts, with an unsigned 16-bit index.
                        kind = extended == 0x09 || extended == 0x0c ? Load :
                            extended == 0x0a || extended == 0x0d ? FrameAddress : Store;
                        if (!argument) operand += arguments;
                    }
                    else if (extended == 0x15)
                    {
                        if (length - pc < 4) return -1;
                        operand = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                        pc += 4;
                        kind = InitializeValue;
                    }
                    else if (extended == 0x0f)
                        kind = LocalAllocate;
                    // #273: cpblk [destination, source, count] shares Unsafe.CopyBlockUnaligned's record and
                    // stack rule; initblk [address, value, count] fills linear memory.
                    else if (extended == 0x17)
                        kind = CopyBlockUnaligned;
                    else if (extended == 0x18)
                        kind = InitializeBlock;
                    else if (extended == 0x16)
                    {
                        if (length - pc < 9) return -1;
                        operand = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                        pc += 4;
                        int call = image[start + pc++];
                        if (call != 0x28 && call != 0x6f) return -2;
                        uint member = ImageBytes.U32(image, (uint)(start + pc));
                        pc += 4;
                        uint table = member >> 24;
                        // A MethodSpec member is a generic static virtual method (decision 0156);
                        // constrained instance calls on generic methods remain unsupported.
                        if ((member & 0xffffff) == 0 || (table != 0x0a && table != 6 && !(table == 0x2b && call == 0x28))) return -2;
                        kind = call == 0x28 ? ConstrainedStatic : ConstrainedInstance;
                        comparison = (int)member;
                    }
                    else if (extended == 0x1c)
                    {
                        if (length - pc < 4) return -1;
                        operand = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                        pc += 4;
                        kind = SizeOf;
                    }
                    else if (extended == 0x1e)
                    {
                        // `readonly. ldelema T` (lane A, Stage 795, #232 row #2672: ObjectEqualityComparer<T>.IndexOf's
                        // `array[i].Equals(value)`). The prefix skips ldelema's covariance type check and promises the
                        // address is not written. Vectors here are exact (decision 0218: a Wasm array is never a
                        // covariant view), so that check can never fail and the prefixed form is the same ldelema record.
                        if (length - pc < 5) return -1;
                        if (image[start + pc++] != 0x8f) return -2;
                        uint token = ImageBytes.U32(image, (uint)(start + pc));
                        pc += 4;
                        uint table = token >> 24;
                        if (table != 1 && table != 2 && table != 0x1b) return -2;
                        int row = (int)(token & 0xffffff);
                        if (row == 0) return -1;
                        operand = row << 2 | (table == 1 ? 1 : table == 2 ? 0 : 2);
                        kind = ObjectElementAddress;
                    }
                    else if (extended == 0x1a)
                    {
                        if (!hasCatches) return -1;
                        kind = Rethrow;
                    }
                    else
                    {
                        if (extended < 1 || extended > 5) return -2;
                        kind = Binary;
                        operand = extended == 1 ? 0x46 : Comparison(extended == 2 ? 5 :
                            extended == 3 ? 10 : extended == 4 ? 7 : 12);
                    }
                }
                else if (op >= 0xd6 && op <= 0xdb)
                {
                    kind = CheckedInteger;
                    operand = op;
                }
                else if (op >= 0x82 && op <= 0x8b || op >= 0xb3 && op <= 0xba || op == 0xd4 || op == 0xd5)
                {
                    kind = CheckedConversion;
                    operand = op;
                }
                else if (op == 0x65 || op == 0x66)
                {
                    kind = Unary;
                    operand = op == 0x65 ? 0x6c : 0x73;
                }
                else if (op == 0x69 || op == 0x6a || op == 0x6d || op == 0x6e || op == 0xd3 || op == 0xe0)
                {
                    kind = ConvertInteger;
                    operand = op;
                }
                else if (op == 0x6b || op == 0x6c || op == 0x76)
                {
                    kind = ConvertFloat;
                    operand = op;
                }
                else if (op == 0x50 || op == 0x51)
                    kind = op == 0x50 ? LoadObjectIndirect : StoreObjectIndirect;
                else if (op >= 0x46 && op <= 0x4f || op >= 0x52 && op <= 0x57 || op == 0xdf)
                {
                    kind = op <= 0x4f ? LoadIndirect : StoreIndirect;
                    operand = op;
                }
                else if (op == 0x71 || op == 0x81)
                {
                    if (length - pc < 4) return -1;
                    operand = unchecked((int)ImageBytes.U32(image, (uint)(start + pc)));
                    pc += 4;
                    kind = op == 0x71 ? LoadObject : StoreObject;
                }
                else if (op == 0) kind = Nop;
                else if (op == 0x2a) kind = Return;
                else if (op == 0x25) kind = Dup;
                else if (op == 0x26) kind = Pop;
                else
                {
                    kind = Binary;
                    operand = op == 0x5d ? 0x6f : StraightLineIl.Binary(op);
                    if (operand < 0) return -2;
                }
                records[slot] = kind;
                records[slot + 1] = operand;
                records[slot + 2] = pc;
                records[slot + 3] = comparison;
            }

            for (int pcIndex = 0; pcIndex < length; pcIndex += records[pcIndex * Width + 2] - pcIndex)
            {
                if (location.Length != 0) location[2] = pcIndex;
                int slot = pcIndex * Width;
                int kind = records[slot];
                if ((kind == Branch || kind == Conditional || kind == Leave) && !NoteTarget(records, records[slot + 1]))
                    return -1;
                if (kind == Switch)
                {
                    int table = records[slot + 1], count = records[slot + 3];
                    for (int i = 0; i < count; i++)
                        if (!NoteTarget(records, SwitchTarget(records, table, i))) return -1;
                }
            }
            FuseUnsignedSingle(records, length);
            MarkNativeZero(records, length);
            return 0;
        }

        private static bool NoteTarget(int[] records, int offset)
        {
            int slot = offset * Width;
            int kind = records[slot];
            if (kind == MethodSpecCall)
                records[slot + 3] = records[slot + 3] | 1;
            else if (kind == ConvertFloat || kind == ConvertInteger || kind == Load)
                records[slot + 3] = 1;
            return kind != 0 && kind != FilterSkip;
        }

        private static void MarkNativeZero(int[] records, int length)
        {
            for (int pc = 0; pc < length;)
            {
                int slot = pc * Width;
                int next = records[slot + 2];
                if (records[slot] == Constant && records[slot + 1] == 0 && next < length)
                {
                    int conversion = next * Width;
                    int opcode = records[conversion + 1];
                    // A jump directly to the conversion could bring a
                    // different value. Only certify the literal's own path.
                    if (records[conversion] == ConvertInteger && (opcode == 0xd3 || opcode == 0xe0) &&
                        records[conversion + 3] == 0)
                        records[conversion + 3] = ProvenNativeZero;
                }
                pc = next;
            }
        }

        private static void FuseUnsignedSingle(int[] records, int length)
        {
            for (int pc = 0; pc < length;)
            {
                int slot = pc * Width;
                int next = records[slot + 2];
                // .NET 10 rounds adjacent conv.r.un + conv.r4 once. Keep a
                // separately reachable conv.r4 and an explicit conv.r8 intact.
                if (records[slot] == ConvertFloat && records[slot + 1] == 0x76 && next < length)
                {
                    int following = next * Width;
                    if (records[following] == ConvertFloat && records[following + 1] == 0x6b && records[following + 3] == 0)
                    {
                        records[slot + 1] = UnsignedSingle;
                        records[slot + 2] = records[following + 2];
                        records[following] = 0;
                    }
                }
                pc = records[slot + 2];
            }
        }

        internal static int SwitchTarget(int[] records, int table, int index) =>
            records[(table + index * 4) * Width + 1];

        // Only the left operand determines shift width. CLI shift counts are i32.
        internal static bool IsShift(int instruction) => instruction >= 0x74 && instruction <= 0x76;

        internal static bool IsComparison(int instruction) => instruction >= 0x46 && instruction <= 0x4f;

        internal static bool IsIntegerDivision(int instruction, int type) =>
            instruction >= 0x6d && instruction <= 0x70 && SignatureTypes.IsInteger(type);

        internal static bool IsSignedIntegerDivision(int instruction, int type) =>
            (instruction == 0x6d || instruction == 0x6f) && SignatureTypes.IsInteger(type);


        private static int SignedByte(int value) => (value ^ 128) - 128;

        private static int Comparison(int branch)
        {
            if (branch == 1) return 0x45; // brfalse
            if (branch == 2) return 0; // brtrue needs no extra instruction
            if (branch == 3) return 0x46;
            if (branch == 4) return 0x4e;
            if (branch == 5) return 0x4a;
            if (branch == 6) return 0x4c;
            if (branch == 7) return 0x48;
            if (branch == 8) return 0x47;
            if (branch == 9) return 0x4f;
            if (branch == 10) return 0x4b;
            if (branch == 11) return 0x4d;
            return 0x49;
        }
    }
}
