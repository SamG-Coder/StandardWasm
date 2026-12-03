# Stage 516 · Native-frame prerequisites of Image.FromStream

Run `npm run demo -- stage-516-native-frame-borrows` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is [decision 0165](../../docs/decisions/0165-native-frame-prerequisites-of-image-streams.md), from lane C2 of #329 (#448 phase 3). A single-method probe of `Image.FromStream(MemoryStream)` stopped at three native-frame shapes, each a census site. This stage reproduces each one in an ordinary net10.0 library.

The x86 CLR runs it against the real kernel32 and ucrtbase. Node and Edge run each kernel with `scripts/native-imports.mjs` as the registry and must return the CLR's values:
- **`CrossAssemblyPointees`:** `FileTimeToSystemTime(FILETIME*, SYSTEMTIME*)` with both structs defined in `FrameLibrary`, so the P/Invoke's pointees are TypeRefs. That's the shape of CsWin32's `GpImage*` in GDI+.
- **`CrossAssemblyEnumAddress`, `EnumAddress`, `ByteEnumAddress`, `LongEnumAddress`:** `&enumLocal` passed to `memcpy`, as `GdipGetImageType(image, &imageType)` does. The enum's integer cell holds the bytes.
- **`ScopedConversion`:** `using var scope = new Scope(42); return Observe(scope);` over a reduced `ComScope<T>`. Dispose clears the field through `op_Implicit : void**`, which gives the local a native slot. The read-only `op_Implicit : nint` inside the try is lent that slot.

These stay a located -2:
- **`RejectWritingStaticBorrow`:** a static member writes through its `ref` argument inside the try.
- **`RejectConversionAfterDispose`:** a borrow after the finally's Dispose already took the slot's address.

Not covered: the six-type exception filter in `Image.GetAnimatedGifRawData`, which belongs to swarm G6 and is the next stop of `Image.FromStream`.
