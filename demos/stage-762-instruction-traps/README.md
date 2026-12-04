# Stage 762 · Instruction traps

Run `npm run demo -- stage-762-instruction-traps` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is decision 0221, from lane C2 of #329. Before it, a trapping build (decision 0180) stubbed a whole method for one unsupported instruction, even one on a rare branch. `Control.WmWindowPosChanging`, for example, passes `ref` to native WINDOWPOS fields only for ActiveX controls. Now a -2 located at an instruction traps only that instruction, and the rest of the method compiles and runs exactly.

`Probe.Changing` has the WinForms shape. Its common path reads a native struct. Modes 7 and 8 pass the whole native struct by `ref` (a native address as a managed struct byref), which StandardWasm does not represent. They used to pass `ref` to its `int` fields, as WinForms does, but Stage 813 (commit 1cb265f1) made a native address passed as `ref int` compile, so the rare operation changed to keep this stage testing the trap mechanism. The runner checks:

- **Strict mode.** `Changing` stays a located -2 at its first rare instruction.
- **Trapping mode.** The build records two instruction traps with their exact messages and IL offsets, and no method trap.
- **Edge against the x86 CLR.** `Changing(0)` and `Changing(1)` return the CLR's values. `Changing(7)` and `Changing(8)` each stop at their own trap, a Wasm trap with `\0trapMethod` naming ordinal 1 or 2.
- **Whole-method fallback.** `CallsWhole` calls `Whole`, whose local of a layout-changing `Pack = 2` struct makes it unsupported as a whole (IL offset -1). That stays decision 0180's method trap. `CallsWhole(0)` matches the CLR, and `CallsWhole(1)` throws the managed InvalidProgramException.
- **Allowlist (decision 0221 amendment).** Instruction traps are opt-in. An allowlist naming `Changing` gives the same two traps. One naming only another method, and plain `CompileBundleTrapping`, keep `Changing` a whole-method trap at its strict site.
