using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class CharacterSpanSearchWasm
    {
        internal const int Capacity = 224;

        // Search modes (#273). Forward and Last return the matching index or -1. EndsWith and
        // StartsWith compare one end of the span with a single needle and return 1 or 0, so an
        // empty span gives 0 (false), as MemoryExtensions does.
        // InRange returns the first index whose unit lies in [first, second] (IndexOfAnyInRange).
        // Contains (#593) is the forward search reduced to 1 when it found a match and 0 otherwise
        // (MemoryExtensions.Contains / ContainsAny, as FrameworkName..ctor calls).
        internal const int Forward = 0, Last = 1, EndsWith = 2, StartsWith = 3, InRange = 4, Contains = 5;

        // Search the evaluated view's current UTF-16 range. A negative
        // second local index means the caller supplied just one needle.
        internal static int Find(byte[] code, int used, int view, int first, int second,
            int result, int length, int index, bool nativeViews, int mode, int third = -1)
        {
            used = NarrowNeedle(code, used, first);
            if (second >= 0) used = NarrowNeedle(code, used, second);
            // #232: a third needle (IndexOfAny(span, a, b, c)), compared like the second.
            if (third >= 0) used = NarrowNeedle(code, used, third);
            used = Local(code, SpanWasm.Length(code, used, view), 0x21, length);
            if (mode == EndsWith || mode == StartsWith) return Edge(code, used, view, first, result, length, index, nativeViews, mode);
            bool last = mode == Last;
            // #273: LastIndexOf scans from length - 1 down to 0; the unsigned bound test below
            // also ends that scan when the index wraps to -1.
            if (last)
            {
                used = Const(code, Local(code, used, 0x20, length), 1);
                code[used++] = 0x6b; // i32.sub
                used = Local(code, used, 0x21, index);
            }
            else used = Local(code, Const(code, used, 0), 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40; // search block
            code[used++] = 0x03; code[used++] = 0x40; // loop
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, length);
            code[used++] = 0x4f; // i32.ge_u
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, Const(code, used, -1), 0x21, result);
            code[used++] = 0x0c; code[used++] = 2; // exhausted
            code[used++] = 0x0b;

            used = Read(code, used, view, index, nativeViews);
            if (second >= 0) used = Local(code, used, 0x22, result);
            used = Local(code, used, 0x20, first);
            // #273: an inclusive range compares unsigned UTF-16 units; an empty range (second < first) never matches.
            code[used++] = mode == InRange ? (byte)0x4f : (byte)0x46; // i32.ge_u or i32.eq
            if (second >= 0)
            {
                used = Local(code, used, 0x20, result);
                used = Local(code, used, 0x20, second);
                code[used++] = mode == InRange ? (byte)0x4d : (byte)0x46; // i32.le_u or i32.eq
                code[used++] = mode == InRange ? (byte)0x71 : (byte)0x72; // i32.and or i32.or
            }
            if (third >= 0)
            {
                used = Local(code, used, 0x20, result);
                used = Local(code, used, 0x20, third);
                code[used++] = 0x46; // i32.eq
                code[used++] = 0x72; // i32.or
            }
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, Local(code, used, 0x20, index), 0x21, result);
            code[used++] = 0x0c; code[used++] = 2; // first match
            code[used++] = 0x0b;
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = last ? (byte)0x6b : (byte)0x6a; // i32.sub or i32.add
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; // loop
            code[used++] = 0x0b; // search block
            if (mode == Contains)
            {
                used = Const(code, Local(code, used, 0x20, result), 0);
                code[used++] = 0x4e; // i32.ge_s: -1 means no match
                used = Local(code, used, 0x21, result);
            }
            return used;
        }

        private static int Edge(byte[] code, int used, int view, int first, int result, int length, int index,
            bool nativeViews, int mode)
        {
            used = Local(code, Const(code, used, 0), 0x21, result);
            used = Local(code, used, 0x20, length);
            code[used++] = 0x04; code[used++] = 0x40; // a non-empty span
            if (mode == EndsWith)
            {
                used = Const(code, Local(code, used, 0x20, length), 1);
                code[used++] = 0x6b; // i32.sub
            }
            else used = Const(code, used, 0);
            used = Local(code, used, 0x21, index);
            used = Read(code, used, view, index, nativeViews);
            used = Local(code, used, 0x20, first);
            code[used++] = 0x46; // i32.eq
            used = Local(code, used, 0x21, result);
            code[used++] = 0x0b;
            return used;
        }

        private static int NarrowNeedle(byte[] code, int used, int needle)
        {
            used = Local(code, used, 0x20, needle);
            used = Const(code, used, 0xffff);
            code[used++] = 0x71; // i32.and
            return Local(code, used, 0x21, needle);
        }

        internal static int Read(byte[] code, int used, int view, int index, bool nativeViews)
        {
            if (nativeViews)
            {
                used = SpanWasm.LoadField(code, used, view, 0);
                code[used++] = 0xd1; // a null owner denotes native backing
                code[used++] = 0x04; code[used++] = 0x7f;
                used = NativeCharacterViewWasm.GuardBase(code, used, view);
                used = NativeCharacterViewWasm.ReadWithinSpan(code, used, view, index);
                code[used++] = 0x05;
            }
            used = SpanWasm.CheckedArrayAddress(code, used, Chars, view, index);
            used = Gc(code, used, 0x0d, Chars); // unsigned packed UTF-16
            if (nativeViews) code[used++] = 0x0b;
            return used;
        }
    }
}
