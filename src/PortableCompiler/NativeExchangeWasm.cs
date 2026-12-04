using PeLibrary;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class NativeExchangeWasm
    {
        // Interlocked.Exchange(ref IntPtr, IntPtr) and CompareExchange(ref IntPtr, IntPtr, IntPtr): CoreLib's own IL
        // reinterprets the location (Unsafe.As<nint, int>), so the exact CoreLib methods get these bodies. A native
        // word is an i32 on wasm32. CompareExchange stores only when the current value equals the comparand, and
        // both return the value that was there (WinForms' ScreenDcCache, Stage 636).
        internal static int WriteBody(byte[] code, int used, byte[] image, int[] layout, int[] heaps, int row,
            int[] signatures, int signature, int arity, ValueFieldProjections projections)
        {
            bool compare = arity == 3;
            if (arity != 2 && arity != 3 || signatures[signature] != Native || signatures[signature + 1] != NativeIntLocation ||
                signatures[signature + 2] != Native || compare && signatures[signature + 3] != Native)
                return used;
            string name = compare ? "CompareExchange" : "Exchange";
            if (!ImageBytes.MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), name))
                return used;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                !CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System.Threading", "Interlocked", name,
                    compare ? new byte[] { 0, 3, 0x18, 0x10, 0x18, 0x18, 0x18 } : new byte[] { 0, 2, 0x18, 0x10, 0x18, 0x18 }, true))
                return used;
            if (code.Length - used < 112) return -3;

            // Both operations stay within the current agent's managed
            // location. No host callback or suspension may intervene.
            const int address = 0, replacement = 1, comparand = 2;
            int previous = arity;
            code[used++] = 1; code[used++] = 1; code[used++] = 0x7f;
            used = ValueFieldProjectionWasm.Read(code, used, 0, address, NativeVector, NativeIntLocation, projections);
            used = Local(code, used, 0x21, previous);
            if (compare)
            {
                used = Local(code, used, 0x20, previous);
                used = Local(code, used, 0x20, comparand);
                code[used++] = 0x46; // i32.eq
                code[used++] = 0x04; code[used++] = 0x40; // if (void)
            }
            used = ValueFieldProjectionWasm.Write(code, used, 0, address, replacement, NativeVector, NativeIntLocation, projections);
            if (compare) code[used++] = 0x0b;
            used = Local(code, used, 0x20, previous);
            code[used++] = 0x0b;
            return used;
        }
    }
}
