# Stage 502 · Stackalloc initializers

Run `npm run demo -- stage-502-stackalloc-initializers` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

A `stackalloc` with an element initializer, `stackalloc byte[] { 1, 2, 3 }`, compiled to -2 (#273). Roslyn
allocates the block with `localloc` and fills it in one of four ways. Each way now lowers to linear memory:

| Initializer | Roslyn IL | Lowering |
| --- | --- | --- |
| distinct byte constants | `ldsflda <RVA field>; ldc N; unaligned. cpblk` | `memory.init` from the static data segment (record 581) |
| distinct wider constants | `RuntimeHelpers.CreateSpan<T>`, then `ReadOnlySpan<T>[0]` as the `cpblk` source | the same `memory.init`; the temporary span is never built |
| one repeated constant | `ldc value; ldc N; initblk` | `memory.fill` (record 580) |
| run-time values | one `stind` per element | existing indirect stores |

`unaligned.` before `cpblk` or `initblk` is only an alignment hint, which Wasm block operations do not need.
`cpblk` shares `Unsafe.CopyBlockUnaligned`'s record. A managed destination, or `unaligned.` before any other
instruction, is still -2. The RVA copy is used only when no branch enters the pattern, the count is within
the field's data and the `CreateSpan` temporary has no other use.

`ReadOnlySpan<byte>(void*, int)` and `Span<byte>` → `ReadOnlySpan<byte>` over native memory now read through
the native view. Previously, a read cast the view's null owner and trapped.

- **Constants, Repeated, Computed:** byte initializers of each form, folded through a `ReadOnlySpan<byte>`.
- **Integers, Characters:** `int` and `char` initializers.
- **Pointer:** `byte* p = stackalloc byte[] { ... }` read through `new ReadOnlySpan<byte>(p, 6)`.

All six results match the CLR.
