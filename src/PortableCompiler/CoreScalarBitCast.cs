using PeLibrary;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class CoreScalarBitCast
    {
        // Equal-width non-reference primitives satisfy all three guards in
        // Unsafe.BitCast. Reinterpret their Wasm bits with no numeric conversion.
        // #232 (Claude, swarm G1; Stage 862): BitCast<T, T> over one closed span or non-nullable value type T (Number.SpanTrim<char>'s
        // BitCast<ReadOnlySpan<TChar>, ReadOnlySpan<char>> on Guid(string)'s path) is the identity: the sizes are equal and T's
        // default is not null, so the CLR's guards pass and ReadUnaligned returns the same value. `parameter` is the body's
        // resolved parameter type. A reference or Nullable<T> argument keeps the body (the CLR throws NotSupportedException).
        internal static bool Lower(byte[] image, int[] layout, int[] heaps, int method,
            int[] arguments, int[] body, int[] records, int parameter = 0, int[] objects = null)
        {
            if (arguments == null || arguments.Length != 2 || body[1] < 3 || body[5] != 0) return false;
            bool spanIdentity = arguments[0] == arguments[1] && (IsSpan(parameter) || objects != null &&
                ObjectLayouts.IsValueType(objects, parameter) && !ObjectLayouts.IsNullableValueType(objects, parameter));
            if (!spanIdentity && (!GenericScalar.IsScalar(arguments[0]) || !GenericScalar.IsScalar(arguments[1]))) return false;
            int from = spanIdentity ? 0 : GenericScalar.Storage(arguments[0]), to = spanIdentity ? 0 : GenericScalar.Storage(arguments[1]);
            // Swarm G4 (#232, Array.IndexOf<int>'s BitCast<T, int>(value)): one storage on both sides (int and uint, long
            // and ulong, nint and nuint, bool and byte) already holds the same bits, so the body returns its argument.
            bool same = spanIdentity || from == to || IsUnsigned16(from) && IsUnsigned16(to);
            // Equal-width narrow integers (Array.IndexOf<char>'s BitCast<char, short>): the CLI conversion of the same
            // width reinterprets the low bits exactly (conv.i1/conv.i2 sign-extend, conv.u1/conv.u2 zero-extend).
            int narrow = same ? 0 : NarrowOpcode(from, to);
            if (!same && narrow == 0 && Opcode(from, to) == 0 || !ImageBytes.MatchesAscii(image, heaps,
                (uint)MethodDefinitions.ReadColumn(image, layout, method, 3), "BitCast")) return false;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                !CoreStringRange.IsMethod(image, layout, heaps, counts, first, method, "System.Runtime.CompilerServices",
                    "Unsafe", "BitCast", new byte[] { 0x10, 2, 1, 0x1e, 1, 0x1e, 0 }, true)) return false;

            records[0] = Load;
            records[2] = 1;
            records[Width] = same ? Nop : narrow != 0 ? Narrow : ScalarBitCast;
            records[Width + 1] = same ? 0 : narrow != 0 ? narrow : from;
            records[Width + 2] = 2;
            records[Width + 3] = same || narrow != 0 ? 0 : to;
            records[2 * Width] = Return;
            records[2 * Width + 2] = body[1];
            return true;
        }

        private static bool IsUnsigned16(int storage) => storage == NarrowStorage.Unsigned16 || storage == NarrowStorage.Character;

        // conv.i1, conv.u1, conv.i2 or conv.u2 for an equal-width narrow pair of different signedness, otherwise 0.
        private static int NarrowOpcode(int from, int to) =>
            to == NarrowStorage.Signed8 && from == NarrowStorage.Unsigned8 ? 0x67 :
            to == NarrowStorage.Unsigned8 && from == NarrowStorage.Signed8 ? 0xd2 :
            to == NarrowStorage.Signed16 && IsUnsigned16(from) ? 0x68 :
            IsUnsigned16(to) && from == NarrowStorage.Signed16 ? 0xd1 : 0;

        internal static int Opcode(int from, int to) =>
            from == F32 && to == I32 ? 0xbc : from == I32 && to == F32 ? 0xbe :
            from == F64 && to == I64 ? 0xbd : from == I64 && to == F64 ? 0xbf : 0;
    }
}
