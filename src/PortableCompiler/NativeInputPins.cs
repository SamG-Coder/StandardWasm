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
        internal static bool PassesToInput(byte[] image, int[] heaps, int[] layout, int[] counts, int[] records, int load,
            PointerWordWraps.Scope scope = null) =>
            PassesFrom(image, heaps, layout, counts, records, load, records[load + 1], scope);

        // The pointer pushed by the record at `push` (an ldloc p, or the conv.u of `ldloc P; conv.u` when the pin's
        // address goes straight onto the stack, as NlsCompareString's sortName does); pointer is its local, or -1.
        // Lane C2 (#329): with a scope, the pointer may first pass through a PointerWordWraps conversion, and an
        // input guarded by a flag argument (DrawTextExW) sets scope.Guard.
        internal static bool PassesFrom(byte[] image, int[] heaps, int[] layout, int[] counts, int[] records, int push, int pointer,
            PointerWordWraps.Scope scope = null)
        {
            int depth = 1;
            // pushes[d]: the one record that pushed the value at depth d above the pointer's slot, or -1.
            var pushes = new int[40];
            pushes[1] = -1;
            // offsets[d]: the value at depth d is a plain integer built only from constants, argument or local loads,
            // conversions and arithmetic, so adding it to the pointer only moves it within the pinned copy.
            var offsets = new bool[40];
            int at = RecordWalk.Successor(records, push);
            var shape = new int[2];
            for (int steps = 0; at >= 0 && steps < 32; steps++)
            {
                int kind = records[at];
                if (kind == Load || kind == FrameAddress)
                {
                    if (records[at + 1] == pointer) return false;
                    pushes[++depth] = kind == Load ? at : -1;
                    offsets[depth] = kind == Load;
                }
                else if (kind == Constant) { pushes[++depth] = at; offsets[depth] = true; }
                else if (kind == ConvertInteger || kind == GetField)
                {
                    if (depth < 2) return false;
                    pushes[depth] = -1;
                    if (kind == GetField) offsets[depth] = false;
                }
                // #232 (lane G): UTF8Encoding.GetBytes(string, int, int, byte[], int) passes `pChars + charIndex` (IL:
                // ldloc p; ldarg charIndex; conv.i; ldc.i4.2; mul; add) as GetBytesCommon's source. Arithmetic above the
                // pointer combines two offsets; adding an offset to the pointer itself leaves a pointer into the same frame
                // copy, which the input still only reads (the CLR validated the index against the string's length first).
                else if (kind == Binary)
                {
                    int operation = records[at + 1];
                    bool arithmetic = operation == 0x6a || operation == 0x6b || operation == 0x6c; // i32 add, sub, mul
                    if (!arithmetic || depth < 2) return false;
                    if (depth == 2 && (operation != 0x6a || !offsets[2])) return false; // only pointer + offset
                    bool plain = offsets[depth] && offsets[depth - 1];
                    depth--;
                    if (depth > 1)
                    {
                        offsets[depth] = plain;
                        pushes[depth] = -1;
                    }
                }
                // Earlier span lowerings: `ldarga span; call get_Length` becomes Nop; SpanLength.
                else if (kind == Nop) { }
                else if (kind == SpanLength || kind == SpanIsEmpty || kind == PinString || kind == PinCharacterSpan ||
                    kind == StringLength || // s.Length (UTF8Encoding.GetByteCount(string) passes it after the pointer)
                    kind == ArrayLength) // bytes.Length (UTF8Encoding.GetBytes(string, ...) passes it after the pointer)
                {
                    if (depth < 2) return false; // above the pointer: one value in, one out
                    pushes[depth] = -1;
                    offsets[depth] = kind != PinString && kind != PinCharacterSpan; // a length or flag, not an address
                }
                // A store of a value above the pointer, for example another pin's ldloc P2; conv.u; stloc p2.
                else if (kind == Store) { if (depth < 2 || records[at + 1] == pointer) return false; depth--; }
                else if (kind == MethodSpecCall)
                {
                    if (!SpecShape(image, heaps, layout, counts, records[at + 1], shape) || shape[0] >= depth) return false;
                    depth = depth - shape[0] + shape[1];
                    pushes[depth] = -1;
                    offsets[depth] = false;
                }
                // A callvirt (operand 3 is 1) may run above the pointer, as s.Length does; only a plain call consumes it.
                else if (kind == Call && (records[at + 3] == 0 || records[at + 3] == 1) || kind == MemberCall)
                {
                    if (!CallShape(image, heaps, layout, counts, records, at, shape)) return false;
                    int arguments = shape[0];
                    if (arguments < depth)
                    {
                        depth = depth - arguments + shape[1]; // a call above the pointer, such as span.Length
                        pushes[depth] = -1;
                        offsets[depth] = false;
                    }
                    // The pointer alone, wrapped as its pointer word (PWSTR): still the pointer.
                    else if (depth == 1 && arguments == 1 && shape[1] == 1 &&
                        PointerWordWraps.IsCharacterWrap(scope, image, layout, heaps, kind == MemberCall, records[at + 1])) { }
                    else
                    {
                        // This call consumes the pointer at argument index arguments - depth.
                        int input;
                        if (kind == MemberCall)
                        {
                            // Decision 0222 amendment (#232, swarm G1): a P/Invoke declared in another bundle assembly, such as
                            // System.Drawing's Graphics.DrawLines calling System.Private.Windows.GdiPlus's GdipDrawLinesI.
                            if (records[at + 3] != 0x28) return false;
                            input = MemberInput(image, heaps, layout, records[at + 1], arguments - depth, scope);
                        }
                        else
                        {
                            if (kind != Call || records[at + 3] != 0) return false;
                            input = IsInput(image, heaps, layout, counts, records[at + 1], arguments - depth, 2);
                        }
                        if (input == TerminatedInput)
                        {
                            // Lane D (Stage 894): a NUL-terminated input with no length; the pin copies to the owner's end.
                            if (scope == null) return false;
                            scope.Terminated = true;
                            return true;
                        }
                        if (input <= 0) return input == 0;
                        // A guarded input: the flags argument's position above the pointer.
                        int flags = (input & 0xff) - 1 - (arguments - depth) + 1;
                        return flags > 1 && flags <= depth && SetGuard(records, pushes[flags], input >> 8, scope);
                    }
                }
                else return false;
                if (depth >= pushes.Length) return false;
                at = RecordWalk.Successor(records, at);
            }
            return false;
        }

        // A flags argument pushed as a constant without the bit needs no guard (and with it stays -2). One pushed
        // by `ldarg` of a parameter that the method never stores or takes the address of has the same value at
        // the pin as at the call, so the pin tests it there.
        private static bool SetGuard(int[] records, int push, int bit, PointerWordWraps.Scope scope)
        {
            if (push < 0) return false;
            if (records[push] == Constant) return (records[push + 1] >> bit & 1) == 0;
            if (scope == null || scope.Guard != 0 || records[push] != Load) return false;
            int local = records[push + 1];
            if (local < 0 || local >= scope.Parameters) return false;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if ((kind == Store || kind == FrameAddress || kind == LoadFrameLocation) && records[slot + 1] == local) return false;
            }
            scope.Guard = CharacterSpanPinWasm.Guard(local, bit);
            return true;
        }

        // The shape of a generic method instantiation's target (MemoryMarshal.GetReference above the pointer).
        internal static bool SpecShape(byte[] image, int[] heaps, int[] layout, int[] counts, int spec, int[] shape)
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
        internal static bool CallShape(byte[] image, int[] heaps, int[] layout, int[] counts, int[] records, int slot, int[] shape)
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

        // #232 (G1b): CoreLib's own UTF-8 transcoding entries take the pinned string as a read-only `char*` source:
        //   UTF8Encoding.GetByteCountCommon(char* pChars, int charCount)                         pChars (1)
        //   UTF8Encoding.GetBytesCommon(char* pChars, int charCount, byte* pBytes, int byteCount) pChars (1)
        // (argument 0 is `this`). They and the Utf8Utility transcoder they call only read the source, so the
        // frame copy reads exactly what the CLR's pinned string holds, as for the ICU inputs above.
        private static bool IsManagedInput(byte[] image, int[] heaps, int[] layout, int[] counts, int row, int index)
        {
            // Lane A (Stage 843): String.CreateStringFromEncoding(byte* bytes, int byteLength, Encoding encoding), argument 0, as
            // Encoding.GetString(ReadOnlySpan<byte>) passes its pinned span. It only reads `bytes`: it asks the encoding for
            // GetCharCount(bytes, byteLength) and GetChars(bytes, byteLength, char*, int) into a new string's characters, and
            // every Encoding's pointer overloads decode their input without writing it (the output is the char buffer).
            if (index == 0 && IsCreateStringFromEncoding(image, heaps, layout, counts, row)) return true;
            if (index != 1 || row < 1 || row > counts[6] || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts))
                return false;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            if (!MatchesAscii(image, heaps, name, "GetByteCountCommon") && !MatchesAscii(image, heaps, name, "GetBytesCommon"))
                return false;
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]);
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            return first >= 0 && owner > 0 &&
                ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System.Text", "UTF8Encoding");
        }

        // CoreLib's `static string System.String::CreateStringFromEncoding(uint8*, int32, class System.Text.Encoding)`.
        private static bool IsCreateStringFromEncoding(byte[] image, int[] heaps, int[] layout, int[] counts, int row)
        {
            if (row < 1 || row > counts[6] || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "CreateStringFromEncoding"))
                return false;
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]);
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (first < 0 || owner < 1 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System", "String"))
                return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, heaps[0] + heaps[1], next);
            int at = next[0];
            // 00 03 0E 0F 05 08 12 <Encoding>: static string (uint8*, int32, class Encoding)
            return size >= 7 && image[at] == 0 && image[at + 1] == 3 && image[at + 2] == 0x0e && image[at + 3] == 0x0f &&
                image[at + 4] == 0x05 && image[at + 5] == 0x08 && image[at + 6] == 0x12;
        }

        // -1 when the argument is not an allowlisted input, 0 when it is, or a guard: (flags argument + 1) | bit << 8.
        private static int IsInput(byte[] image, int[] heaps, int[] layout, int[] counts, int row, int index, int wrappers)
        {
            if (IsManagedInput(image, heaps, layout, counts, row, index)) return 0;
            var map = new int[3];
            int found = NativeImports.ForMethod(image, heaps, layout, counts, row, map);
            if (found < 0) return -1;
            if (found == 1) return IsAllowed(image, heaps, map, index);
            // A pass-through wrapper: ldarg 0..n-1, call <inner>, then only conversion and ret.
            if (wrappers == 0) return -1;
            var body = new int[6];
            if (MethodBodies.Read(image, (uint)MethodDefinitions.ReadColumn(image, layout, row, 0), body) < 0) return -1;
            int start = body[0], end = body[0] + body[1], at = start, argument = 0;
            while (at < end)
            {
                int op = image[at];
                int loaded = op >= 0x02 && op <= 0x05 ? op - 0x02 : op == 0x0e && at + 1 < end ? image[at + 1] : -1;
                if (loaded < 0) break;
                if (loaded != argument++) return -1;
                at += op == 0x0e ? 2 : 1;
            }
            if (at + 5 > end || image[at] != 0x28 || image[at + 4] != 0x06) return -1;
            int inner = (int)(U32(image, (uint)(at + 1)) & 0xffffff);
            // After the call only constants, comparisons and ret: no argument is used again.
            for (int tail = at + 5; tail < end; tail++)
            {
                int op = image[tail];
                bool plain = op >= 0x15 && op <= 0x1e || op == 0x2a || op == 0x26; // ldc.i4.m1..8, ret, pop
                bool compare = op == 0xfe && tail + 1 < end && image[tail + 1] >= 0x01 && image[tail + 1] <= 0x05;
                if (compare) { tail++; continue; }
                if (!plain) return -1;
            }
            int input = IsInput(image, heaps, layout, counts, inner, index, wrappers - 1);
            return argument >= index + 1 && (input == 0 || input > 0 && argument >= (input & 0xff)) ? input : -1;
        }

        // The input verdict of a MemberRef call target resolved in the bundle (IsInput's values), or -1.
        private static int MemberInput(byte[] image, int[] heaps, int[] layout, int member, int index, PointerWordWraps.Scope scope)
        {
            if (scope == null || scope.CallerType < 1) return -1;
            var symbol = new int[7];
            if (AssemblyBundle.Resolve(scope.Bundle, image, layout, heaps, scope.Owner, member, 0x28, false, scope.Objects, symbol,
                scope.Context, scope.CallerType) < 0 || symbol[0] < 0 || symbol[1] < 1) return -1;
            byte[] target = scope.Bundle.Get(symbol[0]);
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            var targetCounts = new int[45];
            if (target == null || CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps) < 0 ||
                MetadataTableRows.ReadCounts(target, targetHeaps[4], targetHeaps[5], targetCounts) < 0) return -1;
            return IsInput(target, targetHeaps, targetLayout, targetCounts, symbol[1], index, 2);
        }

        // Lane D (#232, Stage 894): an input GDI+ reads as a NUL-terminated string, with no length argument:
        // GdipCreateFontFamilyFromName(GDIPCONST WCHAR* name (0), ...). On the CLR a pin of a span over part of a string
        // reads on to the string's own terminator, so the pin's copy must run to the end of the view's owner, not the view's.
        internal const int TerminatedInput = 1 << 20;

        private static int IsAllowed(byte[] image, int[] heaps, int[] map, int index) =>
            IsTerminatedInput(image, heaps, map, index) ? TerminatedInput :
            IsUnguardedInput(image, heaps, map, index) ? 0 : GuardedInput(image, heaps, map, index);

        private static bool IsTerminatedInput(byte[] image, int[] heaps, int[] map, int index)
        {
            uint module = (uint)map[2], entry = (uint)map[1];
            return index == 0 && (MatchesAscii(image, heaps, module, "gdiplus.dll") || MatchesAscii(image, heaps, module, "gdiplus")) &&
                MatchesAscii(image, heaps, entry, "GdipCreateFontFamilyFromName");
        }

        // Lane C2 (#329): user32!DrawTextExW(HDC, LPWSTR lpchText (1), int, LPRECT, UINT format (4), LPDRAWTEXTPARAMS)
        // only reads lpchText and keeps no pointer to it, except under DT_MODIFYSTRING (0x10000, bit 16), when it
        // writes the displayed text back into the buffer (winuser.h; the browser host implements that write).
        // WinForms' PInvoke.DrawTextEx(HDC, ReadOnlySpan<char>, ...) passes a read-only span there; the pin's copy
        // is exact only while the bit is clear, so the input is guarded by argument 4's bit 16.
        private static int GuardedInput(byte[] image, int[] heaps, int[] map, int index)
        {
            uint module = (uint)map[2], entry = (uint)map[1];
            bool user32 = MatchesAscii(image, heaps, module, "USER32.dll") || MatchesAscii(image, heaps, module, "user32.dll") ||
                MatchesAscii(image, heaps, module, "user32");
            return user32 && MatchesAscii(image, heaps, entry, "DrawTextExW") && index == 1 ? (4 + 1) | 16 << 8 : -1;
        }

        private static bool IsUnguardedInput(byte[] image, int[] heaps, int[] map, int index)
        {
            uint module = (uint)map[2], entry = (uint)map[1];
            // Decision 0222 amendment (#232, swarm G1): GDI+'s flat API takes point and rectangle arrays as `GDIPCONST` inputs it only
            // reads and does not retain (gdiplusflat.h): GdipDrawLines(I)(GpGraphics*, GpPen*, GDIPCONST GpPoint(F)* points (2), INT)
            // and GdipFillRectangles(I)(GpGraphics*, GpBrush*, GDIPCONST GpRect(F)* rects (2), INT).
            // Lane D (#232, Stage 894): its text entries take the string as a `GDIPCONST WCHAR*` input they only read and do
            // not retain (gdiplusflat.h): GdipDrawString, GdipMeasureString and GdipMeasureCharacterRanges(GpGraphics*,
            // GDIPCONST WCHAR* string (1), INT length, ...). System.Drawing's Graphics.DrawStringInternal and
            // MeasureStringInternal pin a ReadOnlySpan<char> parameter (`fixed (char* c = text)`) and pass it there.
            // GdipCreateFontFamilyFromName's name is a terminated input (IsTerminatedInput).
            if (MatchesAscii(image, heaps, module, "gdiplus.dll") || MatchesAscii(image, heaps, module, "gdiplus"))
                return index == 2 && (MatchesAscii(image, heaps, entry, "GdipDrawLinesI") || MatchesAscii(image, heaps, entry, "GdipDrawLines") ||
                    MatchesAscii(image, heaps, entry, "GdipFillRectanglesI") || MatchesAscii(image, heaps, entry, "GdipFillRectangles")) ||
                    index == 1 && (MatchesAscii(image, heaps, entry, "GdipDrawString") || MatchesAscii(image, heaps, entry, "GdipMeasureString") ||
                    MatchesAscii(image, heaps, entry, "GdipMeasureCharacterRanges"));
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
    }
}
