# Stage 599 · GetType() table traps

Run `npm run demo -- stage-599-type-identity-traps` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime
and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or
`STANDARDWASM_COMPILER_PATH`. Each build of the calendar's reach takes several minutes.

The fixture is an ordinary netstandard2.0 library. `Probe.MaxYear` constructs a `TaiwanCalendar`. The
calendar's constructor reaches CoreLib code whose GetType() table holds a compiler-made object-array layout
that StandardWasm cannot give a runtime type identity. The table is written after the methods.

Before decision 0196's amendment, the -2 ended even a trapping build, and it was reported at the last
compiled method. For example, C2 saw it at `GregorianCalendarHelper::.ctor` IL 0x46 and at
`RuntimeType.GetMethodBase` IL 2.

The runner checks:
- **Strict build.** `CompileBundleDetailed` still returns -2. Strict mode stops at the first unsupported method
  in reach, before the table is written. When the table itself fails, its location is `[-1, 0, -1]` (no method
  site), not the last method compiled.
- **Trapping build.** `CompileBundleTrapping` builds the entry and prints the trap summary. The summary holds
  exactly one GetType() table trap, with method row 0 and no IL offset:

  `StandardWasm cannot give an object array (compiler layout N) a runtime type identity (StandardWasm status -2). GetType() on such an object fails.`

  When the array's element class has a TypeDef, the message adds `, elements '<Type>' (...)` after the layout
  number.
- **Edge.** The module is instantiated through the stage-74 launcher host (`instantiateManagedModule`),
  which supplies DateTime's host time functions. The goal is the trapping build. With about 114 traps in the
  calendar's reach, the run may reach one. The entry must either return the x86 CLR's year with no trap, or
  throw with `\0trapMethod` naming a recorded trap. The runner prints and records which trap fired. An
  exception with `\0trapMethod` still 0, or a wrong value, fails the stage as a real bug.

In the table, each trapped layout keeps its own case in the most-derived-first order. That case stores its
trap's ordinal in `\0trapMethod` and runs `unreachable`. GetType() on such an object therefore stops with its
own trap and never reports a parent type.

Lane G wrote this stage (#329). Lane A took it over and added the per-layout cases, the cleared location and
the element names.

Results go to `artifacts/stage-599-type-identity-traps/results.json`.
