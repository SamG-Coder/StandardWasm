using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // CoreLib builds many strings by allocating one with String.FastAllocateString and copying other
    // strings' characters into it through managed char references (String.Insert, Remove, Replace,
    // PadLeft, Join...):
    //
    //     call FastAllocateString            [R]
    //     dup; ldflda String::_firstChar     [R, &R]           (the fresh destination)
    //     [<int>; call Unsafe.Add<char>]     [R, &R + k]
    //     ldarg S; ldflda String::_firstChar [R, &R, &S]       (any string: read only)
    //     [<int>; call Unsafe.Add<char>]
    //     <count>; conv.u                    [R, &R, &S, n]
    //     call Buffer.Memmove<char>          [R]
    //
    // The pass follows the fresh string through this straight-line code. Each &R becomes a writable
    // character location over R's Chars array (TakeFreshCharacterLocation). Each other &S becomes
    // the existing read-only location over S's Chars (TakeReadOnlyCharacterLocation), and the allocation
    // becomes AllocateString. The move becomes
    // one array.copy between the two arrays (MoveCharacters), which is exact for overlapping ranges
    // as well. Unsafe.Add<char> keeps its existing element-offset lowering (OffsetCharacterLocation).
    //
    // Only R is ever written. It was allocated here, so no other string shares its Chars array, and
    // the CLR would mutate the same object. Any other instruction touching a tracked reference, a
    // branch into the range, an exception clause, or a move whose destination isn't R leaves the
    // method unchanged, so `ldflda _firstChar` stays a located -2.
    internal static class FreshStringMoves
    {
        private const int Other = 0, Fresh = 1, FreshLocation = 2, SourceLocation = 3, MaxDepth = 16;

        // CoreLibCallLowering rule: the match and rewrite at one slot.
        // CoreLibCallLowering precondition: CoreLib's own bodies without exception handlers.
        internal static bool Prepare(CoreLibCallScan scan)
        {
            if (scan.Clauses.Length != 0) return false;
            int[] counts = scan.Counts();
            return counts != null && PlatformAssemblyIdentity.IsCoreLibDefinition(scan.Image, scan.Heaps, scan.Layout, counts);
        }

        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, records = scan.Records, counts = scan.Counts();
            int first = scan.First;
            if (!IsAllocation(image, layout, heaps, counts, first, records, slot)) return;
            if (scan.BranchTargets == null) scan.BranchTargets = BranchTargets(records);
            Follow(image, layout, heaps, counts, first, records, slot, scan.BranchTargets);
        }

        // Simulates the stack from the allocation until no tracked value remains, then rewrites.
        private static void Follow(byte[] image, int[] layout, int[] heaps, int[] counts, int first,
            int[] records, int allocation, bool[] targets)
        {
            var stack = new int[MaxDepth];
            int depth = 1;
            stack[0] = Fresh;
            int length = records.Length / Width;
            var rewrite = new int[length];
            bool moved = false;
            int at = records[allocation + 2] * Width;
            while (Tracked(stack, depth))
            {
                if (at >= records.Length || targets[at / Width]) return;
                int kind = records[at], operand = records[at + 1];
                if (kind == Nop) { }
                else if (kind == Dup)
                {
                    if (depth == 0 || depth == MaxDepth || stack[depth - 1] != Fresh && stack[depth - 1] != Other) return;
                    stack[depth] = stack[depth - 1];
                    depth++;
                }
                else if (kind == FieldAddress && records[at + 3] == 0 &&
                    StringMetadata.IsFirstCodeUnitDefinition(image, heaps, layout, operand))
                {
                    if (depth == 0) return;
                    int receiver = stack[depth - 1];
                    if (receiver != Fresh && receiver != Other) return;
                    stack[depth - 1] = receiver == Fresh ? FreshLocation : SourceLocation;
                    rewrite[at / Width] = stack[depth - 1];
                }
                else if (kind == MethodSpecCall && records[at + 3] == 0 && IsAddCharacters(image, layout, heaps, counts, first, operand) ||
                    IsCharacterOffset(records, at))
                {
                    if (depth < 2 || stack[depth - 1] != Other ||
                        stack[depth - 2] != FreshLocation && stack[depth - 2] != SourceLocation) return;
                    depth--;
                }
                else if (kind == MethodSpecCall && records[at + 3] == 0 &&
                    CoreStringRange.IsCharacterMemmove(image, layout, heaps, counts, first, 0x2b000000u | (uint)operand))
                {
                    if (depth < 3 || stack[depth - 3] != FreshLocation ||
                        stack[depth - 2] != FreshLocation && stack[depth - 2] != SourceLocation || stack[depth - 1] != Other) return;
                    depth -= 3;
                    rewrite[at / Width] = Fresh;
                    moved = true;
                }
                else if (kind == Load || kind == Constant || kind == WideConstant)
                {
                    if (depth == MaxDepth) return;
                    stack[depth++] = Other;
                }
                else if (kind == ConvertInteger || kind == Unary)
                {
                    if (depth == 0 || stack[depth - 1] != Other) return;
                }
                else if (kind == Binary)
                {
                    if (depth < 2 || stack[depth - 1] != Other || stack[depth - 2] != Other) return;
                    depth--;
                }
                else if (kind == Call && records[at + 3] != 0 &&
                    StringMetadata.AccessorDefinition(image, heaps, layout, operand) == StringMetadata.Length)
                {
                    // R.Length or S.Length: the string reference is only read.
                    if (depth == 0 || stack[depth - 1] != Fresh && stack[depth - 1] != Other) return;
                    stack[depth - 1] = Other;
                }
                else if (kind == Store || kind == Pop || kind == Return)
                {
                    // The fresh string may leave the stack only after its references are consumed.
                    if (depth == 0 || stack[depth - 1] != Fresh && stack[depth - 1] != Other) return;
                    depth--;
                    if (kind == Return) break;
                }
                else return;
                at = records[at + 2] * Width;
            }
            if (!moved || Tracked(stack, depth)) return;
            // The allocation itself becomes the compiler's own fresh string (AllocateString, as the
            // Concat and creation recognizers do). CoreLib's managed FastAllocateString body takes the
            // string's TypeHandle and calls the runtime allocator, which has no Wasm equivalent.
            records[allocation] = AllocateString;
            records[allocation + 1] = 0;
            records[allocation + 3] = 0;
            for (int pc = 0; pc < length; pc++)
            {
                int slot = pc * Width;
                if (rewrite[pc] == FreshLocation)
                {
                    records[slot] = TakeFreshCharacterLocation;
                    records[slot + 1] = 0;
                }
                else if (rewrite[pc] == SourceLocation)
                {
                    records[slot] = TakeReadOnlyCharacterLocation;
                    records[slot + 1] = 0;
                    records[slot + 3] = SignatureTypes.String;
                }
                else if (rewrite[pc] == Fresh)
                {
                    records[slot] = MoveCharacters;
                    records[slot + 1] = 0;
                }
            }
        }

        // True while the fresh string or a character location still sits on the simulated stack.
        private static bool Tracked(int[] stack, int depth)
        {
            for (int i = 0; i < depth; i++)
                if (stack[i] != Other) return true;
            return false;
        }

        private static bool IsAllocation(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int[] records, int slot) =>
            records[slot] == Call && records[slot + 3] == 0 &&
            (CoreStringRange.IsMethod(image, layout, heaps, counts, first, records[slot + 1],
                "System", "String", "FastAllocateString", new byte[] { 0, 1, 0x0e, 0x18 }, true) ||
             CoreStringRange.IsMethod(image, layout, heaps, counts, first, records[slot + 1],
                "System", "String", "FastAllocateString", new byte[] { 0, 1, 0x0e, 8 }, true));

        private static bool IsAddCharacters(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int row) =>
            CoreStringRange.IsClosedMethod(image, layout, heaps, counts, first, 0x2b000000u | (uint)row,
                "System.Runtime.CompilerServices", "Unsafe", "Add", new byte[] { 3 },
                new byte[] { 0x10, 1, 2, 0x10, 0x1e, 0, 0x10, 0x1e, 0, 8 });

        // UnsafeCalls runs earlier (CoreLibCallLowering.Decoded) and already lowers Unsafe.Add<char> and
        // Unsafe.Subtract<char> to the bounds-checked element offset. Stack effect [location, int] ->
        // [location], the same as the call it replaced, so the location stays tracked.
        private static bool IsCharacterOffset(int[] records, int at) =>
            records[at] == OffsetCharacterLocation && (records[at + 3] == StaticByteIntrinsics.CharacterElementOffset ||
                records[at + 3] == StaticByteIntrinsics.CharacterElementBack);

        // Every pc that a branch, conditional or switch can enter other than by falling through.
        private static bool[] BranchTargets(int[] records)
        {
            int length = records.Length / Width;
            var targets = new bool[length];
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if ((kind == Branch || kind == Conditional) && records[slot + 1] >= 0 && records[slot + 1] < length)
                    targets[records[slot + 1]] = true;
                else if (kind == Switch)
                    for (int i = 0; i < records[slot + 3]; i++)
                    {
                        int target = SwitchTarget(records, records[slot + 1], i);
                        if (target >= 0 && target < length) targets[target] = true;
                    }
            }
            return targets;
        }
    }
}
