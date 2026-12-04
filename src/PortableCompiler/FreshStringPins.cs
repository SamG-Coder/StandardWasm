using PeLibrary;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0111: `fixed (char* p = result)` over a string that this method has just created with
    // String.FastAllocateString and writes through `p` (CoreLib's number formatting, TextInfo case
    // changes, Convert.ToBase64String). The fresh string has no other reference, so the decision
    // 0105 copy-pin is exact: the pinned char& local P is retyped to the string's Chars array, its
    // `ldloc P; conv.u` becomes PinArray (a native copy), and the unpin copies the block back into
    // that same array (UnpinByteSpan). Two Roslyn shapes are recognized:
    //   A. the string is in a local R:
    //        call FastAllocateString; stloc R; ...
    //        ldloc R; brtrue L; ldc.i4.0; conv.u; br M; L: ldloc R; call GetRawStringData; stloc P;
    //        ldloc P; conv.u; M: ... ldc.i4.0; conv.u; stloc P; ... ldloc R
    //      R is stored once, never addressed, read while pinned only for its Length, and read
    //      before the pin only for the null test and the pin itself.
    //   B. the string stays on the evaluation stack and is used after the unpin:
    //        call FastAllocateString; dup; dup; brtrue L; pop; ldc.i4.0; conv.u; br M;
    //        L: call GetRawStringData; stloc P; ldloc P; conv.u; M: ... ldc.i4.0; conv.u; stloc P; (ret | use)
    //      The stack copies are dropped: P holds the Chars, and the unpin rewraps them into the
    //      returned string. The original wrapper never escaped, so a new wrapper over the same
    //      array is indistinguishable.
    //   C. (lane A, Stage 843) the string stays on the stack, pinned through its first character's field address:
    //        call FastAllocateString; dup; ldflda _firstChar; stloc P; ldloc P; conv.u; ...; ldc.i4.0; conv.u; stloc P; ret
    //      as String.CreateStringFromEncoding decodes into the new string through Encoding.GetChars(byte*, int, char*, int).
    //      FastAllocateString never returns null, so there is no null test. The dup becomes StringChars and the field
    //      address a Nop; the unpin copies the block back and rewraps the array, as in shape B. GetChars writes only
    //      through the pointer, into the copy, which the unpin copies back; nothing else can reach the fresh string.
    // Any other pinned char& keeps PinnedStrings' read-only copy and its diagnostics.
    internal static class FreshStringPins
    {
        // Returns 0, or 1 + the record index of a shape-B pin (whose stack rewrite makes a later
        // -1 an unsupported shape rather than malformed IL), or a negative status.
        internal static int Lower(byte[] image, int[] heaps, int[] layout, int[] records, int[] pinned, int[] frame,
            int parameters, int locals, int[] clauses, int[] globals)
        {
            if (clauses.Length != 0) return 0;
            int stackPin = 0, heap = -1;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return 0;
            for (int i = 0; i < locals; i++)
            {
                if (pinned[i] != PinnedLocals.Character) continue;
                int local = parameters + i;
                int pin = FindPin(image, heaps, layout, counts, first, records, local);
                if (pin < 0) continue;
                int source = Previous(records, Previous(records, pin));
                bool field = records[Previous(records, pin)] == FieldAddress;
                bool stack = field || source >= 0 && records[source] == Branch;
                if (field ? !ProveField(image, heaps, layout, counts, first, records, local, pin) :
                    stack ? !ProveStack(image, heaps, layout, counts, first, records, local, pin) :
                    !ProveLocal(image, heaps, layout, counts, first, records, frame, parameters, local, pin, source))
                    continue;
                if (heap < 0)
                {
                    heap = StaticFields.Register(globals, NativeMemoryMembers.HeapOwner, 0, I32);
                    if (heap < 0) return heap;
                }
                Rewrite(records, local, pin, heap, stack, field ? 1 : 7);
                frame[local] = Chars;
                pinned[i] = 0;
                if (stack && stackPin == 0) stackPin = pin / Width + 1;
            }
            return stackPin;
        }

        // The one `call GetRawStringData|GetPinnableReference; stloc P` store, when every other
        // store of P is an unpin (`ldc.i4.0; conv.u; stloc P`) and every read of P is `ldloc P; conv.u`.
        private static int FindPin(byte[] image, int[] heaps, int[] layout, int[] counts, int first, int[] records, int local)
        {
            int pin = -1, unpins = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot + 1] != local) continue;
                if (records[slot] == Load)
                {
                    int next = records[slot + 2] * Width;
                    if (next >= records.Length || records[next] != ConvertInteger || records[next + 1] != 0xe0) return -1;
                    continue;
                }
                if (records[slot] == FrameAddress || records[slot] == LoadFrameLocation) return -1;
                if (records[slot] != Store) continue;
                if (IsUnpin(records, slot)) { unpins++; continue; }
                int call = Previous(records, slot);
                if (pin >= 0 || call < 0 || !IsPinCall(image, heaps, layout, counts, first, records, call)) return -1;
                pin = slot;
            }
            return unpins == 0 ? -1 : pin;
        }

        private static bool ProveLocal(byte[] image, int[] heaps, int[] layout, int[] counts, int first, int[] records,
            int[] frame, int parameters, int local, int pin, int source)
        {
            if (source < 0 || records[source] != Load) return false;
            int text = records[source + 1];
            if (text < parameters || frame[text] != String) return false;
            int stores = 0;
            bool[] live = Reach(records, pin, local, true), after = Reach(records, pin, local, false);
            if (live == null || after == null) return false;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if (records[slot + 1] == local && kind == Store && IsUnpin(records, slot))
                {
                    // A loop back to the pin would re-pin a string that may have escaped meanwhile.
                    bool[] again = Reach(records, slot, local, false);
                    if (again == null || again[pin / Width]) return false;
                }
                if (records[slot + 1] != text) continue;
                if (kind == FrameAddress || kind == LoadFrameLocation) return false;
                if (kind == Store)
                {
                    int call = Previous(records, slot);
                    if (++stores > 1 || call < 0 || !IsFreshAllocation(image, heaps, layout, counts, first, records, call)) return false;
                    continue;
                }
                if (kind != Load) continue;
                int next = records[slot + 2] * Width;
                if (next >= records.Length) return false;
                bool length = records[next] == Call && records[next + 3] != 0 &&
                    StringMetadata.AccessorDefinition(image, heaps, layout, records[next + 1]) == StringMetadata.Length ||
                    records[next] == MemberCall && records[next + 3] == 0x6f &&
                    StringMetadata.Member(image, heaps, layout, records[next + 1]) == StringMetadata.Length;
                if (live[slot / Width])
                {
                    if (!length) return false;
                }
                else if (!after[slot / Width] && !length && slot != source && records[next] != Conditional)
                    return false;
            }
            return stores == 1;
        }

        private static bool ProveStack(byte[] image, int[] heaps, int[] layout, int[] counts, int first, int[] records,
            int local, int pin)
        {
            int call = Previous(records, pin), branch = Previous(records, call);
            int conversion = Previous(records, branch), zero = Previous(records, conversion), pop = Previous(records, zero);
            int test = Previous(records, pop), copy = Previous(records, test), original = Previous(records, copy);
            int allocation = Previous(records, original);
            int load = records[pin + 2] * Width;
            int convert = load < records.Length ? records[load + 2] * Width : records.Length;
            if (allocation < 0 || !IsFreshAllocation(image, heaps, layout, counts, first, records, allocation) ||
                records[original] != Dup || records[copy] != Dup || records[test] != Conditional ||
                records[test + 1] != call / Width || records[pop] != Pop || records[zero] != Constant || records[zero + 1] != 0 ||
                records[conversion] != ConvertInteger || records[conversion + 1] != 0xe0 ||
                load >= records.Length || convert >= records.Length || records[load] != Load ||
                records[load + 1] != local || records[branch + 1] != records[convert + 2]) return false;
            // A single unpin, after which the rewrapped string is back on the stack for whatever
            // follows (CoreLib returns it); nothing returns while it is pinned.
            bool[] live = Reach(records, pin, local, true);
            if (live == null) return false;
            int unpins = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (live[slot / Width] && records[slot] == Return) return false;
                if (records[slot] != Store || records[slot + 1] != local || slot == pin) continue;
                if (++unpins > 1) return false;
            }
            return unpins == 1;
        }

        // Shape C: FastAllocateString; dup; ldflda String::_firstChar; stloc P, one unpin, and no return while pinned.
        private static bool ProveField(byte[] image, int[] heaps, int[] layout, int[] counts, int first, int[] records,
            int local, int pin)
        {
            int address = Previous(records, pin), original = Previous(records, address), allocation = Previous(records, original);
            if (allocation < 0 || records[address + 3] != 0 ||
                !StringMetadata.IsFirstCodeUnitDefinition(image, heaps, layout, records[address + 1]) ||
                records[original] != Dup || !IsFreshAllocation(image, heaps, layout, counts, first, records, allocation)) return false;
            bool[] live = Reach(records, pin, local, true);
            if (live == null) return false;
            int unpins = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (live[slot / Width] && records[slot] == Return) return false;
                if (records[slot] != Store || records[slot + 1] != local || slot == pin) continue;
                if (++unpins > 1) return false;
            }
            return unpins == 1;
        }

        private static void Rewrite(int[] records, int local, int pin, int heap, bool stack, int steps)
        {
            int call = Previous(records, pin), chars = call;
            if (stack)
            {
                // [FAS] dup -> StringChars; shape B: dup, brtrue, pop, ldc.i4.0, conv.u, br, call -> nop (7 steps);
                // shape C: ldflda _firstChar -> nop (1 step).
                for (int step = 0; step < steps; step++)
                {
                    int previous = Previous(records, chars);
                    records[chars] = Nop;
                    chars = previous;
                }
            }
            records[chars] = StringChars;
            records[chars + 1] = 0;
            records[chars + 3] = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot + 1] != local) continue;
                if (records[slot] == Load)
                {
                    int convert = records[slot + 2] * Width;
                    if (records[convert] != ConvertInteger) continue; // the rewritten unpin's own load
                    records[convert] = PinArray;
                    records[convert + 1] = local;
                    records[convert + 3] = heap;
                }
                else if (records[slot] == Store && slot != pin)
                {
                    int conversion = Previous(records, slot), zero = Previous(records, conversion);
                    if (stack)
                    {
                        // ldloc P (the Chars); copy back and free; rewrap the same array as the result.
                        records[zero] = Load;
                        records[zero + 1] = local;
                        records[zero + 3] = 0;
                        records[conversion] = UnpinByteSpan;
                        records[conversion + 1] = local;
                        records[conversion + 3] = 0;
                        records[slot] = WrapStringChars;
                        records[slot + 1] = 0;
                    }
                    else
                    {
                        records[zero] = Nop;
                        records[conversion] = Nop;
                        records[slot] = UnpinByteSpan;
                    }
                    records[slot + 3] = 0;
                }
            }
        }

        private static bool IsUnpin(int[] records, int store)
        {
            int conversion = Previous(records, store), zero = Previous(records, conversion);
            return zero >= 0 && records[conversion] == ConvertInteger && records[conversion + 1] == 0xe0 &&
                records[zero] == Constant && records[zero + 1] == 0;
        }

        // A new string no one else references: CoreLib's FastAllocateString, or `new string(char[])`,
        // which copies the characters into a new array (an empty result is the shared empty string,
        // which has no characters to write back).
        private static bool IsFreshAllocation(byte[] image, int[] heaps, int[] layout, int[] counts, int first, int[] records, int slot)
        {
            if (records[slot] == Call && records[slot + 3] == 0)
                return IsFastAllocateString(image, heaps, layout, counts, first, records[slot + 1]);
            return records[slot] == MemberCall && records[slot + 3] == 0x73 &&
                StringMetadata.Member(image, heaps, layout, records[slot + 1]) == StringMetadata.FromChars;
        }

        // String.GetRawStringData/GetPinnableReference by MethodDef (CoreLib), or the
        // GetPinnableReference MemberRef that C# `fixed (char* p = s)` calls in user code.
        private static bool IsPinCall(byte[] image, int[] heaps, int[] layout, int[] counts, int first, int[] records, int slot)
        {
            // Shape C: String's own `ldflda _firstChar`.
            if (records[slot] == FieldAddress && records[slot + 3] == 0)
                return StringMetadata.IsFirstCodeUnitDefinition(image, heaps, layout, records[slot + 1]);
            if (records[slot] == Call && records[slot + 3] == 0)
                return IsRawStringData(image, heaps, layout, counts, first, records[slot + 1]);
            return records[slot] == MemberCall && records[slot + 3] == 0x28 &&
                StringMetadata.Member(image, heaps, layout, records[slot + 1]) == StringMetadata.PinnableReference;
        }

        // CoreCLR's String.FastAllocateString(nint) or Mono's FastAllocateString(int).
        private static bool IsFastAllocateString(byte[] image, int[] heaps, int[] layout, int[] counts, int first, int row) =>
            CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System", "String", "FastAllocateString",
                new byte[] { 0, 1, 0x0e, 0x18 }, true) ||
            CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System", "String", "FastAllocateString",
                new byte[] { 0, 1, 0x0e, 0x08 }, true);

        // String.GetRawStringData() or String.GetPinnableReference(): parameterless String instance
        // methods returning the first character's reference (`ref readonly char` carries a modreq).
        internal static bool IsRawStringData(byte[] image, int[] heaps, int[] layout, int[] counts, int first, int row)
        {
            if (row < 1 || row > counts[6] || (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) != 0) return false;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            if (!ImageBytes.MatchesAscii(image, heaps, name, "GetRawStringData") &&
                !ImageBytes.MatchesAscii(image, heaps, name, "GetPinnableReference")) return false;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            return owner >= 1 && ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System", "String") &&
                blob > 0 && blob < heaps[1] && image[heaps[0] + blob + 1] == 0x20 && image[heaps[0] + blob + 2] == 0;
        }

        // Records reachable after `start`. With `pinned`, the walk stops at a store to `local`
        // (an unpin) and at ret, giving the records that run while the pin is live. Unknown
        // control flow (switch, leave, endfinally) gives null, which fails the proof.
        private static bool[] Reach(int[] records, int start, int local, bool pinned)
        {
            int count = records.Length / Width;
            var seen = new bool[count];
            var work = new int[2 * count + 8];
            int top = 0;
            work[top++] = records[start + 2];
            while (top > 0)
            {
                int index = work[--top];
                if (index < 0 || index >= count || seen[index]) continue;
                seen[index] = true;
                int slot = index * Width, kind = records[slot];
                if (pinned && (kind == Return || kind == Store && records[slot + 1] == local)) continue;
                if (kind == Return || kind == ThrowNull || kind == Rethrow) continue;
                if (kind == Switch || kind == Leave || kind == EndFinally) return null;
                if (top + 2 > work.Length) return null;
                if (kind == Branch || kind == Conditional) work[top++] = records[slot + 1];
                if (kind != Branch) work[top++] = records[slot + 2];
            }
            return seen;
        }

        // The unique straight-line predecessor of `slot`, or -1.
        private static int Previous(int[] records, int slot)
        {
            if (slot < 0) return -1;
            int found = -1;
            for (int at = 0; at < records.Length; at += Width)
                if (records[at] != 0 && records[at + 2] * Width == slot)
                {
                    if (found >= 0) return -1;
                    found = at;
                }
            return found;
        }
    }
}
