# Stage 561 · Span index through a ref

Run `npm run demo -- stage-561-span-index-through-ref` on Windows with the .NET 10 SDK, the x86
.NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from
the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib's `ParseNumbers.GrabInts(int radix, ReadOnlySpan<char> s, ref int i, bool isUnsigned)`
reads `s[i]` with the cursor behind a `ref int`:

```
ldarga.s 1     // s
ldarg.2        // ref int i
ldind.i4
call ReadOnlySpan<char>::get_Item
```

Swarm G1 found this site on #329. It stopped 119 reached WinForms methods (GrabLongs has the same
shape). Element accessors already accepted an index that is a local, a constant, a field read or
simple arithmetic. These all leave the span descriptor unchanged between the address and the call,
so the descriptor can be read once. Now the index can also be an `ldind.i4` or `ldind.u4` through
another local or argument. That read produces an Int32 value from a different cell, so the same
proof holds. The element access itself is unchanged: an out-of-range index still raises
`IndexOutOfRangeException`.

Cases:
- **ParseTwoNumbers, ParseEmpty:** GrabInts' loop over a string's `ReadOnlySpan<char>`. The
  cursor advances through the caller's `ref int`.
- **CountThroughRef:** a writable `Span<int>` element, `counts[slot] += by`, with `ref int slot`.
- **OutOfRange:** `s[i]` past the end throws `IndexOutOfRangeException` and is caught.

On main, all four were a located -2 at the span's `ldarga`. They now match the x86 CLR in Edge.
