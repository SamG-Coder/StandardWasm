using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Swarm G1 (#329): CoreLib's internal `bool String.TryGetSpan(int startIndex, int count,
    // out ReadOnlySpan<char> slice)`, called as
    //   <string>; <start>; <count>; ldloca.s span; callvirt String::TryGetSpan
    // in CompareInfo.Compare/IndexOf and Ordinal.IndexOf. The out argument is always a span local, so
    // the record writes that local directly and no managed address exists:
    //   [String, I32 start, I32 count] -> [I32]; the operand is the span local (record 701).
    // Same semantics as CoreLib's body:
    // - a null receiver raises NullReferenceException (callvirt);
    // - when (ulong)(uint)start + (uint)count > (uint)Length, the slice is default and the result false;
    // - otherwise the slice views characters [start, start + count) and the result is true.
    internal static class StringTryGetSpanWasm
    {
        internal const int Capacity = 96;

        internal static bool IsTryGetSpan(byte[] image, int[] heaps, int[] layout, int row)
        {
            if (row < 1) return false;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (owner < 1 || !PlatformTypeReferences.IsString(image, heaps, layout, owner << 2)) return false;
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) != 0) return false; // instance
            if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "TryGetSpan")) return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int at = next[0];
            // HASTHIS, 3 parameters, bool (int32, int32, ref ReadOnlySpan`1<char>):
            // 20 03 02 08 08 10 15 11 <TypeDefOrRef> 01 03.
            if (size < 11 || size > limit - at) return false;
            if (U32(image, (uint)at) != 0x08020320 || U32(image, (uint)at + 4) != 0x11151008) return false;
            return image[at + size - 2] == 1 && image[at + size - 1] == 3;
        }

        internal static int Emit(byte[] code, int used, int text, int start, int count, int span, int result)
        {
            used = GuardNull(code, used, text);
            // (ulong)(uint)start + (ulong)(uint)count > (ulong)(uint)Length, without wrapping.
            used = Local(code, used, 0x20, start);
            code[used++] = 0xad; // i64.extend_i32_u
            used = Local(code, used, 0x20, count);
            code[used++] = 0xad;
            code[used++] = 0x7c; // i64.add
            used = Local(code, used, 0x20, text);
            used = StringWasm.Unwrap(code, used);
            code[used++] = 0xfb; code[used++] = 0x0f; // array.len
            code[used++] = 0xad;
            code[used++] = 0x56; // i64.gt_u
            code[used++] = 0x04; code[used++] = 0x7f; // if (result i32)
            code[used++] = 0xd0; // ref.null: the default slice
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(CharacterSpan));
            used = Local(code, used, 0x21, span);
            used = Const(code, used, 0);
            code[used++] = 0x05;
            used = Local(code, used, 0x20, text);
            used = StringWasm.Unwrap(code, used);
            used = Local(code, used, 0x20, start);
            used = Local(code, used, 0x20, count);
            used = Gc(code, used, 0, CharacterSpan); // struct.new: owner, element offset, length
            used = Local(code, used, 0x21, span);
            used = Const(code, used, 1);
            code[used++] = 0x0b;
            return Local(code, used, 0x21, result);
        }
    }
}
