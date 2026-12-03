using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #232 (swarm G1): `default(T)` in generic code is `ldloca x; initobj !!0`. When T closes over a
    // primitive (CoreLib's SpanHelpers.Contains<char>, AsyncLocal<bool>.Value, ...), x is a primitive
    // local, and the pair is exactly `x = default(T)`: the typed zero stored to x. No address escapes,
    // so the local needs no managed cell. Only the immediately following initobj of x's own storage
    // type folds; a branch into the initobj, another type or any other use keeps the address path.
    internal static class ScalarDefaults
    {
        // Returns 1 when the pair at `slot` was rewritten, 0 when it doesn't match, or a negative status
        // from resolving the initobj token.
        internal static int Fold(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int[] records, int slot, int type, int[] objects, int[] clauses, int context, int[] methodArguments)
        {
            int zero = type == I32 || IsNarrow(type) ? Constant : type == I64 ? WideConstant :
                type == F32 ? SingleConstant : type == F64 ? DoubleConstant : type == Native ? NativeConstant : 0;
            if (zero == 0) return 0;
            int next = records[slot + 2] * Width;
            if (next >= records.Length || records[next] != InitializeValue || ValueOperands.Entry(records, next / Width, clauses))
                return 0;
            int status = ValueOperands.CheckInitialization(bundle, image, layout, heaps, owner, objects, context, methodArguments,
                records[next + 1], type);
            if (status == -2) return 0;
            if (status < 0) return status;
            int local = records[slot + 1];
            // [] -> [zero]: every zero record's operand 0 (and high word 0) is the type's zero.
            records[slot] = zero;
            records[slot + 1] = 0;
            records[slot + 3] = 0;
            // [zero] -> []: stloc x.
            records[next] = Store;
            records[next + 1] = local;
            records[next + 3] = 0;
            return 1;
        }
    }
}
