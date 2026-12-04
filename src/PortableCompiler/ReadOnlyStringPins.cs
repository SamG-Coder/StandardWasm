using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // #273: CoreLib's read-only fixed strings, such as TextInfo.ToLowerAsciiInvariant's
    // fixed (char* pSource = s). Decision 0077's frame-owned copy is exact only when nothing
    // writes through the pointer, because CoreLib's writes are intentional (decision 0111).
    // This pass lowers the direct String.GetPinnableReference/GetRawStringData call to
    // PinString only when that is proved from the records:
    //
    //   call pin; stloc P                      P is the pinned char& local
    //   ldloc P; conv.u; stloc p               the only read of P; p is a plain local
    //   ldc.i4.0; conv.u; stloc P              optional unpins of P
    //   ldloc p; <value-only offset>; add; ldind.*
    //                                          every read of p is an indirect load
    //
    // A second pin source (#273) is MemoryMarshal.GetReference(span) of a char span, as in
    // Number.NumberToStringFormat's fixed (char* pFormat = &MemoryMarshal.GetReference(format)).
    // Under the same proof it becomes PinCharacterSpan: a native view's own address, or a
    // read-only shadow-stack copy of a managed view's characters.
    //
    // p has exactly one store (the conv.u above, which Roslyn's null branch also reaches with
    // a zero address) and is never address-taken, so the pointer neither escapes nor is
    // written through. Anything else keeps the call, and with it the existing -2 diagnostic.
    //
    // Lane C2 (#329): a third source is `fixed (char* p = text)` over a ReadOnlySpan<char> parameter or local,
    //   ldarga/ldloca S; call ReadOnlySpan<char>::GetPinnableReference(); stloc P
    // as WinForms' PInvoke.DrawTextEx(HDC, ReadOnlySpan<char>, ...) pins its text. The address only names the
    // descriptor the call reads at that point, so it becomes `ldarg/ldloc S; PinCharacterSpan` with
    // NullWhenEmpty, since GetPinnableReference returns a null reference for an empty span. An input that is
    // read-only only while a flag bit is clear (NativeInputPins.GuardedInput) adds that guard to the pin.
    internal static class ReadOnlyStringPins
    {
        internal static void Lower(byte[] image, int[] heaps, int[] layout, int[] records, int[] pinned,
            int parameters, int locals, int[] clauses, int[] methodArguments, PointerWordWraps.Scope scope = null)
        {
            if (clauses.Length != 0) return;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return;
            for (int i = 0; i < locals; i++)
            {
                if (pinned[i] != PinnedLocals.Character) continue;
                int local = parameters + i;
                // Roslyn reuses one pinned slot for consecutive fixed blocks of the same type, so a local
                // may have several pin sites. Each is proved and lowered together, or none is.
                var pins = new int[records.Length / Width];
                int count = 0;
                for (int slot = 0; slot < records.Length; slot += Width)
                {
                    if (PinSource(image, heaps, layout, counts, first, records, slot, methodArguments) == 0 &&
                        SpanReferenceAddress(image, heaps, layout, records, slot, methodArguments, scope) < 0) continue;
                    int store = RecordWalk.Successor(records, slot);
                    if (store >= 0 && records[store] == Store && records[store + 1] == local) pins[count++] = slot;
                }
                if (scope != null) { scope.Guard = 0; scope.Terminated = false; }
                if (count == 0 || !ProveReadOnly(image, heaps, layout, counts, records, local, pins, count, scope)) continue;
                // A guard is proved for one pointer use, so it must belong to the method's one pin site.
                int guard = scope != null ? scope.Guard : 0;
                int terminated = scope != null && scope.Terminated ? CharacterSpanPinWasm.ToOwnerEnd : 0;
                if (guard != 0 && count != 1) continue;
                for (int k = 0; k < count; k++)
                {
                    int pin = pins[k];
                    int view = PinSource(image, heaps, layout, counts, first, records, pin, methodArguments);
                    int address = view == 0 ? SpanReferenceAddress(image, heaps, layout, records, pin, methodArguments, scope) : -1;
                    if (address >= 0)
                    {
                        records[address] = Load;
                        records[pin] = PinCharacterSpan;
                        records[pin + 1] = CharacterSpanPinWasm.NullWhenEmpty | guard | terminated;
                        records[pin + 3] = SignatureTypes.CharacterSpan;
                    }
                    else if (guard != 0) continue; // a guard only applies to a span reference pin
                    else if (view == SignatureTypes.String)
                    {
                        records[pin] = PinString;
                        records[pin + 1] = 0;
                        records[pin + 3] = 1; // the CLR dereferences a null receiver
                    }
                    else
                    {
                        records[pin] = PinCharacterSpan;
                        records[pin + 1] = 0;
                        records[pin + 3] = view;
                    }
                }
            }
        }

        internal static bool ProveReadOnly(byte[] image, int[] heaps, int[] layout, int[] counts, int[] records,
            int local, int[] pins, int count, PointerWordWraps.Scope scope)
        {
            int pointers = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                // Only local accesses name a local in the operand; a constant 2 is not local 2.
                if (records[slot + 1] != local || !NamesLocal(kind)) continue;
                if (kind == FrameAddress || kind == LoadFrameLocation) return false;
                if (kind == Store)
                {
                    bool pinStore = false;
                    for (int k = 0; k < count; k++) if (RecordWalk.Successor(records, pins[k]) == slot) pinStore = true;
                    if (pinStore) continue;
                    // An unpin: ldc.i4.0; conv.u; stloc P.
                    int convert = RecordWalk.Predecessor(records, slot), zero = convert >= 0 ? RecordWalk.Predecessor(records, convert) : -1;
                    if (convert < 0 || zero < 0 || records[convert] != ConvertInteger || records[convert + 1] != 0xe0 ||
                        records[zero] != Constant || records[zero + 1] != 0) return false;
                    continue;
                }
                if (kind != Load) return false;
                // ldloc P; conv.u; stloc p, with p a plain local stored nowhere else and only read through.
                // Roslyn may store other locals between the conversion and p's store (String.
                // GetNonRandomizedHashCode initializes its two hash seeds there), so p's store is the first
                // store that consumes the converted pointer.
                int conversion = RecordWalk.Successor(records, slot);
                if (conversion < 0 || records[conversion] != ConvertInteger || records[conversion + 1] != 0xe0) return false;
                int following = RecordWalk.Successor(records, conversion);
                if (following < 0) return false;
                if (records[following] != Store && NativeInputPins.PassesFrom(image, heaps, layout, counts, records, conversion, -1, scope))
                {
                    // ldloc P; conv.u left on the stack: its only use is a direct ICU input argument.
                    pointers++;
                    continue;
                }
                int save = PointerStore(records, conversion);
                if (save < 0 || records[save + 1] == local ||
                    !ProvePointer(image, heaps, layout, counts, records, local, records[save + 1], save, scope, 0)) return false;
                pointers++;
            }
            return pointers != 0;
        }

        // The pointer local `pointer`, stored from pin `pin`'s pointer at `save`: only read through, advanced, passed to an
        // allowlisted input, or copied to another such pointer.
        private static bool ProvePointer(byte[] image, int[] heaps, int[] layout, int[] counts, int[] records, int pin, int pointer,
            int save, PointerWordWraps.Scope scope, int depth)
        {
            int loads = 0, inputs = 0;
            var advances = new bool[records.Length / Width];
            for (int other = 0; other < records.Length; other += Width)
            {
                int use = records[other];
                if (records[other + 1] != pointer || !NamesLocal(use)) continue;
                // An address of p (ldloca, or an earlier pass's frame location) could write it.
                if (use == FrameAddress || use == LoadFrameLocation) return false;
                if (use != Load) continue;
                loads++;
                // Each read either loads through p, advances p by a value-only offset (`p += 2` in
                // GetNonRandomizedHashCode; still inside the copy, which ends in the zeroed terminator), or
                // (decision 0112, ICU inputs) passes p directly to an allowlisted `const UChar*` parameter
                // of a System.Globalization.Native entry.
                var advance = new int[1];
                if (ReadsThrough(records, other, advance)) continue;
                if (advance[0] > 0)
                {
                    advances[advance[0] / Width] = true;
                    continue;
                }
                // #232 (G1b): a plain copy `ldloc p; stloc q` (String.CompareOrdinalHelper's `char* b = bp`), with q
                // proved the same way: only read through, advanced, or copied again.
                int copy = RecordWalk.Successor(records, other);
                if (copy >= 0 && records[copy] == Store && records[copy + 1] != pointer && records[copy + 1] != pin &&
                    depth < 4 && ProvePointer(image, heaps, layout, counts, records, pin, records[copy + 1], copy, scope, depth + 1))
                    continue;
                if (!NativeInputPins.PassesToInput(image, heaps, layout, counts, records, other, scope)) return false;
                inputs++;
            }
            // Every other store to p is one of those advances.
            for (int other = 0; other < records.Length; other += Width)
                if (records[other] == Store && records[other + 1] == pointer && other != save && !advances[other / Width])
                    return false;
            // A pointer handed to an ICU input has no other use, before or after that call.
            if (inputs != 0 && loads != 1) return false;
            return true;
        }

        // String for a String.GetPinnableReference/GetRawStringData call, the span type for
        // MemoryMarshal.GetReference of a char span, or 0.
        private static int PinSource(byte[] image, int[] heaps, int[] layout, int[] counts, int first, int[] records,
            int slot, int[] methodArguments)
        {
            if (records[slot] == Call && records[slot + 3] == 0)
                return FreshStringPins.IsRawStringData(image, heaps, layout, counts, first, records[slot + 1])
                    ? SignatureTypes.String : 0;
            // String's own `ldflda _firstChar` on the string below it (String.GetNonRandomizedHashCode's
            // fixed (char* src = &_firstChar)): the same [String] -> pin as the calls above.
            if (records[slot] == FieldAddress && records[slot + 3] == 0)
                return StringMetadata.IsFirstCodeUnitDefinition(image, heaps, layout, records[slot + 1]) ? SignatureTypes.String : 0;
            if (records[slot] != MethodSpecCall || (records[slot + 3] & MethodSpecCallvirt) != 0) return 0;
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, records[slot + 1], spec) < 0) return 0;
            int intrinsic = StaticByteIntrinsics.Identify(image, layout, heaps, counts, spec, methodArguments);
            return intrinsic == TakeReadOnlyCharacterLocation ? SignatureTypes.CharacterSpan :
                intrinsic == TakeCharacterSpanLocation ? SignatureTypes.WritableCharacterSpan : 0;
        }

        // The `ldarga/ldloca S` record before a `call ReadOnlySpan<char>::GetPinnableReference()` at slot, or -1.
        // Blob 07 20 00 1f <InAttribute> 10 13 00: HASTHIS, no parameters, modreq(InAttribute) BYREF VAR 0.
        private static int SpanReferenceAddress(byte[] image, int[] heaps, int[] layout, int[] records, int slot,
            int[] methodArguments, PointerWordWraps.Scope scope)
        {
            if (scope == null || records[slot] != MemberCall) return -1;
            int address = RecordWalk.Predecessor(records, slot);
            if (address < 0 || records[address] != FrameAddress || RecordWalk.Successor(records, address) != slot) return -1;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, records[slot + 1], reference, allowClosedParent: true) < 0) return -1;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0 || !ImageBytes.MatchesAscii(image, heaps, (uint)reference[4], "GetPinnableReference")) return -1;
            int blob = reference[5];
            if (blob < 1 || blob + 9 > heaps[1]) return -1;
            uint s = (uint)(heaps[0] + blob);
            int size = image[s];
            if (size < 7 || size > 8 || image[s + 1] != 0x20 || image[s + 2] != 0 || image[s + 3] != 0x1f ||
                ImageBytes.U16(image, s + (uint)size - 1) != 0x0013 || image[s + (uint)size - 2] != 0x10) return -1;
            return ManagedReferenceSignatures.ReadInstantiation(scope.Bundle, image, layout, heaps, scope.Owner, parent,
                scope.Objects, scope.Context, methodArguments) == SignatureTypes.CharacterSpan ? address : -1;
        }

        // ldloc p, then a value-only offset, then add; ldind. The offset may load other locals and
        // constants, convert, add, subtract or multiply them, duplicate them, and store them to other
        // locals (an index post-increment, p[i++]). A small stack simulation proves that p itself is
        // never duplicated, stored, multiplied or passed on: the only operation that consumes it is
        // the add directly before the indirect load (or the load itself).
        // `advance` receives the slot of `stloc p` when the add instead feeds a store back to p (p += offset).
        private static bool ReadsThrough(int[] records, int load, int[] advance)
        {
            int pointer = records[load + 1], depth = 1;
            int at = RecordWalk.Successor(records, load);
            for (int steps = 0; at >= 0 && steps < 32; steps++)
            {
                int kind = records[at];
                // Decision 0222 amendment: `ldobj T` through a struct span pin's pointer reads too.
                if (kind == LoadIndirect || kind == LoadObject) return depth == 1;
                if (kind == Load)
                {
                    if (records[at + 1] == pointer) return false;
                    depth++;
                }
                // Decision 0222 amendment: `sizeof T` scales a struct pointer's index, a value like a constant.
                else if (kind == Constant || kind == SizeOf) depth++;
                else if (kind == ConvertInteger) { if (depth < 2) return false; }
                else if (kind == Dup) { if (depth < 2) return false; depth++; }
                else if (kind == Store) { if (depth < 2 || records[at + 1] == pointer) return false; depth--; }
                else if (kind == Binary)
                {
                    int operation = records[at + 1];
                    if (operation != 0x6a && operation != 0x6b && operation != 0x6c || depth < 2) return false;
                    depth--;
                    // Combining with p is only the final add of an element offset, or of an advance.
                    if (depth == 1)
                    {
                        int next = RecordWalk.Successor(records, at);
                        if (operation == 0x6a && next >= 0 && records[next] == Store && records[next + 1] == pointer)
                            advance[0] = next;
                        return operation == 0x6a && IsLoadIndirect(records, next);
                    }
                }
                else return false;
                at = RecordWalk.Successor(records, at);
            }
            return false;
        }

        // From `conv.u` of the pinned reference: the store of that pointer, past balanced constants, loads and
        // stores of other values (Roslyn's `ldc X; stloc a; ldloc a; stloc b` seed stores), or -1.
        private static int PointerStore(int[] records, int conversion)
        {
            int depth = 1;
            for (int at = RecordWalk.Successor(records, conversion), steps = 0; at >= 0 && steps < 16;
                at = RecordWalk.Successor(records, at), steps++)
            {
                int kind = records[at];
                if (kind == Constant || kind == Load) depth++;
                else if (kind == Store)
                {
                    if (depth == 1) return at;
                    depth--;
                }
                // #232 (G1b): a second pin's setup above the pointer (String.CompareOrdinalHelper pins both strings before
                // storing the first pointer: ldarg.1; ldflda _firstChar; stloc P2; ldloc P2; conv.u; stloc p2). Each of
                // these takes and leaves one value above the pointer, so the pointer itself stays untouched.
                else if (kind == FieldAddress || kind == ConvertInteger)
                {
                    if (depth < 2) return -1;
                }
                else return -1;
            }
            return -1;
        }

        // Record kinds whose operand names a local, as NativeSpanPins and ScopedCharacterPins count them.
        // LoadFrameLocation comes from earlier pin passes (FreshStringPins, NativeSpanPins).
        private static bool NamesLocal(int kind) =>
            kind == Load || kind == Store || kind == FrameAddress || kind == LoadFrameLocation;

        private static bool IsLoadIndirect(int[] records, int slot) =>
            slot >= 0 && (records[slot] == LoadIndirect || records[slot] == LoadObject);

        // Records run in order without exception clauses; next holds the following pc.
    }
}
