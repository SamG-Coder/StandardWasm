# Stage 721 · Ordinal compare pins

`string.CompareOrdinal(string, string)` calls CoreLib's `String.CompareOrdinalHelper` when both strings start with the same character (#232, first JIT #1409, @0x18). The helper pins both strings and compares through `char*` pointers, reading two and four characters at a time. [Decision 0112](../../docs/decisions/0112-corelib-read-only-string-pins.md)'s read-only string pins rejected it for two reasons:

- **Interleaved pins:** the first pin's pointer is still on the stack while the second pin is set up (`ldarg.1; ldflda _firstChar; stloc P2; ldloc P2; conv.u; stloc p2`). The pointer store may now sit past such a setup, whose field address and conversion only take and leave values above the first pointer.
- **Copied pointers:** the second pointer is copied (`char* b = bp`). A plain copy `ldloc p; stloc q` is now accepted when `q` passes the same proof as `p`: it is only read through, advanced or copied again, and stored nowhere else.

The reads are of the pin's frame copy, which ends in the string's terminator, exactly as the CLR's pinned characters do.

`Probe.All` compares 36-character strings that differ at positions 1, 2, 5, 13, 30 and 35, prefixes in both directions, and equal strings built separately. It also runs an ordinary library method that pins two strings and compares them through copied, advancing pointers. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-721-ordinal-compare-pins
```
