# Stage 668 · Character byte offsets

`string.Equals(a, b, StringComparison.OrdinalIgnoreCase)` on short strings runs CoreLib's `Ordinal.EqualsIgnoreCase_Scalar`. It addresses both strings' characters as `Unsafe.AddByteOffset(ref char, offset)`. The `nint` offset local starts at `IntPtr.Zero` and grows by 4. A character location holds an element index, so `CharacterOffsetProof` must show every byte offset is even. Before this stage it couldn't, and the method was a located -2 at [CoreLib 14333, IL 0x0E]. That was the stop for `String.Split(char)`, FrameworkName and the argument checks of Stages 470, 475, 641 and 658.

The proof now covers three more things, all exact:

- **Locals:** a local (never a parameter) is even when its address is never taken and every store stores a value that's even, assuming the local is. It starts at zero, and by induction no store makes it odd.
- **`IntPtr.Zero` and `UIntPtr.Zero`:** they become the native constant 0 (`NativeWordMembers.IsZeroField`). They're `static readonly` and never assigned, so the JIT folds them too.
- **Read-only locations:** a byte offset on a read-only character location (string data) keeps it read-only, as the element forms already do.

The runner checks the following:

1. The strict build of `String.Equals(..., OrdinalIgnoreCase)` stops at an unrelated site, `IndexOfAnyAsciiSearcher.ComputeAsciiState` [CoreLib 15033, IL 0x08], a SIMD site. It was `Unsafe.BitCast` [33654, IL 0x35] until Stage 821 (51705c13) lowered that. The Split and FrameworkName stages now stop at `CompareInfo.NlsCompareStringOrdinalIgnoreCase` [CoreLib 13365, IL 0x01], the non-ASCII fallback.
2. The trapping builds have no trap in `Ordinal.EqualsIgnoreCase_Scalar`.
3. `Probe.All` covers two-unit reads, the last unit, one unit, no units and different lengths. It matches the x86 CLR in Edge without reaching a trap.

`EqualsIgnoreCase_Scalar` reads units in pairs with `ReadUnaligned<uint>(ref Unsafe.As<char, byte>(...))`. A CoreLib `Unsafe.As<char, byte>` that feeds `ReadUnaligned<uint>` directly passes the character location through unchanged. The read then takes the unit at the location and the next one, low unit first: one 4-byte load for a native view, or `owner[i] | owner[i + 1] << 16` (`NativeCharacterViewWasm.ReadPair`).

```sh
npm run demo -- stage-668-character-byte-offsets
```
