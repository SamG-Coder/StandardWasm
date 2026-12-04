# Stage 807 · Byref argument pins

Run `npm run demo -- stage-807-byref-argument-pins` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for #232's startup rows
`PInvoke.DrawThemeBackground` @0x2 and `PInvoke.GetThemeBackgroundContentRect` @0x8. CsWin32's
friendly overloads pin a `ref` or `in` struct parameter with `fixed (T* p = &arg)` and pass the pointer
to the P/Invoke. Decision 0186's struct amendment lent one pinned struct per call, along a straight
path from the pin to the call. Two shapes fell outside that:

- **Several struct pins on one call.** `GetThemeBackgroundContentRect(…, in RECT bounds, out RECT
  content)` pins both rectangles.
  - The first pin still rewrites the call to `CallPinnedValueNative`.
  - Each further pin of the same call becomes a `JoinPinnedValue` record, which names the call and
    its argument position and plan.
  - The call lends every joined struct first, each into its own shadow-stack copy with its own
    scratch locals, then its own pin.
  - After the host call it publishes its own pin, then the joined copies in reverse order.
- **An optional pointer argument.** `DrawThemeBackground(…, in RECT rect, RECT? clip)` passes
  `clip.HasValue ? &clipValue : null` between the pinned pointer and the call.
  - The pin matcher accepts exactly that shape as one argument push: a conditional whose two arms
    each push one simple value (loads, constants, frame addresses, conversions) and rejoin before
    the call.
  - The ternary's own branch records and targets are exempt from the no-branch rule. Any other
    branch keeps the located -2.

The lend copies happen at the call, as before: nothing between the pin and the call can write through
the pinned location (`in`), and the native callee writes only through the copies, which are published
before managed IL resumes.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) declares CsWin32-shaped wrappers over the real
`user32` and `uxtheme` entries. A trapping build (decision 0180) runs `Probe.All` in Edge. It must
return the x86 CLR's value without reaching a trap.

| Kernel | Checks |
| --- | --- |
| `WheelLines`, `HoverWidth` | `SystemParametersInfo<T>(…, ref T)` for `uint` and `int`: a pinned generic scalar |
| `ContentRectInvalidTheme` | `GetThemeBackgroundContentRect` with both pins on a null theme (`E_HANDLE`) |
| `DrawInvalidTheme` | `DrawThemeBackground` with and without a clip on a null theme |
| `ContentRect` | `OpenThemeData(NULL, "BUTTON")`: the content rectangle written through the lent `out RECT` from the lent `in RECT` bounds |
| `DrawButton` | a push button drawn through the lent `in RECT` into a memory DC, unclipped and then clipped to 10 columns, read back with `GetPixel` |
