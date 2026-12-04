# Stage 678 · UTF-8 encoding

`Encoding.UTF8` is on the WinForms startup path (first JIT #415, #420, #561 and #563 in G4's trace on #232). This stage covers its byte counts.

- **The pin:** `UTF8Encoding.GetByteCount(string)` pins the string and passes the pointer to `GetByteCountCommon(char* pChars, int)`. [Decision 0112](../../docs/decisions/0112-corelib-read-only-string-pins.md)'s read-only pin now also allows that pointer as an input to CoreLib's own transcoding entries, `GetByteCountCommon` and `GetBytesCommon` (argument 1, read-only by contract). It also accepts `s.Length` and other virtual calls above the pointer.
- **Pointer reads:** CoreLib's `Unsafe.ReadUnaligned<T>(void*)` and `WriteUnaligned<T>(void*, T)` over a primitive `T` are now the plain `ldind`/`stind` of `T`'s width. Their IL bodies are throw placeholders that the JIT replaces, and Wasm loads and stores have no alignment requirement.

`Probe.All` counts the bytes of ASCII text and of 1-, 2-, 3- and 4-byte sequences. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

The oracle also records cases that still reach located traps:

- **`GetBytes`:** `GetBytesForSmallInput` turns its stackalloc buffer into `Span<byte>(void*, int).ToArray()` (span work, lane G1).
- **`GetString`:** `GetStringForSmallInput` pins the `byte[]` into `GetCharsCommon`, whose virtual fallback calls fail [decision 0105](../../docs/decisions/0105-benchmark-structure-members.md)'s array-pin proof.
- **Lone surrogates and invalid bytes:** these take `Encoding`'s fallback paths.

```sh
npm run demo -- stage-678-utf8-encoding
```
