# Stage 600 · String.TryGetSpan

Run `npm run demo -- stage-600-string-try-get-span` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib's public ordinal searches take their window with an internal helper,
`bool String.TryGetSpan(int startIndex, int count, out ReadOnlySpan<char> slice)`:

```
ldarg source; ldarg startIndex; ldarg count; ldloca.s slice; callvirt String::TryGetSpan
```

The WinForms census located 15 of these `ldloca.s` sites (#329, swarm G1): eight in
`CompareInfo.Compare`, six in `CompareInfo.IndexOf` and one in `Ordinal.IndexOf`. The out argument is
always a `ReadOnlySpan<char>` local that nothing else addresses. So the call lowers to record 701,
`StringTryGetSpan` (`[String, I32, I32] -> [I32]`), which writes that span local directly, and no
managed address exists. It has CoreLib's semantics:

- **Null receiver:** `NullReferenceException`, as the `callvirt` raises it.
- **Out of range:** when `(ulong)(uint)startIndex + (uint)count > (uint)Length`, the slice is the
  default span and the result is false. The sum is 64-bit, so a negative count or two large
  values never wrap into range.
- **In range:** otherwise the slice views characters `[startIndex, startIndex + count)` of the
  string and the result is true.

## Fixture

An ordinary net10.0 library calls the public APIs that reach `TryGetSpan`:

- `string.IndexOf(string, int, int, StringComparison.Ordinal)` (`Ordinal.IndexOf`);
- `CompareInfo.IndexOf(string, string, int, int, CompareOptions.Ordinal)`;
- `CompareInfo.Compare(string, int, int, string, int, int, CompareOptions.Ordinal)`.

The cases cover a match inside the window, a match that ends past the window, an empty window at
the end of the string, and ranges that fail: one past the end, a negative count, and
`int.MaxValue + int.MaxValue`. A failed range must raise `ArgumentOutOfRangeException` from the
caller.

## Trapping build

These callers also reach branches that belong to other #329 groups, such as ICU and NLS
comparison, ignore-case casing tables and pinned span references. So the runner builds each entry
with decision 0180's opt-in `CompileBundleTrapping` and records the trap summary. It requires:

- **No trapped caller:** no trap names `String.TryGetSpan`, `Ordinal.IndexOf`,
  `CompareInfo.IndexOf` or `CompareInfo.Compare`.
- **No trap fires:** every probe returns the x86 CLR's value in Edge, and the module's
  `\0trapMethod` global stays 0.
