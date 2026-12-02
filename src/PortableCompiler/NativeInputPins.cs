using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Decision 0112, ICU inputs (#273): a read-only pin's pointer may also flow, directly, into a
    // `const UChar*` input parameter of a System.Globalization.Native entry. CoreLib's
    // CompareInfo.IcuStartsWith pins its source and prefix and passes both to
    // GlobalizationNative_StartsWith. The pin is then a frame copy the native function only reads,
    // as on the CLR, where the pointers are only read too.
    //
    // The allowlist is keyed by the P/Invoke's ImplMap module and entry plus the argument index, never
    // by managed names. Each entry is a `const UChar*` in .NET 10.0.10's pal_collation.h. The PAL
    // only reads it, through ucol_strcoll, usearch or collation element iterators. The search
    // iterators it caches in the sort handle are re-pointed with usearch_setText/setPattern before
    // any later use, so a stale pointer is never read.
    //   GlobalizationNative_CompareString   lpStr1 (1), lpStr2 (3)        pal_collation.h:23-28
    //   GlobalizationNative_IndexOf         lpTarget (1), lpSource (3)    pal_collation.h:30-36
    //   GlobalizationNative_LastIndexOf     lpTarget (1), lpSource (3)    pal_collation.h:38-44
    //   GlobalizationNative_StartsWith      lpTarget (1), lpSource (3)    pal_collation.h:46-52
    //   GlobalizationNative_EndsWith        lpTarget (1), lpSource (3)    pal_collation.h:54-60
    //   GlobalizationNative_GetSortKey      lpStr (1)                     pal_collation.h:62-67
    //   kernel32.dll!CompareStringEx        lpLocaleName (0), lpString1 (2), lpString2 (4)   winnls.h
    // Outputs (pMatchedLength, sortKey) and every other entry or argument stay -2. A pin pointer may also
    // stay on the stack (`ldloc P; conv.u` consumed directly as the argument, as NlsCompareString's
    // locale name is), under the same single-use rule.
    internal static class NativeInputPins
    {
        // A CoreLib LibraryImport wrapper (for example Interop.Globalization.StartsWith) loads its
        // arguments in order, calls the inner DllImport once and only converts the result. It is
        // accepted at the same argument index as its DllImport.
        internal static bool PassesToInput(byte[] image, int[] heaps, int[] layout, int[] counts, int[] records, int load) =>
            PassesFrom(image, heaps, layout, counts, records, load, records[load + 1]);

        // The pointer pushed by the record at `push` (an ldloc p, or the conv.u of `ldloc P; conv.u` when the pin's
        // address goes straight onto the stack, as NlsCompareString's sortName does); pointer is its local, or -1.
        internal static bool PassesFrom(byte[] image, int[] heaps, int[] layout, int[] counts, int[] records, int push, int pointer)
        {
            int depth = 1;
            int at = Next(records, push);
            var shape = new int[2];
            for (int steps = 0; at >= 0 && steps < 32; steps++)
            {
                int kind = records[at];
                if (kind == Load || kind == FrameAddress)
                {
                    if (records[at + 1] == pointer) return false;
                    depth++;
                }
                else if (kind == Constant) depth++;
                else if (kind == ConvertInteger) { if (depth < 2) return false; }
                else if (kind == GetField) { if (depth < 2) return false; }
                // Earlier span lowerings: `ldarga span; call get_Length` becomes Nop; SpanLength.
                else if (kind == Nop) { }
                else if (kind == SpanLength || kind == SpanIsEmpty || kind == PinString || kind == PinCharacterSpan)
                {
                    if (depth < 2) return false; // above the pointer: one value in, one out
                }
                // A store of a value above the pointer, for example another pin's ldloc P2; conv.u; stloc p2.
                else if (kind == Store) { if (depth < 2 || records[at + 1] == pointer) return false; depth--; }
                else if (kind == MethodSpecCall)
                {
                    if (!SpecShape(image, heaps, layout, counts, records[at + 1], shape) || shape[0] >= depth) return false;
                    depth = depth - shape[0] + shape[1];
                }
                // Earlier span lowerings: `ldarga span; call get_Length` becomes Nop; SpanLength.
                else if (kind == Nop) { }
                else if (kind == SpanLength || kind == SpanIsEmpty || kind == PinString || kind == PinCharacterSpan)
                {
                    if (depth < 2) return false; // above the pointer: one value in, one out
                }
                // A store of a value above the pointer, for example another pin's ldloc P2; conv.u; stloc p2.
                else if (kind == Store) { if (depth < 2 || records[at + 1] == pointer) return false; depth--; }
                else if (kind == MethodSpecCall)
                {
                    if (!SpecShape(image, heaps, layout, counts, records[at + 1], shape) || shape[0] >= depth) return false;
                    depth = depth - shape[0] + shape[1];
                }
                else if (kind == Call && records[at + 3] == 0 || kind == MemberCall)
                {
                    if (!CallShape(image, heaps, layout, counts, records, at, shape)) return false;
                    int arguments = shape[0];
                    if (arguments < depth)
                    {
                        depth = depth - arguments + shape[1]; // a call above the pointer, such as span.Length
                    }
                    else
                    {
                        // This call consumes the pointer at argument index arguments - depth.
                        return kind == Call && IsInput(image, heaps, layout, counts, records[at + 1], arguments - depth, 2);
                    }
                }
                else return false;
                at = Next(records, at);
            }
            return false;
        }

        // The shape of a generic method instantiation's target (MemoryMarshal.GetReference above the pointer).
        private static bool SpecShape(byte[] image, int[] heaps, int[] layout, int[] counts, int spec, int[] shape)
        {
            var reading = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, spec, reading) < 0) return false;
            int target = reading[MethodSpecifications.Target];
            var probe = new int[Width];
            probe[0] = (target & 1) == 0 ? Call : MemberCall;
            probe[1] = target >> 1;
            return CallShape(image, heaps, layout, counts, probe, 0, shape);
        }

        // shape[0] = arguments including `this`, shape[1] = 1 when a value is returned.
        private static bool CallShape(byte[] image, int[] heaps, int[] layout, int[] counts, int[] records, int slot, int[] shape)
        {
            int blob;
            if (records[slot] == Call)
            {
                int row = records[slot + 1];
                if (row < 1 || row > counts[6]) return false;
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            else
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                // A span accessor's parent is a closed generic TypeSpec, such as ReadOnlySpan<char>.get_Length.
                if (AssemblyReferences.ReadMember(image, heaps, layout, records[slot + 1], reference, allowClosedParent: true) < 0)
                    return false;
                blob = reference[5];
            }
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0];
            if (size < 3 || size > end - at) return false;
            int flags = image[at++];
            if ((flags & 0x10) != 0) { CompressedUnsigned(image, at, end, next); at = next[0]; }
            int parameters = CompressedUnsigned(image, at, end, next);
            if (parameters < 0 || next[0] >= end) return false;
            shape[0] = parameters + ((flags & 0x20) != 0 ? 1 : 0);
            shape[1] = image[next[0]] == 0x01 ? 0 : 1;
            return true;
        }

        private static bool IsInput(byte[] image, int[] heaps, int[] layout, int[] counts, int row, int index, int wrappers)
        {
            var map = new int[3];
            int found = NativeImports.ForMethod(image, heaps, layout, counts, row, map);
            if (found < 0) return false;
            if (found == 1) return IsAllowed(image, heaps, map, index);
            // A pass-through wrapper: ldarg 0..n-1, call <inner>, then only conversion and ret.
            if (wrappers == 0) return false;
            var body = new int[6];
            if (MethodBodies.Read(image, (uint)MethodDefinitions.ReadColumn(image, layout, row, 0), body) < 0) return false;
            int start = body[0], end = body[0] + body[1], at = start, argument = 0;
            while (at < end)
            {
                int op = image[at];
                int loaded = op >= 0x02 && op <= 0x05 ? op - 0x02 : op == 0x0e && at + 1 < end ? image[at + 1] : -1;
                if (loaded < 0) break;
                if (loaded != argument++) return false;
                at += op == 0x0e ? 2 : 1;
            }
            if (at + 5 > end || image[at] != 0x28 || image[at + 4] != 0x06) return false;
            int inner = (int)(U32(image, (uint)(at + 1)) & 0xffffff);
            // After the call only constants, comparisons and ret: no argument is used again.
            for (int tail = at + 5; tail < end; tail++)
            {
                int op = image[tail];
                bool plain = op >= 0x15 && op <= 0x1e || op == 0x2a || op == 0x26; // ldc.i4.m1..8, ret, pop
                bool compare = op == 0xfe && tail + 1 < end && image[tail + 1] >= 0x01 && image[tail + 1] <= 0x05;
                if (compare) { tail++; continue; }
                if (!plain) return false;
            }
            return IsInput(image, heaps, layout, counts, inner, index, wrappers - 1) && argument >= index + 1;
        }

        private static bool IsAllowed(byte[] image, int[] heaps, int[] map, int index)
        {
            uint module = (uint)map[2], entry = (uint)map[1];
            // kernel32!CompareStringEx (CompareInfo.NlsCompareString): LPCWSTR lpLocaleName (0), LPCWCH lpString1 (2)
            // and LPCWCH lpString2 (4) in winnls.h are const inputs the API only reads and does not retain.
            // The lengths, flags and lpVersionInformation/lpReserved/lParam arguments are not on the list.
            if ((MatchesAscii(image, heaps, module, "kernel32.dll") || MatchesAscii(image, heaps, module, "kernel32")) &&
                MatchesAscii(image, heaps, entry, "CompareStringEx")) return index == 0 || index == 2 || index == 4;
            if (!MatchesAscii(image, heaps, module, "libSystem.Globalization.Native") &&
                !MatchesAscii(image, heaps, module, "System.Globalization.Native")) return false;
            if (MatchesAscii(image, heaps, entry, "GlobalizationNative_GetSortKey")) return index == 1;
            bool pair = MatchesAscii(image, heaps, entry, "GlobalizationNative_CompareString") ||
                MatchesAscii(image, heaps, entry, "GlobalizationNative_IndexOf") ||
                MatchesAscii(image, heaps, entry, "GlobalizationNative_LastIndexOf") ||
                MatchesAscii(image, heaps, entry, "GlobalizationNative_StartsWith") ||
                MatchesAscii(image, heaps, entry, "GlobalizationNative_EndsWith");
            return pair && (index == 1 || index == 3);
        }

        private static int Next(int[] records, int slot)
        {
            int next = records[slot + 2] * Width;
            return next > slot && next < records.Length ? next : -1;
        }
    }
}
