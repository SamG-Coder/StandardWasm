# Stage 540 · String hash codes

Run `npm run demo -- stage-540-string-hash-codes` on Windows with the .NET 10 SDK, the x86 runtime,
Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll`
natively and set `STANDARDWASM_COMPILER_PATH`.

CoreLib's `String.GetHashCode` (reached from `ConcurrentDictionary<string, …>` and `Dictionary`)
hashes the string's UTF-16 bytes with Marvin:

```csharp
Marvin.ComputeHash32(ref Unsafe.As<char, byte>(ref _firstChar), (uint)_stringLength * 2, (uint)seed, (uint)(seed >> 32))
```

A string's `Chars` array has no byte view. The compiler gives Marvin's own IL one:

- **The byte view:** `ldflda String._firstChar; call Unsafe.As<char, byte>` becomes a byte location
  over a fresh little-endian copy of the characters. Strings are immutable, and this byte location
  admits no stores, so it reads exactly what the CLR's view of the same memory holds.
- **The length:** `ldfld String._stringLength` is the string's length.
- **Marvin's reads:** `Unsafe.ReadUnaligned<uint>(ref byte)` and `Unsafe.Add(ref byte, int)` over
  byte locations.

Marvin's seed comes from `BCryptGenRandom`. The stage host answers it with fixed bytes, and the
oracle computes each expected hash with CoreLib's own `System.Marvin.ComputeHash32` and that seed.
A fixed seed is exact here: the CLR draws a fresh seed per process, so absolute string hash codes
are never portable across runs, and only the algorithm over a given seed is compared.
Node and Edge must return exactly those hashes for an empty string, odd-length, even-length, long
and non-ASCII strings. Equal strings built differently must hash equally, and two near-identical
strings differently, as on the x86 CLR.
