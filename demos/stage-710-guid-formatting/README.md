# Stage 710 · Guid formatting

`Guid.ToString` and `Guid.TryFormat` go through `Guid.TryFormatCore<TChar>`, which the WinForms startup trace JIT-compiles early (#232, first JIT 179). It trapped at IL 0xF7, `Vector128.Widen` over bytes. Behind that was a second stop at IL 0x1F.

## What changed

- **Constant branches after feature queries fold** (`IsaFolding.FoldConstantBranches`). C# compiles `if (Ssse3.IsSupported || AdvSimd.Arm64.IsSupported)` as `call Ssse3.get_IsSupported; brtrue L; ldc.i4.0; brfalse Scalar` once the second query is a compile-time false.
  - The first query already folded (decision 0104). The remaining `ldc.i4 c; brtrue|brfalse` now becomes an unconditional branch or a fall-through when nothing else reaches the branch.
  - The accelerated path then becomes unreachable and is removed, so its byte-lane `Vector128` code is never lowered.
  - This is exact: the branch always goes the same way.
- **Writable `Span<char>` pins** (`PinnedArrays.LowerSpan`). `fixed (TChar* dest = &MemoryMarshal.GetReference(destination))` over a writable `Span<char>` uses the byte-span pin over the `Chars` vector: the view is copied into a native block and copied back on unpin.
  - A read-only char span keeps decision 0112's proved read-only pin.
  - `GetReference<TChar>` with `TChar` closed to `char` or `byte` is recognized (`StaticByteIntrinsics.Identify`).
- **Native views pin in place.** A pinned span whose owner is null, a native view such as a `stackalloc`'d buffer, already lives in linear memory, so its start address is the pinned address. Nothing is copied back.

## Checks

A trapping build (decision 0180) runs `Probe.All` in Edge. It must return the x86 CLR's value without reaching a trap.
- **`ToString` formats:** the default, `N`, `D`, `B`, `P` and `X`, compared through FNV-1a hashes of the text.
- **`TryFormat` destinations:** a `stackalloc`'d destination (a native view), a destination one character too short (false, 0 written), and the UTF-8 form into a `byte[]`, which is `TryFormatCore<byte>`.

```sh
npm run demo -- stage-710-guid-formatting
```
