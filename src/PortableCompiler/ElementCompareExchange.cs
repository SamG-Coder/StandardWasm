using PeLibrary;
using static PortableCompiler.BranchIl;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Lane A (Stage 797, #232: SharedArrayPool<T>.CreatePerCorePartitions @20). The straight-line form
    //   ldelema T; <load value>; <load comparand>; call !!0 Interlocked::CompareExchange<T>(!!0&, !!0, !!0)
    // over a T[] of a reference T, as C# emits for `Interlocked.CompareExchange(ref array[i], value, comparand)`. The
    // element location never leaves the method (decision 0158's locations cannot be passed to a call), so the whole
    // form lowers to one record, CompareExchangeElement: [array, index, value, comparand] -> [T].
    // Its null and bounds checks are ldelema's: the loads between ldelema and the call cannot throw or change the array,
    // so checking them at the call is the same observable order. No ArrayTypeMismatchException is possible: the vector is
    // exact (Wasm arrays are invariant). Wasm runs one agent here, so reading the element, comparing it with ref.eq (the
    // CLR compares references) and storing the value is exactly the atomic exchange.
    internal static class ElementCompareExchange
    {
        // Rewrites the form at `address` (an ObjectElementAddress record) and returns 1; 0 when the form does not match.
        internal static int Lower(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] objects, int[] methodArguments, int[] records, int address, int vector, int type, int[] clauses)
        {
            int at = records[address + 2] * Width;
            for (int load = 0; load < 2; load++)
            {
                if (at >= records.Length || ValueOperands.Entry(records, at / Width, clauses)) return 0;
                int kind = records[at];
                if (kind != Load && kind != NullLiteral) return 0;
                at = records[at + 2] * Width;
            }
            if (at >= records.Length || ValueOperands.Entry(records, at / Width, clauses) ||
                records[at] != MethodSpecCall || records[at + 3] != 0) return 0;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return 0;
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, records[at + 1], spec) < 0 ||
                spec[MethodSpecifications.Arity] != 1) return 0;
            int target = spec[MethodSpecifications.Target];
            // CoreLib calls its own MethodDef; other assemblies reach it through a MemberRef (System.Threading's facade).
            if (!((target & 1) == 0
                ? PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                  CoreStringRange.IsMethod(image, layout, heaps, counts, first, target >> 1, "System.Threading", "Interlocked",
                      "CompareExchange", Signature, true)
                : IsReference(image, layout, heaps, target >> 1)))
                return 0;
            var types = new int[1];
            if (MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner, context, objects, methodArguments,
                spec, types) < 0 || types[0] != type) return 0;
            records[address] = Nop;
            records[address + 1] = 0;
            records[address + 3] = 0;
            records[at] = CompareExchangeElement;
            records[at + 1] = vector;
            records[at + 3] = type;
            return 1;
        }

        // static !!0 CompareExchange<T>(!!0&, !!0, !!0)
        private static readonly byte[] Signature = { 0x10, 1, 3, 0x1e, 0, 0x10, 0x1e, 0, 0x1e, 0, 0x1e, 0 };

        // A MemberRef to System.Threading.Interlocked.CompareExchange<T>(ref T, T, T).
        private static bool IsReference(byte[] image, int[] layout, int[] heaps, int row)
        {
            var member = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, row, member) < 0 || member[AssemblyReferences.Depth] != 0 ||
                !ImageBytes.MatchesAscii(image, heaps, (uint)member[4], "CompareExchange") || !IsInterlocked(image, layout, heaps,
                    member[AssemblyReferences.ParentType]))
                return false;
            int blob = member[5];
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            if (blob < 1 || blob >= heaps[1]) return false;
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, end, next);
            if (size != Signature.Length || size > end - next[0]) return false;
            for (int i = 0; i < size; i++)
                if (image[next[0] + i] != Signature[i]) return false;
            return true;
        }

        // A TypeRef to System.Threading.Interlocked scoped to a platform assembly or to the System.Threading reference
        // assembly, which forwards it to CoreLib.
        private static bool IsInterlocked(byte[] image, int[] layout, int[] heaps, int coded)
        {
            if ((coded & 3) != 1) return false;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return false;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadType(image, heaps, layout, coded >> 2, reference) < 0 ||
                reference[AssemblyReferences.Depth] != 0 ||
                !ImageBytes.MatchesAscii(image, heaps, (uint)reference[2], "Interlocked") ||
                !ImageBytes.MatchesAscii(image, heaps, (uint)reference[3], "System.Threading")) return false;
            int assembly = reference[AssemblyReferences.AssemblyRow];
            return PlatformAssemblyIdentity.IsPlatformAssembly(image, heaps, layout, counts, assembly) ||
                PlatformAssemblyIdentity.IsFrameworkAssembly(image, heaps, layout, counts, assembly, "System.Threading");
        }

        // [array, index, value, comparand] -> [previous element]. `reference`, `index`, `value` and `comparand` hold the
        // operands; `result` (typed T) receives the previous element.
        internal static int Emit(byte[] code, int used, int vector, int type, int reference, int index, int value,
            int valueType, int comparand, int result)
        {
            used = GuardNull(code, used, reference);
            used = GuardArrayIndex(code, used, reference, index, false);
            used = Local(code, used, 0x20, reference);
            used = Local(code, used, 0x20, index);
            used = Gc(code, used, 0x0b, vector); // array.get
            used = Local(code, used, 0x22, result);
            used = Local(code, used, 0x20, comparand);
            code[used++] = 0xd3; // ref.eq: the CLR compares references
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, used, 0x20, reference);
            used = Local(code, used, 0x20, index);
            used = LoadOperand(code, used, value, valueType, type);
            used = Gc(code, used, 0x0e, vector); // array.set
            code[used++] = 0x0b;
            return used;
        }
    }
}
