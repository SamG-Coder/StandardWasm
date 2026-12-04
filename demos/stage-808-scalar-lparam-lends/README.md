# Stage 808 · Scalar LPARAM lends

Run `npm run demo -- stage-808-scalar-lparam-lends` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for #232's startup row `PInvokeCore.SendMessage`
@0x1.

CsWin32's `SendMessage<THwnd, TLParam>(…, ref TLParam lParam)` pins `ref TLParam` and hands its address,
as an LPARAM, to a managed overload. Stage 667 (decision 0186's managed-lend amendment) lends a struct
`TLParam` across that call. WinForms also instantiates it with scalars, for example
`SendMessage<TextBoxBase, int>` and `SendMessage<RichTextBox, int>`. Their pinned local is an `int32&`,
so the stub stayed -2.

## What changed

- **`LendScalarBegin` (786).** It is the scalar form of `LendValueBegin`. A stub whose pinned local is
  an `Int32`, `Int64` or native int cell lends that cell from the pointer load until the managed call
  two records later returns.
  - The lend is a shadow-stack copy made by decision 0186's scalar lend (`ScopedScalarPinWasm`), which
    the call publishes back.
- **Call sites.** Every call to a lending stub must still pass `ldloca L` of an exclusive frame local.
  Under Stage 667's rule, that local may now be a scalar (`int`, `long` or native int) as well as a
  struct.
  - A field argument, or a local with another address use, keeps the located -2. Without that, managed
    code inside the call could reach the location without going through the copy.

## Kernels

The x86 CLR runs the fixture; Edge must return the same values, and the `Reject*` kernels must stay
diagnosed (-2).

| Kernel | Checks |
| --- | --- |
| `IntLParam` | an `int` read and rewritten through LPARAM (EM_GETSEL-style) |
| `LongLParam`, `NativeIntLParam` | `long` and native int lends |
| `TwoMessages` | two lends in one method |
| `RejectFieldArgument` | `ref box.Selection`: a field, not an exclusive local |
| `RejectSecondAddress` | a local whose address is also taken elsewhere |
