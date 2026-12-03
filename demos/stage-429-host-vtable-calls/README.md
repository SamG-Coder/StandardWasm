# Stage 429 · Host calls into guest vtables

Run `npm run demo -- stage-429-host-vtable-calls` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is phase 2b of #448 ([decision 0148](../../docs/decisions/0148-unmanaged-vtable-calls.md), item 3). When WinForms hands native code a managed COM object, native code calls the object's vtable. For example, `Image.FromStream` gives GDI+ an `IStream` whose Read, Seek and Stat are `[UnmanagedCallersOnly]` statics. In the browser, that native code is the host, so the host must be able to call a guest vtable slot it reads from memory 0.

How it works:
- **Compiler (`VtableDispatchers`).** For each word ABI (decision 0107) among the address-taken functions, the module exports one dispatcher, `standardwasm:callback:<abi>(slot, word...)`. The dispatcher loads the slot's funcref from table 2 and finds the matching function type with `ref.test`. It boxes the words, calls with `call_ref` and unwraps the result. A slot of no candidate type traps. A managed exception escaping the target traps too, as the CLR fail-fasts.
- **Host.** `guest-callbacks.mjs` binds the dispatchers once the instance exists. `callVtable(memory, object, slot, words)` reads `object->vtable[slot]` and calls it through the dispatcher, or through the host registries if it holds a host token.
- **First consumer.** shlwapi's `IStream_Read` and `IStream_Size` (`stream-helpers.mjs`) call the stream's own Read and Stat, as Windows' shlwapi does.

The fixture is an ordinary net10.0 library that builds a managed `IStream` in native memory the way WinForms' COM-callable wrappers do. The x86 CLR runs it against the real shlwapi as the oracle, and Edge must return its values:
- **`ReadThroughShlwapi`:** a 5-byte `IStream_Read` (S_OK), then a 5-byte read with only 3 bytes left, which `IStream_Read` reports as `E_FAIL`. The kernel also checks the bytes, the number of Read calls and the stream position.
- **`ReadFailure`:** a Read that returns `STG_E_ACCESSDENIED`, whose HRESULT comes back unchanged.
- **`SizeThroughShlwapi`:** `IStream_Size` through Stat's `STATSTG.cbSize`.

Not covered yet: Seek, whose `LARGE_INTEGER` argument is two words, and GDI+ itself (`Image.FromStream`, Stage 501).
