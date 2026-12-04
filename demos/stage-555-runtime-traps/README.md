# Stage 555 · Located run-time traps

Run `npm run demo -- stage-555-runtime-traps` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

The owner decided on 2026-12-03 (#329, decision 0180) that methods the compiler cannot handle
become located run-time traps. The fixture is an ordinary net10.0 library.
`Probe.Unsupported` uses a TypedReference (`__makeref`/`__refvalue`), which StandardWasm does not
lower. The other entries are supported.

The runner checks:
- **Strict build:** `CompileBundleDetailed` of `CallsUnsupported` still fails with the located -2
  at `Probe.Unsupported`'s `mkrefany`.
- **Trapping build:** `CompileBundleTrapping` builds every entry and prints the build's trap
  summary. `Supported` reaches no trap. Each entry that reaches `Probe.Unsupported` traps exactly
  that method, with this message:

  `StandardWasm cannot compile 'RuntimeTraps.Probe::Unsupported' (RuntimeTraps, MethodDef 0x06000003) uses an unsupported operation at IL_0004 (StandardWasm status -2). The method fails on every call.`

  The message is also embedded as the UTF-16 literal that the stub throws.
- **Edge:** `Supported` and `SupportedBeside(0)` return the x86 CLR's values. The latter's
  untaken branch calls the trapped method, and a trap fires only when called.
  `CallsUnsupported(4)` throws a managed exception where the CLR returns 9. `TrapKind()` sees an
  InvalidProgramException.
- **Unsafe intrinsic:** `SameLocation` calls `Unsafe.AreSame<int>`, a JIT intrinsic whose CoreLib
  body is a placeholder (`throw new PlatformNotSupportedException()`). It used to reach that
  placeholder, which became a located trap. Since lane C3b's Stage 698 (d5c1c0a9, 2026-12-04), UnsafeCalls
  lowers AreSame over managed locations, so `SameLocation` builds without traps and returns the
  x86 CLR's 1 in Edge.
- **Trap global:** the module's exported `\0trapMethod` global then reads 1, naming trap 1 as the
  one that fired. It reads 0 after `SupportedBeside(0)`, and a module without traps has no such
  global.

The fixture does not read `Exception.Message` in the guest. That getter's formatting path reaches
CoreLib's SearchValues code, which still has -1 (malformed) sites, and -1 stays a build failure.
Results go to `artifacts/stage-555-runtime-traps/results.json`.
