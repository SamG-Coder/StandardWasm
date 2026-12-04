# Stage 669 · String hash pins

`Dictionary<string, TValue>` with the default comparer hashes keys with CoreLib's `String.GetNonRandomizedHashCode` [CoreLib 2471]. This is the first trapped method the WinForms reference app runs at startup (first JIT #58 in G4's trace on #232). It does `fixed (char* src = &_firstChar)` and walks the string as `uint` words, two UTF-16 units at a time. For an odd length, the last word includes the terminating `'\0'`.

[Decision 0112](../../docs/decisions/0112-corelib-read-only-string-pins.md)'s read-only pin copies the units, with a zeroed terminator, to the frame's shadow stack, and is exact when nothing writes through the pointer. Three extensions cover this method, and the read-only proof is otherwise unchanged:

- **Pin source:** String's own `ldflda _firstChar` on the string below it, the same `[String] -> pin` as the `GetPinnableReference`/`GetRawStringData` calls.
- **Pointer store:** the pointer's store may follow balanced stores of other locals. Roslyn stores the two hash seeds between `conv.u` and `stloc ptr`.
- **Advance:** besides reads through the pointer, it may be advanced as `ptr = ptr + <value-only offset>` (`ptr += 2`). The copy ends in the zeroed terminator, so the odd-length read sees the same `'\0'` the CLR does.

This .NET 10 library builds a `Dictionary<string, string>` over keys of every length from 0 to 9. It covers lookups, keys rebuilt by concatenation, and missing keys (prefixes, last-unit differences, case). A decision 0180 trapping build must have no trap in `GetNonRandomizedHashCode`, and `Probe.All` must match the x86 CLR in Edge without reaching a trap.

```sh
npm run demo -- stage-669-string-hash-pins
```
