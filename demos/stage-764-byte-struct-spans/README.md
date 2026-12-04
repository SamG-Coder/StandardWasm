# Stage 764 · SpanReader structs from bytes

Run `npm run demo -- stage-764-byte-struct-spans` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is from lane C2 of #329, decision 0222. System.Drawing's `Icon.Initialize` runs for every form's default icon. It parses the icon directory with System.Private.Windows.Core's `SpanReader<byte>`. This stage covers its struct reads, `TryRead<TValue>(out TValue)` via `Unsafe.ReadUnaligned`, and the reader's private `UnsafeAdvance`, which writes `_unread` through `UncheckedSlice(ref ReadOnlySpan<T>, ...)`.

The fixture declares `System.SpanReader<T>` with the real methods' exact IL shapes, plus the ICONDIR and ICONDIRENTRY structs. The x86 CLR runs it, and Edge must return the same values:

- **`TwoHeaders`:** two ICONDIR reads back to back. The second sees the first's advance, and a third finds too few bytes.
- **`ShortData`:** fewer bytes than one header, so `TryRead` returns false.

The entries span (`TryRead<TValue>(count, out ReadOnlySpan<TValue>)` with `get_Item` + `ldobj`, Icon.Initialize IL 0xF6) is the next step of decision 0222.
