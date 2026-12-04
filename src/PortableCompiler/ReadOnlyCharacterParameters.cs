using PeLibrary;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #232 (G1b): a `ref char` parameter that the method body provably never writes through is typed
    // ReadOnlyCharacterLocation, so a caller may pass a read-only location (a ReadOnlySpan<char>'s
    // GetReference, or string data) where the CLR passes the same managed pointer. CoreLib's
    // StringBuilder.Append(ReadOnlySpan<char>) passes `ref MemoryMarshal.GetReference(value)` to the private
    // Append(ref char, int) and AppendWithExpansion(ref char, int), which only read it.
    //
    // A CharacterLocation is still assignable to the parameter (SignatureTypes.Assignable), and both types
    // share one carrier, so writable callers are unchanged. The proof is exact and local: every `ldarg p` in
    // the body must flow, through instructions that leave it untouched on the stack, into one of
    //   ldind.u2 (a read);
    //   Unsafe.Add<char>(ref, int | nint | nuint) as the location, whose result is then followed the same way;
    //   Unsafe.AreSame<char> or ByteOffset<char> (address arithmetic, never an access);
    //   stloc of a local, whose every `ldloc` is then followed the same way (`ldloca` of it keeps the parameter
    //     writable). BitmapCharSearchValues.IndexOfAny walks GetReference(ReadOnlySpan<char>) through ref locals:
    //     `ref char cur = ref searchSpace; ... cur = ref Unsafe.Add(ref cur, 1)` (#232 G1b). Other values stored to
    //     the local are harmless, since only reads go through it;
    //   Buffer.Memmove<char>(dest, src, count) as the source;
    //   newobj ReadOnlySpan<char>(ref char, int) (a read-only view, decision LocationAsSpan);
    //   a non-virtual same-image method whose matching parameter is proven the same way (a cycle assumes the
    //     proof, since every other use on the cycle is checked).
    // `ldarga p`, `starg p`, a conversion to a pointer, dup, or any other consumer keeps the parameter writable, so a
    // read-only argument stays -2 as before. Calls to Unsafe match CoreLib's MethodDefs or other assemblies' MemberRefs.
    //
    // Byte mode (#232 G1b, Stage 678): the mirror image for `ref byte`, which is the read-only StaticByteLocation by
    // default. CoreLib's Utf8Utility writers (WriteTwoUtf16CharsAsTwoUtf8ThreeByteSequences(ref byte, uint)) store
    // through theirs. A `ref byte` parameter becomes WritableByteLocation when every `ldarg p` flows only into
    // ldind.u1, stind.i1 (as the address), Unsafe.Add/AddByteOffset<byte> (followed) or WriteUnaligned<ushort|uint>(ref
    // byte, T), and at least one of them writes. Calls are not followed. A read-only argument (string or RVA bytes) is
    // then not assignable, so writing through read-only memory stays -2.
    internal static class ReadOnlyCharacterParameters
    {
        private const int MaxBody = 4096, MaxSteps = 24, MaxNesting = 4, MaxPaths = 16;

        internal static void Apply(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int assembly,
            int row, int[] types, int offset, int arity, int[] objects)
        {
            if (arity <= 0 || (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x40) != 0) return;
            bool any = false;
            for (int i = 1; i <= arity; i++) any |= types[offset + i] == CharacterLocation;
            if (!any) return;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return;
            var proof = new Proof(bundle, image, layout, heaps, counts, first, assembly, objects, false);
            for (int i = 1; i <= arity; i++)
                if (types[offset + i] == CharacterLocation && proof.IsReadOnly(row, i - 1, 0))
                    types[offset + i] = ReadOnlyCharacterLocation;
        }

        internal static void ApplyBytes(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int assembly,
            int row, int[] types, int offset, int arity, int[] objects)
        {
            if (arity <= 0 || (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x40) != 0) return;
            bool any = false;
            for (int i = 1; i <= arity; i++) any |= types[offset + i] == StaticByteLocation;
            if (!any) return;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return;
            var proof = new Proof(bundle, image, layout, heaps, counts, first, assembly, objects, true);
            for (int i = 1; i <= arity; i++)
            {
                proof.Wrote = false;
                if (types[offset + i] == StaticByteLocation && proof.IsReadOnly(row, i - 1, 0) && proof.Wrote)
                    types[offset + i] = WritableByteLocation;
            }
        }

        private sealed class Proof
        {
            private readonly BundleImages bundle;
            private readonly byte[] image;
            private readonly int[] layout, heaps, counts, objects;
            private readonly int first, assembly;
            private readonly bool bytes;
            internal bool Wrote;
            // (row, argument) pairs whose proof is in progress: a cycle back to one assumes it.
            private readonly int[] pending = new int[MaxNesting * 2];
            private int pendingCount;

            internal Proof(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int[] counts, int first,
                int assembly, int[] objects, bool bytes)
            {
                this.bytes = bytes;
                this.bundle = bundle; this.image = image; this.layout = layout; this.heaps = heaps;
                this.counts = counts; this.first = first; this.assembly = assembly; this.objects = objects;
            }

            internal bool IsReadOnly(int row, int argument, int nesting)
            {
                for (int i = 0; i < pendingCount; i++)
                    if (pending[2 * i] == row && pending[2 * i + 1] == argument) return true;
                if (nesting >= MaxNesting || row < 1 || row > counts[6]) return false;
                int attributes = MethodDefinitions.ReadColumn(image, layout, row, 2);
                if ((attributes & 0x40) != 0 || (attributes & 0x2400) != 0) return false; // virtual, abstract, P/Invoke
                var body = new int[6];
                uint rva = unchecked((uint)MethodDefinitions.ReadColumn(image, layout, row, 0));
                if (MethodBodies.Read(image, rva, body) != 0 || body[1] < 1 || body[1] > MaxBody || body[5] != 0) return false;
                var shape = new int[2];
                var probe = new int[Width];
                probe[0] = Call;
                probe[1] = row;
                if (!NativeInputPins.CallShape(image, heaps, layout, counts, probe, 0, shape) || argument >= shape[0]) return false;
                int locals = 0;
                if (body[3] != 0)
                {
                    int blob = StandaloneSignatures.BlobIndex(image, heaps, layout, counts[6], body[3]);
                    if (blob < 0) return false;
                    locals = LocalCount(image, heaps, blob);
                }
                var records = new int[body[1] * Width];
                if (Decode(image, body[0], body[1], shape[0], locals, records, new int[0], false) != 0) return false;

                pending[2 * pendingCount] = row;
                pending[2 * pendingCount + 1] = argument;
                pendingCount++;
                // Frame slots the location was stored to (character mode): each is walked like the parameter, once.
                var aliases = new bool[shape[0] + locals];
                var walked = new bool[aliases.Length];
                aliases[argument] = true;
                bool proven = true;
                for (int frame = argument; proven && frame >= 0; frame = NextAlias(aliases, walked))
                {
                    walked[frame] = true;
                    for (int slot = 0; proven && slot < records.Length; slot += Width)
                    {
                        int kind = records[slot];
                        if (kind == FrameAddress && records[slot + 1] == frame ||
                            frame == argument && kind == Store && records[slot + 1] == argument) proven = false;
                        else if (kind == Load && records[slot + 1] == frame) proven = OnlyRead(records, slot, nesting, aliases, shape[0]);
                    }
                }
                pendingCount--;
                return proven;
            }

            // The first frame slot marked in `aliases` and not yet in `walked`, or -1.
            private static int NextAlias(bool[] aliases, bool[] walked)
            {
                for (int i = 0; i < aliases.Length; i++)
                    if (aliases[i] && !walked[i]) return i;
                return -1;
            }

            // The location pushed by the record at `push` reaches only a reading consumer.
            // Every path from the push, through value-only work above it and both arms of any branch (a conditional
            // expression computing the stored value: Byte.TryConvertFromTruncating's `result = v >= 255m ? 255 : ...`),
            // ends in an accepted use. `pending` holds (record, depth) pairs still to walk.
            // `argumentCount`: the method's argument count; frame slots from there on are locals.
            private bool OnlyRead(int[] records, int push, int nesting, bool[] aliases, int argumentCount)
            {
                var pending = new int[2 * MaxPaths];
                int count = 0, walked = 0;
                pending[count++] = RecordWalk.Successor(records, push);
                pending[count++] = 1;
                while (count > 0)
                {
                    int depth = pending[--count], start = pending[--count];
                    if (start < 0 || ++walked > MaxPaths || !Path(records, start, depth, nesting, pending, ref count, aliases, argumentCount))
                        return false;
                }
                return true;
            }

            private bool Path(int[] records, int at, int depth, int nesting, int[] pending, ref int count, bool[] aliases, int argumentCount)
            {
                var shape = new int[2];
                for (int steps = 0; steps < MaxSteps; steps++, at = RecordWalk.Successor(records, at))
                {
                    if (at < 0) return false;
                    int kind = records[at];
                    if (kind == Nop) continue;
                    if (kind == Branch || kind == Conditional)
                    {
                        // Only branches over values above the location, never its consumer; a cycle exhausts MaxPaths.
                        int consumed = kind == Branch ? 0 : records[at + 3] == 0 || records[at + 3] == 0x45 ? 1 : 2;
                        int target = records[at + 1] * Width;
                        if (depth <= consumed || target < 0 || target >= records.Length || count + 4 > pending.Length) return false;
                        pending[count++] = target;
                        pending[count++] = depth - consumed;
                        if (kind == Branch) return true;
                        depth -= consumed;
                        continue;
                    }
                    if (kind == BoxValue || kind == UnboxValue)
                    {
                        if (depth == 1) return false; // the location itself boxed
                        continue;
                    }
                    if (kind == Load || kind == Constant || kind == WideConstant || kind == NullLiteral || kind == LoadString)
                        depth++;
                    else if (kind == LoadStaticField) depth++;
                    // Arithmetic on values above the location (the value a writer stores); never on the location itself.
                    else if (kind == Binary || kind == CheckedInteger)
                    {
                        if (depth < 3) return false;
                        depth--;
                    }
                    else if (kind == Unary || kind == Narrow)
                    {
                        if (depth == 1) return false;
                    }
                    else if (kind == ConvertInteger || kind == GetField)
                    {
                        if (depth == 1) return false; // the location itself would become a pointer or a receiver
                    }
                    else if (kind == LoadIndirect)
                    {
                        if (depth == 1) return records[at + 1] == (bytes ? 0x47 : 0x49); // ldind.u1 / ldind.u2 reads it
                    }
                    else if (kind == StoreIndirect && bytes)
                    {
                        if (depth < 2) return false; // the location itself as the stored value
                        if (depth == 2)
                        {
                            Wrote = true;
                            return records[at + 1] == 0x52; // stind.i1 through the location
                        }
                        depth -= 2;
                    }
                    else if (kind == Store || kind == Pop)
                    {
                        if (depth == 1)
                        {
                            // stloc of the location: every load of that local is walked too (IsReadOnly). starg and pop
                            // keep the parameter writable, as before.
                            if (kind != Store || bytes || records[at + 1] < argumentCount) return false;
                            aliases[records[at + 1]] = true;
                            return true;
                        }
                        depth--;
                    }
                    else if (kind == MethodSpecCall)
                    {
                        if (!NativeInputPins.SpecShape(image, heaps, layout, counts, records[at + 1], shape)) return false;
                        if (shape[0] < depth) { depth = depth - shape[0] + shape[1]; continue; }
                        int index = shape[0] - depth;
                        if (bytes)
                        {
                            if (index != 0) return false;
                            int intrinsic = ByteIntrinsic(records[at + 1]);
                            if (intrinsic == StaticByteIntrinsics.WriteUInt16 || intrinsic == StaticByteIntrinsics.WriteUInt32)
                            {
                                Wrote = true;
                                return true;
                            }
                            if (intrinsic != OffsetStaticByteLocation || depth != 2) return false;
                            depth = 1; // Add/AddByteOffset<byte>: follow the derived location
                            continue;
                        }
                        if (index == 1 && CoreStringRange.IsCharacterMemmove(image, layout, heaps, counts, first,
                            0x2b000000u | (uint)records[at + 1])) return true;
                        // Unsafe.AreSame<char>/ByteOffset<char>: either argument, compared or subtracted, never accessed.
                        if (shape[0] == 2 && (IsUnsafe(records[at + 1], "AreSame", UnsafeCalls.AreSameSignature) ||
                            IsUnsafe(records[at + 1], "ByteOffset", UnsafeCalls.ByteOffsetSignature))) return true;
                        // Unsafe.Add<char>(ref location, int | nint | nuint): follow the derived location.
                        if (index != 0 || depth != 2 || !IsAddCharacters(records[at + 1])) return false;
                        depth = 1;
                    }
                    // A closed byte ldobj/stobj (Int32.TryConvertToTruncating<byte>'s `stobj !!0`) is ldind.u1/stind.i1 after
                    // linking; any other type there fails verification, so accepting it here admits nothing else.
                    else if (kind == LoadObject && bytes)
                    {
                        if (depth == 1) return true;
                    }
                    else if (kind == InitializeValue && bytes)
                    {
                        if (depth != 1) return false;
                        Wrote = true; // initobj of a closed byte T stores zero through the location
                        return true;
                    }
                    else if (kind == StoreObject && bytes)
                    {
                        if (depth < 2) return false;
                        if (depth == 2)
                        {
                            Wrote = true;
                            return true;
                        }
                        depth -= 2;
                    }
                    else if ((kind == Call || kind == MemberCall || kind == NewObject) && bytes)
                    {
                        if (!Shape(records, at, shape)) return false;
                        bool construct = kind == NewObject || kind == MemberCall && records[at + 3] == 0x73;
                        int arguments = construct ? shape[0] - 1 : shape[0];
                        if (arguments >= depth) return false; // calls are not followed in byte mode
                        depth = depth - arguments + (construct ? 1 : shape[1]);
                    }
                    else if (kind == Call || kind == MemberCall || kind == NewObject)
                    {
                        if (!Shape(records, at, shape)) return false;
                        bool construct = kind == NewObject || kind == MemberCall && records[at + 3] == 0x73;
                        int arguments = construct ? shape[0] - 1 : shape[0];
                        int pushed = construct ? 1 : shape[1];
                        if (arguments < depth) { depth = depth - arguments + pushed; continue; }
                        int index = arguments - depth;
                        if (construct)
                            return kind == MemberCall && index == 0 && arguments == 2 && IsReadOnlyCharacterView(records[at + 1]);
                        return kind == Call && (records[at + 3] == 0 || records[at + 3] == 1) &&
                            IsReadOnly(records[at + 1], index, nesting + 1);
                    }
                    else return false;
                }
                return false;
            }

            private bool IsUnsafe(int spec, string name, byte[] signature) =>
                UnsafeCalls.IsCharacterCall(image, layout, heaps, counts, first, spec, name, signature);

            private bool IsAddCharacters(int spec) =>
                IsUnsafe(spec, "Add", UnsafeCalls.AddSignature(0x08)) || IsUnsafe(spec, "Add", UnsafeCalls.AddSignature(0x18)) ||
                IsUnsafe(spec, "Add", UnsafeCalls.AddSignature(0x19));

            // CallShape reads a MethodDef row only for Call; a newobj of a MethodDef constructor is read the same way.
            private bool Shape(int[] records, int at, int[] shape)
            {
                if (records[at] != NewObject) return NativeInputPins.CallShape(image, heaps, layout, counts, records, at, shape);
                var probe = new int[Width];
                probe[0] = Call;
                probe[1] = records[at + 1];
                return NativeInputPins.CallShape(image, heaps, layout, counts, probe, 0, shape);
            }

            private int ByteIntrinsic(int spec)
            {
                var reading = new int[MethodSpecifications.Width];
                return MethodSpecifications.Read(image, heaps, layout, counts, spec, reading) < 0 ? 0 :
                    StaticByteIntrinsics.Identify(image, layout, heaps, counts, reading, new int[0]);
            }

            // newobj ReadOnlySpan<char>::.ctor(!0&, int32).
            private bool IsReadOnlyCharacterView(int member)
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0 ||
                    !ImageBytes.MatchesAscii(image, heaps, (uint)reference[4], ".ctor")) return false;
                int blob = reference[5];
                if (blob < 1 || blob >= heaps[1]) return false;
                var next = new int[1];
                int end = heaps[0] + heaps[1];
                int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, end, next);
                int start = next[0];
                if (size != 7 || size > end - start || image[start] != 0x20 || image[start + 1] != 2 || image[start + 2] != 1 ||
                    image[start + 3] != 0x10 || image[start + 4] != 0x13 || image[start + 5] != 0 || image[start + 6] != 8)
                    return false;
                int parent = reference[AssemblyReferences.GenericParent];
                return parent != 0 && ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps,
                    assembly, parent, objects, 0, new int[0]) == CharacterSpan;
            }
        }
    }
}
