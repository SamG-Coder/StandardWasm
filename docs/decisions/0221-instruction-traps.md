# 0221 · Instruction traps

**Status:** accepted. The coordinator approved it on #329/#232 (option B for `Control.WmWindowPosChanging`), and
lane C2 (Claude) implemented it with Stage 762. It amends decision 0180 (located run-time traps) and follows decision
0196's dispatch traps.

## Problem

In trapping mode, decision 0180 turns a method with a located -2 into a stub that throws on every call. Many WinForms
startup traps are whole methods stubbed for one rare branch. For example, `Control.WmWindowPosChanging` passes `ref` to
native WINDOWPOS fields only when `IsActiveX`. Other rare branches are vertical fonts and the NLS paths. Each such stub
also kills the method's common path, which compiles exactly.

## Decision

Only in trapping mode (`CompileBundleTrapping`), and only for a -2 located at an instruction of the method being
compiled (`location` = that method, IL offset ≥ 0):

- **Recording.** `MissingAssemblyStubs.AddInstructionTrap` records a site trap for (method, IL offset). It shares the
  ordinal space and the `warnings`/`messages` report. The record names the method as both method and site, with the
  offset. The message reads:
  `StandardWasm traps at IL_0026 of 'InstructionTraps.Probe::Changing' (InstructionTraps, MethodDef 0x06000004), an unsupported operation (StandardWasm status -2). The method runs until it reaches that instruction.`
  The census reports it as `"kind": "instruction"` in `traps.json`. The other kinds are `"method"` (decision 0180),
  `"dispatch"` (0196) and `"type"`.
- **Recompiling.** The method compiles again in the same pass. Right after decode, before any lowering pass reads the
  records, each instruction trap's record becomes the trap, so no pass pattern-matches through a trapped
  instruction. Another -2 at a new instruction adds another trap and retries again.
- **The trap.** It keeps `ThrowFrameworkArgument`'s record shape with operand `-2 - trapGlobal` and operand 3
  `DiscardsArguments | ordinal << 1`. It emits `"\0trapMethod" = ordinal; unreachable`, as decision 0196's
  dispatchers do. The record is a terminator that drops the evaluation stack. The code after it, up to the next
  branch target, is unreachable: the verifier never visits it, and Wasm's stack-polymorphic `unreachable` keeps the
  function valid. The instructions before it on the same path run as on the CLR.
- **Fallback.** The method becomes decision 0180's whole-method trap, located at its first trapped site, when:
  - a retry fails again at an already trapped offset;
  - the failure is a whole-method -2 (offset -1) or a -2 located in another method;
  - the method has more than 16 instruction traps;
  - a trapped offset has no instruction record;
  - the rewrite makes the method fail with -1.

  Its instruction traps are withdrawn from the report first.
- **Unchanged.** Strict builds keep every -2 as a build failure. Every other status (-1, -3, -4, re-emit) behaves as
  before.

## Difference from method traps

A method trap throws a managed InvalidProgramException that callers' handlers can catch. An instruction trap is a Wasm
trap: no handler can catch it, and it stops the run, as a dispatch trap does. A handler inside the trapped method
therefore never sees an exception that the CLR would not raise. The host names the trap through `\0trapMethod`. It
never approximates: the CLR would run the instruction, and StandardWasm stops at it, explicitly and located.

## Consequences

Lanes' method-level traps may shrink to instruction traps. A trap now fires only when a run reaches that instruction,
so the startup intersection should compare instruction traps by (method, IL offset).

Stage 762 builds `Probe.Changing`, which has two rare `ref`-to-native-field branches. Its common paths match the x86
CLR in Edge. Each rare branch stops at its own trap and ordinal. `Probe.Whole`, unsupported as a whole, stays a
method trap.
