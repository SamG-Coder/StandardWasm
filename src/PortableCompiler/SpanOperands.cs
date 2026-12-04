using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    internal static class SpanOperands
    {
        // Neither accessor mutates the descriptor itself. A load can supply
        // its current value. A constructor initializes the destination slot.
        internal static int Bind(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] records, int address, int spanType, int[] objects, int[] clauses, int[] frame, long[] hostUse,
            int fieldCaller = 0)
        {
            bool field = fieldCaller != 0;
            int call = records[address + 2] * Width;
            if (call >= records.Length || ValueOperands.Entry(records, call / Width, clauses)) return 0;
            if ((spanType == SignatureTypes.CharacterSpan || spanType == SignatureTypes.WritableCharacterSpan) &&
                ToStringCall(bundle, image, layout, heaps, owner, context, methodArguments, records, call, spanType, objects))
            {
                // The exact CoreLib character override copies the view into an
                // immutable string. The descriptor itself is only read.
                records[address] = field ? GetField : Load;
                records[call] = StringFromSpan;
                records[call + 3] = spanType;
                return 1;
            }
            if (!field && (spanType == SignatureTypes.CharacterSpan || spanType == SignatureTypes.WritableCharacterSpan))
            {
                // #288: source.CopyTo(new Span<char>(pointer, length)), as in CoreLib's
                // TextInfo.ToLowerAsciiInvariant. The descriptor is only read; the destination is
                // a native character view whose extent is checked by the copy.
                int copy = NativeDestinationCopy(bundle, image, layout, heaps, owner, context, methodArguments,
                    records, call, frame, objects, clauses, spanType);
                if (copy >= 0)
                {
                    records[address] = Load;
                    records[copy] = CopyCharacterSpan;
                    records[copy + 3] = spanType;
                    hostUse[0] = hostUse[0] | WasmImports.NativeCharacterViews;
                    return 1;
                }
            }
            // #273: Int32 spans copy into an int[] destination, as NumberToStringFormat does when it
            // grows thousandsSepPos: span.CopyTo(newArray).
            bool ints = spanType == SignatureTypes.WritableInt32Span;
            if (spanType == SignatureTypes.CharacterSpan || spanType == SignatureTypes.WritableCharacterSpan || ints)
            {
                int copy = records[call] == Load ? RecordWalk.Following(records, call, clauses) : -1;
                // Swarm G1 (#329): the destination array is a field of the loaded object, as in
                // StringBuilder(string, ...)'s value.AsSpan(...).CopyTo(m_ChunkChars). ldfld reads a
                // reference, so it cannot replace the source span before the copy.
                if (copy >= 0 && !ints && records[copy] == GetField && !field)
                {
                    int converted = RecordWalk.Following(records, copy, clauses);
                    if (converted >= 0 && IsDirectMemberCall(records, converted)) copy = converted;
                    // #232 (G1b): m_ChunkChars.AsSpan(m_ChunkLength), as StringBuilder.AppendWithExpansion copies into the
                    // chunk's tail. The start is a local, a constant or a field of a loaded object: none can replace the
                    // source span. The AsSpan call is lowered to ArrayTailSpan when it is visited.
                    else
                    {
                        int tail = ArrayTailStart(records, converted, clauses);
                        if (tail >= 0 && IsCharacterArrayTail(image, layout, heaps, records, tail))
                            copy = RecordWalk.Following(records, tail, clauses);
                    }
                }
                if (copy >= 0 && records[copy] == FieldAddress && !ints)
                {
                    // The destination's descriptor lives in a field. Its
                    // load and Slice are lowered when that address is visited.
                    int index = RecordWalk.Following(records, copy, clauses);
                    int[] slice = FindSlice(bundle, image, layout, heaps, owner, context, methodArguments,
                        records, index, SignatureTypes.WritableCharacterSpan, objects, clauses, fieldCaller);
                    copy = slice == null ? -1 : RecordWalk.Following(records, slice[0], clauses);
                }
                else if (copy >= 0 && IsDirectMemberCall(records, copy) &&
                    SpanMetadata.ClassifySpanCall(bundle, image, layout, heaps, owner, records[copy + 1],
                        context, methodArguments, objects, constructor: false) == (ints ? Int32ArrayAsSpan : CharacterArrayAsSpan))
                {
                    copy = RecordWalk.Following(records, copy, clauses);
                }
                if (records[call] == FrameAddress && frame[records[call + 1]] == SignatureTypes.WritableCharacterSpan)
                {
                    int index = RecordWalk.Following(records, call, clauses);
                    int slice = SliceWithSpanLength(bundle, image, layout, heaps, owner, context, methodArguments,
                        records, index, frame, objects, clauses);
                    // Stage 621: destination.Slice(i) with a local or constant i, as in CoreLib's
                    // CultureData.NormalizeCultureName (extension.TryCopyTo(buffer.Slice(bufferIndex))), or the
                    // frame span itself. The destination's Slice is lowered when its own address is visited.
                    if (slice < 0 && !ints) slice = SliceWithIndex(bundle, image, layout, heaps, owner, context, methodArguments,
                        records, index, objects, clauses);
                    // Lane C2 (#329): destination.Slice(s, destination.Length - k), C#'s `destination[s..^k]` through
                    // a ref temporary (Font.ToLogFont's `faceName.CopyTo(faceName[1..])`, ByrefSpanLocals).
                    if (slice < 0 && !ints)
                    {
                        slice = SliceWithOwnLength(bundle, image, layout, heaps, owner, context, methodArguments,
                            records, index, records[call + 1], objects, clauses);
                        if (slice >= 0) LowerOwnLengthSlice(records, call, index, slice, clauses);
                    }
                    if (slice >= 0) copy = RecordWalk.Following(records, slice, clauses);
                    else if (!ints && index >= 0 && IsDirectMemberCall(records, index)) copy = index;
                }
                // #232 (G1b, Stage 873): source.CopyTo(s.Member), the destination an argument-free member of another struct
                // local (System.Drawing's `name.CopyTo(logFont.lfFaceName)`). The member receives only s's address, never
                // this span local's, so it cannot replace the source descriptor; its own address is lowered when visited.
                if (copy < 0 && !ints && !field && (records[call] == FrameAddress || records[call] == LoadFrameLocation) &&
                    records[call + 1] != records[address + 1] && records[call + 1] >= 0 && records[call + 1] < frame.Length &&
                    ObjectLayouts.IsValueType(objects, frame[records[call + 1]]))
                {
                    int member = RecordWalk.Following(records, call, clauses);
                    if (member >= 0 && (records[member] == Call || IsDirectMemberCall(records, member)))
                        copy = RecordWalk.Following(records, member, clauses);
                }
                if (copy >= 0 && IsDirectMemberCall(records, copy) &&
                    SpanMetadata.IsCharacterCopyTo(bundle, image, layout, heaps, owner, records[copy + 1],
                        context, methodArguments, spanType, objects))
                {
                    records[address] = field ? GetField : Load;
                    records[copy] = CopyCharacterSpan;
                    records[copy + 3] = spanType;
                    return 1;
                }
                // Stage 621: bool TryCopyTo(Span<char>) copies only when the source fits, and never throws.
                if (!ints && copy >= 0 && IsDirectMemberCall(records, copy) &&
                    SpanMetadata.IsCharacterCopyTo(bundle, image, layout, heaps, owner, records[copy + 1],
                        context, methodArguments, spanType, objects, tryCopy: true))
                {
                    records[address] = field ? GetField : Load;
                    records[copy] = TryCopyCharacterSpan;
                    records[copy + 3] = spanType;
                    return 1;
                }
            }
            if (spanType == SignatureTypes.WritableCharacterSpan)
            {
                int slice = SliceWithSpanLength(bundle, image, layout, heaps, owner, context, methodArguments,
                    records, call, frame, objects, clauses);
                if (slice >= 0)
                {
                    // Taking the other descriptor's length cannot replace
                    // the writable receiver or invalidate its backing owner.
                    int size = records[call + 2] * Width;
                    records[address] = field ? GetField : Load;
                    records[call] = Load;
                    records[size] = SpanLength;
                    records[size + 3] = SignatureTypes.CharacterSpan;
                    records[slice] = SpanSlice;
                    records[slice + 1] = 1;
                    records[slice + 3] = spanType;
                    return 1;
                }
            }
            // ldloca span; pointer; length; call .ctor(void*, int): a native view stored to the local.
            // ReadOnlySpan<char> views (NativeSpanPins) and (#273) byte and Int32 views take the same form.
            if (!field && (spanType == SignatureTypes.WritableCharacterSpan || spanType == SignatureTypes.CharacterSpan ||
                spanType == SignatureTypes.WritableByteSpan || spanType == SignatureTypes.WritableInt32Span) &&
                records[call] == Load &&
                SignatureTypes.IsNativeInteger(frame[records[call + 1]]))
            {
                int size = RecordWalk.Following(records, call, clauses);
                if (size >= 0 && (records[size] == Constant || records[size] == Load))
                {
                    int constructor = RecordWalk.Following(records, size, clauses);
                    int native = constructor >= 0 && IsDirectMemberCall(records, constructor)
                        ? SpanMetadata.ClassifySpanCall(bundle, image, layout, heaps, owner, records[constructor + 1],
                            context, methodArguments, objects, constructor: true) : 0;
                    if (native == NativeCharacterSpan || native == NativeByteSpan || native == NativeInt32Span)
                    {
                        // Operand 1 marks a ReadOnlySpan<char> or ReadOnlySpan<byte> (void*, int) view (the operand
                        // held the member row).
                        bool readOnlyView = SpanMetadata.IsReadOnlyViewInstantiation(bundle, image, layout, heaps,
                            owner, records[constructor + 1], context, methodArguments, objects);
                        records[address] = Nop;
                        records[constructor] = native;
                        records[constructor + 1] = native != NativeInt32Span && readOnlyView ? 1 : 0;
                        records[constructor + 3] = records[address + 1] + 1;
                        hostUse[0] = hostUse[0] | WasmImports.NativeCharacterViews;
                        return 1;
                    }
                }
            }
            // #593: ldloca span; ldloc array; start; length; call .ctor(!0[], int, int) on a value or string span
            // local initializes it in place. The argument reads cannot reach the span's address.
            if (!field && (SignatureTypes.IsVectorSpan(spanType) || SignatureTypes.PrimitiveArrayVector(spanType) != 0) &&
                records[call] == Load)
            {
                int start = RecordWalk.Following(records, call, clauses);
                int length = start >= 0 && (records[start] == Load || records[start] == Constant)
                    ? RecordWalk.Following(records, start, clauses) : -1;
                int constructor = length >= 0 && (records[length] == Load || records[length] == Constant)
                    ? RecordWalk.Following(records, length, clauses) : -1;
                if (constructor >= 0 && IsDirectMemberCall(records, constructor) &&
                    SpanMetadata.ClassifySpanCall(bundle, image, layout, heaps, owner, records[constructor + 1],
                        context, methodArguments, objects, constructor: true) == ValueArrayRangeSpan &&
                    SpanMetadata.DeclaringSpanType(bundle, image, layout, heaps, owner, records[constructor + 1],
                        context, methodArguments, objects) == spanType)
                {
                    records[address] = Nop;
                    records[constructor] = ValueArrayRangeSpan;
                    records[constructor + 1] = spanType;
                    records[constructor + 3] = records[address + 1] + 1;
                    return 1;
                }
            }
            // #232: MemoryMarshal.GetReference's `ldarga span; ldfld _reference` reads the descriptor only.
            if (records[call] == GetField && records[call + 3] != 0 && SignatureTypes.ReferenceLocationType(spanType) != 0 &&
                SpanMetadata.IsReferenceField(bundle, image, layout, heaps, owner, records[call + 1], context, methodArguments,
                    spanType, objects))
            {
                records[address] = field ? GetField : Load;
                records[call] = SpanReference;
                // Span<bool> shares the byte span type; its `ref bool` is a BooleanLocation over the same Bytes cell
                // (MemoryMarshal.GetReference<bool>, a startup trap on #232). Operand 1 holds that location type.
                bool booleans = SignatureTypes.ReferenceLocationType(spanType) == SignatureTypes.WritableByteLocation &&
                    methodArguments != null && methodArguments.Length == 1 && methodArguments[0] == GenericScalar.Key(2);
                records[call + 1] = booleans ? SignatureTypes.BooleanLocation : 0;
                records[call + 3] = spanType;
                return 1;
            }
            // #593: span[range] (C#'s Range indexer lowering), as in FrameworkName..ctor.
            if (!field && HeldRangeSlice(bundle, image, layout, heaps, owner, context, methodArguments, records, address,
                spanType, objects, clauses)) return 1;
            int argument = call, lengthCall = -1;
            bool indexed = records[call] == Load || records[call] == Constant;
            if (records[call] == Dup)
            {
                // Both copies observe the same descriptor. Only a length read and
                // integer arithmetic intervene before the element accessor.
                lengthCall = RecordWalk.Following(records, call, clauses);
                if (lengthCall < 0 || !IsDirectMemberCall(records, lengthCall) ||
                    SpanMetadata.Accessor(bundle, image, layout, heaps, owner, records[lengthCall + 1],
                        context, methodArguments, spanType, objects) != SpanLength) return 0;
                int offset = RecordWalk.Following(records, lengthCall, clauses);
                if (offset < 0 || records[offset] != Constant) return 0;
                int arithmetic = RecordWalk.Following(records, offset, clauses);
                if (arithmetic < 0 || records[arithmetic] != Binary ||
                    (records[arithmetic + 1] != 0x6a && records[arithmetic + 1] != 0x6b)) return 0;
                call = RecordWalk.Following(records, arithmetic, clauses);
                if (call < 0) return 0;
                indexed = true;
            }
            else if (!field && records[call] == FrameAddress && records[call + 1] != records[address + 1] &&
                records[call + 1] >= 0 && records[call + 1] < frame.Length)
            {
                // Lane D (#232, Stage 892): the index is another span's Length (`destination[source.Length] = ' '` in
                // CsWin32's SpanHelpers.CopyAndTerminate). As in #593's slice scan, that call only reads the other
                // descriptor, so it cannot replace this one; its own address is lowered when it is visited.
                call = AfterLengthRead(bundle, image, layout, heaps, owner, context, methodArguments, records, call,
                    frame[records[call + 1]], objects, clauses);
                if (call < 0) return 0;
                indexed = true;
            }
            else if (indexed)
            {
                // Argument reads cannot replace the original span before the call.
                // The descriptor snapshot still shares its backing storage.
                int[] slice = FindSlice(bundle, image, layout, heaps, owner, context, methodArguments,
                    records, call, spanType, objects, clauses, fieldCaller, field ? -1 : records[address + 1], frame);
                if (slice != null)
                {
                    int sliceCall = slice[0];
                    records[address] = field ? GetField : Load;
                    records[sliceCall] = SpanSlice;
                    records[sliceCall + 1] = slice[1];
                    records[sliceCall + 3] = spanType;
                    return 1;
                }
                call = AfterArgumentRead(image, layout, heaps, records, call, clauses, fieldCaller, field ? -1 : records[address + 1]);
                if (call < 0) return 0;
            }
            bool directCall = IsDirectMemberCall(records, call);
            if (!directCall && !field && indexed && lengthCall < 0 && spanType == SignatureTypes.ReadOnlyByteSpan)
                call = ByteIndexCall(records, argument, clauses);
            if (call < 0 || !IsDirectMemberCall(records, call)) return 0;
            if (directCall && !field && indexed && lengthCall < 0 &&
                (spanType == SignatureTypes.WritableCharacterSpan || spanType == SignatureTypes.ReadOnlyByteSpan))
            {
                int span = SpanMetadata.ClassifySpanCall(bundle, image, layout, heaps, owner,
                    records[call + 1], context, methodArguments, objects, constructor: true);
                int expected = spanType == SignatureTypes.ReadOnlyByteSpan ? ByteArrayAsSpan : CharacterArrayAsSpan;
                if (span == expected)
                {
                    records[address] = Nop;
                    records[call] = span;
                    records[call + 3] = records[address + 1] + 1;
                    return 1;
                }
            }

            int accessor = SpanMetadata.Accessor(bundle, image, layout, heaps, owner,
                records[call + 1], context, methodArguments, spanType, objects);
            int element = SignatureTypes.IsWritableSpan(spanType) || SignatureTypes.IsValueSpan(spanType) ? SpanAddress : SpanRead;
            // Swarm G1 (#329): Fill(value) takes its one argument where an indexed accessor takes the index.
            if (indexed ? accessor != element && accessor != SpanFill :
                accessor != SpanLength && accessor != SpanIsEmpty && accessor != SpanClear && accessor != SpanToArray) return 0;

            if (accessor == SpanRead)
            {
                // ReadOnlySpan<T>.get_Item returns a readonly reference. Fuse
                // its immediate read so it never becomes a writable location.
                int load = RecordWalk.Following(records, call, clauses);
                if (load < 0) return 0;
                int indirect = spanType == SignatureTypes.CharacterSpan ? 0x49 :
                    spanType == SignatureTypes.ReadOnlyByteSpan ? 0x47 :
                    spanType == SignatureTypes.ReadOnlyInt16Span ? 0x48 :
                    spanType == SignatureTypes.ReadOnlyInt32Span ? 0x4a :
                    spanType == SignatureTypes.ReadOnlyInt64Span ? 0x4c : 0;
                // A ReadOnlySpan<uint> element is read with ldind.u4 (see ManagedReferenceSignatures).
                bool unsignedWord = indirect == 0x4a && records[load] == LoadIndirect && records[load + 1] == 0x4b;
                // #273: a generic body reads its element with ldobj !T (CoreLib's Any1SearchValues<T, TImpl>
                // reads values[0] as ldobj TImpl). When the TypeSpec closes over the span's own primitive
                // element, it is the same read as the matching ldind.
                bool genericRead = indirect != 0 && records[load] == LoadObject &&
                    ElementLoadObject(bundle, image, layout, heaps, owner, context, methodArguments, objects, records[load + 1], spanType);
                if (indirect != 0 ? (records[load] != LoadIndirect || records[load + 1] != indirect && !unsignedWord) && !genericRead :
                    records[load] != LoadObjectIndirect) return 0;
                int vector = spanType == SignatureTypes.CharacterSpan || spanType == SignatureTypes.ReadOnlyInt16Span ? SignatureTypes.Chars :
                    spanType == SignatureTypes.ReadOnlyByteSpan ? SignatureTypes.Bytes :
                    spanType == SignatureTypes.ReadOnlyInt32Span ? SignatureTypes.Ints :
                    spanType == SignatureTypes.ReadOnlyInt64Span ? SignatureTypes.Longs :
                    // Decision 0213: a ReadOnlySpan<string> reads string[]'s vector.
                    ObjectLayouts.RegisterArray(objects, SignatureTypes.IsReferenceSpan(spanType) ?
                        SignatureTypes.SpanElement(spanType) : ObjectLayouts.ObjectReference);
                if (vector < 0) return vector;
                records[call + 1] = vector;
                records[call + 2] = records[load + 2];
                records[load] = 0;
            }
            // A verified accessor can read the field's descriptor directly.
            // Its backing storage remains shared, including writes through get_Item.
            records[address] = field ? GetField : Load;
            records[call] = accessor;
            records[call + 3] = spanType;
            if (lengthCall >= 0)
            {
                records[lengthCall] = SpanLength;
                records[lengthCall + 3] = spanType;
            }
            return 1;
        }

        // #593: C# lowers `span[range]` on a span local to
        //
        //     ldloca span; <range expression>; stloc rangeTemp; dup; call get_Length; <offsets>; call Slice(int, int)
        //
        // The address only names the descriptor that get_Length and Slice read. When the code from the address
        // to Slice is straight-line (no branch target, handler boundary or branch), never stores to the local,
        // never takes its address again, and never stores indirectly, the descriptor cannot change before
        // Slice, so the address becomes a load of it: `dup` copies the descriptor, get_Length reads one copy
        // and Slice the other. The verifier still checks every record's types: if any other record consumed
        // the value, it fails as a located -2 instead of reading something else.
        private const int MaxHeldRecords = 64;

        private static bool HeldRangeSlice(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] records, int address, int spanType, int[] objects, int[] clauses)
        {
            if (records[address] != FrameAddress) return false;
            int local = records[address + 1];
            int at = RecordWalk.Following(records, address, clauses), previous = address;
            int steps = 0;
            while (at >= 0 && records[at] != Dup)
            {
                if (++steps > MaxHeldRecords || !Neutral(records, at, local)) return false;
                previous = at;
                at = RecordWalk.Following(records, at, clauses);
            }
            // The range is evaluated into a temporary just before the descriptor is duplicated.
            if (at < 0 || previous == address || records[previous] != Store) return false;
            int duplicate = at;
            int lengthCall = RecordWalk.Following(records, duplicate, clauses);
            if (lengthCall < 0 || !IsDirectMemberCall(records, lengthCall) ||
                SpanMetadata.Accessor(bundle, image, layout, heaps, owner, records[lengthCall + 1],
                    context, methodArguments, spanType, objects) != SpanLength) return false;
            at = RecordWalk.Following(records, lengthCall, clauses);
            while (at >= 0 && !(IsDirectMemberCall(records, at) && SpanMetadata.IsSlice(bundle, image, layout, heaps, owner,
                records[at + 1], context, methodArguments, spanType, objects, 2)))
            {
                if (++steps > MaxHeldRecords || records[at] == Dup || !Neutral(records, at, local)) return false;
                at = RecordWalk.Following(records, at, clauses);
            }
            if (at < 0) return false;
            records[address] = Load;
            records[lengthCall] = SpanLength;
            records[lengthCall + 3] = spanType;
            records[at] = SpanSlice;
            records[at + 1] = 2;
            records[at + 3] = spanType;
            return true;
        }

        // A straight-line record that cannot change or alias the span local `local`.
        private static bool Neutral(int[] records, int at, int local)
        {
            int kind = records[at];
            if (kind == Branch || kind == Conditional || kind == Switch || kind == Leave || kind == Return || kind == ThrowNull ||
                kind == Rethrow || kind == EndFinally) return false;
            if ((kind == Store || kind == FrameAddress) && records[at + 1] == local) return false;
            return kind != StoreIndirect && kind != StoreObjectIndirect && kind != StoreObject;
        }

        // An ldobj TypeSpec token that names the read-only span's own primitive element type.
        private static bool ElementLoadObject(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] objects, int token, int spanType)
        {
            if (((uint)token >> 24) != 0x1b) return false;
            int location = ManagedReferenceSignatures.TypeSpecLocation(bundle, image, layout, heaps, owner, token & 0xffffff,
                context, objects, methodArguments);
            return spanType == SignatureTypes.ReadOnlyInt16Span ? location == SignatureTypes.Int16Location :
                spanType == SignatureTypes.CharacterSpan ? location == SignatureTypes.CharacterLocation :
                spanType == SignatureTypes.ReadOnlyInt32Span ? location == SignatureTypes.Int32Location :
                spanType == SignatureTypes.ReadOnlyInt64Span && location == SignatureTypes.Int64Location;
        }

        private static int[] FindSlice(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int context, int[] methodArguments, int[] records, int first, int spanType, int[] objects,
            int[] clauses, int caller, int spanLocal = -1, int[] frame = null)
        {
            // Track only the operand stack above the original span address.
            // Stack analysis later verifies that both accumulated arguments are Int32.
            int depth = 0, slot = first;
            while (slot >= 0)
            {
                int kind = records[slot], operand = records[slot + 1];
                if (kind == Load || kind == Constant)
                {
                    depth++;
                    slot = AfterArgumentRead(image, layout, heaps, records, slot, clauses, caller);
                }
                else if (kind == Binary && depth >= 2 && IsIntegerBinary(operand))
                {
                    depth--;
                    slot = RecordWalk.Following(records, slot, clauses);
                }
                else if (kind == FrameAddress && operand == spanLocal && spanLocal >= 0 &&
                    AfterLengthRead(bundle, image, layout, heaps, owner, context, methodArguments, records, slot,
                        spanType, objects, clauses) >= 0)
                {
                    // #273: the span's own Length (ldloca span; call get_Length) only reads it.
                    depth++;
                    slot = AfterLengthRead(bundle, image, layout, heaps, owner, context, methodArguments, records, slot,
                        spanType, objects, clauses);
                }
                else if (kind == FrameAddress && frame != null && operand >= 0 && operand < frame.Length &&
                    SignatureTypes.IsSpan(frame[operand]) &&
                    AfterLengthRead(bundle, image, layout, heaps, owner, context, methodArguments, records, slot,
                        frame[operand], objects, clauses) >= 0)
                {
                    // #593: another span's Length (ldarga separator; call get_Length), as in String.MakeSeparatorList's
                    // source.Slice(index + separator.Length). It only reads that descriptor, so it cannot replace the
                    // receiver's; its own address is lowered to Load and SpanLength when it is visited.
                    depth++;
                    slot = AfterLengthRead(bundle, image, layout, heaps, owner, context, methodArguments, records, slot,
                        frame[operand], objects, clauses);
                }
                else if (StaticValueShape(image, layout, heaps, records, slot) >= 0 &&
                    depth >= StaticValueShape(image, layout, heaps, records, slot) / 2)
                {
                    int shape = StaticValueShape(image, layout, heaps, records, slot);
                    // #273: a static call that receives only values, such as
                    // MemoryExtensions.LastIndexOf<char>(span, '+') in CoreLib's Type.FilterNameImpl.
                    // It cannot reach the span's address beneath its arguments.
                    depth = depth - shape / 2 + (shape & 1);
                    slot = RecordWalk.Following(records, slot, clauses);
                }
                else
                {
                    if (depth >= 1 && depth <= 2 && IsDirectMemberCall(records, slot) &&
                        SpanMetadata.IsSlice(bundle, image, layout, heaps, owner, operand,
                            context, methodArguments, spanType, objects, depth))
                        return new[] { slot, depth };
                    return null;
                }
            }
            return null;
        }

        // 2 * parameters + (1 when it returns a value) for a static call whose signature has no
        // byref anywhere (a conservative byte scan), or -1. Instance calls give -1, so an instance
        // accessor such as Slice still ends an argument run.
        private static int StaticValueShape(byte[] image, int[] layout, int[] heaps, int[] records, int slot)
        {
            int kind = records[slot], blob;
            if (kind == Call && records[slot + 3] == 0)
                blob = MethodDefinitions.ReadColumn(image, layout, records[slot + 1], 4);
            else if (kind == MemberCall && records[slot + 3] == 0x28)
                blob = MemberSignature(image, layout, heaps, records[slot + 1]);
            else if (kind == MethodSpecCall && (records[slot + 3] & MethodSpecCallvirt) == 0)
            {
                var counts = new int[45];
                var spec = new int[MethodSpecifications.Width];
                if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                    MethodSpecifications.Read(image, heaps, layout, counts, records[slot + 1], spec) < 0) return -1;
                int target = spec[MethodSpecifications.Target];
                blob = (target & 1) == 0 ? MethodDefinitions.ReadColumn(image, layout, target >> 1, 4) :
                    MemberSignature(image, layout, heaps, target >> 1);
            }
            else return -1;
            if (blob < 1 || blob >= heaps[1]) return -1;
            var next = new int[1];
            int heapEnd = heaps[0] + heaps[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, heapEnd, next);
            int start = next[0], end = start + size;
            if (size < 3 || end > heapEnd || (image[start] & 0x20) != 0) return -1;
            int at = start + 1;
            if ((image[start] & 0x10) != 0)
            {
                ImageBytes.CompressedUnsigned(image, at, end, next);
                at = next[0];
            }
            int parameters = ImageBytes.CompressedUnsigned(image, at, end, next);
            at = next[0];
            if (parameters < 0 || at >= end) return -1;
            for (int i = at; i < end; i++) if (image[i] == 0x10) return -1;
            return 2 * parameters + (image[at] == 0x01 ? 0 : 1);
        }

        private static int MemberSignature(byte[] image, int[] layout, int[] heaps, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, member, reference) < 0 ? -1 : reference[5];
        }

        // The record after `ldloca span; call get_Length`, or -1.
        private static int AfterLengthRead(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] records, int address, int spanType, int[] objects, int[] clauses)
        {
            int length = RecordWalk.Following(records, address, clauses);
            if (length < 0 || !IsDirectMemberCall(records, length) ||
                SpanMetadata.Accessor(bundle, image, layout, heaps, owner, records[length + 1],
                    context, methodArguments, spanType, objects) != SpanLength) return -1;
            return RecordWalk.Following(records, length, clauses);
        }

        private static bool IsIntegerBinary(int operation) =>
            operation >= 0x6a && operation <= 0x6c || operation >= 0x71 && operation <= 0x76;

        // Stage 621: an index local or constant, then Span<char>.Slice(int) on the writable frame span whose
        // address precedes it. Returns the Slice slot, or -1. The index is a value, so it cannot replace the span.
        private static int SliceWithIndex(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] records, int index, int[] objects, int[] clauses)
        {
            if (index < 0 || records[index] != Load && records[index] != Constant) return -1;
            int slice = RecordWalk.Following(records, index, clauses);
            return slice >= 0 && IsDirectMemberCall(records, slice) &&
                SpanMetadata.IsSlice(bundle, image, layout, heaps, owner, records[slice + 1],
                    context, methodArguments, SignatureTypes.WritableCharacterSpan, objects, 1) ? slice : -1;
        }

        // Lane C2 (#329): `ldloca D; s; ldloca D; call get_Length; k; sub; call Slice(int, int)` on the writable
        // character span local D. Both addresses only name D's descriptor, which nothing in between can store.
        private static int SliceWithOwnLength(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] records, int index, int local, int[] objects, int[] clauses)
        {
            if (index < 0 || records[index] != Load && records[index] != Constant) return -1;
            int again = RecordWalk.Following(records, index, clauses);
            if (again < 0 || records[again] != FrameAddress || records[again + 1] != local) return -1;
            int size = RecordWalk.Following(records, again, clauses);
            if (size < 0 || !IsDirectMemberCall(records, size) ||
                SpanMetadata.Accessor(bundle, image, layout, heaps, owner, records[size + 1],
                    context, methodArguments, SignatureTypes.WritableCharacterSpan, objects) != SpanLength) return -1;
            int offset = RecordWalk.Following(records, size, clauses);
            if (offset < 0 || records[offset] != Load && records[offset] != Constant) return -1;
            int subtract = RecordWalk.Following(records, offset, clauses);
            if (subtract < 0 || records[subtract] != Binary || records[subtract + 1] != 0x6b) return -1; // i32.sub
            int slice = RecordWalk.Following(records, subtract, clauses);
            return slice >= 0 && IsDirectMemberCall(records, slice) &&
                SpanMetadata.IsSlice(bundle, image, layout, heaps, owner, records[slice + 1],
                    context, methodArguments, SignatureTypes.WritableCharacterSpan, objects, 2) ? slice : -1;
        }

        // The destination's descriptor and its length are read as values; the Slice takes two arguments.
        private static void LowerOwnLengthSlice(int[] records, int destination, int index, int slice, int[] clauses)
        {
            int again = RecordWalk.Following(records, index, clauses);
            int size = RecordWalk.Following(records, again, clauses);
            records[destination] = Load;
            records[again] = Load;
            records[size] = SpanLength;
            records[size + 3] = SignatureTypes.WritableCharacterSpan;
            records[slice] = SpanSlice;
            records[slice + 1] = 2;
            records[slice + 3] = SignatureTypes.WritableCharacterSpan;
        }

        private static int SliceWithSpanLength(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] records, int index, int[] frame, int[] objects, int[] clauses)
        {
            if (index < 0 || records[index] != FrameAddress ||
                frame[records[index + 1]] != SignatureTypes.CharacterSpan) return -1;
            int size = RecordWalk.Following(records, index, clauses);
            if (size < 0 || !IsDirectMemberCall(records, size) ||
                SpanMetadata.Accessor(bundle, image, layout, heaps, owner, records[size + 1],
                    context, methodArguments, SignatureTypes.CharacterSpan, objects) != SpanLength) return -1;
            int slice = RecordWalk.Following(records, size, clauses);
            return slice >= 0 && IsDirectMemberCall(records, slice) &&
                SpanMetadata.IsSlice(bundle, image, layout, heaps, owner, records[slice + 1],
                    context, methodArguments, SignatureTypes.WritableCharacterSpan, objects, 1) ? slice : -1;
        }

        // Track only values above the descriptor. Reads and integer operators
        // cannot use or replace it, and Next excludes branch and handler entries.
        private static int ByteIndexCall(int[] records, int first, int[] clauses)
        {
            int depth = 0;
            for (int slot = first; slot >= 0; slot = RecordWalk.Following(records, slot, clauses))
            {
                int kind = records[slot], operand = records[slot + 1];
                if (kind == Load || kind == Constant) depth++;
                else if (kind == Binary && depth >= 2 &&
                    (operand >= 0x6a && operand <= 0x6c || operand >= 0x71 && operand <= 0x76))
                    depth--;
                else if (kind != LoadIndirect || operand != 0x47 || depth < 1)
                    return depth == 1 && IsDirectMemberCall(records, slot) ? slot : -1;
            }
            return -1;
        }

        private static bool ToStringCall(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int context, int[] methodArguments, int[] records, int call, int spanType, int[] objects)
        {
            if (IsDirectMemberCall(records, call))
                return SpanMetadata.IsToString(bundle, image, layout, heaps, owner, records[call + 1],
                    context, methodArguments, spanType, objects);
            if (records[call] != ConstrainedInstance) return false;
            int type = records[call + 1];
            if (type >> 24 != 0x1b || ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps,
                owner, type & 0xffffff, context, objects, methodArguments) != spanType) return false;

            var declaration = new int[2];
            if (ConstrainedValueCalls.ResolveObjectDeclaration(bundle, image, layout, heaps, owner, records[call + 3],
                context, methodArguments, objects, declaration) < 0) return false;
            byte[] core = bundle.Get(declaration[0]);
            var methods = new int[4];
            var streams = new int[8];
            return CompressedTables.FindWithHeaps(core, methods, streams) >= 0 &&
                RuntimeTypeMetadata.IsCoreObjectToString(core, streams, methods, declaration[1]);
        }

        // pointer [+/- constant]; length; newobj Span<char>(void*, int); call CopyTo. The length is a constant,
        // a local, or a CoreLib string's Length. Returns the CopyTo slot after lowering the
        // constructor to NativeCharacterSpan, or -1 without changing any record.
        private static int NativeDestinationCopy(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] records, int pointer, int[] frame, int[] objects, int[] clauses, int spanType)
        {
            if (records[pointer] != Load || !SignatureTypes.IsNativeInteger(frame[records[pointer + 1]])) return -1;
            int size = RecordWalk.Following(records, pointer, clauses);
            // An optional constant byte offset: pointer + k or pointer - k.
            int offset = size >= 0 && records[size] == Constant ? RecordWalk.Following(records, size, clauses) : -1;
            if (offset >= 0 && records[offset] == Binary && (records[offset + 1] == 0x6a || records[offset + 1] == 0x6b))
                size = RecordWalk.Following(records, offset, clauses);
            if (size < 0 || records[size] != Constant && records[size] != Load) return -1;
            int constructor = RecordWalk.Following(records, size, clauses);
            if (constructor >= 0 && records[size] == Load && records[constructor] == Call && records[constructor + 3] != 0 &&
                StringMetadata.AccessorDefinition(image, heaps, layout, records[constructor + 1]) == StringMetadata.Length)
                constructor = RecordWalk.Following(records, constructor, clauses);
            if (constructor < 0 || records[constructor] != MemberCall || records[constructor + 3] != 0x73 ||
                SpanMetadata.ClassifySpanCall(bundle, image, layout, heaps, owner, records[constructor + 1],
                    context, methodArguments, objects, constructor: true) != NativeCharacterSpan) return -1;
            int copy = RecordWalk.Following(records, constructor, clauses);
            if (copy < 0 || !IsDirectMemberCall(records, copy) ||
                !SpanMetadata.IsCharacterCopyTo(bundle, image, layout, heaps, owner, records[copy + 1],
                    context, methodArguments, spanType, objects)) return -1;
            records[constructor] = NativeCharacterSpan;
            records[constructor + 3] = 0;
            return copy;
        }

        private static int AfterArgumentRead(byte[] image, int[] layout, int[] heaps, int[] records, int read, int[] clauses, int caller,
            int span = -1)
        {
            int next = RecordWalk.Following(records, read, clauses);
            // A receiver load followed by a field read supplies one argument,
            // for example this._pos in Span<T>.Slice(this._pos).
            if (next >= 0 && records[read] == Load && (records[next] == GetField ||
                caller != 0 && records[next] == Call && records[next + 3] == 0 &&
                ScopedFieldReaders.IsInt32(image, layout, heaps, caller, records[next + 1])))
                next = RecordWalk.Following(records, next, clauses);
            // #273: a static one-argument call on that value (for example BitOperations.Log2(value)
            // in CoreLib's FormattingHelpers.CountDigits). It receives only the value, never the
            // span's address beneath it, so it cannot replace the span.
            else if (next >= 0 && records[read] == Load && records[next] == Dup)
            {
                // #273: an index local's post-increment or decrement (format[i++] in CoreLib's
                // Number.ParseFormatSpecifier). The store writes the index local, not the span.
                int step = RecordWalk.Following(records, next, clauses), arithmetic = RecordWalk.Following(records, step, clauses);
                int store = RecordWalk.Following(records, arithmetic, clauses);
                if (store >= 0 && records[step] == Constant && records[arithmetic] == Binary &&
                    (records[arithmetic + 1] == 0x6a || records[arithmetic + 1] == 0x6b) &&
                    records[store] == Store && records[store + 1] == records[read + 1] && records[read + 1] != span)
                    next = RecordWalk.Following(records, store, clauses);
            }
            else if (next >= 0 && (records[read] == Load || records[read] == Constant) &&
                (records[next] == Call && records[next + 3] == 0 && IsStaticValueCall(image, layout, heaps, records[next + 1]) ||
                    IsDirectMemberCall(records, next) && IsStaticValueMember(image, layout, heaps, records[next + 1])))
            {
                next = RecordWalk.Following(records, next, clauses);
                // #232: an integer conversion of that result is value-only too (CountDigits' (int)UInt64.Log2(value)).
                if (next >= 0 && records[next] == ConvertInteger) next = RecordWalk.Following(records, next, clauses);
            }
            // Swarm G1 (#329): an index read through a `ref int` (span[i] with `ref int i` in CoreLib's
            // ParseNumbers.GrabInts). ldind.i4/u4 reads an Int32 cell and yields a value; the cell is not the
            // span's own local or argument, so the read cannot replace the span before the call.
            else if (next >= 0 && records[read] == Load && records[read + 1] != span && records[next] == LoadIndirect &&
                (records[next + 1] == 0x4a || records[next + 1] == 0x4b))
                next = RecordWalk.Following(records, next, clauses);
            // #273: an index plus or minus a constant (span[i + 1] in CoreLib's InvariantModeCasing.ToLower).
            // Both operands are values, so the arithmetic cannot reach the span's address.
            else if (next >= 0 && records[read] == Load && records[next] == Constant)
            {
                int arithmetic = RecordWalk.Following(records, next, clauses);
                if (arithmetic >= 0 && records[arithmetic] == Binary &&
                    (records[arithmetic + 1] == 0x6a || records[arithmetic + 1] == 0x6b))
                    next = RecordWalk.Following(records, arithmetic, clauses);
            }
            return next;
        }

        private static bool IsStaticValueCall(byte[] image, int[] layout, int[] heaps, int row)
        {
            if (row < 1 || (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0) return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob + 4 >= heaps[1]) return false;
            int at = heaps[0] + blob;
            // [length] DEFAULT, one parameter, a primitive return and a primitive parameter.
            return image[at + 1] == 0 && image[at + 2] == 1 && IsPrimitive(image[at + 3]) && IsPrimitive(image[at + 4]);
        }

        // The same shape through a MemberRef (a platform method such as BitOperations.Log2).
        private static bool IsStaticValueMember(byte[] image, int[] layout, int[] heaps, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference) < 0) return false;
            int blob = reference[5];
            if (blob < 1 || blob + 4 >= heaps[1]) return false;
            int at = heaps[0] + blob;
            return image[at + 1] == 0 && image[at + 2] == 1 && IsPrimitive(image[at + 3]) && IsPrimitive(image[at + 4]);
        }

        private static bool IsPrimitive(byte element) => element >= 0x02 && element <= 0x0d || element == 0x18 || element == 0x19;

        // The record after an AsSpan start value (`ldloc i`, `ldc i`, or `ldarg o; ldfld f`) that begins at `start`, or -1.
        private static int ArrayTailStart(int[] records, int start, int[] clauses)
        {
            if (start < 0 || records[start] != Load && records[start] != Constant) return -1;
            int next = RecordWalk.Following(records, start, clauses);
            if (next >= 0 && records[start] == Load && records[next] == GetField)
                next = RecordWalk.Following(records, next, clauses);
            return next;
        }

        // MemoryExtensions.AsSpan<char>(char[], int), unlowered.
        private static bool IsCharacterArrayTail(byte[] image, int[] layout, int[] heaps, int[] records, int slot)
        {
            if (records[slot] != MethodSpecCall || records[slot + 3] != 0) return false;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return false;
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, records[slot + 1], spec) < 0 ||
                spec[MethodSpecifications.Arity] != 1 ||
                spec[MethodSpecifications.End] - spec[MethodSpecifications.Arguments] != 1 ||
                image[spec[MethodSpecifications.Arguments]] != 3) return false;
            return SpanMetadata.IsArrayTailAsSpan(image, layout, heaps, counts, spec[MethodSpecifications.Target]);
        }

        private static bool IsDirectMemberCall(int[] records, int slot) =>
            records[slot] == MemberCall && records[slot + 3] == 0x28;
    }
}
