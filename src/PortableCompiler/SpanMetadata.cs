using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class SpanMetadata
    {
        internal static bool IsDefinition(byte[] image, int[] layout, int[] heaps, int coded, bool writable = false)
        {
            return IsPlatformType(image, layout, heaps, coded, "System", writable ? "Span`1" : "ReadOnlySpan`1");
        }

        internal static bool IsPlatformType(byte[] image, int[] layout, int[] heaps,
            int coded, string space, string name)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return false;
            int row = coded >> 2;
            if ((coded & 3) == 0)
                return PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                    ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, row, space, name);
            if ((coded & 3) != 1) return false;
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadType(image, heaps, layout, row, reference) >= 0 &&
                MatchReference(image, layout, heaps, counts, reference, space, name);
        }

        internal static bool MatchReference(byte[] image, int[] layout, int[] heaps, int[] counts,
            int[] reference, string space, string name, bool includeMemory = false)
        {
            return reference[AssemblyReferences.Depth] == 0 &&
                MatchesAscii(image, heaps, (uint)reference[2], name) &&
                MatchesAscii(image, heaps, (uint)reference[3], space) &&
                PlatformAssemblyIdentity.IsPlatformAssembly(image, heaps, layout, counts,
                    reference[AssemblyReferences.AssemblyRow], includeRuntimeExtensions: false, includeMemory: includeMemory);
        }

        // TBuffer, TElement or just TElement. The returned span must be the
        // platform generic definition, not a similarly named application type.
        internal static bool MatchesFactorySignature(byte[] image, int[] layout, int[] heaps,
            int blob, int arity, int resultArgument, int inputArgument)
        {
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int length = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int start = next[0];
            if (length < 13 || length > limit - start || image[start] != 0x10 ||
                image[start + 1] != arity || image[start + 2] != 2 ||
                image[start + 3] != 0x15 || image[start + 4] != 0x11) return false;

            int end = start + length;
            int span = CompressedUnsigned(image, start + 5, end, next);
            int at = next[0];
            return span > 0 && end - at == 7 && IsDefinition(image, layout, heaps, span) &&
                image[at] == 1 && image[at + 1] == 0x1e && image[at + 2] == resultArgument &&
                image[at + 3] == 0x10 && image[at + 4] == 0x1e && image[at + 5] == inputArgument &&
                image[at + 6] == 8;
        }

        // Identify the platform string overload by its signature and arity,
        // including MethodDef calls from the original CoreLib.
        internal static int StringAsSpanArity(byte[] image, int[] layout, int[] heaps, int row, bool member)
        {
            if (row < 1) return 0;
            const string space = "System";
            const string type = "MemoryExtensions";
            const string method = "AsSpan";
            int blob;
            if (member)
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference) < 0 ||
                    !MatchesAscii(image, heaps, (uint)reference[4], method)) return 0;
                var counts = new int[45];
                if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                    !MatchReference(image, layout, heaps, counts, reference, space, type, includeMemory: true)) return 0;
                blob = reference[5];
            }
            else
            {
                if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), method) ||
                    (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0) return 0;
                var counts = new int[45];
                int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
                if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return 0;
                int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (!ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, space, type)) return 0;
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }

            if (blob < 1 || blob >= heaps[1]) return 0;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int start = next[0];
            if (size < 8 || size > limit - start || image[start] != 0 ||
                image[start + 2] != 0x15 || image[start + 3] != 0x11) return 0;
            int arity = image[start + 1];
            if (arity < 1 || arity > 3) return 0;
            int end = start + size;
            int span = CompressedUnsigned(image, start + 4, end, next);
            int at = next[0];
            if (span < 1 || end - at != arity + 2 || image[at] != 1 || image[at + 1] != 3 ||
                image[at + 2] != 0x0e || !IsDefinition(image, layout, heaps, span)) return 0;
            for (int operand = 1; operand < arity; operand++)
                if (image[at + 2 + operand] != SignatureReader.Int32) return 0;
            return arity;
        }

        // True when a span member's closed parent is ReadOnlySpan<char> or (#273) ReadOnlySpan<byte>: a read-only
        // native view constructor.
        internal static bool IsReadOnlyViewInstantiation(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int[] objects)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0) return false;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0) return false;
            int type = ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps,
                owner, parent, objects, context, methodArguments);
            return type == CharacterSpan || type == ReadOnlyByteSpan;
        }

        // The span stack type of a member's declaring Span<T>/ReadOnlySpan<T> instantiation, or 0.
        internal static int DeclaringSpanType(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int[] objects)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0) return 0;
            int parent = reference[AssemblyReferences.GenericParent];
            return parent == 0 ? 0 : ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps,
                owner, parent, objects, context, methodArguments);
        }

        internal static int ClassifySpanCall(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int[] objects, bool constructor)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0)
                return 0;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0) return 0;
            if (!MatchesAscii(image, heaps, (uint)reference[4], constructor ? ".ctor" : "op_Implicit")) return 0;
            int type = ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps,
                owner, parent, objects, context, methodArguments);
            // ReadOnlySpan<char> is admitted for its (void*, int) native-view constructor and (#273) for
            // its char[] conversions (ReadOnlyCharacterArraySpan).
            bool value = IsValueSpan(type); // decision 0211
            bool strings = IsReferenceSpan(type); // decision 0213
            // ReadOnlySpan<int> is admitted for its ranged array constructor only (#232, below).
            if (!IsWritableSpan(type) && type != ReadOnlyByteSpan && type != CharacterSpan &&
                !(type == ReadOnlyInt32Span && constructor) && !value && !strings) return 0;

            int blob = reference[5];
            if (blob < 1 || blob >= heaps[1]) return 0;
            int limit = heaps[0] + heaps[1];
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int start = next[0];
            if (size < 3 || size > limit - start) return 0;
            if (constructor)
            {
                // instance void .ctor(!0[], int32, int32).
                bool ranged = size == 8 && U32(image, (uint)start) == 0x1d010320 &&
                    U32(image, (uint)(start + 4)) == 0x08080013;
                bool native = size == 6 && U32(image, (uint)start) == 0x0f010220 && U16(image, (uint)(start + 4)) == 0x0801;
                // Decision 0211: a value span over T[], or over this method's own stackalloc (proved by the caller).
                // Decisions 0211/0213: .ctor(!0[], int, int) views part of the array (String.JoinCore), and (#232) for
                // char and Int32 spans too (MemoryExtensions.AsSpan(T[], int, int)).
                if ((value || strings || PrimitiveArrayVector(type) != 0) && ranged) return BranchIl.ValueArrayRangeSpan;
                // #232: instance void .ctor(!0&, int32): a span from a reference and a length (LocationAsSpan).
                if (size == 7 && U32(image, (uint)start) == 0x10010220 && U16(image, (uint)(start + 4)) == 0x0013 &&
                    image[start + 6] == 0x08 && (PrimitiveArrayVector(type) != 0 || type == ReadOnlyByteSpan || type == WritableByteSpan))
                    return BranchIl.LocationAsSpan;
                if (type == ReadOnlyInt32Span) return 0;
                if (value)
                    return native ? BranchIl.StackValueSpan :
                        size == 6 && U32(image, (uint)start) == 0x1d010120 && U16(image, (uint)(start + 4)) == 0x0013
                            ? BranchIl.ValueArrayAsSpan : 0;
                // Decision 0213: a ReadOnlySpan<string> only views a string[] (its .ctor(!0[])).
                if (strings)
                    return size == 6 && U32(image, (uint)start) == 0x1d010120 && U16(image, (uint)(start + 4)) == 0x0013
                        ? BranchIl.ValueArrayAsSpan : 0;
                // #273: instance void .ctor(void*, int) gives a native byte view, as for characters;
                // .ctor(!0[]) falls through to the array conversion below.
                if (type == WritableByteSpan && (ranged || native))
                    return ranged ? BranchIl.WritableByteArraySpan : BranchIl.NativeByteSpan;
                if (type == WritableInt32Span && native) return BranchIl.NativeInt32Span;
                if (type == ReadOnlyByteSpan && ranged) return BranchIl.ReadOnlyByteArraySpan;
                // #273: ReadOnlySpan<byte>(void*, int), a read-only native byte view (operand 1).
                if (type == ReadOnlyByteSpan && native) return BranchIl.NativeByteSpan;
                // instance void .ctor(void*, int), including ReadOnlySpan<char>'s native view (NativeSpanPins).
                if ((type == WritableCharacterSpan || type == CharacterSpan) && native) return BranchIl.NativeCharacterSpan;
                // instance void .ctor(!0[]); any other ReadOnlySpan<char> constructor gives 0 below.
                return size == 6 && U32(image, (uint)start) == 0x1d010120 &&
                    U16(image, (uint)(start + 4)) == 0x0013
                    ? type == ReadOnlyByteSpan ? BranchIl.ByteArrayAsSpan : type == WritableInt32Span ? BranchIl.Int32ArrayAsSpan :
                        type == WritableByteSpan ? BranchIl.WritableByteArrayAsSpan :
                        type == CharacterSpan ? BranchIl.ReadOnlyCharacterArraySpan : BranchIl.CharacterArrayAsSpan : 0;
            }

            if (image[start] != 0 || image[start + 1] != 1) return 0;
            int end = start + size;
            int arrayParameter = OpenSpan(image, layout, heaps, start + 2, end, next, IsWritableSpan(type) || value);
            if (arrayParameter >= 0 && end - arrayParameter == 3 && image[arrayParameter] == 0x1d &&
                image[arrayParameter + 1] == 0x13 && image[arrayParameter + 2] == 0)
                return type == ReadOnlyByteSpan ? BranchIl.ByteArrayAsSpan :
                    type == WritableCharacterSpan ? BranchIl.CharacterArrayAsSpan :
                    // #273: ReadOnlySpan<char>.op_Implicit(char[]), for example from a null array.
                    type == CharacterSpan ? BranchIl.ReadOnlyCharacterArraySpan :
                    // #273: Span<int>.op_Implicit(int[]), as NumberToStringFormat grows thousandsSepPos.
                    type == WritableInt32Span ? BranchIl.Int32ArrayAsSpan :
                    // #273: Span<byte>/Span<bool>.op_Implicit(byte[]/bool[]), as TryGetSingleRange's new bool[range].
                    type == WritableByteSpan ? BranchIl.WritableByteArrayAsSpan :
                    value || strings ? BranchIl.ValueArrayAsSpan : 0;
            if (type == ReadOnlyByteSpan || type == CharacterSpan || value || strings) return 0;

            int parameter = OpenSpan(image, layout, heaps, start + 2, end, next, false);
            if (parameter < 0) return 0;
            return OpenSpan(image, layout, heaps, parameter, end, next, true) == end
                ? type == WritableByteSpan ? BranchIl.ByteSpanAsReadOnly : BranchIl.SpanAsReadOnly : 0;
        }

        // The MemberRef signature uses the declaring Span<T> argument. Its
        // TypeSpec parent has already proved the closed element argument.
        internal static int OpenSpan(byte[] image, int[] layout, int[] heaps,
            int at, int end, int[] next, bool writable)
        {
            if (end - at < 6 || image[at] != 0x15 || image[at + 1] != 0x11) return -2;
            int span = CompressedUnsigned(image, at + 2, end, next);
            at = next[0];
            if (span <= 0 || end - at < 3 || image[at] != 1 ||
                image[at + 1] != 0x13 || image[at + 2] != 0 || !IsDefinition(image, layout, heaps, span, writable))
                return -2;
            return at + 3;
        }

        // #273: 1 + the CharacterSpanCompareWasm mode for MemoryExtensions.SequenceEqual, StartsWith or EndsWith
        // <T>(ReadOnlySpan<T>, ReadOnlySpan<T>), or 0. The caller checks that T is char.
        // #232: static Span<T> MemoryExtensions.AsSpan<T>(T[], int start) (a startup trap on G4's list, CoreLib 6495):
        // 10 01 02, 15 11 <Span`1> 01 1e 00, 1d 1e 00, 08. The MethodSpec's single argument is checked by the caller.
        internal static bool IsArrayTailAsSpan(byte[] image, int[] layout, int[] heaps, int[] counts, int target)
        {
            int row = target >> 1, blob, name;
            if ((target & 1) == 0)
            {
                if (row < 1 || row > counts[6] || (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0) return false;
                int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (owner < 1 || !IsPlatformType(image, layout, heaps, owner << 2, "System", "MemoryExtensions")) return false;
                name = MethodDefinitions.ReadColumn(image, layout, row, 3);
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            else
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference) < 0 ||
                    !MatchReference(image, layout, heaps, counts, reference, "System", "MemoryExtensions", includeMemory: true))
                    return false;
                name = reference[4];
                blob = reference[5];
            }
            if (!MatchesAscii(image, heaps, (uint)name, "AsSpan") || blob < 1 || blob >= heaps[1]) return false;
            var cursor = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, cursor);
            int at = cursor[0], end = at + size;
            if (size < 12 || size > limit - at || image[at] != 0x10 || image[at + 1] != 1 || image[at + 2] != 2 ||
                image[at + 3] != 0x15 || image[at + 4] != 0x11) return false;
            int span = CompressedUnsigned(image, at + 5, end, cursor);
            at = cursor[0];
            // <Span`1> 01 1e 00 (Span<!!0>), then 1d 1e 00 (!!0[]) and 08 (int32).
            return span > 0 && IsDefinition(image, layout, heaps, span, writable: true) && end - at == 7 &&
                image[at] == 1 && image[at + 1] == 0x1e && image[at + 2] == 0 &&
                image[at + 3] == 0x1d && image[at + 4] == 0x1e && image[at + 5] == 0 && image[at + 6] == 0x08;
        }

        internal static int ReadOnlySpanComparison(byte[] image, int[] layout, int[] heaps, int[] counts, int target)
        {
            int row = target >> 1, blob, name;
            if ((target & 1) == 0)
            {
                if (row < 1 || row > counts[6] || (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0) return 0;
                int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (owner < 1 || !IsPlatformType(image, layout, heaps, owner << 2, "System", "MemoryExtensions")) return 0;
                name = MethodDefinitions.ReadColumn(image, layout, row, 3);
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            else
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference) < 0 ||
                    !MatchReference(image, layout, heaps, counts, reference, "System", "MemoryExtensions", includeMemory: true))
                    return 0;
                name = reference[4];
                blob = reference[5];
            }
            int mode = MatchesAscii(image, heaps, (uint)name, "SequenceEqual") ? CharacterSpanCompareWasm.SequenceEqual :
                // #273: SequenceCompareTo<char>, as CompareInfo.Compare's ordinal path and MemoryExtensions.Equals reach it.
                MatchesAscii(image, heaps, (uint)name, "SequenceCompareTo") ? CharacterSpanCompareWasm.SequenceCompareTo :
                MatchesAscii(image, heaps, (uint)name, "StartsWith") ? CharacterSpanCompareWasm.StartsWith :
                MatchesAscii(image, heaps, (uint)name, "EndsWith") ? CharacterSpanCompareWasm.EndsWith :
                // #232: int IndexOf<T>(ReadOnlySpan<T>, ReadOnlySpan<T>), as String.MakeSeparatorList finds string separators.
                MatchesAscii(image, heaps, (uint)name, "IndexOf") ? CharacterSpanCompareWasm.IndexOf :
                // #232: int IndexOfAny<T>(ReadOnlySpan<T>, ReadOnlySpan<T> values), a startup trap at CoreLib 6604.
                MatchesAscii(image, heaps, (uint)name, "IndexOfAny") ? CharacterSpanCompareWasm.IndexOfAny : -1;
            if (mode < 0 || blob < 1 || blob >= heaps[1]) return 0;
            var cursor = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, cursor);
            int at = cursor[0];
            // static bool M<T>(ReadOnlySpan<T>, ReadOnlySpan<T>), or static int SequenceCompareTo<T>(...)
            uint header = mode == CharacterSpanCompareWasm.SequenceCompareTo || mode == CharacterSpanCompareWasm.IndexOf ||
                mode == CharacterSpanCompareWasm.IndexOfAny ? 0x08020110u : 0x02020110u;
            if (size < 12 || size > limit - at || U32(image, (uint)at) != header) return 0;
            cursor[0] = at + 4;
            int end = at + size;
            for (int parameter = 0; parameter < 2; parameter++)
            {
                int span = SignatureReader.ReadSingleArgumentValue(image, cursor, end);
                if (span < 1 || !IsDefinition(image, layout, heaps, span) ||
                    !SignatureReader.TakeElement(image, cursor, end, 0x1e) ||
                    !SignatureReader.TakeElement(image, cursor, end, 0)) return 0;
            }
            return cursor[0] == end ? mode + 1 : 0;
        }

        internal static int ReadOnlySearchArity(byte[] image, int[] layout, int[] heaps, int[] counts, int target)
        {
            int row = target >> 1;
            int blob, arity;
            if ((target & 1) == 0)
            {
                if (row < 1 || row > counts[6] ||
                    (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0) return 0;
                arity = SearchArity(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 3));
                if (arity == 0) return 0;
                int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (owner < 1 || !IsPlatformType(image, layout, heaps, owner << 2, "System", "MemoryExtensions"))
                    return 0;
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            else
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference) < 0) return 0;
                arity = SearchArity(image, heaps, reference[4]);
                if (arity == 0 ||
                    !MatchReference(image, layout, heaps, counts, reference, "System", "MemoryExtensions", includeMemory: true))
                    return 0;
                blob = reference[5];
            }

            if (blob < 1 || blob >= heaps[1]) return 0;
            var cursor = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, cursor);
            int at = cursor[0];
            // static int [Last]IndexOf<T>(ReadOnlySpan<T>, T), static int [Last]IndexOfAny<T>(ReadOnlySpan<T>, T, T),
            // or static bool EndsWith<T>/StartsWith<T>(ReadOnlySpan<T>, T).
            int direction = arity & SearchModes;
            arity &= ~SearchModes;
            int mode = direction >> 8;
            // #232: IndexOfAny<T>(ReadOnlySpan<T>, T, T, T), three needles (a startup trap at CoreLib 6602).
            if (mode == CharacterSpanSearchWasm.Forward && arity == 3 && size >= 16 && size <= limit - at &&
                U32(image, (uint)at) == (0x08000110u | 4u << 16)) arity = 4;
            uint result = mode == CharacterSpanSearchWasm.EndsWith || mode == CharacterSpanSearchWasm.StartsWith ||
                mode == CharacterSpanSearchWasm.Contains
                ? 0x02000110u : 0x08000110u;
            if (size < 8 + 2 * arity || size > limit - at ||
                U32(image, (uint)at) != (result | (uint)arity << 16)) return 0;
            cursor[0] = at + 4;
            int end = at + size;
            int span = SignatureReader.ReadSingleArgumentValue(image, cursor, end);
            if (span < 1 || !IsDefinition(image, layout, heaps, span)) return 0;
            for (int element = 0; element < arity; element++)
                if (!SignatureReader.TakeElement(image, cursor, end, 0x1e) ||
                    !SignatureReader.TakeElement(image, cursor, end, 0)) return 0;
            return cursor[0] == end ? arity | direction : 0;
        }

        // The value count of a character search, plus its CharacterSpanSearchWasm mode shifted by
        // eight bits (#273): LastIndexOf forms scan backward, EndsWith/StartsWith test one end, and
        // IndexOfAnyInRange matches an inclusive range.
        internal const int SearchModes = 0x700;

        internal static int SearchMode(int arity) => (arity & SearchModes) >> 8;

        private static int SearchArity(byte[] image, int[] heaps, int name) =>
            MatchesAscii(image, heaps, (uint)name, "IndexOf") ? 2 :
                MatchesAscii(image, heaps, (uint)name, "IndexOfAny") ? 3 :
                MatchesAscii(image, heaps, (uint)name, "LastIndexOf") ? CharacterSpanSearchWasm.Last << 8 | 2 :
                MatchesAscii(image, heaps, (uint)name, "LastIndexOfAny") ? CharacterSpanSearchWasm.Last << 8 | 3 :
                MatchesAscii(image, heaps, (uint)name, "EndsWith") ? CharacterSpanSearchWasm.EndsWith << 8 | 2 :
                MatchesAscii(image, heaps, (uint)name, "StartsWith") ? CharacterSpanSearchWasm.StartsWith << 8 | 2 :
                // #273: IndexOfAnyInRange(span, low, high), as TextInfo.ToLowerAsciiInvariant searches for 'A'..'Z'.
                MatchesAscii(image, heaps, (uint)name, "IndexOfAnyInRange") ? CharacterSpanSearchWasm.InRange << 8 | 3 :
                // #593: bool Contains<T>(ReadOnlySpan<T>, T) and ContainsAny<T>(ReadOnlySpan<T>, T, T), as FrameworkName..ctor
                // tests its argument for ','. Their generic bodies reinterpret the span (Unsafe.As<char, short>).
                MatchesAscii(image, heaps, (uint)name, "Contains") ? CharacterSpanSearchWasm.Contains << 8 | 2 :
                MatchesAscii(image, heaps, (uint)name, "ContainsAny") ? CharacterSpanSearchWasm.Contains << 8 | 3 : 0;

        // tryCopy (Stage 621): bool TryCopyTo(Span<T>) instead of void CopyTo(Span<T>).
        internal static bool IsCharacterCopyTo(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int sourceType, int[] objects, bool tryCopy = false)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0 ||
                !MatchesAscii(image, heaps, (uint)reference[4], tryCopy ? "TryCopyTo" : "CopyTo")) return false;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0 || ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps, owner,
                parent, objects, context, methodArguments) != sourceType) return false;
            var cursor = new int[1];
            int end = SignatureReader.ReadInstance(image, heaps, reference[5], 1, cursor);
            return end >= 0 && SignatureReader.TakeElement(image, cursor, end, tryCopy ? SignatureReader.Boolean : SignatureReader.Void) &&
                OpenSpan(image, layout, heaps, cursor[0], end, cursor, true) == end;
        }

        // A negative result denotes inequality on the same verified span type.
        internal static int CharacterEquality(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int[] objects)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0)
                return 0;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0) return 0;
            uint name = (uint)reference[4];
            bool unequal = MatchesAscii(image, heaps, name, "op_Inequality");
            if (!unequal && !MatchesAscii(image, heaps, name, "op_Equality")) return 0;
            int type = ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps, owner,
                parent, objects, context, methodArguments);
            bool writable = type == WritableCharacterSpan;
            if (!writable && type != CharacterSpan) return 0;
            var cursor = new int[1];
            int end = SignatureReader.ReadStatic(image, heaps, reference[5], 2, cursor);
            if (end < 0 || !SignatureReader.TakeElement(image, cursor, end, SignatureReader.Boolean)) return 0;
            int second = OpenSpan(image, layout, heaps, cursor[0], end, cursor, writable);
            return second >= 0 && OpenSpan(image, layout, heaps, second, end, cursor, writable) == end
                ? unequal ? -type : type : 0;
        }

        internal static bool IsSingleElementConstructor(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int[] objects, int spanType)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0 ||
                reference[AssemblyReferences.GenericParent] == 0 ||
                !MatchesAscii(image, heaps, (uint)reference[4], ".ctor")) return false;
            uint blob = (uint)reference[5], at = (uint)heaps[0] + blob;
            // instance void .ctor(!0&), on the exact platform readonly span.
            if (!Fits(blob, 7, (uint)heaps[1]) || image[at] != 6 ||
                U32(image, at + 1) != 0x10010120 || U16(image, at + 5) != 0x0013) return false;
            return ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps, owner,
                reference[AssemblyReferences.GenericParent], objects, context, methodArguments) == spanType;
        }

        internal static bool IsBytePointerConstructor(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int[] objects)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0 ||
                reference[AssemblyReferences.GenericParent] == 0 ||
                !MatchesAscii(image, heaps, (uint)reference[4], ".ctor")) return false;
            uint blob = (uint)reference[5], at = (uint)heaps[0] + blob;
            // instance void .ctor(void*, int32), on the platform ReadOnlySpan<byte>.
            if (!Fits(blob, 7, (uint)heaps[1]) || image[at] != 6 ||
                U32(image, at + 1) != 0x0f010220 || U16(image, at + 5) != 0x0801) return false;
            return ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps, owner,
                reference[AssemblyReferences.GenericParent], objects, context, methodArguments) == ReadOnlyByteSpan;
        }

        internal static bool IsSlice(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int spanType, int[] objects, int arity)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0 ||
                !MatchesAscii(image, heaps, (uint)reference[4], "Slice")) return false;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0 || ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps,
                owner, parent, objects, context, methodArguments) != spanType) return false;
            var cursor = new int[1];
            int end = SignatureReader.ReadInstance(image, heaps, reference[5], arity, cursor);
            if (end < 0) return false;
            int result = SignatureReader.ReadGenericValue(image, cursor, end, parameter: 0);
            if (result < 1 || !IsDefinition(image, layout, heaps, result, IsWritableSpan(spanType) || IsValueSpan(spanType)))
                return false;
            for (int argument = 0; argument < arity; argument++)
                if (!SignatureReader.TakeElement(image, cursor, end, SignatureReader.Int32)) return false;
            return cursor[0] == end;
        }

        // #232: Span<T>/ReadOnlySpan<T>._reference of the span type itself (MemoryMarshal.GetReference's ldfld).
        internal static bool IsReferenceField(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int spanType, int[] objects)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0 ||
                !MatchesAscii(image, heaps, (uint)reference[4], "_reference")) return false;
            int parent = reference[AssemblyReferences.GenericParent];
            return parent != 0 && ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps, owner,
                parent, objects, context, methodArguments) == spanType;
        }

        internal static bool IsToString(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int spanType, int[] objects)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0 ||
                !MatchesAscii(image, heaps, (uint)reference[4], "ToString")) return false;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0 || ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps, owner,
                parent, objects, context, methodArguments) != spanType) return false;
            var cursor = new int[1];
            int end = SignatureReader.ReadInstance(image, heaps, reference[5], 0, cursor);
            return end >= 0 && SignatureReader.TakeElement(image, cursor, end, 0x0e) && cursor[0] == end;
        }

        internal static int Accessor(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int member, int context, int[] methodArguments, int spanType, int[] objects)
        {
            // Decision 0222: a struct byte view's members are only StructByteSpans' fused shapes; never a byte span's accessors.
            if (spanType == StructByteSpan) return 0;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0)
                return 0;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0) return 0;
            uint name = (uint)reference[4];
            bool length = MatchesAscii(image, heaps, name, "get_Length");
            bool empty = MatchesAscii(image, heaps, name, "get_IsEmpty");
            bool clear = MatchesAscii(image, heaps, name, "Clear");
            bool fill = MatchesAscii(image, heaps, name, "Fill");
            bool toArray = MatchesAscii(image, heaps, name, "ToArray");
            if (!length && !empty && !clear && !fill && !toArray && !MatchesAscii(image, heaps, name, "get_Item")) return 0;
            if (ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps,
                owner, parent, objects, context, methodArguments) != spanType) return 0;
            int blob = reference[5];
            if (toArray)
            {
                // #232: instance !0[] ToArray() (20 00 1d 13 00) on a char, byte/bool or Int32 span.
                if (ToArrayVector(spanType) == 0 || blob < 1 || blob >= heaps[1]) return 0;
                var arrayCursor = new int[1];
                int arrayLimit = heaps[0] + heaps[1];
                int arraySize = CompressedUnsigned(image, heaps[0] + blob, arrayLimit, arrayCursor);
                int arrayAt = arrayCursor[0];
                return arraySize == 5 && arraySize <= arrayLimit - arrayAt && image[arrayAt] == 0x20 && image[arrayAt + 1] == 0 &&
                    image[arrayAt + 2] == 0x1d && image[arrayAt + 3] == 0x13 && image[arrayAt + 4] == 0 ? BranchIl.SpanToArray : 0;
            }
            if (fill)
            {
                // Swarm G1 (#329): instance void Fill(!0), only on the writable spans SpanFillWasm emits.
                var fillCursor = new int[1];
                int fillEnd = SignatureReader.ReadInstance(image, heaps, blob, 1, fillCursor);
                return SpanFillWasm.Supports(spanType) && fillEnd >= 0 &&
                    SignatureReader.TakeElement(image, fillCursor, fillEnd, SignatureReader.Void) &&
                    SignatureReader.TakeElement(image, fillCursor, fillEnd, 0x13) && // VAR
                    CompressedUnsigned(image, fillCursor[0], fillEnd, fillCursor) == 0 && fillCursor[0] == fillEnd
                    ? BranchIl.SpanFill : 0;
            }
            if (clear)
            {
                // Decision 0182: instance void Clear(), only on the writable spans SpanClearWasm emits.
                var clearCursor = new int[1];
                int clearEnd = SignatureReader.ReadInstance(image, heaps, blob, 0, clearCursor);
                return SpanClearWasm.Supports(spanType) && clearEnd >= 0 &&
                    SignatureReader.TakeElement(image, clearCursor, clearEnd, SignatureReader.Void) && clearCursor[0] == clearEnd
                    ? BranchIl.SpanClear : 0;
            }
            if (length || empty)
            {
                var cursor = new int[1];
                int signatureEnd = SignatureReader.ReadInstance(image, heaps, blob, 0, cursor);
                int result = length ? SignatureReader.Int32 : SignatureReader.Boolean;
                return signatureEnd >= 0 && SignatureReader.TakeElement(image, cursor, signatureEnd, result) && cursor[0] == signatureEnd
                    ? length ? BranchIl.SpanLength : BranchIl.SpanIsEmpty : 0;
            }
            if (blob < 1 || blob >= heaps[1]) return 0;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int at = next[0];
            if (size < 3 || size > limit - at || image[at] != 0x20) return 0;
            // Decision 0211: a value span's get_Item gives the element cell, as a writable span's does.
            if (IsWritableSpan(spanType) || IsValueSpan(spanType))
                return size == 6 && U32(image, (uint)at) == 0x13100120 &&
                    U16(image, (uint)(at + 4)) == 0x0800 ? BranchIl.SpanAddress : 0;
            if (image[at + 1] != 1 || image[at + 2] != 0x1f) return 0;
            int end = at + size;
            int modifier = CompressedUnsigned(image, at + 3, end, next);
            if (modifier < 1 || end - next[0] != 4 ||
                !IsPlatformType(image, layout, heaps, modifier, "System.Runtime.InteropServices", "InAttribute") ||
                U32(image, (uint)next[0]) != 0x08001310) return 0;
            return BranchIl.SpanRead;
        }
    }
}
