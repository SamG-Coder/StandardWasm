# Stage 679 · String first character

CoreLib's `String.GetRawStringData()` [CoreLib 2517] and `GetPinnableReference()` [2516] are `ldarg.0; ldflda _firstChar; ret`. `String.IndexOf(char)` [2678] starts the same way. All three are on the WinForms startup path (first JIT #127, #175 and #652 in G4's trace on #232). No string lowering claimed a bare `ldflda String::_firstChar` (#502), so each was a located -2.

Now any such `ldflda` in CoreLib becomes a `CharacterLocation` over the string's own `Chars` array at index 0. Reads and writes through it act on the string, as on the CLR. A null string throws `NullReferenceException` at the `ldflda`, using the checked form of `TakeFreshCharacterLocation`.

One difference stays explicit. The CLR string ends in a `'\0'` at index `Length`, and the `Chars` array doesn't. Reading that terminator through the location throws `IndexOutOfRangeException` instead of returning 0. It fails loudly, never with a value. [Decision 0112](../../docs/decisions/0112-corelib-read-only-string-pins.md)'s pins copy the terminator, so they are unaffected.

This .NET 10 library runs string operations that reach these methods: a span's first unit, concatenation and substrings. A decision 0180 trapping build must have no trap in `GetPinnableReference` or `GetRawStringData`, and `Probe.All` must match the x86 CLR in Edge without reaching a trap.

`Replace`, `ToUpperInvariant` and `IndexOf(char)` are in the oracle but not in `All`. In Edge they reach a located trap in CoreLib's generic `Unsafe.Add` [33651] on their vectorized paths, which is another lane's site. [Stage 658](../stage-658-calendar-eras/README.md)'s calendar steps now get past `String.IndexOf(char)` and stop at `Unsafe.BitCast` [33654, IL 0x35].

```sh
npm run demo -- stage-679-string-first-char
```
