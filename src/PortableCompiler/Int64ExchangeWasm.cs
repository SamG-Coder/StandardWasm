using PeLibrary;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // CoreLib's 64-bit Interlocked InternalCalls over a managed Int64 location (a static Int64 cell,
    // an array element or a field projection). Interlocked.Increment/Add(ref long) reach
    // ExchangeAdd64 through managed IL. The location belongs to the current Wasm agent, and no host
    // callback or suspension intervenes, so each body is atomic.
    internal static class Int64ExchangeWasm
    {
        internal static int WriteBody(byte[] code, int used, byte[] image, int[] layout, int[] heaps, int row,
            int[] signatures, int signature, int arity, ValueFieldProjections projections)
        {
            if (arity < 2 || arity > 3 || signatures[signature] != I64 || signatures[signature + 1] != Int64Location ||
                signatures[signature + 2] != I64 || (arity == 3 && signatures[signature + 3] != I64)) return used;
            // Only bodiless InternalCalls; the managed overloads compile from their IL.
            if (MethodDefinitions.ReadColumn(image, layout, row, 0) != 0 ||
                (MethodDefinitions.ReadColumn(image, layout, row, 1) & 0x1000) == 0) return used;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            // CoreCLR names the private InternalCalls ExchangeAdd64, Exchange64 and CompareExchange64.
            bool compare = arity == 3;
            bool add = !compare && ImageBytes.MatchesAscii(image, heaps, name, "ExchangeAdd64");
            string expected = compare ? "CompareExchange" : add ? "ExchangeAdd64" : "Exchange";
            if (!add)
            {
                if (ImageBytes.MatchesAscii(image, heaps, name, expected + "64")) expected = expected + "64";
                else if (!ImageBytes.MatchesAscii(image, heaps, name, expected)) return used;
            }
            byte[] methodSignature = compare ? new byte[] { 0, 3, 0x0a, 0x10, 0x0a, 0x0a, 0x0a } :
                new byte[] { 0, 2, 0x0a, 0x10, 0x0a, 0x0a };
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                !CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System.Threading", "Interlocked",
                    expected, methodSignature, true))
                return used;
            if (code.Length - used < 96) return -3;

            // Every form returns the original value.
            const int location = 0, operand = 1, comparand = 2;
            int previous = arity;
            code[used++] = 1;
            code[used++] = 1;
            code[used++] = 0x7e; // i64: the original value
            used = ValueFieldProjectionWasm.Read(code, used, 0, location, Longs, Int64Location, projections);
            used = Local(code, used, 0x21, previous);
            if (compare)
            {
                used = Local(code, used, 0x20, previous);
                used = Local(code, used, 0x20, comparand);
                code[used++] = 0x51; // i64.eq
                code[used++] = 0x04; code[used++] = 0x40; // if (void)
            }
            if (add)
            {
                // The sum wraps, as the CLR's ExchangeAdd does. Store it through the operand local.
                used = Local(code, used, 0x20, previous);
                used = Local(code, used, 0x20, operand);
                code[used++] = 0x7c; // i64.add
                used = Local(code, used, 0x21, operand);
            }
            used = ValueFieldProjectionWasm.Write(code, used, 0, location, operand, Longs, Int64Location, projections);
            if (compare) code[used++] = 0x0b;
            used = Local(code, used, 0x20, previous);
            code[used++] = 0x0b;
            return used;
        }
    }
}
