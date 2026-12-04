using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    internal static class StaticByteIntrinsics
    {
        // Operand 3 of OffsetCharacterLocation: CharacterElementOffset adds whole elements,
        // CharacterElementBack subtracts them (Unsafe.Subtract<char>); 0 adds a byte offset.
        internal const int CharacterElementOffset = 1, CharacterElementBack = 2, AddCharacterElements = -OffsetCharacterLocation;

        internal static bool IsLittleEndian(byte[] image, int[] layout, int[] heaps, int row)
        {
            int table = AssemblyReferences.FieldTable(image, heaps, layout);
            if (table < 0) return false;
            var field = new int[3];
            AssemblyReferences.ReadField(image, layout, table, row, field);
            if ((field[0] & 0x30) != 0x30 || !MatchesAscii(image, heaps, (uint)field[1], "IsLittleEndian") ||
                !Fits((uint)field[2], 3, (uint)heaps[1])) return false;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, true);
            if (owner < 1 || !SpanMetadata.IsPlatformType(image, layout, heaps, owner << 2, "System", "BitConverter"))
                return false;
            uint signature = (uint)(heaps[0] + field[2]);
            return U16(image, signature) == 0x0602 && image[signature + 2] == 2;
        }

        // Identify's result for ReadUnaligned<uint>(byte&); the linker records ReadStaticUInt16 with width 4.
        internal const int ReadUInt32 = -1001;
        // Lane C3b (#232): ReadUnaligned<nint|nuint>(byte&), SpanHelpers.LoadNUInt's word reads in SequenceEqual. A native
        // word is 4 bytes on wasm32 (as on the x86 CLR), so it is the same little-endian 4-byte read, typed native int.
        internal const int ReadNativeWord = -1004;
        // Lane A (Stage 840, #232: BinaryReader reading a .resources header through MemoryMarshal.Read<T>): ReadUnaligned<T>(byte&)
        // with T closed to short, long/ulong, float or double. The linker records ReadStaticUInt16 with widths 6 (two bytes,
        // sign-extended), 8 (eight bytes), 12 (four bytes as float) and 13 (eight bytes as double); int shares ReadUInt32's.
        internal const int ReadInt16 = -1005, ReadUInt64 = -1006, ReadSingle = -1007, ReadDouble = -1008;
        // Identify's results for WriteUnaligned<ushort|uint>(byte&, T); the linker records WriteUnalignedBytes.
        internal const int WriteUInt16 = -1002, WriteUInt32 = -1003;

        internal static int Identify(byte[] image, int[] layout, int[] heaps, int[] counts, int[] spec,
            int[] methodArguments)
        {
            int argument = spec[MethodSpecifications.Arguments];
            int end = spec[MethodSpecifications.End];
            if (spec[MethodSpecifications.Arity] != 1 || argument >= end) return 0;
            int key = image[argument];
            if (key == 0x1e && methodArguments != null)
            {
                var afterIndex = new int[1];
                int index = CompressedUnsigned(image, argument + 1, end, afterIndex);
                if (index < 0 || index >= methodArguments.Length || afterIndex[0] != end) return 0;
                // A method argument that closes `!!0` to char or (lane C3b, Guid.TryFormatCore<byte>) byte is the
                // non-generic member over that element.
                if (methodArguments[index] == GenericScalar.Key(3)) key = 3;
                else if (methodArguments[index] == GenericScalar.Key(5)) key = 5;
                else
                {
                    // Lane A (Stage 840): MemoryMarshal.Read<T>'s ReadUnaligned<T> for the fixed-width scalars.
                    key = 0;
                    for (int element = 6; element <= 0x0d && key == 0; element++)
                        if (methodArguments[index] == GenericScalar.Key(element)) key = element;
                    if (key == 0) return 0;
                }
            }
            else if (end != argument + 1) return 0;
            // Char, Byte, UInt16 or UInt32, and (ReadUnaligned only) UInt32 and the native words.
            if (key != 3 && key != 5 && key != 7 && key != 9 && key != 0x18 && key != 0x19 && (key < 6 || key > 0x0d)) return 0;

            int target = spec[MethodSpecifications.Target], row = target >> 1;
            int signature, name;
            bool marshal, unsafeType;
            if ((target & 1) == 0)
            {
                if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                    (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0) return 0;
                int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
                int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (first < 0 || owner < 1) return 0;
                marshal = ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner,
                    "System.Runtime.InteropServices", "MemoryMarshal");
                unsafeType = ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner,
                    "System.Runtime.CompilerServices", "Unsafe");
                signature = MethodDefinitions.ReadColumn(image, layout, row, 4);
                name = MethodDefinitions.ReadColumn(image, layout, row, 3);
            }
            else
            {
                var member = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, member) < 0) return 0;
                marshal = SpanMetadata.MatchReference(image, layout, heaps, counts, member,
                    "System.Runtime.InteropServices", "MemoryMarshal", includeMemory: true);
                unsafeType = SpanMetadata.MatchReference(image, layout, heaps, counts, member,
                    "System.Runtime.CompilerServices", "Unsafe");
                signature = member[5];
                name = member[4];
            }

            if ((!marshal && !unsafeType) || signature < 1 || signature >= heaps[1]) return 0;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + signature, limit, next);
            int start = next[0];
            if (size <= 0 || size > limit - start) return 0;
            if (marshal && (key == 3 || key == 5) && MatchesAscii(image, heaps, (uint)name, "GetReference"))
            {
                if (IsSpanReference(image, layout, heaps, start, start + size, next, writable: key == 3))
                    return key == 3 ? TakeCharacterSpanLocation : TakeStaticByteLocation;
                // GetReference(Span<byte>), as NumberBuffer.DigitsPtr takes over its stackalloc digits:
                // the same (owner, offset) location as the read-only span's.
                if (key == 5 && IsSpanReference(image, layout, heaps, start, start + size, next, writable: true))
                    return TakeStaticByteLocation;
                if (key == 3 && IsSpanReference(image, layout, heaps, start, start + size, next, writable: false))
                    return TakeReadOnlyCharacterLocation;
            }

            if (!unsafeType) return 0;
            // static T& Add<T>(T&, int) on the verified Char location ABI.
            if (key == 3 && size == 10 && MatchesAscii(image, heaps, (uint)name, "Add") &&
                U32(image, (uint)start) == 0x10020110 && U32(image, (uint)(start + 4)) == 0x1e10001e &&
                image[start + 8] == 0 && image[start + 9] == 8) return AddCharacterElements;
            // #273: static T& Add<T>(T&, nint/nuint) over bytes is the same byte offset, as in CoreLib's
            // Number.WriteTwoDigits (Unsafe.Add(ref GetTwoDigitsBytesRef(...), offset)).
            if (key == 5 && size == 10 && MatchesAscii(image, heaps, (uint)name, "Add") &&
                U32(image, (uint)start) == 0x10020110 && U32(image, (uint)(start + 4)) == 0x1e10001e &&
                image[start + 8] == 0 && (image[start + 9] == 0x18 || image[start + 9] == 0x19 || image[start + 9] == 0x08))
                return OffsetStaticByteLocation;
            // static T& AddByteOffset<T>(T&, nint/nuint)
            if ((key == 3 || key == 5) && size == 10 && MatchesAscii(image, heaps, (uint)name, "AddByteOffset") &&
                U32(image, (uint)start) == 0x10020110 && U32(image, (uint)(start + 4)) == 0x1e10001e &&
                image[start + 8] == 0 && (image[start + 9] == 0x18 || image[start + 9] == 0x19))
                return key == 3 ? OffsetCharacterLocation : OffsetStaticByteLocation;
            // static T ReadUnaligned<T>(byte&) over nint or nuint (SpanHelpers.LoadNUInt).
            if ((key == 0x18 || key == 0x19) && size == 7 && MatchesAscii(image, heaps, (uint)name, "ReadUnaligned") &&
                U32(image, (uint)start) == 0x1e010110 && image[start + 4] == 0 &&
                U16(image, (uint)(start + 5)) == 0x0510)
                return ReadNativeWord;
            if (key == 0x18 || key == 0x19) return 0;
            // static T ReadUnaligned<T>(byte&) over uint (Marvin's block reads): ReadStaticUInt16, width 4.
            if (key == 9 && size == 7 && MatchesAscii(image, heaps, (uint)name, "ReadUnaligned") &&
                U32(image, (uint)start) == 0x1e010110 && image[start + 4] == 0 &&
                U16(image, (uint)(start + 5)) == 0x0510)
                return ReadUInt32;
            // #232 (G1b): static void WriteUnaligned<T>(byte&, T) over ushort or uint (Utf8Utility's UTF-8 writers).
            if ((key == 7 || key == 9) && size == 8 && MatchesAscii(image, heaps, (uint)name, "WriteUnaligned") &&
                U32(image, (uint)start) == 0x01020110 && U32(image, (uint)(start + 4)) == 0x001e0510)
                return key == 7 ? WriteUInt16 : WriteUInt32;
            // Lane A (Stage 840): static T ReadUnaligned<T>(byte&) over short, int, long/ulong, float and double.
            if ((key == 6 || key == 8 || key >= 0x0a && key <= 0x0d) && size == 7 && MatchesAscii(image, heaps, (uint)name, "ReadUnaligned") &&
                U32(image, (uint)start) == 0x1e010110 && image[start + 4] == 0 && U16(image, (uint)(start + 5)) == 0x0510)
                return key == 6 ? ReadInt16 : key == 8 ? ReadUInt32 : key == 0x0c ? ReadSingle : key == 0x0d ? ReadDouble : ReadUInt64;
            if (key == 6 || key == 8 || key >= 0x0a && key <= 0x0d) return 0;
            // static T ReadUnaligned<T>(byte&)
            if (key == 7 && size == 7 && MatchesAscii(image, heaps, (uint)name, "ReadUnaligned") &&
                U32(image, (uint)start) == 0x1e010110 && image[start + 4] == 0 &&
                U16(image, (uint)(start + 5)) == 0x0510)
                return ReadStaticUInt16;
            return 0;
        }

        // static T& GetReference<T>(valuetype Span<T> or ReadOnlySpan<T>).
        private static bool IsSpanReference(byte[] image, int[] layout, int[] heaps, int start, int end,
            int[] next, bool writable)
        {
            if (end - start < 12 || U32(image, (uint)start) != 0x10010110 ||
                U32(image, (uint)(start + 4)) != 0x1115001e) return false;
            int span = CompressedUnsigned(image, start + 8, end, next);
            int at = next[0];
            return span > 0 && end - at == 3 && image[at] == 1 && image[at + 1] == 0x1e &&
                image[at + 2] == 0 && SpanMetadata.IsDefinition(image, layout, heaps, span, writable);
        }
    }
}
