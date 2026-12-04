using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Decision 0222 (lane C2, #329): System.Private.Windows.Core's SpanReader<T>, which System.Drawing's Icon.Initialize
    // uses to parse an icon's directory, advances through
    //
    //   private void UnsafeAdvance(int count) => UncheckedSlice(ref _unread, count, _unread.Length - count);
    //   private static void UncheckedSlice(ref ReadOnlySpan<T> span, int start, int length) =>
    //       span = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.Add(ref MemoryMarshal.GetReference(span), (nint)(uint)start), length);
    //
    // which passes a byref to a span field, which StandardWasm does not represent. Every caller in SpanReader passes
    // 0 <= count <= _unread.Length (it checks the length first), so the pair is exactly `_unread = _unread.Slice(count)`.
    // When the method is SpanReader`1::UnsafeAdvance of a type in namespace System, its 26-byte body is exactly the one
    // above, and its callee is SpanReader`1::UncheckedSlice with exactly the 31-byte body above (tokens checked by role,
    // opcodes byte for byte), the records become
    //   ldarg.0; ldarg.0; ldfld _unread; ldarg.1; SpanSlice(1); stfld _unread; ret
    // Any other body keeps its existing records and diagnostics.
    internal static class SpanReaderAdvance
    {
        internal static bool Lower(byte[] image, int[] layout, int[] heaps, int row, int[] body, int[] records, int[] objects,
            int context)
        {
            if (body[1] != 26 || records.Length < 26 * Width) return false;
            uint at = (uint)body[0];
            // 02 7C f 03 02 7C f 28 len 03 59 28 slice 2A
            if (image[at] != 0x02 || image[at + 1] != 0x7c || image[at + 6] != 0x03 || image[at + 7] != 0x02 ||
                image[at + 8] != 0x7c || image[at + 13] != 0x28 || image[at + 18] != 0x03 || image[at + 19] != 0x59 ||
                image[at + 20] != 0x28 || image[at + 25] != 0x2a) return false;
            uint field = U32(image, at + 2);
            if (U32(image, at + 9) != field || field >> 24 != 0x0a) return false;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return false;
            int type = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (!ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type, "System", "SpanReader`1") ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "UnsafeAdvance") ||
                (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x17) != 0x01) return false; // private instance
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, (int)(field & 0xffffff), reference, allowClosedParent: true) < 0 ||
                !MatchesAscii(image, heaps, (uint)reference[4], "_unread")) return false;
            if (!IsMember(image, layout, heaps, U32(image, at + 14), "get_Length") ||
                !IsUncheckedSlice(image, layout, heaps, counts, first, type, U32(image, at + 21))) return false;
            // The span type of _unread in this instantiation.
            int fieldRow = FieldRow(image, layout, heaps, type, reference[4]);
            if (fieldRow <= 0 || context < ObjectLayouts.FirstClass) return false;
            int spanType = ObjectLayouts.FieldType(objects, context, fieldRow);
            if (!SignatureTypes.IsSpan(spanType)) return false;

            int w = Width, linked = records[1 * w + 3];
            for (int slot = 0; slot < 26; slot++)
                for (int k = 0; k < w; k++) records[slot * w + k] = 0;
            Set(records, 0, Load, 0, 1, 0);                      // ldarg.0 (the receiver of stfld)
            Set(records, 1, Load, 0, 2, 0);                      // ldarg.0
            Set(records, 2, GetField, (int)(field & 0xffffff), 6, linked); // ldfld _unread
            Set(records, 6, Load, 1, 7, 0);                      // ldarg.1
            Set(records, 7, SpanSlice, 1, 8, spanType);          // .Slice(count)
            Set(records, 8, SetField, (int)(field & 0xffffff), 25, linked); // stfld _unread
            Set(records, 25, Return, 0, 26, 0);
            return true;
        }

        private static void Set(int[] records, int pc, int kind, int operand, int next, int extra)
        {
            records[pc * Width] = kind;
            records[pc * Width + 1] = operand;
            records[pc * Width + 2] = next;
            records[pc * Width + 3] = extra;
        }

        private static bool IsMember(byte[] image, int[] layout, int[] heaps, uint token, string name)
        {
            if (token >> 24 != 0x0a) return false;
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, (int)(token & 0xffffff), reference, allowClosedParent: true) >= 0 &&
                MatchesAscii(image, heaps, (uint)reference[4], name);
        }

        // SpanReader`1::UncheckedSlice: private static, and its body is exactly
        // 02 02 71 t 28 GetReference 03 E0 28 Add 04 28 CreateReadOnlySpan 81 t 2A (31 bytes).
        private static bool IsUncheckedSlice(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int type, uint token)
        {
            int row;
            if (token >> 24 == 0x06) row = (int)(token & 0xffffff);
            else if (token >> 24 == 0x0a)
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, (int)(token & 0xffffff), reference, allowClosedParent: true) < 0 ||
                    !MatchesAscii(image, heaps, (uint)reference[4], "UncheckedSlice")) return false;
                row = MethodByName(image, layout, heaps, type, "UncheckedSlice");
            }
            else return false;
            if (row < 1 || row > counts[6] || ObjectLayouts.Owner(image, heaps, layout, row, false) != type ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "UncheckedSlice") ||
                (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x17) != 0x11) return false; // private static
            var body = new int[6];
            uint rva = unchecked((uint)MethodDefinitions.ReadColumn(image, layout, row, 0));
            if (rva == 0 || MethodBodies.Read(image, rva, body) != 0 || body[1] != 31 || body[5] != 0) return false;
            uint at = (uint)body[0];
            return image[at] == 0x02 && image[at + 1] == 0x02 && image[at + 2] == 0x71 && image[at + 7] == 0x28 &&
                image[at + 12] == 0x03 && image[at + 13] == 0xe0 && image[at + 14] == 0x28 && image[at + 19] == 0x04 &&
                image[at + 20] == 0x28 && image[at + 25] == 0x81 && image[at + 30] == 0x2a;
        }

        private static int MethodByName(byte[] image, int[] layout, int[] heaps, int type, string name)
        {
            var range = new int[2];
            if (ObjectLayouts.MethodRange(image, heaps, layout, type, range) < 0) return 0;
            for (int row = range[0]; row < range[1]; row++)
                if (MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), name)) return row;
            return 0;
        }

        private static int FieldRow(byte[] image, int[] layout, int[] heaps, int type, int name)
        {
            var shape = new int[6];
            if (ObjectLayouts.ReadShape(image, heaps, layout, type, shape, true) < 0) return 0;
            var record = new int[3];
            for (int field = shape[1]; field < shape[1] + shape[2]; field++)
            {
                AssemblyReferences.ReadField(image, layout, shape[0], field, record);
                if ((record[0] & 0x10) == 0 && AssemblyReferences.SameString(image, heaps, record[1], image, heaps, name)) return field;
            }
            return 0;
        }
    }
}
