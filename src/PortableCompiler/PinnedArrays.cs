using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0105: `fixed (T* p = array)` over a primitive array.
    //
    // A Wasm GC array has no address, so the pinned address is a block of the module's NativeMemory
    // heap (NativeHeapWasm) holding a copy of the elements. Decision 0025 rejects copying in
    // general because the CLR makes managed and pointer accesses to a pinned array alias. This
    // lowering is applied only where that aliasing is proved impossible:
    //   - while any pin of the frame is live, this method performs no managed element access, element
    //     address or array operation on an array of the same storage, and hands no such array (nor a
    //     span) to a call;
    //   - every method it can call (transitively, read from raw IL) can never hold the pinned array
    //     (array provenance, decision 0105 amendment #232): it loads no field of such an array type and
    //     casts nothing to one, so its arrays are fresh or other arrays;
    //   - no call there can reach unknown code: delegate and indirect calls, and platform members whose
    //     signature carries objects, byrefs or spans, fail the proof. A virtual or interface call is
    //     followed to every target the bundle's closed world can dispatch to (VirtualTargets), and fails
    //     when those are unknown;
    //   - the same array pinned twice in one frame shares one block.
    // The block is copied back into the array and freed when the pinned local is cleared, before
    // every ret, and when an exception leaves the frame (the frame cleanup region), so the array
    // holds every pointer write whenever managed code can observe it. Anything else stays a
    // located diagnostic.
    internal static class PinnedArrays
    {
        private const int MaxDepth = 48;
        // Bodies one proof may scan; virtual call targets (VirtualTargets) widen the graph.
        private const int VisitedCapacity = 1024;

        // The Wasm vector of a pinnable primitive element type, or 0.
        internal static int Vector(int element) =>
            element == 0x04 || element == 0x05 ? Bytes : element == 0x06 || element == 0x07 || element == 0x03 ? Chars :
            element == 0x08 || element == 0x09 ? Ints : element == 0x0a || element == 0x0b ? Longs :
            element == 0x0c ? Singles : element == 0x0d ? Doubles : 0;

        internal static int ElementBytes(int vector) =>
            vector == Bytes ? 1 : vector == Chars ? 2 : vector == Longs || vector == Doubles ? 8 : 4;

        // Rewrites each proved pin of a pinned array local. Returns -2 (located at the pin) when a
        // pinned array local's pin cannot be proved alias-free, 0 otherwise.
        internal static int Lower(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int[] records, int[] pinned, int[] frame, int parameters, int locals, int[] clauses, int[] globals,
            int[] location, int[] objects, int[] methodArguments = null)
        {
            bool any = false;
            for (int i = 0; i < locals; i++)
                any |= pinned[i] == PinnedLocals.Array || pinned[i] == PinnedLocals.Byte || pinned[i] == PinnedLocals.Character;
            if (!any) return 0;
            int heap = -1;
            int bytePins = 0, spanPins = 0;
            for (int i = 0; i < locals; i++)
            {
                if (pinned[i] == PinnedLocals.Character)
                {
                    if (heap < 0)
                    {
                        heap = StaticFields.Register(globals, NativeMemoryMembers.HeapOwner, 0, I32);
                        if (heap < 0) return heap;
                    }
                    int characters = LowerArrayReference(bundle, image, layout, heaps, owner, records, frame, parameters + i,
                        clauses, location, heap, objects);
                    if (characters < 0) return characters;
                    // Lane C3b (#232, Guid.TryFormatCore<char>): `fixed (char* p = &MemoryMarshal.GetReference(destination))`
                    // over a writable Span<char> is the byte-span pin over the Chars vector.
                    if (characters == 0)
                    {
                        characters = LowerSpan(bundle, image, layout, heaps, owner, records, frame, parameters + i,
                            clauses, location, heap, objects, methodArguments);
                        if (characters < 0) return characters;
                        if (characters > 0)
                        {
                            // A span pin, as a byte-span pin is: no later character-pin pass may take it for a string pin.
                            spanPins += characters;
                            pinned[i] = PinnedLocals.Byte;
                            continue;
                        }
                    }
                    // Now an array pin: no later character-pin pass may treat it as a read-only string pin.
                    if (characters > 0) pinned[i] = PinnedLocals.Array;
                    continue;
                }
                if (pinned[i] == PinnedLocals.Byte)
                {
                    if (heap < 0)
                    {
                        heap = StaticFields.Register(globals, NativeMemoryMembers.HeapOwner, 0, I32);
                        if (heap < 0) return heap;
                    }
                    int lowered = LowerSpan(bundle, image, layout, heaps, owner, records, frame, parameters + i,
                        clauses, location, heap, objects, methodArguments);
                    if (lowered < 0) return lowered;
                    if (lowered == 0)
                    {
                        lowered = LowerArrayReference(bundle, image, layout, heaps, owner, records, frame, parameters + i,
                            clauses, location, heap, objects);
                        if (lowered < 0) return lowered;
                        if (lowered > 0) pinned[i] = PinnedLocals.Array;
                        bytePins += lowered;
                        continue;
                    }
                    spanPins += lowered;
                    bytePins += lowered;
                    continue;
                }
                if (pinned[i] != PinnedLocals.Array) continue;
                if (frame[parameters + i] == Bytes) bytePins++;
                int local = parameters + i, vector = frame[local];
                for (int slot = 0; slot < records.Length; slot += Width)
                {
                    // ldloc L; ldc.i4.0; ldelema T; conv.u; stloc P
                    if (records[slot] != Load || records[slot + 1] != local) continue;
                    int zero = RecordWalk.FollowingFrom(records, slot, clauses), address = RecordWalk.FollowingFrom(records, zero, clauses);
                    int convert = RecordWalk.FollowingFrom(records, address, clauses), store = RecordWalk.FollowingFrom(records, convert, clauses);
                    if (store < 0 || records[zero] != Constant || records[zero + 1] != 0 ||
                        records[address] != ObjectElementAddress || records[convert] != ConvertInteger ||
                        records[convert + 1] != 0xe0 || records[store] != Store) continue;
                    int pointer = records[store + 1];
                    if (pointer < parameters || frame[pointer] != Native) continue;
                    if (!SpansStayOut(image, layout, heaps, records, frame, objects, clauses, Live(records, clauses, store / Width, local)) ||
                        !AliasFree(bundle, image, layout, heaps, owner, records, vector, 0, new int[VisitedCapacity],
                        Live(records, clauses, store / Width, local)))
                    {
                        if (location.Length != 0) location[2] = slot / Width;
                        return -2;
                    }
                    if (heap < 0)
                    {
                        heap = StaticFields.Register(globals, NativeMemoryMembers.HeapOwner, 0, I32);
                        if (heap < 0) return heap;
                    }
                    records[zero] = Nop;
                    records[address] = Nop;
                    records[convert] = PinArray;
                    records[convert + 1] = local;
                    records[convert + 3] = heap;
                }
                // ldnull; stloc L clears the pin: copy back first.
                for (int slot = 0; slot < records.Length; slot += Width)
                    if (records[slot] == Store && records[slot + 1] == local) records[slot + 3] = PinnedLocals.Array;
            }
            // Two different pinned locals could view overlapping byte ranges of one array; their
            // separate copies would not alias, so a span pin must be the frame's only byte pin local.
            if (spanPins != 0 && bytePins > 1) return -2;
            return 0;
        }

        // The pins of a frame: [pinned local, block local, pinned type, heap global] per PinArray or
        // PinByteSpan record. `blocks` is the first of the per-site i32 block locals.
        internal static int[] Pins(int[] records, int[] frame, int blocks)
        {
            int count = PinnedArraysWasm.CountPins(records);
            if (count == 0) return null;
            var pins = new int[count * 4];
            int at = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != PinArray && records[slot] != PinByteSpan) continue;
                int local = records[slot + 1];
                pins[at] = local;
                pins[at + 1] = blocks + at / 4;
                pins[at + 2] = frame[local];
                pins[at + 3] = records[slot + 3];
                at += 4;
            }
            return pins;
        }

        // The ordinal of the pin site at `slot` among the frame's pin records.
        internal static int Site(int[] records, int slot)
        {
            int site = 0;
            for (int at = 0; at < slot; at += Width) if (records[at] == PinArray || records[at] == PinByteSpan) site++;
            return site;
        }

        // A PinByteSpan record's heap operand carries this flag when the pin came from
        // MemoryMarshal.GetReference rather than GetPinnableReference. The two differ only for an
        // empty span: GetPinnableReference returns null, while GetReference returns null only for
        // a default span and otherwise a valid (non-null, non-dereferenceable) address.
        internal const int ReferencePin = 1 << 30;

        // Lane A (Stage 843, decision 0105/0222 amendment): a read-only span pin. The copy is a snapshot: the pointer reaches only
        // what ReadOnlyStringPins.ProveReadOnly allows (read through, or passed to an allowlisted input that only reads it), so
        // nothing writes the copy, and the unpin frees the block without copying it back (a copy-back could overwrite writes
        // the managed code made to the array meanwhile).
        internal const int ReadOnlyPin = 1 << 29;

        // Lane C3b (#232): whether LowerSpan would lower pinned local `local` as a span copy-pin. A dry run over copies of
        // the records and frame, so the caller (NativeSpanPins) can prefer the copy-pin without committing to it.
        internal static bool CopyPinProves(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int[] records, int[] frame, int local, int[] clauses, int[] objects, int[] methodArguments)
        {
            return LowerSpan(bundle, image, layout, heaps, owner, Copy(records), Copy(frame), local, clauses,
                new int[0], 0, objects, methodArguments) == 1;
        }

        private static int[] Copy(int[] values)
        {
            var copy = new int[values.Length];
            for (int i = 0; i < values.Length; i++) copy[i] = values[i];
            return copy;
        }

        // `fixed (byte* p = span)` over an array-backed ReadOnlySpan<byte> or Span<byte>:
        //   ldloca/ldarga S; call !0& GetPinnableReference(); stloc P (pinned uint8&)
        //   or ldloc/ldarg S; call !!0& MemoryMarshal.GetReference(ReadOnlySpan<!!0>); stloc P
        //   ...; ldloc P; conv.u            (the pinned address)
        //   ...; ldc.i4.0; conv.u; stloc P  (the unpin)
        // P is retyped to the span: it holds the pinned view, and the conv.u becomes PinByteSpan.
        // Spans backed by module data keep PinnedByteSpans' immutable path. Returns 1 when P was
        // lowered, 0 when the shape is not this one, or -2 (located) when it cannot be proved.
        private static int LowerSpan(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int[] records, int[] frame, int local, int[] clauses, int[] location, int heap, int[] objects,
            int[] methodArguments = null)
        {
            int spanType = 0, sawReference = -1;
            bool sawNonNull = false;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != Store || records[slot + 1] != local) continue;
                int previous = Previous(records, slot);
                if (previous < 0) return 0;
                if (records[previous] == ConvertInteger && records[previous + 1] == 0xe0)
                {
                    int zero = Previous(records, previous);
                    if (zero < 0 || records[zero] != Constant || records[zero + 1] != 0) return 0;
                    continue; // the unpin
                }
                int address = Previous(records, previous);
                if (address < 0) return 0;
                // ldloca/ldarga S; call GetPinnableReference (the C# `fixed` form), or
                // ldloc/ldarg S; call MemoryMarshal.GetReference<byte> (CoreLib's form, a method
                // spec call over the span value). One pinned local uses one form.
                bool nonNull = records[address] == Load && IsNonNullByteSpanReference(image, layout, heaps, records, previous);
                if (nonNull) sawNonNull = true;
                bool reference = records[address] == Load &&
                    (nonNull || IsByteSpanReference(image, layout, heaps, records, previous, methodArguments));
                if (!reference && (records[previous] != MemberCall || records[previous + 3] != 0x28 ||
                    records[address] != FrameAddress)) return 0;
                if (sawReference >= 0 && sawReference != (reference ? 1 : 0)) return 0;
                sawReference = reference ? 1 : 0;
                int type = frame[records[address + 1]];
                // Lane C3b: a writable Span<char> too. A read-only char span keeps decision 0112's proved read-only pin,
                // since copying back could write into a string.
                if (type != ReadOnlyByteSpan && type != WritableByteSpan && type != WritableCharacterSpan ||
                    spanType != 0 && spanType != type) return 0;
                if (!reference && !IsPinnableReference(image, layout, heaps, records[previous + 1])) return 0;
                if (type != WritableCharacterSpan && PinnedByteSpans.FindStaticBacking(records, address, clauses) >= 0) return 0;
                spanType = type;
            }
            if (spanType == 0) return 0;
            // Every read of P is the pinned address.
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != Load || records[slot + 1] != local) continue;
                int convert = RecordWalk.FollowingFrom(records, slot, clauses);
                if (convert < 0 || records[convert] != ConvertInteger || records[convert + 1] != 0xe0)
                {
                    if (location.Length != 0) location[2] = slot / Width;
                    return -2;
                }
            }
            var live = new bool[records.Length / Width];
            for (int slot = 0; slot < records.Length && live != null; slot += Width)
                if (records[slot] == Load && records[slot + 1] == local)
                    live = Union(live, Live(records, clauses, slot / Width, local));
            // A GetNonNullPinnableReference pin is taken only as a read-only pin: its empty-span address is a dummy no reader
            // dereferences (an allowlisted input gets length 0), so the copy pin's null or block address cannot be observed.
            bool readOnly = sawNonNull;
            if (sawNonNull && !(spanType == ReadOnlyByteSpan && ReadOnlyPinProves(image, layout, heaps, records, local))) return 0;
            if (!readOnly && (!SpansStayOut(image, layout, heaps, records, frame, objects, clauses, live, local) ||
                !AliasFree(bundle, image, layout, heaps, owner, records, spanType == WritableCharacterSpan ? Chars : Bytes, 0,
                    new int[VisitedCapacity], live)))
                readOnly = spanType == ReadOnlyByteSpan && ReadOnlyPinProves(image, layout, heaps, records, local);
            if (!readOnly && (!SpansStayOut(image, layout, heaps, records, frame, objects, clauses, live, local) ||
                !AliasFree(bundle, image, layout, heaps, owner, records, spanType == WritableCharacterSpan ? Chars : Bytes, 0,
                    new int[VisitedCapacity], live)))
            {
                for (int slot = 0; slot < records.Length; slot += Width)
                    if (records[slot] == Load && records[slot + 1] == local && location.Length != 0) { location[2] = slot / Width; break; }
                return -2;
            }
            frame[local] = spanType;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] == Store && records[slot + 1] == local)
                {
                    int previous = Previous(records, slot);
                    if (records[previous] == ConvertInteger)
                    {
                        // ldc.i4.0; conv.u; stloc P: copy back, free and clear the pinned view.
                        records[Previous(records, previous)] = Nop;
                        records[previous] = Nop;
                        records[slot] = UnpinByteSpan;
                        records[slot + 3] = 0;
                    }
                    else
                    {
                        int address = Previous(records, previous);
                        if (records[address] == FrameAddress)
                        {
                            records[address] = Load;
                            records[address + 3] = 0;
                        }
                        records[previous] = Nop;
                        records[slot + 3] = PinnedLocals.Array; // a re-pin ends the previous pin first
                    }
                }
                else if (records[slot] == Load && records[slot + 1] == local)
                {
                    int convert = records[slot + 2] * Width;
                    records[convert] = PinByteSpan;
                    records[convert + 1] = local;
                    records[convert + 3] = heap | (sawReference == 1 ? ReferencePin : 0) | (readOnly ? ReadOnlyPin : 0);
                }
            }
            return 1;
        }

        // Lane A (Stage 843): a ReadOnlySpan<byte> pin whose pointer is only read: through it, or by an allowlisted input
        // (NativeInputPins, which now includes CoreLib's String.CreateStringFromEncoding, a managed decoder that only reads its
        // input). The pin sites are the calls whose result is stored to `local`.
        private static bool ReadOnlyPinProves(byte[] image, int[] layout, int[] heaps, int[] records, int local)
        {
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return false;
            var pins = new int[records.Length / Width];
            int count = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != Store || records[slot + 1] != local) continue;
                int previous = Previous(records, slot);
                if (previous < 0) return false;
                if (records[previous] == ConvertInteger) continue; // the unpin
                pins[count++] = previous;
            }
            return count != 0 && ReadOnlyStringPins.ProveReadOnly(image, heaps, layout, counts, records, local, pins, count, null);
        }

        // Decision 0105 amendment (#232): CoreLib's `fixed (byte* p = &MemoryMarshal.GetArrayDataReference(array))`, as
        // DecoderNLS.GetChars pins its byte[] and char[]:
        //   <array>; call GetArrayDataReference<T>(T[]) (or its ArrayDataReference record); stloc P (pinned T&, T a primitive)
        //   ...; ldloc P; conv.u            (the pinned address)
        //   ...; ldc.i4.0; conv.u; stloc P  (the unpin, when present)
        // P is retyped to the array: it holds the pinned array, as a pinned T[] local does, and each conv.u becomes
        // PinArray, which copies the array into a block and back. Unlike `fixed (T* p = array)`, the call raises
        // NullReferenceException for a null array and gives an empty array a non-null address (ReferencePin), and the
        // unpin becomes `ldnull; stloc P`. The pin must pass the same proof. Returns 1 when P was lowered, 0 when the
        // shape is not this one, or -2 (located) when it cannot be proved.
        private static int LowerArrayReference(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int[] records, int[] frame, int local, int[] clauses, int[] location, int heap, int[] objects)
        {
            int vector = 0;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return 0;
            var spec = new int[MethodSpecifications.Width];
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != Store || records[slot + 1] != local) continue;
                int previous = Previous(records, slot);
                if (previous < 0) return 0;
                if (records[previous] == ConvertInteger && records[previous + 1] == 0xe0)
                {
                    int zero = Previous(records, previous);
                    if (zero < 0 || records[zero] != Constant || records[zero + 1] != 0) return 0;
                    continue; // the unpin
                }
                int array = Previous(records, previous);
                if (array < 0) return 0;
                int element;
                if (records[previous] == ArrayDataReference)
                    element = records[previous + 1]; // already lowered (UnsafeCalls): the operand is the vector
                else
                {
                    if (records[previous] != MethodSpecCall || records[previous + 3] != 0 ||
                        MethodSpecifications.Read(image, heaps, layout, counts, records[previous + 1], spec) < 0 ||
                        spec[MethodSpecifications.Arity] != 1 ||
                        spec[MethodSpecifications.End] - spec[MethodSpecifications.Arguments] != 1 ||
                        !IsArrayDataReference(image, layout, heaps, counts, spec[MethodSpecifications.Target]))
                        return 0;
                    element = Vector(image[spec[MethodSpecifications.Arguments]]);
                }
                if (element != Bytes && element != Chars && element != Ints && element != Longs && element != Singles &&
                    element != Doubles) return 0;
                if (vector != 0 && vector != element) return 0;
                vector = element;
            }
            if (vector == 0) return 0;
            // Every read of P is the pinned address.
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != Load || records[slot + 1] != local) continue;
                int convert = RecordWalk.FollowingFrom(records, slot, clauses);
                if (convert < 0 || records[convert] != ConvertInteger || records[convert + 1] != 0xe0) return 0;
            }
            var live = new bool[records.Length / Width];
            int firstRead = -1;
            for (int slot = 0; slot < records.Length && live != null; slot += Width)
                if (records[slot] == Load && records[slot + 1] == local)
                {
                    if (firstRead < 0) firstRead = slot;
                    live = Union(live, Live(records, clauses, slot / Width, local));
                }
            if (firstRead < 0) return 0;
            if (!SpansStayOut(image, layout, heaps, records, frame, objects, clauses, live) ||
                !AliasFree(bundle, image, layout, heaps, owner, records, vector, 0, new int[VisitedCapacity], live))
            {
                if (location.Length != 0) location[2] = firstRead / Width;
                return -2;
            }
            frame[local] = vector;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] == Store && records[slot + 1] == local)
                {
                    int previous = Previous(records, slot);
                    if (records[previous] == ConvertInteger)
                    {
                        // ldc.i4.0; conv.u; stloc P -> ldnull; stloc P: copy back and free, as a pinned array's unpin.
                        int zero = Previous(records, previous);
                        records[zero] = NullLiteral;
                        records[zero + 1] = 0;
                        records[previous] = Nop;
                    }
                    else records[previous] = Nop; // the array itself is stored
                    records[slot + 3] = PinnedLocals.Array; // a store ends the previous pin first
                }
                else if (records[slot] == Load && records[slot + 1] == local)
                {
                    int convert = records[slot + 2] * Width;
                    records[convert] = PinArray;
                    records[convert + 1] = local;
                    records[convert + 3] = heap | ReferencePin;
                }
            }
            return 1;
        }

        // A MemberRef whose parent is the TypeRef System.String.
        private static bool IsStringMember(byte[] image, int[] layout, int[] heaps, int row)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, row, reference) >= 0 &&
                reference[AssemblyReferences.Depth] == 0 &&
                MatchesAscii(image, heaps, (uint)reference[2], "String") && MatchesAscii(image, heaps, (uint)reference[3], "System");
        }

        // MemoryMarshal.GetArrayDataReference<T>(T[]): CoreLib's own MethodDef, or another assembly's MemberRef to it
        // (MethodDefOrRef coded: tag 0 MethodDef, 1 MemberRef).
        private static bool IsArrayDataReference(byte[] image, int[] layout, int[] heaps, int[] counts, int target)
        {
            if ((target & 1) == 0) return UnsafeCalls.IsCoreArrayDataReference(image, layout, heaps, counts, target >> 1);
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, target >> 1, reference) < 0) return false;
            int blob = reference[5];
            // Blob 09 10 01 01 10 1E 00 1D 1E 00: GENERIC, one parameter, ref !!0 (T[]).
            return MatchesAscii(image, heaps, (uint)reference[4], "GetArrayDataReference") &&
                MatchesAscii(image, heaps, (uint)reference[2], "MemoryMarshal") &&
                MatchesAscii(image, heaps, (uint)reference[3], "System.Runtime.InteropServices") &&
                blob > 0 && blob + 10 <= heaps[1] && image[heaps[0] + blob] == 9 && image[heaps[0] + blob + 1] == 0x10 &&
                image[heaps[0] + blob + 2] == 1 && image[heaps[0] + blob + 3] == 1 && image[heaps[0] + blob + 4] == 0x10 &&
                image[heaps[0] + blob + 5] == 0x1e && image[heaps[0] + blob + 7] == 0x1d && image[heaps[0] + blob + 8] == 0x1e;
        }

        // The records that can run while the pin taken at record `start` is live: everything reachable
        // from it before a store to (or span unpin of) the pinned local or a ret. Any record inside a
        // protected region also reaches that region's handler.
        private static bool[] Live(int[] records, int[] clauses, int start, int local)
        {
            int count = records.Length / Width;
            var live = new bool[count];
            var work = new int[4 * count + 64];
            int top = 0;
            work[top++] = start;
            while (top > 0)
            {
                int index = work[--top];
                if (index < 0 || index >= count || live[index]) continue;
                live[index] = true;
                int slot = index * Width, kind = records[slot];
                if (index != start && ((kind == Store || kind == UnpinByteSpan) && records[slot + 1] == local || kind == Return))
                    continue;
                // An exception raised inside a protected region reaches its handler.
                for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
                {
                    int tryStart = clauses[clause + 1], tryEnd = tryStart + clauses[clause + 2];
                    if (index >= tryStart && index < tryEnd)
                    {
                        if (top >= work.Length) return null;
                        work[top++] = clauses[clause + 3];
                    }
                }
                if (kind == Rethrow || kind == ThrowNull || kind == EndFinally) continue;
                if (kind == Branch || kind == Conditional || kind == Leave)
                {
                    if (top >= work.Length) return null;
                    work[top++] = records[slot + 1];
                }
                if (kind == Switch)
                    for (int i = 0; i < records[slot + 3]; i++)
                    {
                        if (top >= work.Length) return null;
                        work[top++] = SwitchTarget(records, records[slot + 1], i);
                    }
                if (kind != Branch && kind != Leave)
                {
                    if (top >= work.Length) return null;
                    work[top++] = records[slot + 2];
                }
            }
            return live;
        }

        // null (everything) absorbs; otherwise the element-wise union into `left`.
        private static bool[] Union(bool[] left, bool[] right)
        {
            if (left == null || right == null) return null;
            for (int i = 0; i < left.Length; i++) left[i] |= right[i];
            return left;
        }

        // The record whose fall-through successor is `slot` (straight-line predecessor), or -1.
        private static int Previous(int[] records, int slot)
        {
            int found = -1;
            for (int at = 0; at < records.Length; at += Width)
                if (records[at] != 0 && records[at + 2] * Width == slot)
                {
                    if (found >= 0) return -1;
                    found = at;
                }
            return found;
        }

        // `call !!0& MemoryMarshal.GetReference<uint8>(ReadOnlySpan<!!0>)`, the record the
        // intrinsic pass would later turn into TakeStaticByteLocation.
        // MemoryMarshal.GetReference over a byte span, or (lane C3b) over a writable Span<char>, including a generic
        // `GetReference<TChar>` that the method's arguments close.
        private static bool IsByteSpanReference(byte[] image, int[] layout, int[] heaps, int[] records, int call,
            int[] methodArguments = null)
        {
            if (records[call] != MethodSpecCall || records[call + 3] != 0) return false;
            var counts = new int[45];
            var spec = new int[MethodSpecifications.Width];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                MethodSpecifications.Read(image, heaps, layout, counts, records[call + 1], spec) < 0) return false;
            int intrinsic = StaticByteIntrinsics.Identify(image, layout, heaps, counts, spec, methodArguments);
            return intrinsic == TakeStaticByteLocation || intrinsic == TakeCharacterSpanLocation;
        }

        // Lane A (Stage 843): CoreLib's `!!0& MemoryMarshal.GetNonNullPinnableReference<uint8>(ReadOnlySpan<!!0>)`, as
        // Encoding.GetString(ReadOnlySpan<byte>) pins its input.
        private static bool IsNonNullByteSpanReference(byte[] image, int[] layout, int[] heaps, int[] records, int call)
        {
            if (records[call] != MethodSpecCall || records[call + 3] != 0) return false;
            var counts = new int[45];
            var spec = new int[MethodSpecifications.Width];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || MethodSpecifications.Read(image, heaps, layout, counts, records[call + 1], spec) < 0 ||
                spec[MethodSpecifications.Arity] != 1 || spec[MethodSpecifications.End] != spec[MethodSpecifications.Arguments] + 1 ||
                image[spec[MethodSpecifications.Arguments]] != 0x05) return false;
            int target = spec[MethodSpecifications.Target];
            if ((target & 1) != 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return false;
            int row = target >> 1;
            if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "GetNonNullPinnableReference"))
                return false;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (owner < 1 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner,
                "System.Runtime.InteropServices", "MemoryMarshal")) return false;
            // 10 01 01 10 1E 00 15 11 <ReadOnlySpan`1> 01 1E 00
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0];
            if (size < 12 || U32(image, (uint)at) != 0x10010110 || U32(image, (uint)(at + 4)) != 0x1115001e) return false;
            int span = CompressedUnsigned(image, at + 8, at + size, next);
            return span > 0 && at + size - next[0] == 3 && image[next[0]] == 1 && image[next[0] + 1] == 0x1e &&
                image[next[0] + 2] == 0 && SpanMetadata.IsDefinition(image, layout, heaps, span, false);
        }

        private static bool IsPinnableReference(byte[] image, int[] layout, int[] heaps, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) >= 0 &&
                reference[AssemblyReferences.GenericParent] != 0 &&
                MatchesAscii(image, heaps, (uint)reference[4], "GetPinnableReference");
        }

        // Decision 0105 amendment (#232): while a pin is live, no span or other by-ref-like value of the compiled method
        // reaches a call whose IL the scan reads (except `pinnedSpan`, the byte-span pin's own view). The scan resolves
        // span members into CoreLib's IL (ResolveLocalMember), which is sound only for spans that scanned code made itself:
        // from a pointer, or from an array or element ref, which already fails the proof where it is made. A span this
        // method made earlier could view the pinned array. Each load of such a local must be consumed (SpanUseStaysLocal)
        // by a MemberRef call (judged by its signature, as AliasFree does), a store, a pop or a ret.
        private static bool SpansStayOut(byte[] image, int[] layout, int[] heaps, int[] records, int[] frame, int[] objects,
            int[] clauses, bool[] live, int pinnedSpan = -1)
        {
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (live != null && !live[slot / Width]) continue;
                int kind = records[slot];
                if (kind != Load && kind != FrameAddress && kind != LoadFrameLocation) continue;
                int local = records[slot + 1];
                if (local < 0 || local >= frame.Length || local == pinnedSpan) continue;
                int type = frame[local];
                bool spanLike = IsSpan(type) || objects != null && type >= ObjectLayouts.FirstClass &&
                    type < ObjectLayouts.FirstClass + objects[0] && ObjectLayouts.IsByRefLikeValue(objects, type);
                if (spanLike && !SpanUseStaysLocal(image, layout, heaps, records, slot, clauses)) return false;
            }
            return true;
        }

        // Follows the value pushed at `load` through a straight run of records to the one that consumes it.
        private static bool SpanUseStaysLocal(byte[] image, int[] layout, int[] heaps, int[] records, int load, int[] clauses)
        {
            int depth = 1; // the value's depth from the top of the stack
            var shape = new int[2];
            for (int at = RecordWalk.FollowingFrom(records, load, clauses); at >= 0; at = RecordWalk.FollowingFrom(records, at, clauses))
            {
                int kind = records[at];
                if (kind == Nop) continue;
                if (kind == Load || kind == Constant || kind == WideConstant || kind == FrameAddress || kind == LoadFrameLocation ||
                    kind == NullLiteral || kind == LoadString) { depth++; continue; }
                if (kind == ConvertInteger || kind == Unary)
                {
                    if (depth == 1) return false;
                    continue;
                }
                if (kind == Binary)
                {
                    if (depth <= 2) return false;
                    depth--;
                    continue;
                }
                if (kind == Return) return depth == 1;
                if (kind == Store || kind == Pop)
                {
                    if (depth == 1) return true; // stored to a local (whose loads are checked too) or dropped
                    depth--;
                    continue;
                }
                if (kind != MemberCall || !MemberShape(image, layout, heaps, records[at + 1], records[at + 3] == 0x73, shape))
                    return false;
                if (shape[0] >= depth) return true; // the call takes the value: AliasFree judges it by its signature
                depth = depth - shape[0] + shape[1];
            }
            return false;
        }

        // [values popped, values pushed] of a MemberRef call (newobj: the arguments, then the new object).
        private static bool MemberShape(byte[] image, int[] layout, int[] heaps, int member, bool construct, int[] shape)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0) return false;
            int blob = reference[5];
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size < 3 || size > limit - next[0]) return false;
            int at = next[0], end = at + size;
            int convention = image[at++];
            if ((convention & 0x10) != 0)
            {
                if (CompressedUnsigned(image, at, end, next) < 0) return false;
                at = next[0];
            }
            int count = CompressedUnsigned(image, at, end, next);
            if (count < 0 || next[0] >= end) return false;
            bool instance = (convention & 0x20) != 0;
            shape[0] = count + (instance && !construct ? 1 : 0);
            shape[1] = construct || image[next[0]] != 0x01 ? 1 : 0;
            return true;
        }

        // Proves that no managed access to an array of `vector` storage can run in this method's
        // decoded records (other than its own pin sequences) or in anything it calls.
        private static bool AliasFree(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int[] records, int vector, int depth, int[] visited, bool[] live)
        {
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (live != null && !live[slot / Width]) continue;
                int kind = records[slot];
                if (kind == ObjectElementAddress)
                {
                    // An element address of another primitive element type cannot alias the pin.
                    int element = ArrayTypeRefs.PrimitiveElement(image, heaps, layout, records[slot + 1]);
                    int other = element > 0 ? Vector(element) : 0;
                    if (other != 0 && other != vector) continue;
                    // Otherwise allowed only as the ldelema of a pin sequence: ldc.i4.0 before it, conv.u after it.
                    int next = records[slot + 2] * Width;
                    if (next >= records.Length || records[next] != ConvertInteger || records[next + 1] != 0xe0) return false;
                    continue;
                }
                if (kind == ArrayGet || kind == ArraySet)
                {
                    if (StorageOfOpcode(records[slot + 1]) == vector || StorageOfOpcode(records[slot + 1]) == 0) return false;
                    continue;
                }
                if (kind == InvokeDelegate || kind == DynamicInvokeDelegate || kind == CallIndirect) return false;
                if (kind == MemberCall)
                {
                    if (records[slot + 3] == 0x6f) return false;
                    if (!SafeMember(image, layout, heaps, records[slot + 1], vector)) return false;
                    continue;
                }
                if (kind == MethodSpecCall)
                {
                    if ((records[slot + 3] & MethodSpecCallvirt) != 0) return false; // bit 1 only marks a branch target
                    if (SpecArgumentsMayCarryPinned(image, layout, heaps, records[slot + 1], vector)) return false;
                    if (!SafeMethodSpec(bundle, image, layout, heaps, owner, records[slot + 1], vector, depth, visited, false)) return false;
                    continue;
                }
                if (kind == Call || kind == NewObject)
                {
                    if (ArgumentsMayCarryPinned(image, layout, heaps, records[slot + 1], vector)) return false;
                    // callvirt of a MethodDef: every closed-world target must be alias-free (VirtualTargets).
                    if (kind == Call && records[slot + 3] != 0)
                    {
                        if (!SafeVirtual(bundle, image, layout, heaps, owner, records[slot + 1], vector, depth, visited, false)) return false;
                        continue;
                    }
                    if (!SafeDefinition(bundle, image, layout, heaps, owner, records[slot + 1], vector, depth, visited, false)) return false;
                }
            }
            return true;
        }

        // Array provenance at the compiled method (decision 0105 amendment): a call it makes while the pin is live must
        // not hand scanned code the pinned array, which the scan's element accesses no longer refuse. True when a
        // parameter's type HoldsPinnedArray or is System.Array, when the receiver is an array (a System.Array instance
        // method), or when the signature cannot be read. Objects stay allowed: scanned code needs a cast
        // (CastMayYieldPinned) or a runtime call (PlaceholderSignature) to use one as an array.
        private static bool ArgumentsMayCarryPinned(byte[] image, int[] layout, int[] heaps, int row, int vector)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || row < 1 || row > counts[6]) return true;
            int type = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (type > 0 && (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0 &&
                ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type, "System", "Array")) return true;
            return SignatureMayCarryPinned(image, layout, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4), vector);
        }

        // A MethodSpec call: its generic method's parameters (an array of !!N counts, whatever N is bound to).
        private static bool SpecArgumentsMayCarryPinned(byte[] image, int[] layout, int[] heaps, int row, int vector)
        {
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return true;
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, row, spec) < 0) return true;
            int target = spec[MethodSpecifications.Target];
            // A MemberRef target is judged by its signature with arrays refused (SafeMember).
            return (target & 1) == 0 && ArgumentsMayCarryPinned(image, layout, heaps, target >> 1, vector);
        }

        private static bool SignatureMayCarryPinned(byte[] image, int[] layout, int[] heaps, int blob, int vector)
        {
            if (blob < 1 || blob >= heaps[1]) return true;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size < 1 || size > limit - next[0]) return true;
            int at = next[0], end = at + size;
            if ((image[at++] & 0x10) != 0)
            {
                if (CompressedUnsigned(image, at, end, next) < 0) return true;
                at = next[0];
            }
            int count = CompressedUnsigned(image, at, end, next);
            if (count < 0) return true;
            at = TypeEnd(image, next[0], end); // the return type
            for (int i = 0; i < count; i++)
            {
                if (at < 0) return true;
                int after = TypeEnd(image, at, end);
                if (after < 0) return true;
                int inner = at;
                while (inner < after && (image[inner] == 0x10 || image[inner] == 0x0f)) inner++; // through byrefs
                if (HoldsPinnedArray(image, inner, after, vector) || IsArrayClass(image, layout, heaps, inner, after)) return true;
                at = after;
            }
            return false;
        }

        // CLASS System.Array (TypeDef or TypeRef).
        private static bool IsArrayClass(byte[] image, int[] layout, int[] heaps, int at, int end)
        {
            if (at >= end || image[at] != 0x12) return false;
            var next = new int[1];
            int coded = CompressedUnsigned(image, at + 1, end, next);
            if (coded < 0) return true;
            var names = new int[2];
            if ((coded & 3) == 0)
            {
                if (ObjectLayouts.TypeDefinitionNames(image, heaps, layout, coded >> 2, names) < 0) return true;
                return MatchesAscii(image, heaps, (uint)names[0], "Array") && MatchesAscii(image, heaps, (uint)names[1], "System");
            }
            var type = new int[AssemblyReferences.SymbolWidth];
            if ((coded & 3) != 1 || AssemblyReferences.ReadType(image, heaps, layout, coded >> 2, type) < 0) return true;
            return MatchesAscii(image, heaps, (uint)type[2], "Array") && MatchesAscii(image, heaps, (uint)type[3], "System");
        }

        // The offset after the signature type starting at `at`, or -1.
        private static int TypeEnd(byte[] image, int at, int end)
        {
            if (at < 0 || at >= end) return -1;
            var next = new int[1];
            int element = image[at++];
            if (element >= 0x01 && element <= 0x0e || element == 0x16 || element == 0x18 || element == 0x19 || element == 0x1c)
                return at;
            if (element == 0x0f || element == 0x10 || element == 0x1d || element == 0x45) return TypeEnd(image, at, end);
            if (element == 0x11 || element == 0x12 || element == 0x13 || element == 0x1e)
                return CompressedUnsigned(image, at, end, next) < 0 ? -1 : next[0];
            if (element == 0x1f || element == 0x20)
                return CompressedUnsigned(image, at, end, next) < 0 ? -1 : TypeEnd(image, next[0], end);
            if (element == 0x15)
            {
                if (at >= end) return -1;
                if (CompressedUnsigned(image, at + 1, end, next) < 0) return -1;
                int count = CompressedUnsigned(image, next[0], end, next);
                if (count < 0) return -1;
                at = next[0];
                for (int i = 0; i < count && at >= 0; i++) at = TypeEnd(image, at, end);
                return at;
            }
            if (element == 0x14)
            {
                at = TypeEnd(image, at, end);
                if (at < 0 || CompressedUnsigned(image, at, end, next) < 0) return -1; // rank
                int sizes = CompressedUnsigned(image, next[0], end, next);
                for (int i = 0; i < sizes && sizes >= 0; i++) if (CompressedUnsigned(image, next[0], end, next) < 0) return -1;
                int bounds = sizes < 0 ? -1 : CompressedUnsigned(image, next[0], end, next);
                if (bounds < 0) return -1;
                for (int i = 0; i < bounds; i++) if (CompressedUnsigned(image, next[0], end, next) < 0) return -1; // signed, same length encoding
                return next[0];
            }
            return -1;
        }

        // The element storage an ldelem/stelem opcode accesses: a primitive vector, -1 for native int (unknown width),
        // ReferenceElements for ldelem.ref/stelem.ref (an array of references, never a pinnable primitive array), or 0
        // (typed: unknown).
        private const int ReferenceElements = -2;
        private static int StorageOfOpcode(int opcode) =>
            opcode == 0x90 || opcode == 0x91 || opcode == 0x9c ? Bytes :
            opcode == 0x92 || opcode == 0x93 || opcode == 0x9d ? Chars :
            opcode == 0x94 || opcode == 0x95 || opcode == 0x9e ? Ints :
            opcode == 0x96 || opcode == 0x9f ? Longs : opcode == 0x98 || opcode == 0xa0 ? Singles :
            opcode == 0x99 || opcode == 0xa1 ? Doubles : opcode == 0x9a || opcode == 0xa2 ? ReferenceElements :
            opcode == 0x97 ? -1 : 0;

        // System.Runtime.CompilerServices.RuntimeHelpers.InitializeArray(Array, RuntimeFieldHandle), by MemberRef.
        private static bool IsInitializeArray(byte[] image, int[] layout, int[] heaps, int row)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, row, reference) >= 0 &&
                MatchesAscii(image, heaps, (uint)reference[4], "InitializeArray") &&
                MatchesAscii(image, heaps, (uint)reference[2], "RuntimeHelpers") &&
                MatchesAscii(image, heaps, (uint)reference[3], "System.Runtime.CompilerServices");
        }

        private static bool IsInitializeArrayDefinition(byte[] image, int[] layout, int[] heaps, int row)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            int type = ObjectLayouts.Owner(image, heaps, layout, row, false);
            return first >= 0 && type > 0 &&
                MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "InitializeArray") &&
                PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type, "System.Runtime.CompilerServices", "RuntimeHelpers");
        }

        // Array provenance: a type that is (or holds, as an array of arrays) an array whose elements share the pinned
        // vector's storage, or whose element type is a type parameter (any storage). Object and class elements need a
        // cast first (CastMayYieldPinned); generic instances are scanned where their own fields are read.
        private static bool HoldsPinnedArray(byte[] image, int at, int end, int vector)
        {
            int depth = 0;
            while (at < end && (image[at] == 0x1d || image[at] == 0x1f || image[at] == 0x20))
            {
                if (image[at] == 0x1d) { depth++; at++; continue; }
                var next = new int[1];
                if (CompressedUnsigned(image, at + 1, end, next) < 0) return true; // custom modifier
                at = next[0];
            }
            if (at >= end) return true;
            if (image[at] == 0x14) return true; // a multidimensional array: unknown
            if (depth == 0) return false;
            int element = image[at];
            if (element == 0x13 || element == 0x1e) return true;
            int storage = Vector(element);
            return storage == vector || element == 0x18 || element == 0x19; // native ints share storage by width
        }

        // ldfld/ldflda/ldsfld/ldsflda of a field whose type HoldsPinnedArray; unreadable fields count as yes.
        private static bool FieldMayHoldPinned(byte[] image, int[] layout, int[] heaps, uint token, int vector)
        {
            int blob;
            int row = (int)(token & 0xffffff);
            if (token >> 24 == 0x04)
            {
                int table = AssemblyReferences.FieldTable(image, heaps, layout);
                if (table < 0 || row < 1) return true;
                var field = new int[3];
                AssemblyReferences.ReadField(image, layout, table, row, field);
                blob = field[2];
            }
            else if (token >> 24 == 0x0a)
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference, allowClosedParent: true, allowLocalParent: true) < 0)
                    return true;
                // CoreLib's EmptyArray<T>.Value (Array.Empty<T>()) always has length 0: no element access can alias it.
                if (IsEmptyArrayValue(image, layout, heaps, reference)) return false;
                blob = reference[5];
            }
            else return true;
            if (blob < 1 || blob >= heaps[1]) return true;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size < 2 || size > limit - next[0] || image[next[0]] != 0x06) return true; // FIELD
            return HoldsPinnedArray(image, next[0] + 1, next[0] + size, vector);
        }

        // `EmptyArray<T>.Value` of CoreLib's System.Array+EmptyArray`1 (a private nested type), by a MemberRef on a generic instance of its TypeDef.
        private static bool IsEmptyArrayValue(byte[] image, int[] layout, int[] heaps, int[] reference)
        {
            int blob = reference[AssemblyReferences.GenericParent];
            if (blob < 1 || blob >= heaps[1] || !MatchesAscii(image, heaps, (uint)reference[4], "Value")) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int at = next[0];
            if (size < 3 || size > limit - at || image[at] != 0x15 || image[at + 1] != 0x12) return false;
            int coded = CompressedUnsigned(image, at + 2, at + size, next);
            if (coded < 0 || (coded & 3) != 0) return false;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, coded >> 2, "", "EmptyArray`1", nested: true))
                return false;
            int enclosing = NestedTypes.Enclosing(image, heaps, layout, counts, coded >> 2);
            return enclosing > 0 && ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, enclosing, "System", "Array");
        }

        // castclass/isinst/unbox.any to a type that HoldsPinnedArray, to System.Array, or (in a non-strict scan) to a
        // type parameter, which could be bound to an array type.
        private static bool CastMayYieldPinned(byte[] image, int[] layout, int[] heaps, uint token, int vector, bool strict)
        {
            int row = (int)(token & 0xffffff);
            if (token >> 24 == 0x1b)
            {
                int blob = AssemblyReferences.TypeSpecBlob(image, heaps, layout, row);
                if (blob < 1 || blob >= heaps[1]) return true;
                var next = new int[1];
                int limit = heaps[0] + heaps[1];
                int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
                if (size < 1 || size > limit - next[0]) return true;
                int at = next[0];
                if (image[at] == 0x13 || image[at] == 0x1e) return !strict;
                return HoldsPinnedArray(image, at, at + size, vector);
            }
            var names = new int[2];
            if (token >> 24 == 0x02)
            {
                if (ObjectLayouts.TypeDefinitionNames(image, heaps, layout, row, names) < 0) return true;
                return MatchesAscii(image, heaps, (uint)names[0], "Array") && MatchesAscii(image, heaps, (uint)names[1], "System");
            }
            if (token >> 24 == 0x01)
            {
                var type = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadType(image, heaps, layout, row, type) < 0) return true;
                return MatchesAscii(image, heaps, (uint)type[2], "Array") && MatchesAscii(image, heaps, (uint)type[3], "System");
            }
            return true;
        }

        // Decision 0105 amendment (#232): a MemberRef whose parent is an instance of a generic TypeDef of this image
        // (CoreLib's ReadOnlySpan<byte>.Slice, List<T>.get_Count): the MethodDef of that TypeDef with the same name and
        // signature, or 0. bound[0] is 1 when the instance's arguments keep the scan strict (primitives, SIMD vectors, a
        // strict scan's type parameters) and 0 for classes or a non-strict scan's parameters; anything else is 0 (unknown).
        private static int ResolveLocalMember(byte[] image, int[] layout, int[] heaps, int row, bool strict, int[] bound,
            bool slot = false)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference, allowClosedParent: true) < 0) return 0;
            int blob = reference[AssemblyReferences.GenericParent];
            if (blob < 1 || blob >= heaps[1]) return 0;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size < 4 || size > limit - next[0]) return 0;
            int at = next[0], end = at + size;
            if (image[at] != 0x15 || image[at + 1] != 0x11 && image[at + 1] != 0x12) return 0;
            int coded = CompressedUnsigned(image, at + 2, end, next);
            if (coded < 0 || (coded & 3) != 0) return 0; // a TypeDef of this image
            int count = CompressedUnsigned(image, next[0], end, next);
            if (count < 1) return 0;
            bool argumentsStrict = true;
            var cursor = new int[] { next[0] };
            for (int i = 0; i < count; i++)
            {
                int element = image[cursor[0]];
                if (element >= 0x02 && element <= 0x0d || element == 0x18 || element == 0x19) { cursor[0]++; continue; }
                if (element == 0x1e || element == 0x13)
                {
                    cursor[0]++;
                    if (!Skip(image, cursor, end)) return 0;
                    argumentsStrict &= strict;
                    continue;
                }
                if (element == 0x1c || element == 0x0e) { cursor[0]++; argumentsStrict = false; continue; }
                if (element == 0x11 || element == 0x12)
                {
                    if (CompressedUnsigned(image, cursor[0] + 1, end, next) < 0) return 0;
                    cursor[0] = next[0];
                    argumentsStrict = false;
                    continue;
                }
                if (element != 0x15 || !SafeType(image, layout, heaps, cursor, end)) return 0; // SIMD vectors only
            }
            if (cursor[0] != end) return 0;
            var range = new int[2];
            if (VirtualSlotMetadata.ReadMethodRange(image, heaps, layout, coded >> 2, range) < 0) return 0;
            for (int method = range[0]; method < range[1]; method++)
            {
                if (!AssemblyReferences.SameString(image, heaps, MethodDefinitions.ReadColumn(image, layout, method, 3),
                        image, heaps, reference[4]) ||
                    !SameBlob(image, heaps, MethodDefinitions.ReadColumn(image, layout, method, 4), reference[5])) continue;
                // A direct call needs a body; a callvirt (`slot`) names the virtual slot, whose overrides VirtualTargets finds.
                if (!slot && MethodDefinitions.ReadColumn(image, layout, method, 0) == 0) return 0; // abstract or runtime-provided
                bound[0] = argumentsStrict ? 1 : 0;
                return method;
            }
            return 0;
        }

        private static bool SameBlob(byte[] image, int[] heaps, int left, int right)
        {
            if (left == right) return true;
            if (left < 1 || right < 1 || left >= heaps[1] || right >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + left, limit, next);
            int leftAt = next[0];
            if (CompressedUnsigned(image, heaps[0] + right, limit, next) != size || size < 0 ||
                size > limit - leftAt || size > limit - next[0]) return false;
            for (int i = 0; i < size; i++) if (image[leftAt + i] != image[next[0] + i]) return false;
            return true;
        }

        // The `constrained.` type is a primitive, a SIMD vector of primitives, or (inside a scanned callee, depth > 0)
        // a method type parameter bound by the checked instantiation that reached it: a value type whose methods are
        // CoreLib's own.
        private static bool ConstrainedToChecked(byte[] image, int[] layout, int[] heaps, uint token, bool strict)
        {
            if (token >> 24 != 0x1b) return false;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return false;
            int row = (int)(token & 0xffffff);
            if (row < 1 || row > counts[27]) return false;
            int table = MetadataTableRows.TableStart(heaps, layout, counts, 27);
            if (table < 0) return false;
            uint at = (uint)(table + (row - 1) * layout[3]);
            int blob = layout[3] == 2 ? (int)U16(image, at) : unchecked((int)U32(image, at));
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size < 1 || size > limit - next[0]) return false;
            int start = next[0], end = start + size;
            if (image[start] == 0x1e) return strict;
            if (image[start] == 0x13) return false;
            var cursor = new int[] { start };
            return (image[start] >= 0x02 && image[start] <= 0x0d || image[start] == 0x15) &&
                SafeType(image, layout, heaps, cursor, end) && cursor[0] == end;
        }

        // Decision 0105 amendment (#232): a callvirt of MethodDef `row` is alias-free when every body it can run in the
        // bundle's closed world is (VirtualTargets); unknown targets fail the proof.
        private static bool SafeVirtual(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int row, int vector, int depth, int[] visited, bool strict)
        {
            var targets = new int[64];
            int count = VirtualTargets.Find(bundle, image, layout, heaps, owner, row, targets);
            if (count < 0) return false;
            for (int i = 0; i < count; i++)
                if (!SafeDefinition(bundle, image, layout, heaps, owner, targets[i], vector, depth, visited, strict)) return false;
            return true;
        }

        // Two CoreLib classes whose members are not scanned, because they never read or write an array a caller pinned:
        //   - System.Threading.Monitor (lock statements) takes or releases a lock on an object. Its QCall plumbing passes
        //     the object's address through Unsafe.AsPointer, which the scan would have to reject.
        //   - System.SR formats exception messages from the runtime's resources (this compiler folds its lookups to the
        //     neutral strings, #304). Its resource reader only reads its own data.
        //   - Object.GetType() reads the receiver's type only.
        //   - System.Type's queries (==, !=, IsValueType, GetEnumUnderlyingType, ...: members whose signature carries only
        //     primitives, structs and Type itself) read type metadata. Their Type subclass overrides run CoreLib's
        //     reflection code unless another bundle image derives from Type (VirtualTargets.ClosedHierarchy), which keeps
        //     them scanned. Members taking objects or arrays (InvokeMember's arguments) stay scanned too.
        private static bool IsOpaqueSafeMember(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int row)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            int type = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (first < 0 || type < 1 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return false;
            if (ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type, "System.Threading", "Monitor") ||
                ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type, "System", "SR")) return true;
            // Object.GetType() reads the receiver's type (its method table), never its elements.
            if (ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type, "System", "Object") &&
                MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "GetType")) return true;
            return ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type, "System", "Type") &&
                TypeQuerySignature(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4), type) &&
                VirtualTargets.ClosedHierarchy(bundle, image, layout, heaps, owner, type);
        }

        // A signature whose return and parameters are primitives, strings, structs (no generic instance) or the class `type`.
        private static bool TypeQuerySignature(byte[] image, int[] heaps, int blob, int type)
        {
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size < 1 || size > limit - next[0]) return false;
            int at = next[0], end = at + size;
            if ((image[at++] & 0x10) != 0) return false; // generic methods are not queries
            int count = CompressedUnsigned(image, at, end, next);
            if (count < 0) return false;
            at = next[0];
            for (int i = 0; i <= count; i++)
            {
                if (at >= end) return false;
                int element = image[at++];
                if (element >= 0x01 && element <= 0x0e || element == 0x18 || element == 0x19) continue;
                if (element != 0x11 && element != 0x12) return false;
                int coded = CompressedUnsigned(image, at, end, next);
                if (coded < 0 || element == 0x12 && coded != type << 2) return false;
                at = next[0];
            }
            return at == end;
        }

        // A placeholder can reach array elements only if it is handed an array or an object to turn into a ref
        // (GetArrayDataReference(T[]), RuntimeHelpers.GetRawData(object)). Refs, pointers and values it receives were
        // made by code the scan saw, where `ldelema` and every array-to-ref conversion already fail the proof, so
        // Unsafe.Add, As<TFrom, TTo>(ref), SkipInit and the vector intrinsics pass. Any array, object or class in its
        // signature (return included) fails.
        private static bool PlaceholderSignature(byte[] image, int[] heaps, int blob)
        {
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size < 1 || size > limit - next[0]) return false;
            int at = next[0], end = at + size;
            int convention = image[at++];
            if ((convention & 0x10) != 0)
            {
                if (CompressedUnsigned(image, at, end, next) < 0) return false;
                at = next[0];
            }
            int count = CompressedUnsigned(image, at, end, next);
            if (count < 0) return false;
            var cursor = new int[] { next[0] };
            for (int i = 0; i <= count; i++)
                if (!PlaceholderType(image, cursor, end)) return false;
            return cursor[0] == end;
        }

        private static bool PlaceholderType(byte[] image, int[] cursor, int end)
        {
            if (cursor[0] >= end) return false;
            int element = image[cursor[0]++];
            var next = new int[1];
            if (element >= 0x01 && element <= 0x0e || element == 0x18 || element == 0x19) return true;
            // pointer, byref; an array (SZARRAY) in scanned code is never the pinned one (array provenance)
            if (element == 0x0f || element == 0x10 || element == 0x1d) return PlaceholderType(image, cursor, end);
            if (element == 0x11 || element == 0x13 || element == 0x1e || element == 0x1f || element == 0x20)
            {
                if (CompressedUnsigned(image, cursor[0], end, next) < 0) return false;
                cursor[0] = next[0];
                return element < 0x1f || PlaceholderType(image, cursor, end); // a custom modifier precedes a type
            }
            if (element != 0x15 || cursor[0] >= end || image[cursor[0]++] != 0x11) return false; // a generic struct only
            if (CompressedUnsigned(image, cursor[0], end, next) < 0) return false;
            int arguments = CompressedUnsigned(image, next[0], end, next);
            if (arguments < 1) return false;
            cursor[0] = next[0];
            for (int i = 0; i < arguments; i++)
                if (!PlaceholderType(image, cursor, end)) return false;
            return true;
        }

        // A CoreLib InternalCall (an FCall such as MethodTable.GetPrimitiveCorElementType or Buffer's
        // BulkMoveWithWriteBarrierInternal) is runtime code that sees only what it is passed. Like an intrinsic
        // placeholder (PlaceholderSignature), it may take refs, pointers and values made by scanned code, but no array,
        // object or class; and its receiver cannot be an array (none, a struct's address, or the object a constructor creates). Other instance calls on classes
        // (Array.GetValue's array receiver) stay unknown.
        private static bool SafeRuntimeCall(byte[] image, int[] layout, int[] heaps, int row)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, row, 1) & 0x1000) == 0 ||
                !PlaceholderSignature(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4))) return false;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return false;
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) != 0) return true; // static
            // A runtime constructor (String(char*)) receives the object being created, never an existing array.
            if (ObjectLayouts.IsConstructor(image, heaps, layout, row)) return true;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            int extends = owner > 0 ? ObjectLayouts.TypeDefinitionBase(image, heaps, layout, owner) : -1;
            return extends > 0 && (extends & 3) == 0 &&
                ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, extends >> 2, "System", "ValueType");
        }

        // A MethodDef in this image: its raw IL must be alias-free too (recursively).
        // strict: every method type parameter in scope is bound to a primitive or a SIMD vector of primitives, so a
        // `constrained.` call on one runs CoreLib's own value-type code (ConstrainedToChecked). A body is visited once
        // per strictness; a strict pass does not stand for a non-strict one.
        private static bool SafeDefinition(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int row, int vector, int depth, int[] visited, bool strict)
        {
            if (depth >= MaxDepth) return false;
            int key = strict ? row : row | 0x40000000;
            for (int i = 1; i <= visited[0]; i++) if (visited[i] == key) return true;
            if (visited[0] + 1 >= visited.Length) return false;
            visited[++visited[0]] = key;
            // A direct call runs exactly this body, whose IL is scanned, so class parameters are fine.
            // Its signature needs no check: every array it receives can only be reached through the
            // instructions and calls scanned below.
            if (IsOpaqueSafeMember(bundle, image, layout, heaps, owner, row)) return true;
            var body = new int[6];
            uint rva = unchecked((uint)MethodDefinitions.ReadColumn(image, layout, row, 0));
            // A P/Invoke has no IL. Native code receives only what its signature passes; with no
            // array, byref, object or generic instance parameter (SafeSignature), it can reach the
            // pinned data only through a pointer the caller passes, which is the pinned copy, and
            // the unpin copies that back. So it cannot alias the array behind the pin (#275).
            // Array provenance (decision 0105 amendment): refs and arrays a scanned caller passes are never the pinned
            // array, and the compiled method's own arguments are checked (ArgumentsMayCarryPinned), so a P/Invoke is
            // judged like a runtime call: no object or class it could reach the pinned array through.
            if (rva == 0)
                return (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x2000) != 0 && // PinvokeImpl
                    PlaceholderSignature(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4)) ||
                    SafeRuntimeCall(image, layout, heaps, row);
            if (MethodBodies.Read(image, rva, body) != 0) return false;
            // An intrinsic placeholder's IL is not its meaning (MemoryMarshal.GetArrayDataReference forwards to itself, yet
            // turns an array into a ref to its elements). It is judged by its signature (PlaceholderSignature).
            if (IntrinsicPlaceholders.IsPlaceholderBody(image, layout, heaps, row))
                return PlaceholderSignature(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4));
            return SafeIl(bundle, image, layout, heaps, owner, body[0], body[1], vector, depth + 1, visited, strict);
        }

        // Scans raw IL opcodes. Unknown or unsafe instructions fail the proof.
        private static bool SafeIl(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int start, int length, int vector, int depth, int[] visited, bool strict)
        {
            int[] pointerSpans = PointerSpanLocals(image, layout, heaps, start, length);
            if (pointerSpans == null) return false;
            // last and last2: the starts of the one and two instructions before the current one.
            int pc = 0, current = -1, last = -1, last2 = -1, last3 = -1;
            // The pc after a `constrained.` prefix whose type is a checked value (ConstrainedToChecked), or -1.
            int constrainedCall = -1;
            while (pc < length)
            {
                last3 = last2;
                last2 = last;
                last = current;
                current = pc;
                int op = image[start + pc++];
                if (op == 0xfe)
                {
                    if (pc >= length) return false;
                    int extended = image[start + pc++];
                    // ldftn/ldvirtftn hand out code; calli is checked below; cpblk/initblk are pointer-only.
                    if (extended == 0x06 || extended == 0x07) return false;
                    if (extended == 0x16 && pc + 4 <= length &&
                        ConstrainedToChecked(image, layout, heaps, U32(image, (uint)(start + pc)), strict)) constrainedCall = pc + 4;
                    pc += ExtendedOperand(extended);
                    continue;
                }
                if (op >= 0x8f && op <= 0xa4)
                {
                    // ldelema, ldelem.*, stelem.*, ldelem/stelem with tokens. Array provenance (decision 0105
                    // amendment): an array in scanned code is fresh or another array, never the pinned one, because
                    // every way the pinned array could enter is refused (FieldMayHoldPinned, CastMayYieldPinned, and
                    // the compiled method's arguments, ArgumentsMayCarryPinned).
                    if (op == 0x8f || op == 0xa3 || op == 0xa4) pc += 4;
                    continue;
                }
                if ((op == 0x7b || op == 0x7c || op == 0x7e || op == 0x7f) && pc + 4 <= length)
                {
                    // ldfld, ldflda, ldsfld, ldsflda: a field could hold the pinned array.
                    if (FieldMayHoldPinned(image, layout, heaps, U32(image, (uint)(start + pc)), vector)) return false;
                    pc += 4;
                    continue;
                }
                if ((op == 0x74 || op == 0x75 || op == 0xa5) && pc + 4 <= length)
                {
                    // castclass, isinst, unbox.any: an object could be the pinned array.
                    if (CastMayYieldPinned(image, layout, heaps, U32(image, (uint)(start + pc)), vector, strict)) return false;
                    pc += 4;
                    continue;
                }
                if (op == 0x29) return false; // calli
                if (op == 0x6f)
                {
                    // callvirt: a MethodDef's closed-world targets (VirtualTargets); any other token is unknown code.
                    if (pc + 4 > length) return false;
                    uint virtualToken = U32(image, (uint)(start + pc));
                    pc += 4;
                    // `constrained. T callvirt` on a checked value type T runs T's own CoreLib method, like a direct
                    // MemberRef call: its signature decides, as SafeMember does.
                    if (virtualToken >> 24 == 0x0a && current == constrainedCall)
                    {
                        if (!SafeMember(image, layout, heaps, (int)(virtualToken & 0xffffff), vector, true)) return false;
                        continue;
                    }
                    if (virtualToken >> 24 == 0x0a && IsStringMember(image, layout, heaps, (int)(virtualToken & 0xffffff)))
                    {
                        // System.String is sealed: a callvirt of its member runs String's own code, judged by signature
                        // like any platform call (string's Length and indexer from another assembly).
                        if (!SafeMember(image, layout, heaps, (int)(virtualToken & 0xffffff), vector, true)) return false;
                        continue;
                    }
                    if (virtualToken >> 24 == 0x0a)
                    {
                        // A member of CoreLib's own generic type instance: its closed-world targets (VirtualTargets).
                        var bound = new int[1];
                        int local = ResolveLocalMember(image, layout, heaps, (int)(virtualToken & 0xffffff), strict, bound, true);
                        if (local <= 0 ||
                            !SafeVirtual(bundle, image, layout, heaps, owner, local, vector, depth, visited, bound[0] != 0))
                            return false;
                        continue;
                    }
                    if (virtualToken >> 24 != 0x06 ||
                        !SafeVirtual(bundle, image, layout, heaps, owner, (int)(virtualToken & 0xffffff), vector, depth, visited, strict))
                        return false;
                    continue;
                }
                if (op == 0x28 || op == 0x73)
                {
                    if (pc + 4 > length) return false;
                    uint token = U32(image, (uint)(start + pc));
                    pc += 4;
                    int table = (int)(token >> 24), row = (int)(token & 0xffffff);
                    if (table == 0x06)
                    {
                        // CoreLib's own `newarr; dup; ldtoken F; call RuntimeHelpers.InitializeArray`: the fresh array.
                        if (op == 0x28 && last3 >= 0 && image[start + last3] == 0x8d && image[start + last2] == 0x25 &&
                            image[start + last] == 0xd0 && IsInitializeArrayDefinition(image, layout, heaps, row)) continue;
                        if (!SafeDefinition(bundle, image, layout, heaps, owner, row, vector, depth, visited, strict)) return false;
                    }
                    else if (table == 0x0a)
                    {
                        // A span over native memory never views an array: its constructor, and
                        // Fill(constant)/Clear() through `ldloca S` of a local only ever assigned one.
                        int spanMember = PointerSpanMember(image, layout, heaps, row);
                        if ((spanMember == 1 || spanMember == 4) && op == 0x73) continue;
                        // GetPinnableReference of a native span yields its pointer; no array is read.
                        if (spanMember > 1 && spanMember != 4 && op == 0x28)
                        {
                            int receiver = spanMember == 2 ? last2 : last;
                            if (spanMember == 2 && (last < 0 || !IsConstant(image, start + last))) return false;
                            int span = AddressedLocal(image, receiver < 0 ? -1 : start + receiver);
                            if (span < 0 || span >= pointerSpans.Length || pointerSpans[span] != 1) return false;
                            continue;
                        }
                        // `newarr; dup; ldtoken F; call RuntimeHelpers.InitializeArray`: fills the array just allocated.
                        if (op == 0x28 && last3 >= 0 && image[start + last3] == 0x8d && image[start + last2] == 0x25 &&
                            image[start + last] == 0xd0 && IsInitializeArray(image, layout, heaps, row)) continue;
                        // A member of CoreLib's own generic type instance (ReadOnlySpan<byte>.Slice): scan its IL. A
                        // `constrained.` call on a checked value (a static abstract ISimdVector member) keeps its signature.
                        var bound = new int[1];
                        int local = current == constrainedCall ? 0 : ResolveLocalMember(image, layout, heaps, row, strict, bound);
                        if (local > 0)
                        {
                            if (!SafeDefinition(bundle, image, layout, heaps, owner, local, vector, depth, visited, bound[0] != 0))
                                return false;
                            continue;
                        }
                        if (!SafeMember(image, layout, heaps, row, vector, true)) return false;
                    }
                    else if (table == 0x2b)
                    {
                        if (!SafeMethodSpec(bundle, image, layout, heaps, owner, row, vector, depth, visited, strict)) return false;
                    }
                    else return false;
                    continue;
                }
                int operand = Operand(op);
                if (operand < 0)
                {
                    if (op != 0x45) return false;
                    if (pc + 4 > length) return false;
                    int targets = (int)U32(image, (uint)(start + pc));
                    pc += 4 + 4 * targets;
                    continue;
                }
                pc += operand;
            }
            return pc == length;
        }

        // Per local of a method body: 1 when every store to it is `newobj (ReadOnly)Span<T>::.ctor(void*, int32);
        // stloc`, 2 when some other store reaches it, 0 when it is never stored. null on malformed IL.
        private static int[] PointerSpanLocals(byte[] image, int[] layout, int[] heaps, int start, int length)
        {
            var kinds = new int[65536];
            int pc = 0, previous = -1;
            while (pc < length)
            {
                int at = pc, op = image[start + pc++];
                int stored = op >= 0x0a && op <= 0x0d ? op - 0x0a : op == 0x13 && pc < length ? image[start + pc] : -1;
                if (op == 0xfe)
                {
                    if (pc >= length) return null;
                    int extended = image[start + pc++];
                    if (extended == 0x0e && pc + 2 <= length) stored = (int)U16(image, (uint)(start + pc));
                    pc += ExtendedOperand(extended);
                }
                else
                {
                    int operand = Operand(op);
                    if (operand < 0)
                    {
                        if (pc + 4 > length) return null;
                        pc += 4 + 4 * (int)U32(image, (uint)(start + pc));
                    }
                    else pc += operand;
                }
                if (stored >= 0)
                {
                    bool pointer = previous >= 0 && image[start + previous] == 0x73 &&
                        U32(image, (uint)(start + previous + 1)) >> 24 == 0x0a &&
                        PointerSpanKind(image, layout, heaps, (int)(U32(image, (uint)(start + previous + 1)) & 0xffffff));
                    kinds[stored] = pointer && kinds[stored] != 2 ? 1 : 2;
                }
                previous = at;
            }
            return pc == length ? kinds : null;
        }

        // A span constructor over a native pointer (Span or ReadOnlySpan).
        private static bool PointerSpanKind(byte[] image, int[] layout, int[] heaps, int row)
        {
            int member = PointerSpanMember(image, layout, heaps, row);
            return member == 1 || member == 4;
        }

        // The local of `ldloca.s n` or `ldloca n` at `at`, or -1.
        private static int AddressedLocal(byte[] image, int at)
        {
            if (at < 0) return -1;
            if (image[at] == 0x12) return image[at + 1];
            if (image[at] == 0xfe && image[at + 1] == 0x0d) return (int)U16(image, (uint)(at + 2));
            return -1;
        }

        // ldc.i4.m1 .. ldc.i4.8, ldc.i4.s, ldc.i4, ldc.i8, ldc.r4 or ldc.r8 at `at`.
        private static bool IsConstant(byte[] image, int at) => at >= 0 && image[at] >= 0x15 && image[at] <= 0x23;

        // 1 for Span<T>::.ctor(void*, int32), 2 for Span<T>::Fill(!0), 3 for Span<T>::Clear(),
        // 4 for ReadOnlySpan<T>::.ctor(void*, int32) and 5 for GetPinnableReference() of either,
        // with T a primitive; otherwise 0.
        // The primitive T of a Span<T> MemberRef recognized by PointerSpanMember.
        internal static int PointerSpanLane(byte[] image, int[] layout, int[] heaps, int row)
        {
            int parent = AssemblyReferences.MemberParent(image, heaps, layout, row);
            int blob = AssemblyReferences.TypeSpecBlob(image, heaps, layout, parent >> 3);
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, heaps[0] + heaps[1], next);
            return image[next[0] + size - 1];
        }

        internal static int PointerSpanMember(byte[] image, int[] layout, int[] heaps, int row)
        {
            int parent = AssemblyReferences.MemberParent(image, heaps, layout, row);
            if (parent < 0 || (parent & 7) != 4) return 0; // MemberRefParent tag 4: TypeSpec
            int blob = AssemblyReferences.TypeSpecBlob(image, heaps, layout, parent >> 3);
            if (blob <= 0) return 0;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int at = next[0];
            if (size < 5 || size > limit - at || image[at] != 0x15 || image[at + 1] != 0x11) return 0;
            int coded = CompressedUnsigned(image, at + 2, at + size, next);
            if (coded < 0 || next[0] + 2 != at + size || image[next[0]] != 1) return 0;
            int lane = image[next[0] + 1];
            if (lane < 0x02 || lane > 0x0d) return 0;
            bool readOnly;
            if ((coded & 3) == 0)
            {
                // Inside CoreLib the span types are TypeDefs.
                readOnly = SpanMetadata.IsDefinition(image, layout, heaps, coded);
                if (!readOnly && !SpanMetadata.IsDefinition(image, layout, heaps, coded, writable: true)) return 0;
            }
            else
            {
                var type = new int[AssemblyReferences.SymbolWidth];
                if ((coded & 3) != 1 || AssemblyReferences.ReadType(image, heaps, layout, coded >> 2, type) < 0 ||
                    !MatchesAscii(image, heaps, (uint)type[3], "System")) return 0;
                readOnly = MatchesAscii(image, heaps, (uint)type[2], "ReadOnlySpan`1");
                if (!readOnly && !MatchesAscii(image, heaps, (uint)type[2], "Span`1")) return 0;
            }
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference, allowClosedParent: true) < 0) return 0;
            uint name = (uint)reference[4];
            int signature = reference[5];
            if (signature < 1 || signature + 6 > heaps[1]) return 0;
            uint s = (uint)(heaps[0] + signature);
            // instance void .ctor(void*, int32): 06 20 02 01 0f 01 08
            if (MatchesAscii(image, heaps, name, ".ctor"))
                return image[s] == 6 && U32(image, s + 1) == 0x0f010220 && U16(image, s + 5) == 0x0801
                    ? readOnly ? 4 : 1 : 0;
            // instance !0& GetPinnableReference() (ReadOnlySpan adds modreq(InAttribute) to the return)
            if (MatchesAscii(image, heaps, name, "GetPinnableReference"))
                return image[s + 1] == 0x20 && image[s + 2] == 0 ? 5 : 0;
            if (readOnly) return 0;
            // instance void Fill(!0): 05 20 01 01 13 00
            if (MatchesAscii(image, heaps, name, "Fill"))
                return image[s] == 5 && U32(image, s + 1) == 0x13010120 && image[s + 5] == 0 ? 2 : 0;
            // instance void Clear(): 03 20 00 01
            if (MatchesAscii(image, heaps, name, "Clear"))
                return image[s] == 3 && image[s + 1] == 0x20 && image[s + 2] == 0 && image[s + 3] == 1 ? 3 : 0;
            return 0;
        }

        // Operand size of a one-byte opcode (ECMA-335 III); -1 for switch.
        internal static int Operand(int op)
        {
            if (op == 0x45) return -1;
            if (op == 0x0e || op == 0x0f || op == 0x10 || op == 0x11 || op == 0x12 || op == 0x13 ||
                op == 0x1f || (op >= 0x2b && op <= 0x37) || op == 0xde) return 1;
            if (op == 0x20 || op == 0x22 || op == 0x27 || op == 0x28 || op == 0x29 || (op >= 0x38 && op <= 0x44) ||
                op == 0x6f || op == 0x70 || op == 0x71 || op == 0x72 || op == 0x73 || op == 0x74 || op == 0x75 ||
                op == 0x79 || (op >= 0x7b && op <= 0x81) || op == 0x8c || op == 0x8d || op == 0x8f ||
                op == 0xa3 || op == 0xa4 || op == 0xa5 || op == 0xc2 || op == 0xc6 || op == 0xd0 || op == 0xdd) return 4;
            if (op == 0x21 || op == 0x23) return 8;
            return 0;
        }

        internal static int ExtendedOperand(int op) =>
            op == 0x09 || op == 0x0a || op == 0x0b || op == 0x0c || op == 0x0d || op == 0x0e ? 2 :
            op == 0x12 ? 1 : op == 0x06 || op == 0x07 || op == 0x15 || op == 0x16 || op == 0x1c || op == 0x1d ? 4 : 0;

        private static bool SafeMember(byte[] image, int[] layout, int[] heaps, int row, int vector, bool arrays = false)
        {
            // GC.Collect/WaitForPendingFinalizers/KeepAlive never read or write array elements.
            if (GarbageCollectorMembers.Identify(image, heaps, layout, row) != 0) return true;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference, allowClosedParent: true) < 0) return false;
            // A member of a closed generic type (such as CoreLib's ISimdVector<!!0, byte> static abstract members, called
            // through `constrained.`) may name the type's parameters (VAR) in its signature. Each one is an argument of
            // the parent TypeSpec, so the signature is safe when those arguments are.
            bool variables = reference[AssemblyReferences.GenericParent] > 0 &&
                SafeInstantiation(image, layout, heaps, reference[AssemblyReferences.GenericParent]);
            return SafeSignature(image, layout, heaps, reference[5], variables, arrays);
        }

        // A GENERICINST TypeSpec blob whose arguments are all safe types (no VAR of an enclosing type).
        private static bool SafeInstantiation(byte[] image, int[] layout, int[] heaps, int blob)
        {
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size < 3 || size > limit - next[0]) return false;
            int at = next[0], end = at + size;
            if (image[at] != 0x15 || image[at + 1] != 0x11 && image[at + 1] != 0x12) return false;
            if (CompressedUnsigned(image, at + 2, end, next) < 0) return false; // the generic definition
            int count = CompressedUnsigned(image, next[0], end, next);
            if (count < 1) return false;
            var cursor = new int[] { next[0] };
            for (int i = 0; i < count; i++)
                if (!SafeType(image, layout, heaps, cursor, end)) return false;
            return cursor[0] == end;
        }

        // The instantiation's arguments decide what the target may see (any type is allowed; strictness differs):
        //   - a primitive, a SIMD vector of primitives, or a strict caller's !!N or !N keeps the target strict;
        //   - object, a non-generic class or struct, or a non-strict caller's !!N, makes a scanned target non-strict (it cannot
        //     reach an array through such a T except by instructions and calls the scan sees);
        //   - anything else (an array, a span or another generic instance) is unknown.
        // A MemberRef target is judged by its signature, so it needs strict arguments.
        private static bool SafeMethodSpec(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int row,
            int vector, int depth, int[] visited, bool strict)
        {
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return false;
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, row, spec) < 0) return false;
            var cursor = new int[1];
            var next = new int[1];
            bool argumentsStrict = true;
            int end = spec[MethodSpecifications.End];
            for (int at = spec[MethodSpecifications.Arguments]; at < end;)
            {
                int element = image[at];
                if (element >= 0x02 && element <= 0x0d || element == 0x18 || element == 0x19) { at++; continue; } // primitives, nint/nuint
                if (element == 0x1e || element == 0x13) // !!N, or !N of the scanned generic type's instance
                {
                    cursor[0] = at + 1;
                    if (!Skip(image, cursor, end)) return false;
                    argumentsStrict &= strict;
                    at = cursor[0];
                    continue;
                }
                if (element == 0x1c || element == 0x0e) { argumentsStrict = false; at++; continue; } // object, string
                if (element == 0x11 || element == 0x12)
                {
                    if (CompressedUnsigned(image, at + 1, end, next) < 0) return false;
                    argumentsStrict = false;
                    at = next[0];
                    continue;
                }
                cursor[0] = at;
                if (element == 0x15 && SafeType(image, layout, heaps, cursor, end)) { at = cursor[0]; continue; } // SIMD
                // Any other type (an array, a span, another generic instance): the scanned target is non-strict, so it
                // can neither cast a value of it to an array (CastMayYieldPinned) nor make a constrained call on it.
                at = TypeEnd(image, at, end);
                if (at < 0) return false;
                argumentsStrict = false;
            }
            int target = spec[MethodSpecifications.Target];
            // A generic method of this module: its IL is scanned like any other.
            if ((target & 1) == 0)
                return SafeDefinition(bundle, image, layout, heaps, owner, target >> 1, vector, depth, visited, argumentsStrict);
            return argumentsStrict && SafeMember(image, layout, heaps, target >> 1, vector, depth > 0);
        }

        // A platform method signature whose parameters and return carry no array, byref, object or
        // generic instance (such as Span<T>) cannot hand the callee a managed view of an array. The
        // one generic instance accepted is a SIMD vector of a primitive (Vector64/128/256/512<T>,
        // Vector<T>): a value of lanes that holds no reference.
        private static bool SafeSignature(byte[] image, int[] layout, int[] heaps, int blob, bool variables = false, bool arrays = false)
        {
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size < 1 || size > limit - next[0]) return false;
            int at = next[0], end = at + size;
            int convention = image[at++];
            if ((convention & 0x10) != 0)
            {
                CompressedUnsigned(image, at, end, next); // generic parameter count
                at = next[0];
            }
            int count = CompressedUnsigned(image, at, end, next);
            if (count < 0) return false;
            var cursor = new int[] { next[0] };
            for (int i = 0; i <= count; i++) // the return type, then each parameter
                if (!SafeType(image, layout, heaps, cursor, end, variables, arrays)) return false;
            return cursor[0] == end;
        }

        // variables: VAR (a type parameter of the member's closed parent) is safe, as SafeMember proved its arguments.
        private static bool SafeType(byte[] image, int[] layout, int[] heaps, int[] cursor, int end, bool variables = false,
            bool arrays = false)
        {
            if (cursor[0] >= end) return false;
            int element = image[cursor[0]++];
            // In scanned callees an array is never the pinned one (array provenance), so a platform member may take it.
            if (arrays && element == 0x1d) return SafeType(image, layout, heaps, cursor, end, variables, arrays);
            if (element >= 0x01 && element <= 0x0e || element == 0x18 || element == 0x19 || element == 0x1e && Skip(image, cursor, end) ||
                variables && element == 0x13 && Skip(image, cursor, end))
                return true;
            if (element == 0x0f) return SafeType(image, layout, heaps, cursor, end, variables, arrays); // pointer
            var next = new int[1];
            if (element == 0x11)
            {
                if (CompressedUnsigned(image, cursor[0], end, next) < 0) return false;
                cursor[0] = next[0];
                return true;
            }
            if (element != 0x15 || cursor[0] >= end || image[cursor[0]++] != 0x11) return false;
            int coded = CompressedUnsigned(image, cursor[0], end, next);
            if (coded < 0 || !IsSimdVector(image, layout, heaps, coded)) return false;
            if (CompressedUnsigned(image, next[0], end, next) != 1 || next[0] >= end) return false;
            cursor[0] = next[0];
            int lane = image[cursor[0]];
            if (lane == 0x1e) { cursor[0]++; return Skip(image, cursor, end); } // Vector512<!!0>
            if (lane == 0x13) { cursor[0]++; return Skip(image, cursor, end); } // Vector512<!0>
            if (lane < 0x02 || lane > 0x0d && lane != 0x18 && lane != 0x19) return false;
            cursor[0]++;
            return true;
        }

        // A TypeRef (or, in CoreLib, a TypeDef) to System.Runtime.Intrinsics.Vector64/128/256/512`1 or System.Numerics.Vector`1.
        // A method instantiation of such a member is separately limited to primitive arguments.
        private static bool IsSimdVector(byte[] image, int[] layout, int[] heaps, int coded)
        {
            uint name, space;
            if ((coded & 3) == 1)
            {
                var type = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadType(image, heaps, layout, coded >> 2, type) < 0) return false;
                name = (uint)type[2];
                space = (uint)type[3];
            }
            else if ((coded & 3) == 0)
            {
                // CoreLib's own code names the vector types by TypeDef (Ascii.WidenAsciiToUtf16's Vector512<byte>).
                var counts = new int[45];
                var names = new int[2];
                if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                    !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                    ObjectLayouts.TypeDefinitionNames(image, heaps, layout, coded >> 2, names) < 0) return false;
                name = (uint)names[0];
                space = (uint)names[1];
            }
            else return false;
            if (MatchesAscii(image, heaps, space, "System.Numerics")) return MatchesAscii(image, heaps, name, "Vector`1");
            return MatchesAscii(image, heaps, space, "System.Runtime.Intrinsics") &&
                (MatchesAscii(image, heaps, name, "Vector64`1") || MatchesAscii(image, heaps, name, "Vector128`1") ||
                 MatchesAscii(image, heaps, name, "Vector256`1") || MatchesAscii(image, heaps, name, "Vector512`1"));
        }

        // Skips the compressed MVAR index after ELEMENT_TYPE_MVAR.
        private static bool Skip(byte[] image, int[] cursor, int end)
        {
            var next = new int[1];
            if (CompressedUnsigned(image, cursor[0], end, next) < 0) return false;
            cursor[0] = next[0];
            return true;
        }
    }
}
