# Stage 661 · Pinned locals of closed generic methods

Run `npm run demo -- stage-661-generic-pinned-locals` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is from lane C2 of #329. CoreLib's number parsing and formatting are generic over the character type, and they pin the span's first element:

```csharp
fixed (TChar* stringPointer = &MemoryMarshal.GetReference(value))
```

The locals signature holds `!!0& pinned`. The compiler only recognised pinned byrefs of a named element type, so `Number.TryStringToNumber`, `Number.FormatFixed` and CsWin32's `SystemParametersInfo<T>(..., ref T)` were rejected at method level (the WinForms discovery list's "export ABI" sites on #232). A closed instantiation now gives the pin its argument's kind: `char` is a pinned character, `int`, `uint`, `long`, `ulong` and `nint` are pinned scalar cells, and a blittable struct is a pinned value cell (Stage 660). The existing lowerings then apply unchanged: the read-only span pin (decision 0112) and the scalar P/Invoke lend (decision 0186).

The fixture is an ordinary net10.0 library. The x86 CLR runs it against the real ucrtbase. Edge runs each kernel with `scripts/native-imports.mjs` as the registry and must return the CLR's values:

- **`CharDigits`, `EmptyCharSpan`:** a read-only scan through the pinned first `char` of a span, including an empty span.
- **`GenericIntLocal`, `GenericLongElement`:** a generic `ref T` lent to `memcpy`, for an `int` local and a `long` array element.
- **`GenericStructLocal`:** the same generic `ref T` with a struct `T`, lent as decision 0186's struct pin. `SystemParametersInfo<NONCLIENTMETRICSW>` takes this path during WinForms startup.
- **`ByteDigits`:** the same scan with `TChar = byte`. This was a located -2 until Stage 850, which lowers `GetReference<TChar>` closed to `byte` as the byte-span pin.

- **`WriteThroughCharPin`:** a write through the pinned first `char` of a writable `Span<char>`. The read-only lowering mustn't apply, and doesn't. Stage 850's copy-pin with write-back takes it, so the write reaches the array as on the CLR.
