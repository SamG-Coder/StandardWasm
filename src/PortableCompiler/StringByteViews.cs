using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // String.GetHashCode (CoreLib) hashes a string's UTF-16 bytes with Marvin:
    //     Marvin.ComputeHash32(ref Unsafe.As<char, byte>(ref _firstChar), (uint)_stringLength * 2, ...)
    // A string's Chars array has no byte view. A string is immutable and the byte location this makes
    // is read only (StaticByteLocation admits no stores), so a fresh little-endian copy of its
    // characters reads exactly as the CLR's view of the same memory, and Marvin's own IL runs over it.
    //     ldflda String::_firstChar; call Unsafe.As<char, byte>  ->  StringByteView; nop
    internal static class StringByteViews
    {
        internal static void Lower(byte[] image, int[] layout, int[] heaps, int[] records, int[] clauses)
        {
            int[] counts = null;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                // `ldfld String::_stringLength` is the string's Length.
                if (records[slot] == GetField && records[slot + 3] == 0 &&
                    StringMetadata.IsLengthDefinition(image, heaps, layout, records[slot + 1]))
                {
                    records[slot] = StringLength;
                    records[slot + 1] = 0;
                    continue;
                }
                if (records[slot] != FieldAddress || records[slot + 3] != 0 ||
                    !StringMetadata.IsFirstCodeUnitDefinition(image, heaps, layout, records[slot + 1])) continue;
                int next = records[slot + 2] * Width;
                if (next >= records.Length || records[next] != MethodSpecCall || records[next + 3] != 0 ||
                    ValueOperands.Entry(records, next / Width, clauses)) continue;
                if (counts == null)
                {
                    counts = new int[45];
                    if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return;
                }
                var spec = new int[MethodSpecifications.Width];
                if (MethodSpecifications.Read(image, heaps, layout, counts, records[next + 1], spec) < 0) continue;
                int target = spec[MethodSpecifications.Target], arguments = spec[MethodSpecifications.Arguments];
                // Unsafe.As<char, byte>(ref char)
                if ((target & 1) != 0 || spec[MethodSpecifications.Arity] != 2 ||
                    arguments + 2 != spec[MethodSpecifications.End] || image[arguments] != 0x03 || image[arguments + 1] != 0x05 ||
                    !UnsafeCalls.IsCoreAsLocation(image, layout, heaps, counts, target >> 1)) continue;
                records[slot] = StringByteView;
                records[slot + 1] = 0;
                records[next] = Nop;
                records[next + 1] = 0;
            }
        }
    }
}
