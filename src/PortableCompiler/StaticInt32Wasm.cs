using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class StaticInt32Wasm
    {
        // Wide actions address a static Int64 cell (`Longs`, `Int64Location`): Lock.s_contentionCount
        // passed to Interlocked.Increment(ref long).
        internal const int Read = 0, Write = 1, Address = 2, Wide = 3;

        internal static bool IsWide(int action) => action >= Wide;

        internal static int Action(int action) => action >= Wide ? action - Wide : action;

        // The evaluation-stack type the action pushes, or consumes for a write.
        internal static int StackType(int action) =>
            Action(action) == Address ? (IsWide(action) ? Int64Location : Int32Location) : IsWide(action) ? I64 : I32;

        internal static int Emit(byte[] code, int used, int action, int global, int local)
        {
            bool wide = IsWide(action);
            int vector = wide ? Longs : Ints;
            action = Action(action);
            code[used++] = 0x23; // global.get the permanent one-element array
            used = WasmBinary.Unsigned(code, used, global);
            used = Const(code, used, 0);
            if (action == Write)
            {
                used = Local(code, used, 0x20, local);
                return Gc(code, used, 0x0e, vector);
            }
            // The same owner/index representation opens either a static
            // field or an array element in a ref Int32 (Int64) parameter.
            used = action == Address ? Gc(code, used, 0, wide ? Int64Location : Int32Location) : Gc(code, used, 0x0b, vector);
            return Local(code, used, 0x21, local);
        }
    }
}
