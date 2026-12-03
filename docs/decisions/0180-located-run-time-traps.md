# 0180 · Located run-time traps

**Status:** accepted. This is the owner's decision of 2026-12-03 (#329 comment 7364149251), implemented by lane G (Claude) with Stage 555.

## Decision

The opt-in whole-program mode `CompileBundleTrapping` builds a program even when some reached methods cannot be compiled.

- **-2 (located unsupported):** the method becomes a *trap*. Its body throws, and the program runs until something calls it.
- **-1 (malformed):** still fails the build.
- **Every other status still fails the build:** -3 (workspace), -4 (missing assembly, decision 0080's own opt-in) and the host-feature re-emit.
- **Default:** off. `CompileBundleDetailed` and the other entry points are unchanged, so every existing stage still fails at build time where it did.

A trap never approximates or skips work (AGENTS.md: diagnose unsupported operations explicitly). The call fails, every time, before any of the method's code runs.

## The trap body

The trap reuses decision 0080's pre-linked stub path (`MissingAssemblyStubs`). Its body is:

```
ldc.i4 <trap ordinal + 1>
stsfld <module global "\0trapMethod">
ldstr "<message>"
newobj instance void [System.Private.CoreLib]System.InvalidProgramException::.ctor(string)
throw
```

It uses the bundled CoreLib's own exception, so the failure travels through the ordinary managed exception path. Handlers in callers run as they would for any exception. Like a CLR JIT failure, the stub runs no type initializer.

**Why InvalidProgramException.** It is what the CLR throws when its JIT cannot compile a method. NotSupportedException and PlatformNotSupportedException would be wrong: CoreLib and libraries catch those as feature probes, so a trap would silently take a fallback path. CoreLib does not catch InvalidProgramException.

**The message** names the trapped method, its assembly and MethodDef token, and the located site:

```
StandardWasm cannot compile 'RuntimeTraps.Probe::Unsupported' (RuntimeTraps, MethodDef 0x06000003) uses an unsupported operation at IL_0004 (StandardWasm status -2). The method fails on every call.
```

When the located site is in another method, for example a callee whose layout or signature the trapped method needs, the message adds `: its body needs '<site method>' (...), which uses an unsupported operation at IL_xxxx`. A method rejected as a whole (IL offset -1) reads `is unsupported as a whole`.

**Byref field detail (Stage 620).** A trap site that is a `ldfld`, `ldflda` or `stfld` of a field reference the compiler refused as a byref field (`ref T`, such as `ReadOnlySpan<T>._reference`) adds `: '<Type>::<field>' is a byref field (ref T), which StandardWasm does not represent` after the IL offset. The compiler uses its record of the refused field only when the site instruction names the same MemberRef in the same assembly, so the clause never describes a different failure. Such a field was -6 (member not found) before Stage 620, which stopped trapping builds.

**Granularity.** Traps are keyed by method definition. Every instantiation of a trapped generic method traps, including one that might compile on its own. That still fails explicitly, never silently.

## CoreLib Unsafe placeholders

CoreLib's `System.Runtime.CompilerServices.Unsafe` members are JIT intrinsics. Their IL bodies are placeholders the JIT never runs: `newobj PlatformNotSupportedException::.ctor(); throw`, in some cases after an `ldtoken; call; callvirt; pop` prelude. `UnsafeCalls` lowers the calls it understands. In trapping mode, any other call that reaches a placeholder compiles it as a located -2 at its `newobj` (`UnsafePlaceholders`), so it becomes a trap. It no longer throws a PlatformNotSupportedException that callers might catch as a feature probe.

Strict mode keeps compiling the placeholder. A call under a dead `sizeof(T)` guard, such as in `SpanHelpers.Reverse<T>`, must not fail the build.

## Recovery inside one pass

A whole-program pass over the WinForms reference app takes minutes natively (205 s to its first stop). So the trap is not found by restarting the pass per trap, as decision 0080 does for missing assemblies. Instead, `CompileProgramPass` handles it in place:

1. Each per-method failure that can be a -2 jumps to one `MethodFailed` point in the method loop instead of returning. These are the `return status`-style exits. The literal `-1`, `-3` and `Reemit` returns stay direct.
2. In trapping mode a -2 records the trap. The loop then compiles the same function again as the stub. Any other status, a failure of the stub itself, or strict mode returns exactly as before.
3. The abandoned attempt never wrote to the module code. The function count and module length it may have clobbered are restored. Callees it registered are kept: registration only appends and always writes a nonzero signature offset into tables that start zeroed each pass, so the true count is recovered exactly. Those callees compile like any other function. One of them may itself become a trap.

## Reporting

**Run time.** Every module that contains a trap exports the i32 global `\0trapMethod`, following decision 0104's `\0exitStatus`. Each stub stores its trap's ordinal + 1 there before throwing; zero means no trap fired. A managed exception is opaque to the host. With this global, a launcher can name the trap a run hit last after the exception escapes, or after the app swallows it.

**Build time.**

`CompileBundleTrapping(bundle, entries, output, location, warnings, messages)` returns the module length, or the first non-trappable failure with its location. `warnings` receives the trap count, then per trap the method (assembly, MethodDef row), the located site (assembly, MethodDef row, IL offset) and the message length. `messages` receives the ASCII messages, concatenated. The host prints them as the build's trap summary (Stage 555's runner does).

## Engine requirements

None new. A trap is an ordinary managed throw, using Wasm exception handling as every other managed exception does.

## Tools

- **Census:** Stage 117's census tool takes `--trap-entry <dir>`. It compiles `Program.Main` once in trapping mode with the census inputs and writes `traps.json`, with each trap's census category, and the module.

## Consequences

- **Triage:** lanes triage by the first trap on the executed path, not by the build-time stop (#232).
- **Remaining build stops:** -1 sites remain hard stops in trapping mode. Reaching further into CoreLib exposes more of them. For example, `Exception.Message`'s formatting path reaches `ProbabilisticWithAsciiCharSearchValues<T>::.ctor` (-1 at `stfld _map`, an unrepresented layout field) and `ProbabilisticMapState::.ctor`. These are #401 sweep items.

## Amendment: discovery mode (2026-12-03)

At the owner's direction ("do what's best to get it compiling"), the census can list every remaining build stop in one pass instead of finding them one at a time.

- **What it does:** `CompileBundleCollectingStops` works like `CompileBundleTrapping`, but a method that fails with any status other than -3 (workspace) is also recorded as a trap. That includes -1, -4 and internal statuses. Its message names the status, for example `(StandardWasm status -1)`.
- **Who uses it:** only the census, via `Census --trap-entry <dir> --collect-stops`, for reporting. `CompileBundleTrapping`, the launcher and `npm run winforms:traps` never set it. For a real build, -1 (malformed) stays a build failure, as the decision above says.
- **Limit:** dispatch-expansion failures (decision 0196) are still collected only when they are -2.

