using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0163: CoreLib's String.GetHashCode() is Marvin-32 (System.Marvin.ComputeHash32) over the
    // string's UTF-16 bytes with the process seed Marvin.DefaultSeed. CoreLib reaches the bytes through
    // `ref byte` reinterpretation of _firstChar, which this compiler does not lower, so the body is
    // emitted directly over the packed i16 character array. The algorithm is CoreLib's: each 4-byte
    // little-endian block (two code units) is added to p0 and mixed; the tail appends the 0x80 pad byte
    // after the last odd code unit (0x800000 | unit) or alone (0x80); two final mixes; p1 ^ p0.
    // The seed comes from the host (`standardwasm:runtime` / `stringHashSeed`, () -> i64), random per
    // instance as CoreCLR's is per process, so hash flooding stays as hard as on the CLR.
    internal static class StringHashWasm
    {
        private const string Module = "standardwasm:runtime", Member = "stringHashSeed";
        internal const int BodyCapacity = 320, TypeBytes = 4;
        private const int Text = 0, Units = 1, Length = 2, Index = 3, P0 = 4, P1 = 5, Seed = 6;

        // Whether row is CoreLib's `public override int String.GetHashCode()`.
        internal static bool IsStringHash(byte[] image, int[] layout, int[] heaps, int row)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x50) != 0x40 ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "GetHashCode"))
                return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob <= 0 || blob > heaps[1] - 4) return false;
            int at = heaps[0] + blob;
            // HASTHIS, no parameters, returns int32.
            if (image[at] != 3 || image[at + 1] != 0x20 || image[at + 2] != 0 || image[at + 3] != 0x08) return false;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return false;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            return ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System", "String");
        }

        internal static int EntryBytes(int type) => Module.Length + Member.Length + 3 + WasmBinary.UnsignedSize(type);

        internal static int WriteType(byte[] output, int used)
        {
            output[used++] = 0x60;
            output[used++] = 0;
            output[used++] = 1;
            output[used++] = 0x7e; // i64 seed: p0 is its low word, p1 its high word
            return used;
        }

        internal static int WriteEntry(byte[] output, int used, int type)
        {
            used = Win32ErrorWasm.WriteName(output, used, Module);
            used = Win32ErrorWasm.WriteName(output, used, Member);
            output[used++] = 0;
            return WasmBinary.Unsigned(output, used, type);
        }

        // Parameter 0 is the string; the caller's callvirt already checked it for null.
        internal static int WriteBody(byte[] code, int used, int seedImport, int hostImports, int initializer)
        {
            code[used++] = 3; // local groups
            code[used++] = 1; code[used++] = 0x63; // (ref null chars)
            used = WasmBinary.Unsigned(code, used, WasmBinary.HeapType(Chars));
            code[used++] = 4; code[used++] = 0x7f; // length, index, p0, p1
            code[used++] = 1; code[used++] = 0x7e; // seed
            if (initializer >= 0)
            {
                code[used++] = 0x10;
                used = WasmBinary.Unsigned(code, used, hostImports + initializer);
            }
            used = StringWasm.Unwrap(code, Local(code, used, 0x20, Text));
            used = Local(code, used, 0x22, Units);
            code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            used = Local(code, used, 0x21, Length);

            code[used++] = 0x10;
            used = WasmBinary.Unsigned(code, used, seedImport);
            used = Local(code, used, 0x22, Seed);
            code[used++] = 0xa7; // i32.wrap_i64
            used = Local(code, used, 0x21, P0);
            used = Local(code, used, 0x20, Seed);
            code[used++] = 0x42; code[used++] = 32; // i64.const 32
            code[used++] = 0x88; // i64.shr_u
            code[used++] = 0xa7;
            used = Local(code, used, 0x21, P1);

            // Full 4-byte blocks: two code units, the first in the low half.
            code[used++] = 0x02; code[used++] = 0x40; // block
            code[used++] = 0x03; code[used++] = 0x40; // loop
            used = Local(code, used, 0x20, Length);
            used = Local(code, used, 0x20, Index);
            code[used++] = 0x6b; // i32.sub: units left
            used = Const(code, used, 2);
            code[used++] = 0x48; // i32.lt_s
            code[used++] = 0x0d; code[used++] = 1; // br_if out of the block
            used = Local(code, used, 0x20, P0);
            used = MarvinUnit(code, used, 0);
            used = MarvinUnit(code, used, 1);
            used = Const(code, used, 16);
            code[used++] = 0x74; // i32.shl
            code[used++] = 0x72; // i32.or
            code[used++] = 0x6a; // i32.add
            used = Local(code, used, 0x21, P0);
            used = MarvinMix(code, used);
            used = Local(code, used, 0x20, Index);
            used = Const(code, used, 2);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, Index);
            code[used++] = 0x0c; code[used++] = 0; // br loop
            code[used++] = 0x0b;
            code[used++] = 0x0b;

            // Tail: an odd last code unit is followed by the 0x80 pad byte; otherwise the pad stands alone.
            used = Local(code, used, 0x20, Length);
            used = Local(code, used, 0x20, Index);
            code[used++] = 0x6b;
            code[used++] = 0x04; code[used++] = 0x7f; // if (result i32)
            used = MarvinUnit(code, used, 0);
            used = Const(code, used, 0x800000);
            code[used++] = 0x72;
            code[used++] = 0x05; // else
            used = Const(code, used, 0x80);
            code[used++] = 0x0b;
            used = Local(code, used, 0x20, P0);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, P0);
            used = MarvinMix(code, used);
            used = MarvinMix(code, used);
            used = Local(code, used, 0x20, P1);
            used = Local(code, used, 0x20, P0);
            code[used++] = 0x73; // i32.xor
            code[used++] = 0x0b;
            return used;
        }

        // units[index + offset], zero-extended.
        private static int MarvinUnit(byte[] code, int used, int offset)
        {
            used = Local(code, used, 0x20, Units);
            used = Local(code, used, 0x20, Index);
            if (offset != 0)
            {
                used = Const(code, used, offset);
                code[used++] = 0x6a;
            }
            return Gc(code, used, 0x0d, Chars); // array.get_u
        }

        // Marvin's Block(ref p0, ref p1).
        private static int MarvinMix(byte[] code, int used)
        {
            used = MarvinXor(code, used, P1, P0);
            used = MarvinRotate(code, used, P0, 20);
            used = MarvinAdd(code, used, P0, P1);
            used = MarvinRotate(code, used, P1, 9);
            used = MarvinXor(code, used, P1, P0);
            used = MarvinRotate(code, used, P0, 27);
            used = MarvinAdd(code, used, P0, P1);
            return MarvinRotate(code, used, P1, 19);
        }

        private static int MarvinXor(byte[] code, int used, int target, int source)
        {
            used = Local(code, used, 0x20, target);
            used = Local(code, used, 0x20, source);
            code[used++] = 0x73;
            return Local(code, used, 0x21, target);
        }

        private static int MarvinAdd(byte[] code, int used, int target, int source)
        {
            used = Local(code, used, 0x20, target);
            used = Local(code, used, 0x20, source);
            code[used++] = 0x6a;
            return Local(code, used, 0x21, target);
        }

        private static int MarvinRotate(byte[] code, int used, int target, int bits)
        {
            used = Local(code, used, 0x20, target);
            used = Const(code, used, bits);
            code[used++] = 0x77; // i32.rotl
            return Local(code, used, 0x21, target);
        }
    }
}
