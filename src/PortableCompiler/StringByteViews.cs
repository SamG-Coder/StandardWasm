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
        // CoreLibCallLowering rule: the match and rewrite at one slot.
        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, records = scan.Records, clauses = scan.Clauses;
            // `ldfld String::_stringLength` is the string's Length.
            if (records[slot] == GetField && records[slot + 3] == 0 &&
                StringMetadata.IsLengthDefinition(image, heaps, layout, records[slot + 1]))
            {
                records[slot] = StringLength;
                records[slot + 1] = 0;
                return;
            }
            if (records[slot] != FieldAddress || records[slot + 3] != 0 ||
                !StringMetadata.IsFirstCodeUnitDefinition(image, heaps, layout, records[slot + 1])) return;
            int next = records[slot + 2] * Width;
            if (next >= records.Length || records[next] != MethodSpecCall || records[next + 3] != 0 ||
                ValueOperands.Entry(records, next / Width, clauses)) return;
            int[] counts = scan.Counts();
            if (counts == null) { scan.Stop(); return; }
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, records[next + 1], spec) < 0) return;
            int target = spec[MethodSpecifications.Target], arguments = spec[MethodSpecifications.Arguments];
            // Unsafe.As<char, byte>(ref char)
            if ((target & 1) != 0 || spec[MethodSpecifications.Arity] != 2 ||
                arguments + 2 != spec[MethodSpecifications.End] || image[arguments] != 0x03 || image[arguments + 1] != 0x05 ||
                !UnsafeCalls.IsCoreAsLocation(image, layout, heaps, counts, target >> 1)) return;
            records[slot] = StringByteView;
            records[slot + 1] = 0;
            records[next] = Nop;
            records[next + 1] = 0;
        }
    }
}
