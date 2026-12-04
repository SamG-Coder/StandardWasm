using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // `fixed (char* p = span)` where the Span<char> local only ever holds memory that is already
    // native, as CoreLib's Interop.Kernel32.GetMessage does with a stackalloc buffer:
    //
    //     localloc; ...; newobj Span<char>(void*, int); stloc S      (every store of S)
    //     ldloca S; call Span<char>::GetPinnableReference(); stloc P  (P: pinned char&)
    //     ldloc P; conv.u ...                                        (the pointer reads)
    //     ldc.i4.0; conv.u; stloc P                                  (the unpin)
    //
    // A Span<char>(void*, int) is a native view (NativeCharacterSpan: a null owner and a linear-memory
    // byte address). Its pinnable reference is that address; GetPinnableReference returns a null
    // reference for an empty span, so the pointer is 0 then. A default span (`initobj`, or
    // `stackalloc char[0]`) is empty too. Every `ldloca S` must reach a non-constructor instance call,
    // `initobj`, or the native constructor, so no array can be assigned to S in place. Nothing moves and nothing is copied: P
    // becomes a native-int local and the pin needs no tracking. Other uses of S keep their existing
    // span lowering. Any other store of S, another use of P, or a span of another kind leaves the
    // method unchanged (the existing located diagnostic).
    //
    // #232 (System.Drawing FontFamily.GetName(Span<char>, ushort), JIT #2250): S may also be a Span<char>
    // parameter, pinned through `ldarga.s S`. Its incoming value is the caller's, so nothing proves it native:
    // the pointer record then checks the owner at run time (CheckedOwner). A native or empty view pins as
    // above; a nonempty managed view (an array's Chars) has no linear-memory address the native code could
    // write through, so it traps rather than passing a copy whose writes the CLR would have kept.
    internal static class NativeSpanPins
    {
        // NativeSpanPointer's operand: the span is a parameter, so a managed owner is checked at run time.
        internal const int CheckedOwner = 1;

        internal static void Lower(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] records, int[] pinned, int[] frame, int parameters, int locals,
            int[] clauses)
        {
            for (int i = 0; i < locals; i++)
            {
                if (pinned[i] != PinnedLocals.Character) continue;
                int pin = parameters + i;
                for (int address = 0; address < records.Length; address += Width)
                {
                    if (records[address] != FrameAddress || frame[records[address + 1]] != WritableCharacterSpan) continue;
                    int call = Next(records, address, clauses);
                    if (call < 0 || records[call] != MemberCall || records[call + 3] != 0x28 ||
                        !IsPinnableReference(bundle, image, layout, heaps, owner, context, methodArguments, objects, records[call + 1]))
                        continue;
                    int store = Next(records, call, clauses);
                    if (store < 0 || records[store] != Store || records[store + 1] != pin) continue;
                    int span = records[address + 1];
                    bool parameter = span < parameters;
                    int stores = NativeStores(bundle, image, layout, heaps, owner, context, methodArguments, objects, records, span, clauses);
                    if (stores < 0 || stores == 0 && !parameter || !PointerUsesOnly(records, pin, store, clauses))
                        continue;
                    records[address] = Load;
                    records[call] = NativeSpanPointer;
                    records[call + 1] = parameter ? CheckedOwner : 0;
                    records[call + 3] = 0;
                    frame[pin] = Native;
                    pinned[i] = 0;
                    break;
                }
            }
        }

        // Every store of the span local comes straight from `newobj Span<char>(void*, int)`, and every
        // address of it either initializes it to default, constructs a native view in place, or is
        // the receiver of an ordinary instance call (Length, Slice, the indexer, the pin itself).
        // The number of such stores, or -1 when any store or address has another shape.
        private static int NativeStores(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] objects, int[] records, int span, int[] clauses)
        {
            int stores = 0, previous = -1;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if ((records[slot] == FrameAddress || records[slot] == LoadFrameLocation) && records[slot + 1] == span)
                {
                    int consumer = AddressConsumer(records, slot, clauses);
                    if (consumer < 0) return -1;
                    if (records[consumer] == InitializeValue) stores++;
                    else if (records[consumer] == MemberCall && records[consumer + 3] == 0x28 &&
                        IsConstructor(image, heaps, layout, records[consumer + 1]))
                    {
                        if (SpanMetadata.ClassifySpanCall(bundle, image, layout, heaps, owner, records[consumer + 1],
                            context, methodArguments, objects, constructor: true) != NativeCharacterSpan) return -1;
                        stores++;
                    }
                    else if (records[consumer] != MemberCall || records[consumer + 3] != 0x28) return -1;
                }
                if (records[slot] == Store && records[slot + 1] == span)
                {
                    if (previous < 0 || Next(records, previous, clauses) != slot || records[previous] != MemberCall ||
                        records[previous + 3] != 0x73 ||
                        SpanMetadata.ClassifySpanCall(bundle, image, layout, heaps, owner, records[previous + 1],
                            context, methodArguments, objects, constructor: true) != NativeCharacterSpan)
                        return -1;
                    stores++;
                }
                if (records[slot] != 0) previous = slot;
            }
            return stores;
        }

        // The record that consumes the address pushed at `address`: the first record after a straight
        // run of argument pushes (loads, constants, conversions, arithmetic) that leaves only the address
        // and those arguments on the stack. -1 when the run has any other shape.
        private static int AddressConsumer(int[] records, int address, int[] clauses)
        {
            int at = Next(records, address, clauses), depth = 1;
            while (at >= 0)
            {
                int kind = records[at];
                if (kind == InitializeValue) return depth == 1 ? at : -1;
                if (kind == MemberCall) return at;
                if (kind == Load || kind == Constant || kind == WideConstant) depth++;
                else if (kind == Binary) { if (depth < 3) return -1; depth--; }
                else if (kind != ConvertInteger && kind != Unary && kind != Nop) return -1;
                at = Next(records, at, clauses);
            }
            return -1;
        }

        private static bool IsConstructor(byte[] image, int[] heaps, int[] layout, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) >= 0 &&
                MatchesAscii(image, heaps, (uint)reference[4], ".ctor");
        }

        // P is read only as `ldloc P; conv.u` and stored only by the pin and by `ldc.i4.0; conv.u; stloc P`.
        private static bool PointerUsesOnly(int[] records, int pin, int store, int[] clauses)
        {
            int previous = -1, earlier = -1, reads = 0;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if (kind == 0) continue;
                bool namesLocal = kind == Load || kind == Store || kind == FrameAddress || kind == LoadFrameLocation;
                if (namesLocal && records[slot + 1] == pin && slot != store)
                {
                    if (kind == FrameAddress || kind == LoadFrameLocation) return false;
                    if (kind == Load)
                    {
                        int convert = Next(records, slot, clauses);
                        if (convert < 0 || records[convert] != ConvertInteger || records[convert + 1] != 0xe0) return false;
                        reads++;
                    }
                    else if (kind == Store)
                    {
                        if (previous < 0 || earlier < 0 || records[previous] != ConvertInteger || records[previous + 1] != 0xe0 ||
                            records[earlier] != Constant || records[earlier + 1] != 0 ||
                            Next(records, earlier, clauses) != previous || Next(records, previous, clauses) != slot)
                            return false;
                    }
                    else return false;
                }
                earlier = previous;
                previous = slot;
            }
            return reads != 0;
        }

        // Span<char>::GetPinnableReference(): instance !0& ().
        private static bool IsPinnableReference(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int context, int[] methodArguments, int[] objects, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0) return false;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0 || !MatchesAscii(image, heaps, (uint)reference[4], "GetPinnableReference")) return false;
            int type = ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps, owner, parent, objects,
                context, methodArguments);
            int blob = reference[5];
            // Blob 05 20 00 10 13 00: length 5, HASTHIS, no parameters, BYREF VAR 0.
            return type == WritableCharacterSpan && blob > 0 && blob <= heaps[1] - 6 &&
                U32(image, (uint)(heaps[0] + blob)) == 0x10002005 && U16(image, (uint)(heaps[0] + blob + 4)) == 0x0013;
        }

        private static int Next(int[] records, int slot, int[] clauses)
        {
            if (slot < 0 || slot >= records.Length) return -1;
            int next = records[slot + 2] * Width;
            return next < records.Length && !ValueOperands.Entry(records, next / Width, clauses) ? next : -1;
        }
    }
}
