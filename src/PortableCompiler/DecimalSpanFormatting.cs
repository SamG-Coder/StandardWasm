using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // #232 (int formatting): CoreLib's default-format digit writers, `Number.TryUInt32ToDecStr<char>(uint value,
    // Span<char> destination, out int charsWritten)` and `TryUInt64ToDecStr<char>(ulong, ...)`. Int32/UInt32/Int64/UInt64
    // TryFormat call them for a non-negative value and an empty format, so StringBuilder.Append(int) and interpolation
    // reach them. Their bodies pin `MemoryMarshal.GetReference(destination)` and write the digits through the pointer
    // from a managed callee (UInt32ToDecChars), which this target cannot lend a managed array to.
    //
    // The call lowers to FormatDecimalIntoSpan, the method's own contract: the invariant decimal digits of `value`
    // (EnumFormattingWasm.FormatDecimal, decision 0104) are copied to destination[0..n) when n fits, charsWritten = n
    // and the result is true; otherwise nothing is written to destination, charsWritten = 0 and the result is false,
    // as the CLR body does (IL_0033). Only the UTF-16 instantiation is lowered; TChar = byte (IUtf8SpanFormattable)
    // keeps its body and diagnostic.
    internal static class DecimalSpanFormatting
    {
        // Record operand: the value's width.
        internal const int Narrow = 0, Wide = 1;
        internal const int Capacity = EnumFormattingWasm.Capacity + CharacterSpanCopyWasm.Capacity + 96;

        // For a MethodSpec whose target is CoreLib's System.Number::TryUInt32ToDecStr or TryUInt64ToDecStr with the
        // signature `bool <TChar>(uint32|uint64, Span<!!0>, int32&)`: 1 + its operand (Narrow or Wide). Otherwise 0.
        internal static int Identify(byte[] image, int[] layout, int[] heaps, int[] counts, int[] spec)
        {
            int target = spec[MethodSpecifications.Target];
            if ((target & 1) != 0) return 0; // CoreLib calls its own MethodDef.
            int row = target >> 1;
            if (row < 1 || row > counts[6] || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return 0;
            int name = MethodDefinitions.ReadColumn(image, layout, row, 3);
            bool narrow = MatchesAscii(image, heaps, (uint)name, "TryUInt32ToDecStr");
            if (!narrow && !MatchesAscii(image, heaps, (uint)name, "TryUInt64ToDecStr")) return 0;
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]);
            int declaring = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (first < 0 || declaring < 1 ||
                !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, declaring, "System", "Number")) return 0;
            // 10 01 03 02 (09|0b) 15 11 <Span`1> 01 1e 00 10 08: generic, one type parameter, three parameters,
            // returns bool; uint or ulong; GENERICINST valuetype Span`1<!!0>; byref int32.
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || !Fits((uint)blob, 1, (uint)heaps[1])) return 0;
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, heaps[0] + heaps[1], next);
            int at = next[0], end = at + size;
            if (size < 13 || end > heaps[0] + heaps[1] || image[at] != 0x10 || image[at + 1] != 1 || image[at + 2] != 3 ||
                image[at + 3] != 0x02 || image[at + 4] != (narrow ? 0x09 : 0x0b) ||
                image[at + 5] != 0x15 || image[at + 6] != 0x11) return 0;
            int span = CompressedUnsigned(image, at + 7, end, next);
            at = next[0];
            if (span < 0 || !SpanMetadata.IsPlatformType(image, layout, heaps, span, "System", "Span`1") ||
                at + 5 != end || image[at] != 1 || image[at + 1] != 0x1e || image[at + 2] != 0 ||
                image[at + 3] != 0x10 || image[at + 4] != 0x08) return 0;
            return 1 + (narrow ? Narrow : Wide);
        }
    }
}
