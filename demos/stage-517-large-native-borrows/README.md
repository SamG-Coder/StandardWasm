# Stage 517 · Large native-frame borrows

Run `npm run demo -- stage-517-large-native-borrows` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is a fix forward for [decision 0158](../../docs/decisions/0158-native-value-borrows.md), from lane C2 of #329. The Stage 117 census on main `6c3754d0` threw `IndexOutOfRangeException` instead of returning a verdict. The methods were `System.Windows.Forms.SystemInformation.GetMenuFontForDpi` and `GetMenuFontHelper` (lane F found them).

Both lend `NONCLIENTMETRICSW` by `ref`. It's 504 bytes on x86: five `LOGFONTW`s, each with a fixed 32-char face name. Decision 0158 loads the whole slot into a managed cell and stores it back after the call. Those two sequences are about 240 leaf accesses, but the function's code-buffer estimate covered frame-cell loads and stores, not borrows. In a short method the emitter ran past the buffer. MethodCompiler now reserves both sequences per `BorrowNativeValue`, at the same per-byte bound as a frame-cell load or store.

The fixture is an ordinary net10.0 library with the same struct shapes. The x86 CLR runs it as the oracle, and Node and Edge must return its values:
- **`MinimalBorrow`:** the shortest body, which has the least slack. It threw before this fix.
- **`BorrowedMetrics`:** a sized local lent to a callee that reads and fills it, then read and written through its address, including the fixed char buffers.
- **`BorrowedTwice`:** two borrows of the same slot in one function.
