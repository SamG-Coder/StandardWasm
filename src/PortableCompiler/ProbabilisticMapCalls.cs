using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // CoreLib's String.MakeSeparatorListAny (every String.Split and MemoryExtensions.Split over
    // char separators when Vector128 is not accelerated, as in Wasm) filters candidates through a
    // bloom filter held in a ProbabilisticMap local:
    //
    //   ldloca map; ldarg separators; call ProbabilisticMap::.ctor(ReadOnlySpan<char>)
    //   ldloca map; call Unsafe.As<ProbabilisticMap, uint>; stloc charMap
    //   ...
    //   ldloc charMap; ldarg separators; <c: ... ldind.u2>; call ProbabilisticMap::Contains(ref uint, ReadOnlySpan<char>, int)
    //
    // The map is eight uint fields that the constructor and IsCharBitSet address as one 32-byte
    // block through Unsafe.Add over ref _e0, which a managed field location cannot represent.
    //
    // CLR: Contains(ref charMap, values, ch) is
    //   IsCharBitSet(charMap, (byte)ch) && IsCharBitSet(charMap, (byte)(ch >> 8)) && values.Contains((char)ch),
    // and the constructor sets the low-byte bit of every value and its high-byte bit (bit 0 when the
    // high byte is zero). A value in `values` therefore always passes both bit tests, so the result
    // is exactly values.Contains((char)ch): the filter only skips the final search. ch is a
    // zero-extended ldind.u2 here, so (char)ch == ch. The constructor writes only the local, reads
    // `values` without side effects, and throws nothing.
    //
    // When the map local and the charMap local have no other use, the map is removed: the
    // constructor's argument is evaluated and dropped, the cast and its store vanish, and each
    // Contains becomes the character-span Contains search (FindCharacterInSpan) over (values, ch).
    // Any other use of either local leaves the IL to the ordinary lowering and its diagnostics.
    internal static class ProbabilisticMapCalls
    {
        // CoreLibCallLowering rule: at the constructor call, match the whole shape and rewrite it.
        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            int[] records = scan.Records;
            if (records[slot] != Call || records[slot + 3] != 0) return;
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, clauses = scan.Clauses;
            int[] counts = scan.Counts();
            if (counts == null) { scan.Stop(); return; }
            if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) { scan.Stop(); return; }
            int map = MapType(image, layout, heaps, counts, scan.First, records[slot + 1], ".ctor", 0x20, 1);
            if (map == 0) return;

            // ldloca map; <one pushed separators span>; call .ctor
            int argument = RecordWalk.OnlyFallthroughPredecessor(records, clauses, slot);
            int address = argument < 0 ? -1 : RecordWalk.OnlyFallthroughPredecessor(records, clauses, argument);
            if (address < 0 || records[argument] != Load || records[address] != FrameAddress) return;
            int mapLocal = records[address + 1];
            if (mapLocal < scan.Parameters) return;

            // ldloca map; call Unsafe.As<ProbabilisticMap, uint>; stloc charMap
            int retake = RecordWalk.Forward(records, slot, clauses);
            int cast = retake < 0 ? -1 : RecordWalk.Forward(records, retake, clauses);
            int store = cast < 0 ? -1 : RecordWalk.Forward(records, cast, clauses);
            if (store < 0 || !RecordWalk.At(records, retake, FrameAddress, mapLocal) ||
                records[cast] != MethodSpecCall || records[cast + 3] != 0 || records[store] != Store ||
                !IsMapToUInt32(image, layout, heaps, counts, records[cast + 1], map)) return;
            int charMap = records[store + 1];
            if (charMap < scan.Parameters || charMap == mapLocal) return;

            // Every other use of the two locals must be `ldloc charMap` opening a Contains call.
            // A leave or handler entry cannot land inside the arguments: those start with an empty stack.
            bool[] targets = RecordWalk.BranchTargets(records);
            int uses = 0;
            for (int at = 0; at < records.Length; at += Width)
            {
                int kind = records[at];
                if (kind != Load && kind != Store && kind != FrameAddress) continue;
                int local = records[at + 1];
                if (local != mapLocal && local != charMap) continue;
                if (at == address || at == retake || at == store) continue;
                if (kind != Load || local != charMap) return;
                if (ContainsCall(scan, records, at, targets, map) < 0) return;
                uses++;
            }
            if (uses == 0) return;

            for (int at = 0; at < records.Length; at += Width)
                if (records[at] == Load && records[at + 1] == charMap)
                {
                    int call = ContainsCall(scan, records, at, targets, map);
                    records[at] = Nop;
                    records[call] = FindCharacterInSpan;
                    records[call + 1] = 2; // [span, needle] -> [found]
                    records[call + 3] = CharacterSpanSearchWasm.Contains;
                }
            records[address] = Nop;
            records[slot] = Pop; // the constructor's separators argument
            records[slot + 1] = 0;
            records[retake] = Nop;
            records[cast] = Nop;
            records[store] = Nop;
        }

        // From `ldloc charMap` at `load`: the slot of the ProbabilisticMap.Contains call that takes it
        // as its first argument, or -1. The arguments in between run straight through (no branch
        // enters them) with a depth that never drops to charMap's own slot, and the needle is a
        // zero-extended ldind.u2.
        private static int ContainsCall(CoreLibCallScan scan, int[] records, int load, bool[] targets, int map)
        {
            int depth = 0, previous = load;
            for (int at = RecordWalk.Forward(records, load, scan.Clauses); at >= 0;
                previous = at, at = RecordWalk.Forward(records, at, scan.Clauses))
            {
                if (targets[at / Width]) return -1;
                int kind = records[at];
                if (kind == Call && records[at + 3] == 0 &&
                    MapType(scan.Image, scan.Layout, scan.Heaps, scan.Counts(), scan.First, records[at + 1], "Contains", 0, 3) == map)
                    return depth == 2 && records[previous] == LoadIndirect && records[previous + 1] == 0x49 ? at : -1;
                int effect = kind == Load || kind == FrameAddress || kind == Constant ? 1 :
                    kind == LoadIndirect || kind == ConvertInteger || kind == Nop ? 0 :
                    kind == Binary ? -1 :
                    kind == Call && records[at + 3] == 0 ? CallEffect(scan, records[at + 1], false) :
                    kind == MemberCall && records[at + 3] == 0x28 ? CallEffect(scan, records[at + 1], true) : int.MinValue;
                if (effect == int.MinValue) return -1;
                depth += effect;
                if (depth < 1) return -1;
            }
            return -1;
        }

        // The stack effect of a `call` to a MethodDef or MemberRef (such as ReadOnlySpan<char>::get_Item
        // on its TypeSpec) that returns one value, or MinValue.
        private static int CallEffect(CoreLibCallScan scan, int row, bool memberReference)
        {
            int[] counts = scan.Counts();
            int blob;
            if (memberReference)
            {
                var member = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(scan.Image, scan.Heaps, scan.Layout, row, member,
                    allowClosedParent: true) < 0) return int.MinValue;
                blob = member[5];
            }
            else
            {
                if (row < 1 || row > counts[6]) return int.MinValue;
                blob = MethodDefinitions.ReadColumn(scan.Image, scan.Layout, row, 4);
            }
            if (blob < 1 || !Fits((uint)blob, 3, (uint)scan.Heaps[1])) return int.MinValue;
            int at = scan.Heaps[0] + blob + 1; // past the blob size
            int convention = scan.Image[at], count = scan.Image[at + 1], result = scan.Image[at + 2];
            if ((convention & 0x0f) != 0 || count > 0x7f || result == 0x01) return int.MinValue;
            return 1 - count - ((convention & 0x20) != 0 ? 1 : 0);
        }

        // The TypeDef of System.Buffers.ProbabilisticMap when `row` is its member `name` with the
        // given calling convention and parameter count; else 0. `.ctor(ReadOnlySpan<char>)` is the
        // type's only constructor, and Contains has a two-parameter overload besides
        // `static bool Contains(ref uint, ReadOnlySpan<char>, int)`, checked here by its bytes.
        private static int MapType(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int row,
            string name, int convention, int parameters)
        {
            if (row < 1 || row > counts[6] ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), name)) return 0;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (owner < 1 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner,
                "System.Buffers", "ProbabilisticMap")) return 0;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || !Fits((uint)blob, 6, (uint)heaps[1])) return 0;
            int at = heaps[0] + blob + 1;
            if (image[at] != convention || image[at + 1] != parameters) return 0;
            if (parameters == 3 && (image[at + 2] != 0x02 || image[at + 3] != 0x10 || image[at + 4] != 0x09 ||
                image[at + image[at - 1] - 1] != 0x08)) return 0; // bool (ref uint, ..., int32)
            return owner;
        }

        // Whether MethodSpec `row` is CoreLib's Unsafe.As<ProbabilisticMap, uint>.
        private static bool IsMapToUInt32(byte[] image, int[] layout, int[] heaps, int[] counts, int row, int map)
        {
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, row, spec) < 0 ||
                spec[MethodSpecifications.Arity] != 2) return false;
            int target = spec[MethodSpecifications.Target];
            if ((target & 1) != 0 || !UnsafeCalls.IsCoreAsLocation(image, layout, heaps, counts, target >> 1)) return false;
            int at = spec[MethodSpecifications.Arguments], end = spec[MethodSpecifications.End];
            var next = new int[1];
            if (at >= end || image[at] != 0x11) return false;
            int coded = CompressedUnsigned(image, at + 1, end, next);
            return coded == map << 2 && next[0] + 1 == end && image[next[0]] == 0x09;
        }

    }
}
