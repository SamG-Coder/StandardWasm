using PeLibrary;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Lane A (Stage 801, #232: SharedArrayPool<T>.InitializeTlsBucketsAndTrimming's Interlocked.Exchange(ref
    // _trimCallbackCreated, true)). Since .NET 9, Interlocked.Exchange<T>(ref T, T) and CompareExchange<T>(ref T, T, T) take
    // primitive T as well as references; C# binds `Exchange(ref bool, bool)` to them. Their IL branches on
    // typeof(T).IsPrimitive and sizeof(T), which the JIT folds. For a closed T whose location is a bool, int/uint or
    // long/ulong cell, the body here is the operation itself, as Int32ExchangeWasm's: read the cell, store the replacement
    // (CompareExchange: only when the old value equals the comparand), return the old value. The cell belongs to this
    // Wasm agent and no host call or suspension occurs between the read and the write, so this is the atomic operation.
    internal static class GenericScalarExchangeWasm
    {
        private static readonly byte[] ExchangeSignature = { 0x10, 1, 2, 0x1e, 0, 0x10, 0x1e, 0, 0x1e, 0 };
        private static readonly byte[] CompareSignature = { 0x10, 1, 3, 0x1e, 0, 0x10, 0x1e, 0, 0x1e, 0, 0x1e, 0 };

        internal static int WriteBody(byte[] code, int used, byte[] image, int[] layout, int[] heaps, int row,
            int[] signatures, int signature, int arity, ValueFieldProjections projections)
        {
            if (arity != 2 && arity != 3) return used;
            int location = signatures[signature + 1];
            int vector = location == BooleanLocation ? Bytes : location == Int32Location ? Ints : location == Int64Location ? Longs : 0;
            // A bool value is typed as unsigned 8-bit storage (NarrowStorage.Unsigned8); all of them are i32 in Wasm.
            int value = location == BooleanLocation ? NarrowStorage.Unsigned8 : vector == 0 ? 0 : CellValue(location);
            if (vector == 0 || signatures[signature] != value || signatures[signature + 2] != value ||
                arity == 3 && signatures[signature + 3] != value) return used;
            bool compare = arity == 3;
            string name = compare ? "CompareExchange" : "Exchange";
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                !CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System.Threading", "Interlocked",
                    name, compare ? CompareSignature : ExchangeSignature, true))
                return used;
            if (code.Length - used < 128) return -3;

            const int cell = 0, replacement = 1, comparand = 2;
            int previous = arity;
            code[used++] = 1;
            code[used++] = 1;
            code[used++] = (byte)(value == I64 ? 0x7e : 0x7f); // the previous value
            used = ValueFieldProjectionWasm.Read(code, used, 0, cell, vector, location, projections);
            used = Local(code, used, 0x21, previous);
            if (compare)
            {
                used = Local(code, used, 0x20, previous);
                used = Local(code, used, 0x20, comparand);
                code[used++] = (byte)(value == I64 ? 0x51 : 0x46); // i64.eq / i32.eq
                code[used++] = 0x04; code[used++] = 0x40;
            }
            used = ValueFieldProjectionWasm.Write(code, used, 0, cell, replacement, vector, location, projections);
            if (compare) code[used++] = 0x0b;
            used = Local(code, used, 0x20, previous);
            code[used++] = 0x0b;
            return used;
        }
    }
}
