# Stage 599 · GetType() table traps

Run `npm run demo -- stage-599-type-identity-traps` on Windows with the .NET 10 SDK, the x86 .NET
10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the
last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The fixture is an ordinary netstandard2.0 library. `Probe.MaxYear` and `Probe.MinYear` construct
a `TaiwanCalendar`. The calendar's constructor reaches CoreLib code whose GetType() table holds a
compiler-made object-array layout that StandardWasm cannot give a runtime type identity. The table
is written after the methods. Before decision 0196's amendment, the -2 ended even a trapping
build, and it was reported at the last compiled method. For example, C2 saw it at
`GregorianCalendarHelper::.ctor` IL 0x46 and at `RuntimeType.GetMethodBase` IL 2.

The runner checks:
- **Strict build:** `CompileBundleDetailed` of each entry still returns -2.
- **Trapping build:** `CompileBundleTrapping` builds each entry and prints the trap summary. The
  summary holds exactly one GetType() table trap, with method row 0 and no IL offset:

  `StandardWasm cannot give an object array (compiler layout N) a runtime type identity (StandardWasm status -2). GetType() on such an object fails.`
- **Edge:** both entries return the x86 CLR's years, and `\0trapMethod` reads 0, so no trap
  fired.

Results go to `artifacts/stage-599-type-identity-traps/results.json`.
