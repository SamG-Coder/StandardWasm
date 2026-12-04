# Stage 678 · UTF-8 encoding

`Encoding.UTF8` is on the WinForms startup path (first JIT #415, #420, #561 and #563 in G4's trace on #232). This stage covers its byte counts and `GetBytes`.

- **The pin:** `UTF8Encoding.GetByteCount(string)` pins the string and passes the pointer to `GetByteCountCommon(char* pChars, int)`. [Decision 0112](../../docs/decisions/0112-corelib-read-only-string-pins.md)'s read-only pin now also allows that pointer as an input to CoreLib's own transcoding entries, `GetByteCountCommon` and `GetBytesCommon` (argument 1, read-only by contract). It also accepts `s.Length` and other virtual calls above the pointer.
- **Stackalloc span:** `GetBytesForSmallInput` encodes into a stackalloc buffer, then wraps it as `new Span<byte>(ref *pDestination, bytesWritten)`. That passes an unmanaged pointer to the internal `Span<T>(ref T, int)` constructor, which is valid but unverifiable IL. When a native-pointer local reaches that constructor only by fallthrough, the span is now the native byte view that `Span<T>(void*, int)` builds. `Span<byte>.ToArray()` then copies it out (lane G1's Stage 659).
- **Writable `ref byte` parameters:** `Utf8Utility.TranscodeToUtf8` passes its `byte*` output to `ref byte` writers such as `WriteTwoUtf16CharsAsTwoUtf8ThreeByteSequences`. These store through the parameter with `Unsafe.WriteUnaligned<uint>` and `Unsafe.Add`. A `ref byte` parameter is normally the read-only `StaticByteLocation`. A non-virtual method's `ref byte` parameter now becomes a `WritableByteLocation` when its body provably uses it only through `ldind.u1`, `stind.i1`, `Unsafe.Add`/`AddByteOffset<byte>` (followed) and `WriteUnaligned<ushort|uint>(ref byte, T)`, and writes through it at least once. Read-only bytes (string or RVA data) are not assignable to it, so writing through them stays -2.
- **Native pointers as `ref byte`:** a native-pointer local passed directly as a writable `ref byte` argument becomes a byte location with a null owner, holding the native byte address (the native-view form from #273). `WriteUnaligned<ushort|uint>(ref byte, T)` stores to linear memory for such a location. For a managed location it writes the owner's bytes little-endian; a write past the owner traps, where the CLR's would corrupt memory.
- **Pointer reads:** CoreLib's `Unsafe.ReadUnaligned<T>(void*)` and `WriteUnaligned<T>(void*, T)` over a primitive `T` are now the plain `ldind`/`stind` of `T`'s width. Their IL bodies are throw placeholders that the JIT replaces, and Wasm loads and stores have no alignment requirement.

`Probe.All` counts and encodes the bytes of ASCII text and of 1-, 2-, 3- and 4-byte sequences. It also runs the same writer shape in an ordinary library: a `ref byte` parameter written through `Unsafe.WriteUnaligned`, `Unsafe.Add` and a plain store, given a stackalloc buffer's pointer and then an array element. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

The oracle also records cases that still reach located traps:

- **`GetString`:** `GetStringForSmallInput` pins the `byte[]` into `GetCharsCommon`, whose virtual fallback calls fail [decision 0105](../../docs/decisions/0105-benchmark-structure-members.md)'s array-pin proof.
- **Lone surrogates and invalid bytes:** these take `Encoding`'s fallback paths.

```sh
npm run demo -- stage-678-utf8-encoding
```
