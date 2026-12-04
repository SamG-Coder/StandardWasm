using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Decision 0104: `newobj <platform exception>::.ctor(...)` immediately followed by `throw`,
    // when no CoreLib is bundled (the exception classes cannot be constructed then).
    //
    // The constructor arguments are still evaluated in order. The newobj becomes a nop and the
    // throw becomes the fixed typed throw of decision 0054's tags, discarding the arguments:
    //   ArgumentException -> Argument, ArgumentNullException -> ArgumentNull,
    //   ArgumentOutOfRangeException -> ArgumentOutOfRange, InvalidCastException -> InvalidCast.
    // The message and parameter name are not carried. A typed catch observes the same type,
    // but not Message or ParamName. InvalidOperationException and OutOfMemoryException have no
    // fixed tag, so the throw traps (`unreachable`): the CLR terminates the process on an
    // unhandled exception without running finally blocks, which is the same outcome unless a
    // caller would catch it.
    //
    // With a bundled CoreLib every one of these stays an ordinary managed newobj and throw, so a
    // catch observes the exception object exactly as on the CLR: a handler that binds it
    // (`catch (ArgumentException e)`, Stage 155, #590) gets the object, and a failing static
    // constructor's TypeInitializationException wraps it (Stage 222). A fixed tag carries no
    // object, and a bound handler reached by one traps.
    internal static class PlatformExceptionThrows
    {
        internal const int Trap = -1;
        // Operand 3 of the ThrowFrameworkArgument record: the evaluation stack holds the
        // constructor arguments, which the throw discards instead of an int32 operand.
        internal const int DiscardsArguments = 1;

        // Decision 0221: an instruction trap. The record keeps ThrowFrameworkArgument's shape (a terminator that
        // drops the evaluation stack, so the code after it up to the next branch target is unreachable), with operand
        // -2 - trapGlobal and operand 3 DiscardsArguments | ordinal << 1. It emits `"\0trapMethod" = ordinal;
        // unreachable`, as decision 0196's dispatch traps do.
        internal static void InstructionTrap(int[] records, int slot, int ordinal, int trapGlobal)
        {
            records[slot] = ThrowFrameworkArgument;
            records[slot + 1] = -2 - trapGlobal;
            records[slot + 3] = DiscardsArguments | ordinal << 1;
        }

        internal static bool IsInstructionTrap(int operand) => operand <= -2;

        // Decision 0221: the records after an instruction trap, up to the next branch target, handler boundary or
        // filter, are unreachable. They become Nop (keeping their successor links), so no pass links a callee, binds
        // a layout or registers anything for code that can never run: the CLR would not have compiled it either.
        internal static void ClearUnreachableAfter(int[] records, int slot, int[] clauses)
        {
            for (int at = records[slot + 2] * Width; at > slot && at < records.Length; )
            {
                if (records[at] == FilterSkip || ValueOperands.Entry(records, at / Width, clauses)) return;
                int next = records[at + 2] * Width;
                records[at] = Nop;
                records[at + 1] = 0;
                records[at + 3] = 0;
                if (next <= at) return;
                at = next;
            }
        }

        // CoreLibCallLowering rule: the match and rewrite at one slot.
        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, records = scan.Records, clauses = scan.Clauses;
            bool coreLibBundled = scan.CoreLibBundled;
            if (records[slot] != MemberCall || records[slot + 3] != 0x73) return;
            int next = records[slot + 2] * Width;
            if (next >= records.Length || records[next] != ThrowNull ||
                ValueOperands.Entry(records, next / Width, clauses)) return;
            int tag = Tag(image, layout, heaps, records[slot + 1]);
            if (tag == 0 || coreLibBundled) return;
            // [arguments...] stays on the stack, never deeper than before the newobj (so the
            // body's maxstack still holds); ThrowFrameworkArgument ends the block and drops it.
            records[slot] = Nop;
            records[slot + 3] = 0;
            records[next] = ThrowFrameworkArgument;
            records[next + 1] = tag;
            records[next + 3] = DiscardsArguments;
        }

        // The fixed tag for the platform exception constructor, Trap, or 0 for any other member.
        private static int Tag(byte[] image, int[] layout, int[] heaps, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference) < 0 ||
                reference[AssemblyReferences.Depth] != 0 ||
                !ImageBytes.MatchesAscii(image, heaps, (uint)reference[4], ".ctor")) return 0;
            int parent = reference[AssemblyReferences.ParentType];
            if (SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "ArgumentException"))
                return ExceptionTagsWasm.ArgumentTag;
            if (SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "ArgumentNullException"))
                return ExceptionTagsWasm.ArgumentNullTag;
            if (SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "ArgumentOutOfRangeException"))
                return ExceptionTagsWasm.ArgumentOutOfRangeTag;
            // Decision 0105: the fixed tag castclass raises, so typed catches see the same type.
            if (SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "InvalidCastException"))
                return ExceptionTagsWasm.InvalidCastTag;
            return SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "InvalidOperationException") ||
                SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "OutOfMemoryException") ? Trap : 0;
        }
    }
}
