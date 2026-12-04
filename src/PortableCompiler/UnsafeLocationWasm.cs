using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Address comparisons of two managed locations (Unsafe.IsAddressLessThan/GreaterThan).
    //
    // A location here is an (owner, element index) pair, not an address. Two locations in the same
    // owner are ordered exactly as their CLR addresses are, since elements are laid out by index.
    // Locations in different owners have no address order in this model (the CLR's answer depends
    // on where the GC placed each object), so that comparison traps instead of inventing an order.
    internal static class UnsafeLocationWasm
    {
        // [left, right] -> [left < right] (or left > right); `type` is the location's struct type.
        internal static int Compare(byte[] code, int used, int left, int right, int result, bool greater, int type)
        {
            used = Field(code, used, left, 0, type);
            used = Field(code, used, right, 0, type);
            code[used++] = 0xd3; // ref.eq
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x04; // if
            code[used++] = 0x40; // (no result)
            code[used++] = 0x00; // unreachable: different owners have no address order here
            code[used++] = 0x0b; // end
            used = Field(code, used, left, 1, type);
            used = Field(code, used, right, 1, type);
            // Indices are signed: Unsafe.Subtract may step a location before element 0.
            code[used++] = (byte)(greater ? 0x4a : 0x48); // i32.gt_s or i32.lt_s
            return Local(code, used, 0x21, result);
        }

        // Unsafe.AreSame (lane C3b): 1 when both locations are null, or both are non-null with the same owner (ref.eq) and
        // the same index; 0 otherwise. Locations of one element type share decision 0042's (owner, index) carrier, and a
        // location's pair names its storage, so different owners or indices are different storage.
        internal static int Same(byte[] code, int used, int left, int right, int result)
        {
            used = Local(code, used, 0x20, left);
            code[used++] = 0xd1; // ref.is_null
            used = Local(code, used, 0x20, right);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x72; // i32.or: either is null
            code[used++] = 0x04; // if (result i32)
            code[used++] = 0x7f;
            used = Local(code, used, 0x20, left);
            used = Local(code, used, 0x20, right);
            code[used++] = 0xd3; // ref.eq: both null
            code[used++] = 0x05; // else
            used = Field(code, used, left, 0, ObjectLocation);
            used = Field(code, used, right, 0, ObjectLocation);
            code[used++] = 0xd3; // ref.eq: the same owner
            used = Field(code, used, left, 1, ObjectLocation);
            used = Field(code, used, right, 1, ObjectLocation);
            code[used++] = 0x46; // i32.eq: the same index
            code[used++] = 0x71; // i32.and
            code[used++] = 0x0b;
            return Local(code, used, 0x21, result);
        }

        private static int Field(byte[] code, int used, int location, byte field, int type)
        {
            used = Local(code, used, 0x20, location);
            used = Gc(code, used, 2, type); // struct.get
            code[used++] = field;
            return used;
        }
    }
}
