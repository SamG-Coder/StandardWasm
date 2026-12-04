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

## Amendment: compiler gaps become method traps in trapping builds (coordinator decision, #232)

Instruction traps let more of a program compile, which also reaches methods that no trapping build had compiled
before. Several of those stopped the whole build with a located -1 (malformed by the compiler's checks, though the IL is
valid) or -6 (an unresolved member). Before the amendment, the WinForms trapping build ended at the first one.

- **Trapping builds** (`CompileBundleTrapping`). A located -1 or -6 in a method becomes that method's trap (decision
  0180's stub), as the census's discovery mode already does. Its message keeps the status. A plain trapping build
  therefore always produces a module. The trap is exact: it fires only when that method is called, and never
  approximates. A method with instruction traps whose retry fails with -1 or -6 falls back to the method trap too.
- **Visibility.** The census reports such traps in `traps.json` as kind `"compiler -1"` or `"unresolved -6"`.
  `npm run winforms:traps` prints the trap count per kind. They are compiler gaps on valid IL and stay tracked on #232.
- **-5 too (coordinator).** A located -5, an ambiguous member binding, is the same kind of compiler gap. It becomes the method's trap, of kind `"ambiguous -5"`. The combined run at 7baf8844 stopped on one (SWF 11767 IL 0xD4).
- **-4 too (coordinator, #232 swarm G1).** A -4 located in the method being compiled (an unresolved assembly or generic
  instantiation that the method's own code names) becomes the method's trap, of kind `"missing -4"`. The combined run at
  bcacd393 stopped on one ([System.Text.Encodings.Web, MethodDef 31, IL 0x08]). A -4 located elsewhere still ends the build.
- **Strict builds** keep -1, -4, -5 and -6 as build failures. -3 (workspace) and re-emit are unchanged.

Fixes that arrived with this decision:
- `AssemblyBundle.Resolve` now binds a protected static method (`ResourceManager.GetNeutralResourcesLanguage`) from a
  derived caller.
- A native address stored to a pointer local whose pointee has no native layout is a located -2, not -1.
- Instruction traps clear their unreachable records, so dead code registers no callees.

## Amendment: instruction traps are opt-in, per method (coordinator, #232)

C3b measured the WinForms trapping build at e2151a16 (instruction traps for every method). It took 2,974 s and ended -2 [module] with
1,384 traps; at 3bca93bf it took 237 s with 949 traps. Methods that used to be whole-method traps compiled their other paths, which
reached about 741 new methods (System.Net.Http, Sockets, Compression, Cryptography, EventSource and others).

- **Default: off.** `CompileBundleTrapping` keeps decision 0180's whole-method trap for every method, so reach is as before.
- **Allowlist.** `CompileBundleTrappingWithInstructionTraps` takes `[count, then (bundle index, MethodDef row) pairs]`
  (`MissingAssemblyStubs.InstructionMethods`). Only listed methods take instruction traps; a count of -1 allows every method.
  The intended list is the startup trace: the methods WinForms actually executes, from `scripts/winforms-startup-methods.mjs`.
  Those methods run their common paths, and every other method keeps the whole-method trap. Both forms are exact.
- **Unchanged.** Located run-time checks inside a compiled instruction, such as BufferScope's array-backed pin (Stage 763), and
  the -1/-6 method traps above.

Stage 762 opts in for every method.
