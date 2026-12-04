# Stage 652 · `MemoryExtensions.Contains` on character spans

Run `npm run demo -- stage-652-span-contains` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

`FrameworkName..ctor` calls `MemoryExtensions.Contains<char>(ReadOnlySpan<char>, char)` to test for `','`
(#593, after [Stage 642](../stage-642-range-spans/README.md)). CoreLib's generic body [MethodDef 6509]
reinterprets the span with `MemoryMarshal.GetReference` and `Unsafe.As<char, short>`, and that was a
located -2 at IL_0040.

The call is now lowered at its call site, as `IndexOf` and `IndexOfAny` on character spans already are
(#273). `Contains` and `ContainsAny` with two needles run the same forward scan of the span's UTF-16 units.
They give `true` when it finds a match, and `false` for an empty or default span. The scan reads managed
and native views alike, so the generic body is never compiled.

The fixture is an ordinary net10.0 library:

- **ContainsString, ContainsSlice:** search a span over a string, and slices that include or exclude the
  needle.
- **ContainsEmpty:** an empty span and the default span contain nothing, not even `'\0'`.
- **ContainsArray:** a span over a `char[]` sees a later store into the array.
- **ContainsWide:** units above 0x7f and a lone surrogate compare as UTF-16 code units; case matters.
- **ContainsAnyTwo:** `ContainsAny` with two needles.

All six match the x86 CLR in Edge.

**FrameworkNameParse, FrameworkNameProfile** get past `Contains` and, with the separator `ProbabilisticMap`
removed ([Stage 655](../stage-655-split-separator-sets/README.md)), stop at the located -2 in
`Ordinal.EqualsIgnoreCase_Scalar` [CoreLib MethodDef 14333, IL_000e], lane A's `Unsafe.AddByteOffset` site.

**IndexOfAny (startup traps on #232):** two more `MemoryExtensions.IndexOfAny<char>` forms are now lowered at
the call site.

- **`IndexOfAny(span, a, b, c)`** [CoreLib 6602]: the forward character search with a third needle.
- **`IndexOfAny(span, ReadOnlySpan<char> values)`** [CoreLib 6604]: a two-span comparison mode that returns the
  first index whose unit occurs in `values`. Empty `values` never match, so the result is -1.

Both read native and managed views. **IndexOfAnyThree** searches a path for `\`, `/` and `:`, a slice for a
non-ASCII needle, and a miss. **IndexOfAnySpan** uses one, two, three, five (a `stackalloc`'d view) and zero
needles, and a miss. Both match the x86 CLR in Edge.

**SearchValues and `Contains<bool>` (the startup exception on #232).** `SearchValues.Create("0123456789")` and
`IndexOfAny` over it threw `InvalidOperationException` in a trapping build where the CLR returns, with no trap
fired. The Sv* cases reduce it step by step, each returning a code that names any exception. The throw came from
`RuntimeHelpers.IsBitwiseEquatable<T>()`, a JIT intrinsic whose IL body is `throw new InvalidOperationException()`;
`SearchValues.TryGetSingleRange` reaches it through `MemoryExtensions.Contains<bool>`. It now folds to the JIT's
answer for the resolved `T`: true for bool, char, the integers, nint/nuint and enums, false otherwise (for other
structs the flag only picks the bitwise or the Equals path, which agree). The second `Unsafe` placeholder form
(`typeof(T).ToString()` before the throw) is also a located trap now. The cases then stop at named located traps
(`As<bool, byte>`, and since Stage 821's `Unsafe.BitCast` lowering, `IndexOfAnyAsciiSearcher.ComputeAsciiState`'s
`initobj Vector128` [4, 15033, 8] for the SearchValues cases) instead of escaping, and the generic-math and
stackalloc'd `Span<bool>` steps match the CLR.
