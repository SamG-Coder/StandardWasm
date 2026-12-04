# Stage 559 · Dispatch traps

Run `npm run demo -- stage-559-dispatch-traps` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Decision 0196 makes virtual dispatch failures trappable. `Probe.ReceiverToString(which)` calls
`Object.ToString` on a receiver that is either a `Bird` (an ordinary class with an override) or
`EventArgs.Empty`. EventArgs is a compiler-owned host object, which leaves the root `Object`
dispatch unsupported.

The runner checks:
- **Strict build:** `CompileBundleDetailed` keeps the located -2 at the `callvirt`.
- **Trapping build:** `CompileBundleTrapping` builds with exactly one site trap, located at the
  call, with this message:
  `StandardWasm cannot dispatch the virtual call to 'System.Object::ToString' (...) at IL_0006 of 'DispatchTraps.Probe::ReceiverToString' (...) for some receiver types: host objects, which have no Object arm (StandardWasm status -2). The call fails when it reaches one.`
- **Edge, bound receiver:** `ReceiverToString(0)` dispatches to `Bird.ToString` and returns the
  x86 CLR's 4. No trap fires.
- **Edge, unsupported receiver:** `ReceiverToString(1)` reaches the dispatcher's fallthrough. The
  run stops with a Wasm trap, where the CLR returns 16, and the module's `\0trapMethod` export
  reads 1.
- **Edge, control:** `BirdLegs`, an ordinary virtual call, matches the CLR.
